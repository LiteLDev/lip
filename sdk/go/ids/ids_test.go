package ids

import (
	"encoding/json"
	"errors"
	"io/fs"
	"os"
	"path/filepath"
	"testing"
)

type kindCase struct {
	Description string  `json:"description"`
	Key         string  `json:"key"`
	Value       string  `json:"value"`
	Kind        string  `json:"kind"`
	Short       bool    `json:"short"`
	Expanded    string  `json:"expanded"`
	ID          *string `json:"id"`
	Variant     *string `json:"variant"`
	BuildHint   *string `json:"buildHint"`
	Canonical   *string `json:"canonical"`
}

func p(s string) *string { return &s }

// sampleKinds are dependency keys of every kind (prot/lip-package.7.scd,
// "Dependency kinds").
var sampleKinds = []kindCase{
	{"fake", "@modpack", "*", "fake", false, "@modpack", nil, nil, nil, nil},
	{"minecraft", "github.com/LiteLDev/minecraft", "1.21.130", "virtual", false, "github.com/LiteLDev/minecraft", p(MinecraftID), nil, p(""), p(MinecraftID)},
	{"minecraft, case", "github.com/liteldev/MINECRAFT", "*", "virtual", false, "github.com/liteldev/MINECRAFT", p(MinecraftID), nil, p(""), p(MinecraftID)},
	{"bds", "github.com/LiteLDev/bds", "*", "virtual", false, "github.com/LiteLDev/bds", p(MinecraftID), nil, p(""), p(MinecraftID)},
	{"bds#windows", "github.com/LiteLDev/bds#windows", "*", "virtual", false, "github.com/LiteLDev/bds#windows", p(MinecraftID), nil, p("windows"), p(MinecraftID + "#windows")},
	{"bds, case", "GitHub.com/LiteLDev/BDS", "*", "virtual", false, "GitHub.com/LiteLDev/BDS", p(MinecraftID), nil, p(""), p(MinecraftID)},
	{"short minecraft", "minecraft", "*", "virtual", true, "github.com/LiteLDev/minecraft", p(MinecraftID), nil, p(""), p(MinecraftID)},
	{"short bds#linux", "bds#linux", "*", "virtual", true, "github.com/LiteLDev/bds#linux", p(MinecraftID), nil, p("linux"), p(MinecraftID + "#linux")},
	{"short BDS", "BDS", "*", "virtual", true, "github.com/LiteLDev/BDS", p(MinecraftID), nil, p(""), p(MinecraftID)},
	{"short normal", "LeviLamina", "*", "normal", true, "github.com/LiteLDev/LeviLamina", p("github.com/LiteLDev/LeviLamina"), p(""), nil, nil},
	{"short normal variant", "LeviLamina#client", "*", "normal", true, "github.com/LiteLDev/LeviLamina#client", p("github.com/LiteLDev/LeviLamina"), p("client"), nil, nil},
	{"normal", "github.com/GroupMountain/FuckNetherHeight", "*", "normal", false, "github.com/GroupMountain/FuckNetherHeight", p("github.com/GroupMountain/FuckNetherHeight"), p(""), nil, nil},
	{"other owner bds", "github.com/example/bds", "*", "normal", false, "github.com/example/bds", p("github.com/example/bds"), p(""), nil, nil},
	{"bds-plus", "github.com/LiteLDev/bds-plus", "*", "normal", false, "github.com/LiteLDev/bds-plus", p("github.com/LiteLDev/bds-plus"), p(""), nil, nil},
	{"below minecraft", "github.com/LiteLDev/minecraft/v2", "*", "normal", false, "github.com/LiteLDev/minecraft/v2", p("github.com/LiteLDev/minecraft/v2"), p(""), nil, nil},
	{"library", "@library", "*", "fake", false, "@library", nil, nil, nil, nil},
	{"unknown @ key", "@whatever", "1.0.0", "ignored", false, "@whatever", nil, nil, nil, nil},
	{"@Modpack, case", "@Modpack", "1", "ignored", false, "@Modpack", nil, nil, nil, nil},
	{"minecraft#linux", "github.com/LiteLDev/minecraft#linux", "*", "virtual", false, "github.com/LiteLDev/minecraft#linux", p(MinecraftID), nil, p("linux"), p(MinecraftID + "#linux")},
	{"short minecraft#windows", "minecraft#windows", "*", "virtual", true, "github.com/LiteLDev/minecraft#windows", p(MinecraftID), nil, p("windows"), p(MinecraftID + "#windows")},
	{"curseforge", "curseforge.com/123456", "*", "normal", false, "curseforge.com/123456", p("curseforge.com/123456"), p(""), nil, nil},
}

