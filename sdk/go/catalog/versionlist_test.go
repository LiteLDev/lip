package catalog

import (
	"bytes"
	"context"
	"encoding/json"
	"errors"
	"io"
	"net/http"
	"os"
	"path/filepath"
	"slices"
	"strings"
	"sync"
	"testing"

	"github.com/LiteLDev/lip/sdk/go/ids"
)

// recorder is an http.RoundTripper that serves files of conformance/ by URL
// and records every URL asked for; any other URL is a 404.
type recorder struct {
	mu    sync.Mutex
	urls  []string
	files map[string]string
}

func (r *recorder) RoundTrip(req *http.Request) (*http.Response, error) {
	r.mu.Lock()
	r.urls = append(r.urls, req.URL.String())
	r.mu.Unlock()
	status, body := http.StatusNotFound, []byte("not found")
	if f, ok := r.files[req.URL.String()]; ok {
		b, err := os.ReadFile(filepath.Join("..", "..", "..", "conformance", filepath.FromSlash(f)))
		if err != nil {
			return nil, err
		}
		status, body = http.StatusOK, b
	}
	return &http.Response{StatusCode: status, Header: http.Header{}, Body: io.NopCloser(bytes.NewReader(body)),
		Request: req}, nil
}

func recordingClient(files map[string]string) (*Client, *recorder) {
	r := &recorder{files: files}
	return NewClientWithHTTP(&http.Client{Transport: r}), r
}

// checkOnlyLevimc fails unless every URL asked for is one of want, all of
// levimc.org, and none of a repository.
func checkOnlyLevimc(t *testing.T, r *recorder, want ...string) {
	t.Helper()
	for _, u := range r.urls {
		if !strings.HasPrefix(u, "https://levimc.org/api/v5/") || strings.Contains(u, ".git/") ||
			strings.Contains(u, "info/refs") || !slices.Contains(want, u) {
			t.Errorf("unexpected request %s", u)
		}
	}
	if len(r.urls) == 0 {
		t.Error("no request")
	}
}

// TestPackageVersionsReadOnlyFromLevimc: the catalogue listing of
// LeviLamina's versions reads its file of levimc.org and nothing else.
func TestPackageVersionsReadOnlyFromLevimc(t *testing.T) {
	const u = "https://levimc.org/api/v5/mods/github.com/LiteLDev/LeviLamina/index.json"
	c, r := recordingClient(map[string]string{u: "catalog/mods/github.com/LiteLDev/LeviLamina/index.json"})
	got, err := c.PackageVersions(context.Background(), "github.com/LiteLDev/LeviLamina#client")
	if err != nil {
		t.Fatal(err)
	}
	checkOnlyLevimc(t, r, u)
	var file struct {
		Versions []struct {
			Version string `json:"version"`
		} `json:"versions"`
	}
	b, _ := os.ReadFile(filepath.Join("..", "..", "..", "conformance", "catalog", "mods", "github.com", "LiteLDev",
		"LeviLamina", "index.json"))
	if err := json.Unmarshal(b, &file); err != nil {
		t.Fatal(err)
	}
	var want []string
	for _, v := range file.Versions {
		want = append(want, v.Version)
	}
	if len(want) == 0 || !slices.Equal(got, want) {
		t.Fatalf("PackageVersions = %v, want %v", got, want)
	}
	if !slices.Contains(got, "1.8.0-rc.2") || !slices.Contains(got, "0.4.0") {
		t.Errorf("prereleases or versions read from a tooth.json are missing: %v", got)
	}
}

func TestPackageVersionsNotInCatalogue(t *testing.T) {
	c, r := recordingClient(nil)
	_, err := c.PackageVersions(context.Background(), "github.com/LiteLDev/NoSuchMod")
	if !errors.Is(err, ErrPackageNotFound) || !strings.HasPrefix(err.Error(), "ERR_PKG_NOT_FOUND") {
		t.Fatalf("err = %v, want ERR_PKG_NOT_FOUND", err)
	}
	checkOnlyLevimc(t, r, "https://levimc.org/api/v5/mods/github.com/LiteLDev/NoSuchMod/index.json")
}

