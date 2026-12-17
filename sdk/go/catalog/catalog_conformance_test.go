package catalog

import (
	"context"
	"encoding/json"
	"io"
	"math"
	"net/http"
	"net/url"
	"os"
	"path/filepath"
	"reflect"
	"strings"
	"testing"

	lip "github.com/LiteLDev/lip/sdk/go"
	"github.com/LiteLDev/lip/sdk/go/host"
	"github.com/LiteLDev/lip/sdk/go/internal/hosttest"
	"github.com/LiteLDev/lip/sdk/go/versions"
)

func conformanceRoot(elem ...string) string {
	return filepath.Join(append([]string{"..", "..", "..", "conformance"}, elem...)...)
}

func readConformance(t *testing.T, rel string, out any) {
	t.Helper()
	b, err := os.ReadFile(conformanceRoot(filepath.FromSlash(rel)))
	if err != nil {
		t.Fatal(err)
	}
	if err := json.Unmarshal(b, out); err != nil {
		t.Fatalf("%s: %v", rel, err)
	}
}

func loadDetailFixture(t *testing.T, rel string) *parsedDetail {
	t.Helper()
	b, err := os.ReadFile(conformanceRoot("catalog", filepath.FromSlash(rel)))
	if err != nil {
		t.Fatal(err)
	}
	pd, err := parseDetailBytes(b, "")
	if err != nil {
		t.Fatalf("%s: %v", rel, err)
	}
	return pd
}

func TestConformanceHeat(t *testing.T) {
	var f struct {
		Mods []struct {
			Stars      float64  `json:"stars"`
			Downloads  *float64 `json:"downloads"`
			Percentile float64  `json:"percentile"`
			Heat       int64    `json:"heat"`
		} `json:"mods"`
	}
	readConformance(t, "catalog/heat.json", &f)
	mods := make([]rawIndexMod, len(f.Mods))
	for i, m := range f.Mods {
		var dl *int64
		if m.Downloads != nil {
			v := int64(*m.Downloads)
			dl = &v
		}
		mods[i] = rawIndexMod{ID: string(rune('a' + i)), Stars: int64(m.Stars), Downloads: dl}
	}
	stats := computeStats(mods)
	for i, m := range f.Mods {
		got := stats[mods[i].ID]
		if math.Abs(got.Percentile-m.Percentile) > 1e-12 || got.Heat != m.Heat {
			t.Errorf("mod %d: got %+v, want percentile=%v heat=%d", i, got, m.Percentile, m.Heat)
		}
	}
}

func TestConformanceHeatEdge(t *testing.T) {
	var f struct {
		Cases []struct {
			Description string          `json:"description"`
			Mods        json.RawMessage `json:"mods"`
			Ranks       []struct {
				ID         string  `json:"id"`
				Percentile float64 `json:"percentile"`
				Heat       int64   `json:"heat"`
			} `json:"ranks"`
		} `json:"cases"`
	}
	readConformance(t, "catalog/heat-edge.json", &f)
	for _, tc := range f.Cases {
		rawIndex := append([]byte(`{"mods":`), tc.Mods...)
		rawIndex = append(rawIndex, '}')
		mods, err := parseIndexMods(rawIndex)
		if err != nil {
			t.Fatalf("%s: %v", tc.Description, err)
		}
		stats := computeStats(mods)
		if len(stats) != len(tc.Ranks) {
			t.Errorf("%s: got %d mods, want %d", tc.Description, len(stats), len(tc.Ranks))
			continue
		}
		for _, want := range tc.Ranks {
			got, ok := stats[want.ID]
			if !ok {
				t.Errorf("%s: missing mod %q", tc.Description, want.ID)
				continue
			}
			if math.Abs(got.Percentile-want.Percentile) > 1e-12 || got.Heat != want.Heat {
				t.Errorf("%s (%s): got %+v, want percentile=%v heat=%d", tc.Description, want.ID, got, want.Percentile, want.Heat)
			}
		}
	}
}