func checkKind(t *testing.T, c kindCase) {
	t.Helper()
	d := ClassifyDependency(c.Key)
	if d.Kind.String() != c.Kind || d.Short != c.Short || d.Expanded != c.Expanded {
		t.Errorf("%s: ClassifyDependency(%q) = %+v, want kind %s short %v expanded %q",
			c.Description, c.Key, d, c.Kind, c.Short, c.Expanded)
	}
	str := func(s *string) string {
		if s == nil {
			return ""
		}
		return *s
	}
	if d.ID != str(c.ID) || d.Variant != str(c.Variant) || d.BuildHint != str(c.BuildHint) ||
		d.Canonical != str(c.Canonical) {
		t.Errorf("%s: ClassifyDependency(%q) = id %q variant %q hint %q canonical %q, want %q %q %q %q",
			c.Description, c.Key, d.ID, d.Variant, d.BuildHint, d.Canonical,
			str(c.ID), str(c.Variant), str(c.BuildHint), str(c.Canonical))
	}
	if problem := DependencyProblem(c.Key, c.Value); problem != "" {
		t.Errorf("%s: DependencyProblem(%q, %q) = %q", c.Description, c.Key, c.Value, problem)
	}
	if IsGame(c.Key) != (d.Kind == KindVirtual) {
		t.Errorf("%s: IsGame(%q) = %v", c.Description, c.Key, IsGame(c.Key))
	}
}

func TestClassifyDependency(t *testing.T) {
	for _, c := range sampleKinds {
		checkKind(t, c)
	}
	for _, c := range []struct {
		key, value string
		bad        bool
	}{
		{"@modpack", "*", false}, {"@library", "*", false}, {"@modpack", "1.0.0", true}, {"@library", "1", true},
		{"@other", "anything", false}, {"@Library", "1", false},
	} {
		if got := FakeDependencyProblem(c.key, c.value) != ""; got != c.bad {
			t.Errorf("FakeDependencyProblem(%q, %q) = %q", c.key, c.value, FakeDependencyProblem(c.key, c.value))
		}
	}
	for key, bad := range map[string]bool{
		"LeviLamina#": true, "github.com/LiteLDev/minecraft#": true, "bds#": true,
		"LeviLamina": false, "LeviLamina#client": false, "@foo#": false,
	} {
		if got := DependencyProblem(key, "*") != ""; got != bad {
			t.Errorf("DependencyProblem(%q) = %q", key, DependencyProblem(key, "*"))
		}
	}
	for key, canonical := range map[string]string{
		"bds#linux": "github.com/LiteLDev/minecraft#linux", "GitHub.com/LiteLDev/BDS": MinecraftID,
		"minecraft#windows": "github.com/LiteLDev/minecraft#windows", "LeviLamina#client": "", "@modpack": "",
	} {
		if got := ClassifyDependency(key).Canonical; got != canonical {
			t.Errorf("Canonical of %q = %q, want %q", key, got, canonical)
		}
	}
}

// TestConformanceDependencyKinds reads conformance/ids/depkinds.json, when
// the checkout has it.
func TestConformanceDependencyKinds(t *testing.T) {
	data, err := os.ReadFile(filepath.Join("..", "..", "..", "conformance", "ids", "depkinds.json"))
	if errors.Is(err, fs.ErrNotExist) {
		t.Skip("conformance/ids/depkinds.json is not in this checkout")
	}
	if err != nil {
		t.Fatal(err)
	}
	var f struct {
		Cases   []kindCase `json:"cases"`
		Invalid []struct {
			Description string `json:"description"`
			Key         string `json:"key"`
			Value       string `json:"value"`
		} `json:"invalid"`
	}
	if err := json.Unmarshal(data, &f); err != nil {
		t.Fatal(err)
	}
	for _, c := range f.Cases {
		checkKind(t, c)
	}
	for _, c := range f.Invalid {
		if DependencyProblem(c.Key, c.Value) == "" {
			t.Errorf("%s: %q = %q is accepted", c.Description, c.Key, c.Value)
		}
	}
}