func TestParsePackageVersions(t *testing.T) {
	got := ParsePackageVersions([]byte(`{"versions":[{"version":"1.0.0"},{"version":""},{"version":2},"x",{"version":"0.1.0-rc.1"}]}`))
	if !slices.Equal(got, []string{"1.0.0", "0.1.0-rc.1"}) {
		t.Fatalf("ParsePackageVersions = %v", got)
	}
	if got := ParsePackageVersions([]byte(`[]`)); len(got) != 0 {
		t.Fatalf("ParsePackageVersions([]) = %v", got)
	}
}

// TestGameVersionsServer reads the server's versions of the game from the
// builds list (mc/bds) and checks them against conformance/server/packages.json:
// the same versions, from the highest to the lowest, each with the first
// build of the platform win-x64.
func TestGameVersionsServer(t *testing.T) {
	const u = "https://levimc.org/api/v5/mc/bds/versions/index.json"
	c, r := recordingClient(map[string]string{u: "server/bds-versions.json"})
	got, err := c.GameVersions(context.Background(), SideServer, "win-x64")
	if err != nil {
		t.Fatal(err)
	}
	checkOnlyLevimc(t, r, u)
	b, err := os.ReadFile(filepath.Join("..", "..", "..", "conformance", "server", "packages.json"))
	if err != nil {
		t.Fatal(err)
	}
	var f struct {
		Packages []struct {
			Version  string            `json:"version"`
			Variants map[string]string `json:"variants"`
		} `json:"packages"`
	}
	if err := json.Unmarshal(b, &f); err != nil {
		t.Fatal(err)
	}
	var want []GameBuild
	for _, p := range f.Packages {
		if build, ok := p.Variants["windows"]; ok {
			want = append(want, GameBuild{Version: p.Version, Build: build})
		}
	}
	if len(want) == 0 || !slices.Equal(got, want) {
		t.Fatalf("GameVersions(server, win-x64): got %d versions, want %d\ngot  %v\nwant %v", len(got), len(want),
			got[:min(6, len(got))], want[:min(6, len(want))])
	}

	// Linux reads its own member; a platform without builds has none and
	// asks for nothing.
	linux, err := c.GameVersions(context.Background(), "SERVER", "Linux-X64")
	if err != nil || len(linux) == 0 {
		t.Fatalf("GameVersions(server, linux-x64) = %v, %v", linux, err)
	}
	n := len(r.urls)
	if none, err := c.GameVersions(context.Background(), SideServer, "osx-arm64"); err != nil || len(none) != 0 ||
		len(r.urls) != n {
		t.Fatalf("GameVersions(server, osx-arm64) = %v, %v", none, err)
	}
}

func TestGameVersionsClient(t *testing.T) {
	gdk := `{"release":[{"version":"1.26.70.03"},{"version":"1.26.65.01"}],` +
		`"preview":[{"version":"1.27.0.22"},{"version":"1.26.70.26"},{"version":"bad"}]}`
	got := ParseGameVersions(SideClient, "win-x64", []byte(gdk))
	want := []GameBuild{
		{Version: "1.27.0", Build: "1.27.0.22", Preview: true},
		{Version: "1.27.0-patch.22", Build: "1.27.0.22", Preview: true},
		{Version: "1.26.70", Build: "1.26.70.03"},
		{Version: "1.26.70-patch.26", Build: "1.26.70.26", Preview: true},
		{Version: "1.26.70-patch.3", Build: "1.26.70.03"},
		{Version: "1.26.65", Build: "1.26.65.01"},
		{Version: "1.26.65-patch.1", Build: "1.26.65.01"},
	}
	if !slices.Equal(got, want) {
		t.Fatalf("ParseGameVersions(client, win-x64) =\n%v\nwant\n%v", got, want)
	}
	android := `{"arm64-v8a":[{"version":"1.26.70.3","beta":false},{"version":"1.26.80.20","beta":true}]}`
	got = ParseGameVersions(SideClient, "android-arm64", []byte(android))
	if len(got) != 4 || got[0] != (GameBuild{Version: "1.26.80", Build: "1.26.80.20", Preview: true}) {
		t.Fatalf("ParseGameVersions(client, android-arm64) = %v", got)
	}
	if GameVersionsURL(SideClient, "win-x64") != "https://levimc.org/api/v5/mc/gdk/versions/index.json" ||
		GameVersionsURL(SideServer, "linux-x64") != "https://levimc.org/api/v5/mc/bds/versions/index.json" ||
		GameVersionsURL(SideServer, "android-arm64") != "" {
		t.Fatal("GameVersionsURL")
	}
}

