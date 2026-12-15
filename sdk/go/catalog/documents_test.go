package catalog

import (
	"context"
	"encoding/json"
	"errors"
	"net/http"
	"net/http/httptest"
	"os"
	"path/filepath"
	"reflect"
	"strings"
	"sync"
	"testing"
	"time"
)

// levimcServer serves the real files of conformance/: LeviLamina's file at
// /api/v5/mods/<id>/index.json and the lists of versions of the client at
// /api/v5/mc/<kind>/versions/index.json, with an ETag; requests counts the
// requests by path and conditional those answered 304.
type levimcServer struct {
	*httptest.Server
	mu          sync.Mutex
	docs        map[string][]byte
	requests    map[string]int
	conditional int
}

func newLevimcServer(t *testing.T) *levimcServer {
	t.Helper()
	read := func(path string) []byte {
		b, err := os.ReadFile(conformanceRoot(filepath.FromSlash(path)))
		if err != nil {
			t.Fatal(err)
		}
		return b
	}
	s := &levimcServer{requests: map[string]int{}, docs: map[string][]byte{
		"/api/v5/mods/github.com/LiteLDev/LeviLamina/index.json": read("catalog/mods/github.com/LiteLDev/LeviLamina/index.json"),
		"/api/v5/mc/gdk/versions/index.json":                     read("mc/gdk-versions.json"),
		"/api/v5/mc/android/versions/index.json":                 read("mc/android-versions.json"),
	}}
	s.Server = httptest.NewServer(http.HandlerFunc(func(w http.ResponseWriter, r *http.Request) {
		s.mu.Lock()
		defer s.mu.Unlock()
		s.requests[r.URL.Path]++
		body, ok := s.docs[r.URL.Path]
		if !ok {
			http.NotFound(w, r)
			return
		}
		etag := `"` + strings.ReplaceAll(strings.Trim(r.URL.Path, "/"), "/", "-") + `"`
		w.Header().Set("ETag", etag)
		if r.Header.Get("If-None-Match") == etag {
			s.conditional++
			w.WriteHeader(http.StatusNotModified)
			return
		}
		_, _ = w.Write(body)
	}))
	t.Cleanup(s.Close)
	return s
}

func (s *levimcServer) client() *Client {
	return &Client{BaseURL: s.URL + "/api/v5/mods/", MCBaseURL: s.URL + "/api/v5/mc/", HTTP: s.Client(), Platform: testPlatform}
}

func (s *levimcServer) count(path string) int {
	s.mu.Lock()
	defer s.mu.Unlock()
	return s.requests[path]
}

// The loader list is LeviLamina's file of the catalogue, read with the
// client's HTTP client (protocol/lip-catalog.md, "Compatibility of the
// client").
func TestFetchLoaderDB(t *testing.T) {
	srv := newLevimcServer(t)
	db, err := srv.client().FetchLoaderDB(context.Background())
	if err != nil {
		t.Fatal(err)
	}
	if got := db.Versions("1.21.132.1"); len(got) != 10 || got[0] != "1.9.9" || got[9] != "1.9.0" {
		t.Fatalf("Versions(1.21.132.1) = %v", got)
	}
	if n := srv.count("/api/v5/mods/github.com/LiteLDev/LeviLamina/index.json"); n != 1 {
		t.Fatalf("requests = %d", n)
	}
	missing := &Client{BaseURL: srv.URL + "/nothing/", HTTP: srv.Client()}
	if _, err := missing.FetchLoaderDB(context.Background()); !errors.Is(err, ErrPackageNotFound) {
		t.Fatalf("no file: %v", err)
	}
	srv.Close()
	if _, err := srv.client().FetchLoaderDB(context.Background()); !errors.Is(err, ErrIndexUnavailable) {
		t.Fatalf("offline: %v", err)
	}
}

