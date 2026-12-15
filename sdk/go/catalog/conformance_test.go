package catalog

import (
	"encoding/json"
	"os"
	"path/filepath"
	"reflect"
	"strings"
	"testing"

	"github.com/LiteLDev/lip/sdk/go/pkgmodel"
)

// conformancePath is the path of a shared fixture below conformance/catalog.
func conformancePath(elem ...string) string {
	return filepath.Join(append([]string{"..", "..", "..", "conformance", "catalog"}, elem...)...)
}

// conformanceRoot is the path of a shared fixture below conformance/.
func conformanceRoot(elem ...string) string {
	return filepath.Join(append([]string{"..", "..", "..", "conformance"}, elem...)...)
}

// readConformance decodes a shared fixture below conformance/catalog.
func readConformance(t *testing.T, path string, out any) {
	t.Helper()
	data, err := os.ReadFile(conformancePath(filepath.FromSlash(path)))
	if err != nil {
		t.Fatal(err)
	}
	if err := json.Unmarshal(data, out); err != nil {
		t.Fatalf("%s: %v", path, err)
	}
}

// conformanceDetail is a real file of the catalogue below
// conformance/catalog (such as "mods/<id>/index.json").
func conformanceDetail(t *testing.T, file string) *Detail {
	t.Helper()
	var d Detail
	readConformance(t, file, &d)
	if strings.TrimSpace(d.ID) == "" {
		t.Fatalf("%s has no id", file)
	}
	return &d
}

// TestConformanceOffered checks the offered variants of
// protocol/lip-catalog.md, "Offered variants", against
// conformance/catalog/offered.json: those of a launcher (side "client", on
// each platform of an instance), those of lip (side "server"), and the one
// lip offers first.
func TestConformanceOffered(t *testing.T) {
	var fixture struct {
		Mods []struct {
			Description   string  `json:"description"`
			File          string  `json:"file"`
			LatestVersion string  `json:"latestVersion"`
			LipFirst      *string `json:"lipFirst"`
			Versions      []struct {
				Version  string              `json:"version"`
				Lip      []string            `json:"lip"`
				Launcher map[string][]string `json:"launcher"`
			} `json:"versions"`
		} `json:"mods"`
	}
	readConformance(t, "offered.json", &fixture)
	if len(fixture.Mods) == 0 {
		t.Fatal("conformance/catalog/offered.json has no mods")
	}
	for _, m := range fixture.Mods {
		t.Run(m.File, func(t *testing.T) {
			d := conformanceDetail(t, m.File)
			if len(d.Versions) != len(m.Versions) {
				t.Fatalf("versions = %d, the fixture has %d", len(d.Versions), len(m.Versions))
			}
			if i := latestOf(d); i < 0 || d.Versions[i].Version != m.LatestVersion {
				t.Errorf("latest version = %d, want %s", i, m.LatestVersion)
			}
			for i, want := range m.Versions {
				v := d.Versions[i]
				if v.Version != want.Version {
					t.Fatalf("version %d = %s, want %s", i, v.Version, want.Version)
				}
				if got := OfferedVariants(v, SideServer, ""); !reflect.DeepEqual(got, want.Lip) {
					t.Errorf("%s: lip = %q, want %q", v.Version, got, want.Lip)
				}
				if len(want.Launcher) == 0 {
					t.Fatalf("%s: no platforms", v.Version)
				}
				for platform, names := range want.Launcher {
					if got := OfferedVariants(v, SideClient, platform); !reflect.DeepEqual(got, names) {
						t.Errorf("%s on %s: launcher = %q, want %q", v.Version, platform, got, names)
					}
				}
			}
			first, ok := ChooseVariant(d, "", SideServer, "")
			switch {
			case m.LipFirst == nil && ok:
				t.Errorf("lip offers %q first, want none", first)
			case m.LipFirst != nil && (!ok || first != *m.LipFirst):
				t.Errorf("lip offers %q (%v) first, want %q", first, ok, *m.LipFirst)
			}
		})
	}
}

// TestConformanceInstallVariant checks the variant a launcher asks for
// (protocol/lip-catalog.md, "Legacy client variants") against
// conformance/catalog/installvariant.json.
func TestConformanceInstallVariant(t *testing.T) {
	var fixture struct {
		Cases []struct {
			Description string `json:"description"`
			File        string `json:"file"`
			Version     string `json:"version"`
			Variant     string `json:"variant"`
			Request     string `json:"request"`
			Fallback    bool   `json:"fallback"`
		} `json:"cases"`
	}
	readConformance(t, "installvariant.json", &fixture)
	if len(fixture.Cases) == 0 {
		t.Fatal("conformance/catalog/installvariant.json has no cases")
	}
	details := map[string]*Detail{}
	for _, tc := range fixture.Cases {
		d := details[tc.File]
		if d == nil {
			d = conformanceDetail(t, tc.File)
			details[tc.File] = d
		}
		request, fallback := InstallVariant(d, tc.Version, tc.Variant)
		if request != tc.Request || fallback != tc.Fallback {
			t.Errorf("%s (%s %s %q): %q %v, want %q %v", tc.Description, tc.File, tc.Version, tc.Variant,
				request, fallback, tc.Request, tc.Fallback)
		}
	}
}

