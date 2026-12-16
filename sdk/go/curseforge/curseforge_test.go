package curseforge

import (
	"context"
	"errors"
	"fmt"
	"net/http"
	"net/http/httptest"
	"slices"
	"strings"
	"sync"
	"testing"
	"time"

	"github.com/LiteLDev/lip/sdk/go/catalog"
)

// fakeAPI is a Reader that serves the CurseForge API from a map of URLs,
// counting the requests of each.
type fakeAPI struct {
	mu    sync.Mutex
	pages map[string]string
	asked map[string]int
}

func (a *fakeAPI) read(_ context.Context, u string) ([]byte, error) {
	a.mu.Lock()
	defer a.mu.Unlock()
	if a.asked == nil {
		a.asked = map[string]int{}
	}
	a.asked[u]++
	if body, ok := a.pages[u]; ok {
		return []byte(body), nil
	}
	return nil, fmt.Errorf("404 %s", u)
}

const classesURL = APIURL + "/categories?gameId=78022&classesOnly=true"

func projectJSON(id, class int, file string) string {
	return fmt.Sprintf(`{"id":%d,"classId":%d,"name":"P%d","summary":"S%d","downloadCount":12.7,`+
		`"dateModified":"2026-01-02T00:00:00Z","links":{"websiteUrl":"https://www.curseforge.com/p/%d"},`+
		`"authors":[{"name":"A"}],"categories":[{"slug":"addons"},{"slug":"addons"}],`+
		`"latestFilesIndexes":[{"filename":%q,"gameVersion":"26.60"},{"filename":"x.zip","gameVersion":"1.21.1"}]}`,
		id, class, id, id, id, file)
}

func page(projects []string, total int) string {
	return `{"data":[` + strings.Join(projects, ",") + fmt.Sprintf(`],"pagination":{"totalCount":%d}}`, total)
}

func TestFeed(t *testing.T) {
	var first []string
	for i := 1; i <= PageSize; i++ {
		file := "a.McAddon"
		if i == 2 {
			file = "a.zip" // not installable: left out
		}
		class := 1
		if i == 3 {
			class = 9 // not of a listed class: left out
		}
		first = append(first, projectJSON(i, class, file))
	}
	search := APIURL + "/mods/search?gameId=78022&sortField=2&sortOrder=desc"
	api := &fakeAPI{pages: map[string]string{
		classesURL: `{"data":[{"id":1,"slug":"Addons"},{"id":9,"slug":"skins"}]}`,
		search + "&index=0&pageSize=50&searchFilter=a%20b%2Bc":  page(first, 70),
		search + "&index=50&pageSize=50&searchFilter=a%20b%2Bc": page([]string{projectJSON(100, 1, "w.mcworld")}, 70),
	}}
	c := &Client{Read: api.read, Side: "client", Platform: "win-x64"}
	if !c.Available() || (&Client{}).Available() {
		t.Fatal("Available")
	}
	f := c.Feed(" a b+c ", catalog.SortRelevance)
	if c.Feed("a b+c", catalog.SortPopularity) != f {
		t.Fatal("relevance and popularity are not the same feed")
	}
	if err := f.ReadNext(context.Background()); err != nil {
		t.Fatal(err)
	}
	l := f.Listing()
	if l.Exhausted || len(l.Packages) != PageSize-2 {
		t.Fatalf("after one page: %d packages, exhausted %v", len(l.Packages), l.Exhausted)
	}
	p := l.Packages[0]
	if p.Identifier != "curseforge.com/1" || p.Name != "P1" || p.Description != "S1" || p.Owner != "A" ||
		p.Downloads != 12 || !slices.Equal(p.Tags, []string{"addons"}) || !slices.Equal(p.GameVersions, []string{"1.26.60"}) ||
		p.ProjectURL != "https://www.curseforge.com/p/1" || !slices.Equal(p.Side, []string{"client"}) {
		t.Fatalf("package = %+v", p)
	}
	if err := f.ReadNext(context.Background()); err != nil {
		t.Fatal(err)
	}
	if l = f.Listing(); !l.Exhausted || len(l.Packages) != PageSize-1 {
		t.Fatalf("after two pages: %d packages, exhausted %v", len(l.Packages), l.Exhausted)
	}
	// Every page was read: nothing more is asked for.
	if err := f.ReadNext(context.Background()); err != nil {
		t.Fatal(err)
	}
	if api.asked[classesURL] != 1 {
		t.Fatalf("classes read %d times", api.asked[classesURL])
	}
	for u := range api.asked {
		if !strings.HasPrefix(u, APIURL+"/") {
			t.Errorf("request outside the API: %s", u)
		}
	}
}

