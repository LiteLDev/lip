package curseforge

import (
	"context"
	"fmt"
	"io"
	"net/http"
	"reflect"
	"strings"
	"testing"
	"time"

	lip "github.com/LiteLDev/lip/sdk/go"
	"github.com/LiteLDev/lip/sdk/go/host"
	"github.com/LiteLDev/lip/sdk/go/internal/hosttest"
)

type mapTransport struct {
	pages map[string]string
	asked []string
}

func (m *mapTransport) RoundTrip(req *http.Request) (*http.Response, error) {
	u := req.URL.String()
	m.asked = append(m.asked, u)
	if body, ok := m.pages[u]; ok {
		return &http.Response{
			StatusCode: 200,
			Body:       io.NopCloser(strings.NewReader(body)),
			Request:    req,
		}, nil
	}
	return &http.Response{
		StatusCode: 404,
		Body:       io.NopCloser(strings.NewReader("{}")),
		Request:    req,
	}, nil
}

func projectJSON(id, class int, file string) string {
	return fmt.Sprintf(`{"id":%d,"classId":%d,"name":"P%d","summary":"S%d","downloadCount":12.7,`+
		`"dateModified":"2026-01-02T00:00:00Z","dateCreated":"2025-01-01T00:00:00Z",`+
		`"links":{"websiteUrl":"https://www.curseforge.com/p/%d"},`+
		`"authors":[{"name":"AuthorA"}],"categories":[{"slug":"addons"},{"slug":"addons"}],`+
		`"latestFilesIndexes":[{"filename":%q,"gameVersion":"26.60"},{"filename":"x.zip","gameVersion":"1.21.1"}]}`,
		id, class, id, id, id, file)
}

func TestBrowseAndPackages(t *testing.T) {
	ctx := context.Background()
	tr := &mapTransport{pages: map[string]string{
		apiURL + "/categories?gameId=78022&classesOnly=true": `{"data":[{"id":1,"slug":"addons"},{"id":99,"slug":"other"}]}`,
		apiURL + "/mods/search?gameId=78022&sortField=2&sortOrder=desc&index=0&pageSize=50": `{"data":[` +
			projectJSON(10, 1, "pack.mcaddon") + `,` +
			projectJSON(11, 1, "notinstallable.zip") + `,` +
			projectJSON(12, 99, "wrongclass.mcpack") +
			`],"pagination":{"totalCount":3}}`,
		apiURL + "/mods/10": `{"data":{"gameId":78022,"classId":1}}`,
		apiURL + "/mods/10/files?index=0&pageSize=50": `{"data":[` +
			`{"id":100,"isAvailable":true,"downloadUrl":"https://edge.forgecdn.net/a.mcpack","fileName":"a.mcpack","releaseType":1},` +
			`{"id":200,"isAvailable":true,"downloadUrl":"https://edge.forgecdn.net/b.mcaddon","fileName":"b.mcaddon","releaseType":2},` +
			`{"id":300,"isAvailable":false,"downloadUrl":"https://edge.forgecdn.net/c.mcpack","fileName":"c.mcpack","releaseType":1}` +
			`]}`,
		apiURL + "/mods/999": `{"data":{"gameId":432,"classId":1}}`,
	}}
	h := host.Host{Environment: &hosttest.Env{RoundTripper: tr}}
	cl := Open("test-key", h)

	feed, err := cl.Browse(ctx, nil, 0, 0)
	if err != nil {
		t.Fatalf("Browse: %v", err)
	}
	if len(feed.Items) != 1 || feed.Items[0].ID != "curseforge.com/10" || feed.Items[0].Owner != "AuthorA" {
		t.Fatalf("Browse items = %+v", feed.Items)
	}
	if feed.Items[0].Downloads == nil || *feed.Items[0].Downloads != 12 {
		t.Fatalf("Downloads = %v", feed.Items[0].Downloads)
	}
	if !reflect.DeepEqual(feed.Items[0].GameVersions, []string{"1.26.60"}) {
		t.Fatalf("GameVersions = %v", feed.Items[0].GameVersions)
	}

	pkgs, err := cl.Packages(ctx, 10)
	if err != nil {
		t.Fatalf("Packages: %v", err)
	}
	if !reflect.DeepEqual(pkgs, []string{"200.0.0-beta", "100.0.0"}) {
		t.Fatalf("Packages = %v", pkgs)
	}

	if _, err := cl.Packages(ctx, 999); lip.CodeOf(err) != lip.CodeNotFound {
		t.Fatalf("non-Bedrock project code = %q", lip.CodeOf(err))
	}
	if _, err := Open("", h).Packages(ctx, 10); lip.CodeOf(err) != lip.CodeIndexUnavailable {
		t.Fatalf("missing key code = %q", lip.CodeOf(err))
	}
}

func TestFileVersionAndGroups(t *testing.T) {
	if FileVersion(123, 1) != "123.0.0" || FileVersion(123, 2) != "123.0.0-beta" || FileVersion(123, 3) != "123.0.0-alpha" {
		t.Fatal("FileVersion")
	}
	t0 := time.Date(2026, 1, 1, 12, 0, 0, 0, time.UTC)
	groups := FileGroups([]CurseForgeFile{
		{ID: 10, FileName: "CoolAddon_BP_v1.mcpack", ReleaseType: 1, GameVersions: []string{"1.21.50"}, FileDate: t0},
		{ID: 20, FileName: "CoolAddon_RP_v1.mcpack", ReleaseType: 1, GameVersions: []string{"1.21.50"}, FileDate: t0.Add(5 * time.Minute)},
		{ID: 30, FileName: "Single.mcaddon", ReleaseType: 1, GameVersions: []string{"1.21.50"}, FileDate: t0},
	})
	if !reflect.DeepEqual(groups[10], []int64{10, 20}) || !reflect.DeepEqual(groups[20], []int64{10, 20}) || len(groups[30]) != 0 {
		t.Fatalf("FileGroups = %+v", groups)
	}
}