func TestVersionSourceOf(t *testing.T) {
	for id, want := range map[string]VersionSource{
		"github.com/LiteLDev/LeviLamina":            SourceGit,
		"github.com/liteldev/mimalloc#client":       SourceGit,
		"LeviLamina":                                SourceGit,
		"github.com/LiteLDev/NoSuchMod":             SourceGit,
		"minecraft#linux":                           SourceGame,
		"github.com/LiteLDev/minecraft":             SourceGame,
		"github.com/LiteLDev/bds#linux":             SourceGame,
		"bds":                                       SourceGame,
		"github.com/GroupMountain/FuckNetherHeight": SourceGit,
		"github.com/amatouhake/Lamium":              SourceGit,
		"github.com/LiteLDev/minecraft/v2":          SourceGit,
		"curseforge.com/1":                          SourceGit,
	} {
		if got := VersionSourceOf(id); got != want {
			t.Errorf("VersionSourceOf(%q) = %v, want %v", id, got, want)
		}
	}
}

func TestVirtualDependencyProblem(t *testing.T) {
	for key, bad := range map[string]bool{
		"minecraft": false, "bds": false, "bds#windows": false, "bds#linux": false, "minecraft#linux": false,
		"github.com/LiteLDev/Minecraft#windows": false, "github.com/LiteLDev/minecraft#beta": true,
		"minecraft#client": true, "bds#macos": true, "LeviLamina#x": false,
	} {
		if got := VirtualDependencyProblem(key) != ""; got != bad {
			t.Errorf("VirtualDependencyProblem(%q) = %q", key, VirtualDependencyProblem(key))
		}
	}
}

func TestHasImplicitLibrary(t *testing.T) {
	for id, want := range map[string]bool{
		"github.com/LiteLDev/LeviLamina":           true,
		"github.com/liteldev/leviLAMINA#client":    true,
		" github.com/LiteLDev/PreLoader ":          true,
		"LeviLamina":                               false,
		"github.com/LiteLDev/CrashLogger":          true,
		"github.com/LiteLDev/bedrock-runtime-data": true,
		"github.com/LiteLDev/PeEditor#client":      true,
		"github.com/LiteLDev/PreLoader":            true,
		"github.com/LiteLDev/mimalloc":             false,
		"github.com/other/LeviLamina":              false,
		"github.com/LiteLDev/minecraft":            false,
	} {
		if got := HasImplicitLibrary(id); got != want {
			t.Errorf("HasImplicitLibrary(%q) = %v, want %v", id, got, want)
		}
	}
	// A marker only: the kind of the key is unchanged.
	if d := ClassifyDependency("LeviLamina"); d.Kind != KindNormal || VersionSourceOf("LeviLamina") != SourceGit {
		t.Errorf("LeviLamina = %+v", d)
	}
}

// TestConformanceLibrary reads conformance/ids/library.json, when the
// checkout has it: a package is a library when its entry declares
// LibraryKey, or its id is one of ImplicitLibraries.
func TestConformanceLibrary(t *testing.T) {
	data, err := os.ReadFile(filepath.Join("..", "..", "..", "conformance", "ids", "library.json"))
	if errors.Is(err, fs.ErrNotExist) {
		t.Skip("conformance/ids/library.json is not in this checkout")
	}
	if err != nil {
		t.Fatal(err)
	}
	var f struct {
		ImplicitLibrary []string `json:"implicitLibrary"`
		Cases           []struct {
			Description string            `json:"description"`
			ID          string            `json:"id"`
			Deps        map[string]string `json:"deps"`
			Library     bool              `json:"library"`
		} `json:"cases"`
	}
	if err := json.Unmarshal(data, &f); err != nil {
		t.Fatal(err)
	}
	if len(f.ImplicitLibrary) != len(ImplicitLibraries) {
		t.Errorf("ImplicitLibraries = %q, want %q", ImplicitLibraries, f.ImplicitLibrary)
	}
	for i, id := range f.ImplicitLibrary {
		if i < len(ImplicitLibraries) && ImplicitLibraries[i] != id {
			t.Errorf("ImplicitLibraries[%d] = %q, want %q", i, ImplicitLibraries[i], id)
		}
	}
	for _, c := range f.Cases {
		library := HasImplicitLibrary(c.ID)
		for k := range c.Deps {
			if ClassifyDependency(k).Kind == KindFake && k == LibraryKey {
				library = true
			}
		}
		if library != c.Library {
			t.Errorf("%s: %q with deps %v is a library: %v, want %v", c.Description, c.ID, c.Deps, library, c.Library)
		}
	}
}