func TestConformanceOfferedVariants(t *testing.T) {
	var f struct {
		Mods []struct {
			File     string `json:"file"`
			Versions []struct {
				Version  string              `json:"version"`
				Lip      []string            `json:"lip"`
				Launcher map[string][]string `json:"launcher"`
			} `json:"versions"`
		} `json:"mods"`
	}
	readConformance(t, "catalog/offered.json", &f)
	for _, m := range f.Mods {
		pd := loadDetailFixture(t, m.File)
		for _, vc := range m.Versions {
			idx := -1
			for i, v := range pd.detail.Versions {
				if v.Version == vc.Version {
					idx = i
					break
				}
			}
			if idx < 0 {
				t.Fatalf("%s: version %s not found", m.File, vc.Version)
			}
			gotServer := offeredVariantsOrdered(pd.detail.Versions[idx], pd.variantOrders[idx], "server", "")
			if !reflect.DeepEqual(gotServer, vc.Lip) {
				t.Errorf("%s@%s server = %v, want %v", m.File, vc.Version, gotServer, vc.Lip)
			}
			for plat, wantClient := range vc.Launcher {
				gotClient := OfferedVariants(pd.detail.Versions[idx], "client", plat)
				if !reflect.DeepEqual(gotClient, wantClient) {
					t.Errorf("%s@%s client/%s = %v, want %v", m.File, vc.Version, plat, gotClient, wantClient)
				}
			}
		}
	}
}

func TestConformanceInstallVariant(t *testing.T) {
	var f struct {
		Cases []struct {
			Description string `json:"description"`
			File        string `json:"file"`
			Version     string `json:"version"`
			Variant     string `json:"variant"`
			Request     string `json:"request"`
		} `json:"cases"`
	}
	readConformance(t, "catalog/installvariant.json", &f)
	for _, tc := range f.Cases {
		var d Detail
		if tc.File != "" {
			d = loadDetailFixture(t, tc.File).detail
		}
		if got := InstallVariant(d, tc.Version, tc.Variant); got != tc.Request {
			t.Errorf("%s: InstallVariant = %q, want %q", tc.Description, got, tc.Request)
		}
	}
}

func TestConformanceLoaderList(t *testing.T) {
	var f struct {
		File    string              `json:"file"`
		Games   map[string][]string `json:"games"`
		Lookups []struct {
			Game     string   `json:"game"`
			Versions []string `json:"versions"`
		} `json:"lookups"`
	}
	readConformance(t, "catalog/loaderlist.json", &f)
	pd := loadDetailFixture(t, f.File)
	ll := loaderListFromDetail(&pd.detail)
	if !reflect.DeepEqual(ll.byGame, f.Games) {
		t.Errorf("loader list map mismatch")
	}
	for _, lc := range f.Lookups {
		got := ll.Versions(lc.Game)
		want := lc.Versions
		if len(want) == 0 {
			want = nil
		}
		if !reflect.DeepEqual(got, want) {
			t.Errorf("Versions(%q) = %v, want %v", lc.Game, got, want)
		}
	}
}

func TestConformanceServerFits(t *testing.T) {
	var f struct {
		Server []struct {
			Description string        `json:"description"`
			Version     DetailVersion `json:"version"`
			Variant     string        `json:"variant"`
			Game        *string       `json:"game"`
			Loader      *string       `json:"loader"`
			Fits        bool          `json:"fits"`
		} `json:"server"`
	}
	readConformance(t, "catalog/compat.json", &f)
	for _, tc := range f.Server {
		var gv *versions.GameVersion
		if tc.Game != nil {
			if parsed, ok := versions.ParseGame(*tc.Game); ok {
				gv = &parsed
			} else {
				g := versions.GameVersion{Build: *tc.Game}
				gv = &g
			}
		}
		got := Fits(tc.Version, tc.Variant, gv, tc.Loader)
		if got != tc.Fits {
			t.Errorf("%s: Fits = %v, want %v", tc.Description, got, tc.Fits)
		}
	}
}

func TestConformanceClientVersions(t *testing.T) {
	var f struct {
		Files []struct {
			File      string `json:"file"`
			Platforms map[string][]struct {
				Version string `json:"version"`
				Preview bool   `json:"preview"`
			} `json:"platforms"`
		} `json:"files"`
	}
	readConformance(t, "mc/clientversions.json", &f)
	for _, file := range f.Files {
		doc, err := os.ReadFile(conformanceRoot(filepath.FromSlash(file.File)))
		if err != nil {
			t.Fatal(err)
		}
		for plat, wantList := range file.Platforms {
			kind, member, hint := gameVersionFile("client", plat)
			got := parseGameVersionsDoc(kind, member, hint, doc)
			if len(got) != len(wantList) {
				t.Errorf("%s (%s): got %d versions, want %d", file.File, plat, len(got), len(wantList))
				continue
			}
			for i, w := range wantList {
				if got[i].Build != w.Version || got[i].Preview != w.Preview {
					t.Errorf("%s (%s)[%d]: got %+v, want %+v", file.File, plat, i, got[i], w)
				}
			}
		}
	}
}