func TestDetailReadme(t *testing.T) {
	d := &Detail{Readmes: []Readme{{Lang: "en", Text: "en"}, {Lang: "zh-Hant", Text: "hant"}, {Lang: "ja", Text: ""}}}
	for lang, want := range map[string]string{"en": "en", "zh-Hans": "hant", "zh-Hant": "hant", "ja": "en", "fr": "en"} {
		if got := d.Readme(lang); got != want {
			t.Errorf("Readme(%q) = %q, want %q", lang, got, want)
		}
	}
	d = &Detail{Readmes: []Readme{{Lang: "en", Text: "en"}, {Lang: "zh-CN", Text: "cn"}}}
	if got := d.Readme("zh-Hans"); got != "cn" {
		t.Errorf("Readme(zh-Hans) = %q, want cn", got)
	}
	if got := (&Detail{}).Readme("en"); got != "" {
		t.Errorf("Readme of none = %q", got)
	}
}

// TestConformanceGameVersions reads the cases "files" of
// conformance/versions/game.json, when the checkout has it.
func TestConformanceGameVersions(t *testing.T) {
	b, err := os.ReadFile(filepath.Join("..", "..", "..", "conformance", "versions", "game.json"))
	if errors.Is(err, os.ErrNotExist) {
		t.Skip("conformance/versions/game.json is not in this checkout")
	}
	if err != nil {
		t.Fatal(err)
	}
	var f struct {
		Files []struct {
			Side     string `json:"side"`
			Platform string `json:"platform"`
			File     string `json:"file"`
			Versions []struct {
				Version string `json:"version"`
				Build   string `json:"build"`
			} `json:"versions"`
		} `json:"files"`
	}
	if err := json.Unmarshal(b, &f); err != nil {
		t.Fatal(err)
	}
	for _, file := range f.Files {
		doc, err := os.ReadFile(filepath.Join("..", "..", "..", "conformance", filepath.FromSlash(file.File)))
		if err != nil {
			t.Fatal(err)
		}
		got := ParseGameVersions(file.Side, file.Platform, doc)
		if len(got) != len(file.Versions) {
			t.Errorf("%s %s: %d versions, want %d", file.Side, file.Platform, len(got), len(file.Versions))
			continue
		}
		for i, w := range file.Versions {
			if got[i].Version != w.Version || got[i].Build != w.Build {
				t.Errorf("%s %s #%d: %+v, want %s (%s)", file.Side, file.Platform, i, got[i], w.Version, w.Build)
				break
			}
		}
	}
}

// TestConformanceVersionList reads conformance/catalog/versionlist.json, when
// the checkout has it: the versions that the catalogue lists for an id (a
// case with "url"), read from that URL alone, and, for a case with
// "source" "git" or "game", where its versions are listed for resolution.
func TestConformanceVersionList(t *testing.T) {
	b, err := os.ReadFile(filepath.Join("..", "..", "..", "conformance", "catalog", "versionlist.json"))
	if errors.Is(err, os.ErrNotExist) {
		t.Skip("conformance/catalog/versionlist.json is not in this checkout")
	}
	if err != nil {
		t.Fatal(err)
	}
	var f struct {
		Cases []struct {
			Description string   `json:"description"`
			ID          string   `json:"id"`
			Source      string   `json:"source"`
			URL         *string  `json:"url"`
			File        *string  `json:"file"`
			Versions    []string `json:"versions"`
			Error       *string  `json:"error"`
		} `json:"cases"`
	}
	if err := json.Unmarshal(b, &f); err != nil {
		t.Fatal(err)
	}
	for _, c := range f.Cases {
		if c.Source == "git" || c.Source == "game" {
			if got := ids.VersionSourceOf(c.ID).String(); got != c.Source {
				t.Errorf("%s: VersionSourceOf(%q) = %s, want %s", c.Description, c.ID, got, c.Source)
			}
		}
		if c.URL == nil {
			continue
		}
		files := map[string]string{}
		if c.File != nil {
			files[*c.URL] = "catalog/" + *c.File
		}
		client, r := recordingClient(files)
		got, err := client.PackageVersions(context.Background(), c.ID)
		checkOnlyLevimc(t, r, *c.URL)
		if c.Error != nil {
			if err == nil || !strings.HasPrefix(err.Error(), *c.Error) {
				t.Errorf("%s: err = %v, want %s", c.Description, err, *c.Error)
			}
			continue
		}
		if err != nil || !slices.Equal(got, c.Versions) {
			t.Errorf("%s: PackageVersions = %v, %v; want %v", c.Description, got, err, c.Versions)
		}
	}
}