func TestFeedFailureIsReadAgain(t *testing.T) {
	api := &fakeAPI{pages: map[string]string{classesURL: `{"data":[]}`}}
	now := time.Unix(0, 0)
	c := &Client{Read: api.read, Now: func() time.Time { return now }}
	f := c.Feed("", catalog.SortNewest)
	err := f.ReadNext(context.Background())
	if !errors.Is(err, catalog.ErrIndexUnavailable) {
		t.Fatalf("err = %v", err)
	}
	u := APIURL + "/mods/search?gameId=78022&sortField=11&sortOrder=desc&index=0&pageSize=50"
	api.mu.Lock()
	api.pages[u] = page(nil, 0)
	api.mu.Unlock()
	if err := f.ReadNext(context.Background()); err != nil || !f.Listing().Exhausted {
		t.Fatalf("second read: %v, %+v", err, f.Listing())
	}
	// A feed is kept for MaxAge.
	if c.Feed("", catalog.SortNewest) != f {
		t.Fatal("feed not kept")
	}
	now = now.Add(MaxAge + time.Second)
	if c.Feed("", catalog.SortNewest) == f {
		t.Fatal("stale feed kept")
	}
}

func TestUnavailableWithoutKey(t *testing.T) {
	c := NewClient(HTTPReader(nil, ""))
	if c.Available() {
		t.Fatal("available without a key")
	}
	if err := c.Feed("", "").ReadNext(context.Background()); !errors.Is(err, catalog.ErrIndexUnavailable) {
		t.Fatalf("err = %v", err)
	}
}

func TestHTTPReaderSendsKey(t *testing.T) {
	srv := httptest.NewTLSServer(http.HandlerFunc(func(w http.ResponseWriter, r *http.Request) {
		if r.Header.Get("x-api-key") != "k" {
			w.WriteHeader(http.StatusForbidden)
			return
		}
		_, _ = w.Write([]byte(`{"data":[]}`))
	}))
	defer srv.Close()
	read := HTTPReader(srv.Client(), "k")
	if b, err := read(context.Background(), srv.URL); err != nil || string(b) != `{"data":[]}` {
		t.Fatalf("read = %q, %v", b, err)
	}
	if _, err := HTTPReader(srv.Client(), "other")(context.Background(), srv.URL); err == nil {
		t.Fatal("a 403 is no error")
	}
}

func TestDetail(t *testing.T) {
	files := func(ids ...int) string {
		var out []string
		for _, id := range ids {
			out = append(out, fmt.Sprintf(`{"id":%d,"isAvailable":true,"downloadUrl":"https://x/%d","fileName":"f%d.mcpack","releaseType":%d}`,
				id, id, id, id%3+1))
		}
		return `{"data":[` + strings.Join(out, ",") + `]}`
	}
	var many []int
	for i := 1; i <= 50; i++ {
		many = append(many, i)
	}
	api := &fakeAPI{pages: map[string]string{
		APIURL + "/mods/7":                            `{"data":{"gameId":78022,"classId":1}}`,
		APIURL + "/mods/7/files?index=0&pageSize=50":  files(many...),
		APIURL + "/mods/7/files?index=50&pageSize=50": `{"data":[{"id":99,"isAvailable":false,"downloadUrl":"https://x","fileName":"a.mcpack"}]}`,
		APIURL + "/mods/7/description":                `{"data":"<p>Hello &amp; <b>world</b></p><p></p><p></p><br>end"}`,
		APIURL + "/mods/8":                            `{"data":{"gameId":432,"classId":1}}`,
	}}
	c := NewClient(api.read)
	d, err := c.Detail(context.Background(), "CurseForge.com/7#x")
	if err != nil {
		t.Fatal(err)
	}
	if d.ID != "curseforge.com/7" || len(d.Versions) != 50 || d.Versions[0] != "50.0.0-alpha" ||
		d.Readme != "Hello & world\n\nend" {
		t.Fatalf("detail = %+v", d)
	}
	if d.LatestVersion() != "48.0.0" {
		t.Fatalf("LatestVersion = %s", d.LatestVersion())
	}
	if _, err := c.Detail(context.Background(), "curseforge.com/7"); err != nil || api.asked[APIURL+"/mods/7"] != 1 {
		t.Fatalf("detail not kept: %v", err)
	}
	if _, err := c.Detail(context.Background(), "curseforge.com/8"); !errors.Is(err, catalog.ErrPackageNotFound) {
		t.Fatalf("Java project: %v", err)
	}
	if _, err := c.Detail(context.Background(), "github.com/a/b"); !errors.Is(err, catalog.ErrPackageNotFound) {
		t.Fatalf("not a project: %v", err)
	}
}

func TestHelpers(t *testing.T) {
	for in, want := range map[string]string{"1.21.50": "1.21.50", "1.21": "1.21.0", "26.60": "1.26.60",
		"26.60.1": "1.26.60", "01.2": "1.2.0", "x": "", "1.2.3.4": ""} {
		if got := GameVersion(in); got != want {
			t.Errorf("GameVersion(%q) = %q, want %q", in, got, want)
		}
	}
	if !IsProject("curseforge.com/12") || IsProject("curseforge.com/012") || IsProject("curseforge.com/a") {
		t.Error("IsProject")
	}
	if FileVersion(5, 1) != "5.0.0" || FileVersion(5, 2) != "5.0.0-beta" || FileVersion(5, 3) != "5.0.0-alpha" {
		t.Error("FileVersion")
	}
}