// A Source keeps LeviLamina's file and the lists of versions of the client
// as it keeps the catalogue: fresh for MaxAge, then revalidated, a 304
// keeping it, and the cached copy, however old, when the server cannot be
// reached. The catalogue's own documents stay in the cache beside them.
func TestSourceKeepsDocuments(t *testing.T) {
	srv := newLevimcServer(t)
	now := time.Date(2026, 12, 15, 12, 0, 0, 0, time.UTC)
	cache := &Cache{Path: filepath.Join(t.TempDir(), "catalog.json")}
	if err := cache.Save([]*Detail{detail(t, fixtureHolo)}, now); err != nil {
		t.Fatal(err)
	}
	src := &Source{Client: srv.client(), Cache: cache, Now: func() time.Time { return now }}
	ctx := context.Background()
	llPath := "/api/v5/mods/github.com/LiteLDev/LeviLamina/index.json"
	gdkPath := "/api/v5/mc/gdk/versions/index.json"

	db, stale, err := src.LoaderDB(ctx, false)
	if err != nil || stale || len(db.Versions("1.26.60.05")) != 15 {
		t.Fatalf("loader list = %v, stale %v, %v", db, stale, err)
	}
	versions, stale, err := src.ClientVersions(ctx, "WIN-X64", false)
	if err != nil || stale || len(versions) != 96 || versions[0] != (ClientVersion{Version: "1.26.70.03"}) {
		t.Fatalf("client versions = %d, stale %v, %v", len(versions), stale, err)
	}
	if games := SetupGames(versions); len(games) != 34 || !CanSetUp(versions)("1.26.60.5") || CanSetUp(versions)("1.27.0.22") {
		t.Fatalf("setup games = %d", len(games))
	}
	android, _, err := src.ClientVersions(ctx, "android-arm64", false)
	if err != nil || len(android) != 413 {
		t.Fatalf("android = %d, %v", len(android), err)
	}
	if none, _, err := src.ClientVersions(ctx, "linux-x64", false); err != nil || len(none) != 0 {
		t.Fatalf("linux-x64 = %v, %v", none, err)
	}

	// Fresh: no request.
	now = now.Add(9 * time.Minute)
	if _, _, err := src.LoaderDB(ctx, false); err != nil || srv.count(llPath) != 1 {
		t.Fatalf("fresh: %d requests, %v", srv.count(llPath), err)
	}
	if _, _, err := src.GDKVersions(ctx, false); err != nil || srv.count(gdkPath) != 1 {
		t.Fatalf("fresh gdk: %d requests, %v", srv.count(gdkPath), err)
	}
	// Then revalidated: a 304 keeps it.
	now = now.Add(2 * time.Minute)
	db, stale, err = src.LoaderDB(ctx, false)
	if err != nil || stale || srv.count(llPath) != 2 || srv.conditional != 1 || len(db) != 8 {
		t.Fatalf("revalidated: %d requests, %d conditional, %v", srv.count(llPath), srv.conditional, err)
	}
	// A refresh asks again at once.
	if _, _, err := src.LoaderDB(ctx, true); err != nil || srv.count(llPath) != 3 {
		t.Fatalf("refresh: %d requests, %v", srv.count(llPath), err)
	}
	// The catalogue's details are still there.
	if details, _, err := cache.Load(); err != nil || len(details) != 1 {
		t.Fatalf("details = %d, %v", len(details), err)
	}

	// Offline: the cached copy, however old, with the error.
	srv.Close()
	now = now.Add(48 * time.Hour)
	db, stale, err = src.LoaderDB(ctx, false)
	if !stale || err == nil || len(db) != 8 {
		t.Fatalf("offline loader list = %d games, stale %v, %v", len(db), stale, err)
	}
	gdk, stale, err := src.GDKVersions(ctx, false)
	if !stale || err == nil || gdk == nil || len(gdk.Release) != 34 || len(gdk.Preview) != 62 {
		t.Fatalf("offline gdk = %+v, stale %v, %v", gdk, stale, err)
	}
	if android, stale, err := src.AndroidVersions(ctx, false); !stale || err == nil || len(android["arm64-v8a"]) != 413 {
		t.Fatalf("offline android = %d, stale %v, %v", len(android["arm64-v8a"]), stale, err)
	}
	empty := &Source{Client: src.Client, Cache: &Cache{Path: filepath.Join(t.TempDir(), "none.json")}}
	if db, stale, err := empty.LoaderDB(ctx, false); db != nil || stale || !errors.Is(err, ErrIndexUnavailable) {
		t.Fatalf("offline without a copy = %v, stale %v, %v", db, stale, err)
	}
}

// A cache of documents of another version of the catalogue (without "api":
// 5) is not read.
func TestCacheOfAnotherAPI(t *testing.T) {
	path := filepath.Join(t.TempDir(), "catalog.json")
	old := `{"fetchedAt":"2026-01-01T00:00:00Z","details":[` + fixtureHolo + `]}`
	if err := os.WriteFile(path, []byte(old), 0o644); err != nil {
		t.Fatal(err)
	}
	cache := Cache{Path: path}
	if _, _, err := cache.Load(); err == nil {
		t.Fatal("a cache without the API version was read")
	}
	if err := cache.Save([]*Detail{detail(t, fixtureHolo)}, time.Now()); err != nil {
		t.Fatal(err)
	}
	b, _ := os.ReadFile(path)
	var doc struct {
		API int `json:"api"`
	}
	if json.Unmarshal(b, &doc) != nil || doc.API != 5 {
		t.Fatalf("cache = %s", b)
	}
	if details, _, err := cache.Load(); err != nil || len(details) != 1 {
		t.Fatalf("details = %d, %v", len(details), err)
	}
}

// The documents of the lists of versions are read as the protocol reads
// them; the members it does not define are kept as given.
func TestParseMCVersions(t *testing.T) {
	gdk := ParseGDKVersions([]byte(`{"release":[{"version":"1.26.70.03","urls":["http://a/x.msixvc"],"timestamp":1796752016,"md5":"ae"},
		{"version":7},"x"],"preview":"none"}`))
	if !reflect.DeepEqual(gdk, &GDKVersions{Release: []GDKVersion{{Version: "1.26.70.03", URLs: []string{"http://a/x.msixvc"},
		Timestamp: 1796752016, MD5: "ae"}}, Preview: []GDKVersion{}}) {
		t.Fatalf("gdk = %+v", gdk)
	}
	android := ParseAndroidVersions([]byte(`{"arm64-v8a":[{"code":972606004,"version":"1.26.60.4","beta":false},{"code":1,"version":null}],"x86":{}}`))
	if !reflect.DeepEqual(android, AndroidVersions{"arm64-v8a": {{Code: 972606004, Version: "1.26.60.4"}}}) {
		t.Fatalf("android = %+v", android)
	}
	if len(ParseGDKVersions([]byte(`[]`)).ClientVersions()) != 0 || len(ParseAndroidVersions([]byte(`nope`))) != 0 {
		t.Fatal("a document that is not an object has no versions")
	}
	if ClientVersionsURL("Android-Arm64") != "https://levimc.org/api/v5/mc/android/versions/index.json" ||
		ClientVersionsURL("win-x64") != "https://levimc.org/api/v5/mc/gdk/versions/index.json" || ClientVersionsURL("linux-x64") != "" {
		t.Fatal("ClientVersionsURL")
	}
}