func TestPackageVersionsShortID(t *testing.T) {
	const u = "https://levimc.org/api/v5/mods/github.com/LiteLDev/mimalloc/index.json"
	c, r := recordingClient(map[string]string{u: "catalog/mods/github.com/LiteLDev/mimalloc/index.json"})
	got, err := c.PackageVersions(context.Background(), "mimalloc@3.6.1")
	if err != nil || len(got) == 0 {
		t.Fatalf("PackageVersions = %v, %v", got, err)
	}
	checkOnlyLevimc(t, r, u)
}

func TestEntryGameOfHintedKeys(t *testing.T) {
	for range 20 {
		var e Entry
		if err := json.Unmarshal([]byte(`{"side":"server","platform":"win-x64","deps":{"bds#windows":">=1.21.120",`+
			`"bds#linux":">=1.21.130","LeviLamina":"1.0.0","@modpack":"*"}}`), &e); err != nil {
			t.Fatal(err)
		}
		if e.Game != ">=1.21.130" || !e.Modpack || len(e.Deps) != 1 || e.Deps["github.com/LiteLDev/LeviLamina"] != "1.0.0" {
			t.Fatalf("entry = %+v", e)
		}
		if err := json.Unmarshal([]byte(`{"deps":{"bds#windows":"1","minecraft":"2"}}`), &e); err != nil || e.Game != "2" {
			t.Fatalf("entry = %+v", e)
		}
	}
}

func libraryDetail(t *testing.T, id, kinds, deps string) *Detail {
	t.Helper()
	var d Detail
	if err := json.Unmarshal([]byte(`{"id":"`+id+`","kinds":`+kinds+`,"versions":[{"version":"1.0.0",`+
		`"variants":{"":[{"side":"server","platform":"win-x64","deps":`+deps+`}]}}]}`), &d); err != nil {
		t.Fatal(err)
	}
	return &d
}

// TestLibraryKind: the kind "library" comes from the catalogue's kinds, from
// "@library", or from the implicit "@library" of ids.ImplicitLibraries,
// which marks every entry as if declared.
func TestLibraryKind(t *testing.T) {
	for _, c := range []struct {
		id, kinds string
		want      []string
	}{
		{"github.com/LiteLDev/LeviLamina", `["mod"]`, []string{"mod", "library"}},
		{"github.com/liteldev/preloader", `[]`, []string{"mod", "library"}},
		{"github.com/LiteLDev/CrashLogger", `["mod","library"]`, []string{"mod", "library"}},
		{"github.com/LiteLDev/mimalloc", `["mod"]`, []string{"mod"}},
	} {
		d := libraryDetail(t, c.id, c.kinds, `{}`)
		if got := latestKinds(d); !slices.Equal(got, c.want) {
			t.Errorf("%s kinds %s: %v, want %v", c.id, c.kinds, got, c.want)
		}
		if lib := d.Versions[0].Variants[""][0].Library; lib != ids.HasImplicitLibrary(c.id) {
			t.Errorf("%s: Entry.Library = %v", c.id, lib)
		}
	}
	for _, c := range []struct {
		kinds, deps string
		want        []string
	}{
		{`["library"]`, `{}`, []string{"mod", "library"}},
		{`["addon","library"]`, `{}`, []string{"addon", "library"}},
		{`["mod","library"]`, `{}`, []string{"mod", "library"}},
		{`["mod"]`, `{"@library":"*","@other":"1"}`, []string{"mod", "library"}},
		{`[]`, `{"@library":"*"}`, []string{"mod", "library"}},
		{`["modpack"]`, `{"@library":"*"}`, []string{"modpack"}},
		{`["mod"]`, `{"@other":"*"}`, []string{"mod"}},
	} {
		d := libraryDetail(t, "github.com/a/lib", c.kinds, c.deps)
		if got := latestKinds(d); !slices.Equal(got, c.want) {
			t.Errorf("kinds %s, deps %s: %v, want %v", c.kinds, c.deps, got, c.want)
		}
		for _, e := range d.Versions[0].Variants[""] {
			if len(e.Deps) != 0 {
				t.Errorf("fake keys left in deps: %v", e.Deps)
			}
		}
	}
}