func TestConformanceVersionList(t *testing.T) {
	var f struct {
		Cases []struct {
			Description string          `json:"description"`
			Doc         json.RawMessage `json:"doc"`
			File        string          `json:"file"`
			Versions    []string        `json:"versions"`
		} `json:"cases"`
	}
	readConformance(t, "catalog/versionlist.json", &f)
	for _, tc := range f.Cases {
		raw := tc.Doc
		if tc.File != "" {
			b, err := os.ReadFile(conformanceRoot("catalog", filepath.FromSlash(tc.File)))
			if err != nil {
				t.Fatal(err)
			}
			raw = b
		}
		got := parseVersionList(raw)
		if !reflect.DeepEqual(got, tc.Versions) {
			t.Errorf("%s: got %v, want %v", tc.Description, got, tc.Versions)
		}
	}
}

type mockTransport struct {
	pages map[string]string
}

func (m *mockTransport) RoundTrip(req *http.Request) (*http.Response, error) {
	if body, ok := m.pages[req.URL.String()]; ok {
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

func TestClientEndToEndSearchDecideAndSetupTarget(t *testing.T) {
	ctx := context.Background()
	tr := &mockTransport{pages: map[string]string{
		"https://levimc.org/api/v5/mods/index.json": `{"mods":[{"id":"github.com/a/Demo","name":"Demo","description":"A demo mod","owner":"a","side":["client"],"platform":["win-x64"],"stars":10,"downloads":100}]}`,
		"https://levimc.org/api/v5/mods/github.com/a/Demo/index.json": `{
			"id":"github.com/a/Demo","name":"Demo","description":"A demo mod","owner":"a","license":"MIT","tags":["money"],
			"side":["client"],"platform":["win-x64"],"stars":10,"games":{"client":["1.21.50"]},
			"versions":[{"version":"1.0.0","format":4,"games":{"client":["1.21.50"]},"variants":{"":[{"side":"client","platform":"win-x64","deps":{"github.com/LiteLDev/LeviLamina":"^1.0.0"}}]}}]
		}`,
		"https://levimc.org/api/v5/mods/github.com/LiteLDev/LeviLamina/index.json": `{
			"id":"github.com/LiteLDev/LeviLamina","versions":[{"version":"1.1.0","builds":{"client":["1.21.50.07"]}}]
		}`,
	}}
	u, _ := url.Parse("https://levimc.org/api/v5/mods/")
	h := host.Host{Environment: &hosttest.Env{Cache: t.TempDir(), RoundTripper: tr}}
	cl := Open(CatalogOptions{BaseURL: u, Side: "client", Platform: "win-x64"}, h)

	idx, err := cl.Load(ctx, false)
	if err != nil {
		t.Fatalf("Load: %v", err)
	}
	if len(idx.Packages) != 1 || idx.Packages[0].Identifier != "github.com/a/Demo" {
		t.Fatalf("Packages = %+v", idx.Packages)
	}
	res := Search(idx.Packages, Query{Text: "demo", Tags: Facet{Include: []string{"economy"}}})
	if len(res) != 1 {
		t.Fatalf("Search = %+v", res)
	}
	facets := CollectFacets(idx.Packages)
	if !containsStr(facets.Tags, "economy") || LicenseFamily("MIT") != "permissive" {
		t.Fatalf("facets = %+v", facets)
	}
	ll, err := cl.LoaderList(ctx)
	if err != nil {
		t.Fatalf("LoaderList: %v", err)
	}
	g, _ := versions.ParseGame("1.21.50.07")
	plan := Decide(PlanInput{
		Variant: idx.Packages[0].Variants[0],
		Game:    &g,
		Loaders: ll,
		Package: InstallState{Installed: true, Explicit: false, Version: strPtr("1.0.0")},
	})
	if plan.Blocker != nil || !plan.NeedsLoader || plan.Action != "mark" || plan.LoaderVersion == nil || *plan.LoaderVersion != "1.1.0" {
		t.Fatalf("Decide = %+v", plan)
	}
	target, ok := FindSetupTarget([]string{"^1.0.0"}, nil, ll, []versions.GameVersion{g})
	if !ok || target.Game.Build != "1.21.50.07" || target.Loader == nil || *target.Loader != "1.1.0" {
		t.Fatalf("FindSetupTarget = %+v, %v", target, ok)
	}
	if _, err := cl.Detail(ctx, "github.com/none/missing"); lip.CodeOf(err) != lip.CodeNotFound {
		t.Fatalf("missing detail code = %q", lip.CodeOf(err))
	}
}