// TestConformanceLoaderList checks the loader list (protocol/lip-catalog.md,
// "Compatibility of the client") of LeviLamina's real file against
// conformance/catalog/loaderlist.json.
func TestConformanceLoaderList(t *testing.T) {
	var fixture struct {
		File    string              `json:"file"`
		Games   map[string][]string `json:"games"`
		Lookups []struct {
			Description string   `json:"description"`
			Game        string   `json:"game"`
			Versions    []string `json:"versions"`
		} `json:"lookups"`
	}
	readConformance(t, "loaderlist.json", &fixture)
	if len(fixture.Games) == 0 || len(fixture.Lookups) == 0 {
		t.Fatal("conformance/catalog/loaderlist.json has no games or no lookups")
	}
	d := conformanceDetail(t, fixture.File)
	if d.ID != LeviLaminaID {
		t.Fatalf("id = %q", d.ID)
	}
	db := LoaderDBFromDetail(d)
	if !reflect.DeepEqual(db, LoaderDB(fixture.Games)) {
		t.Fatalf("loader list = %v, want %v", db, fixture.Games)
	}
	for _, tc := range fixture.Lookups {
		got := db.Versions(tc.Game)
		if len(got) == 0 && len(tc.Versions) == 0 {
			continue
		}
		if !reflect.DeepEqual(got, tc.Versions) {
			t.Errorf("%s: Versions(%q) = %q, want %q", tc.Description, tc.Game, got, tc.Versions)
		}
	}
}

// TestConformanceClientVersions checks the versions of the client
// (protocol/lip-catalog.md, "Versions of the client") of the real lists of
// versions of levimc.org, and of the documents of its cases, against
// conformance/mc/clientversions.json.
func TestConformanceClientVersions(t *testing.T) {
	data, err := os.ReadFile(conformanceRoot("mc", "clientversions.json"))
	if err != nil {
		t.Fatal(err)
	}
	var fixture struct {
		Files []struct {
			Platform string          `json:"platform"`
			File     string          `json:"file"`
			Versions []ClientVersion `json:"versions"`
		} `json:"files"`
		Cases []struct {
			Description string          `json:"description"`
			Platform    string          `json:"platform"`
			Document    json.RawMessage `json:"document"`
			Versions    []ClientVersion `json:"versions"`
		} `json:"cases"`
	}
	if err := json.Unmarshal(data, &fixture); err != nil {
		t.Fatal(err)
	}
	if len(fixture.Files) == 0 || len(fixture.Cases) == 0 {
		t.Fatal("conformance/mc/clientversions.json has no files or no cases")
	}
	for _, f := range fixture.Files {
		doc, err := os.ReadFile(conformanceRoot(filepath.FromSlash(f.File)))
		if err != nil {
			t.Fatal(err)
		}
		if got := ParseClientVersions(f.Platform, doc); !reflect.DeepEqual(got, f.Versions) {
			t.Errorf("%s (%s): %d versions, want %d", f.File, f.Platform, len(got), len(f.Versions))
		}
	}
	for _, tc := range fixture.Cases {
		if got := ParseClientVersions(tc.Platform, tc.Document); !reflect.DeepEqual(got, tc.Versions) {
			t.Errorf("%s: %+v, want %+v", tc.Description, got, tc.Versions)
		}
	}
}

// TestConformanceClientGame checks the game of an instance
// (protocol/lip-catalog.md, "Compatibility of the client") against
// conformance/catalog/clientgame.json, with ranges read as InRange reads
// them.
func TestConformanceClientGame(t *testing.T) {
	data, err := os.ReadFile(conformancePath("clientgame.json"))
	if err != nil {
		t.Fatal(err)
	}
	var fixture struct {
		Cases []struct {
			Description string `json:"description"`
			Game        string `json:"game"`
			Range       string `json:"range"`
			Satisfies   bool   `json:"satisfies"`
		} `json:"cases"`
	}
	if err := json.Unmarshal(data, &fixture); err != nil {
		t.Fatal(err)
	}
	if len(fixture.Cases) == 0 {
		t.Fatal("conformance/catalog/clientgame.json has no cases")
	}
	for _, tc := range fixture.Cases {
		if got := pkgmodel.ClientGameSatisfies(tc.Game, tc.Range, InRange); got != tc.Satisfies {
			t.Errorf("%s: ClientGameSatisfies(%q, %q) = %v, want %v", tc.Description, tc.Game, tc.Range, got, tc.Satisfies)
		}
		if got := GameCompatible(tc.Game, []string{tc.Range}); got != tc.Satisfies {
			t.Errorf("%s: GameCompatible(%q, [%q]) = %v, want %v", tc.Description, tc.Game, tc.Range, got, tc.Satisfies)
		}
	}
}
