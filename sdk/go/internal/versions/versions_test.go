package versions

import (
	"encoding/json"
	"os"
	"path/filepath"
	"slices"
	"testing"
)

type parseCase struct {
	Description string  `json:"description"`
	Build       string  `json:"build"`
	Release     *string `json:"release"`
	Patch       *string `json:"patch"`
}

func s(v string) *string { return &v }

var parseCases = []parseCase{
	{"four numbers", "1.21.130.4", s("1.21.130"), s("1.21.130-patch.4")},
	{"zero-padded patch", "1.21.90.03", s("1.21.90"), s("1.21.90-patch.3")},
	{"leading zeros", "01.021.050.007", s("1.21.50"), s("1.21.50-patch.7")},
	{"v", "v1.21.50.07", s("1.21.50"), s("1.21.50-patch.7")},
	{"V", "V1.21.50.07", s("1.21.50"), s("1.21.50-patch.7")},
	{"three numbers", "1.21.50", s("1.21.50"), nil},
	{"c below 1000", "1.21.999.5", s("1.21.999"), s("1.21.999-patch.5")},
	{"c packed", "1.21.13001.0", s("1.21.130"), s("1.21.130-patch.1")},
	{"c packed, two digits", "1.21.13010.3", s("1.21.130"), s("1.21.130-patch.10")},
	{"c of 1000", "1.21.1000.9", s("1.21.10"), s("1.21.10-patch.0")},
	{"c packed, three numbers", "1.21.13001", s("1.21.130"), s("1.21.130-patch.1")},
	{"two numbers", "1.21", nil, nil},
	{"five numbers", "1.21.50.7.1", nil, nil},
	{"not decimal", "1.21.x.1", nil, nil},
	{"empty number", "1..50.7", nil, nil},
	{"sign", "1.21.+50.7", nil, nil},
	{"prerelease", "1.21.50-patch.7", nil, nil},
	{"white space", " 1.21.50.7", nil, nil},
	{"two prefixes", "vv1.21.50.7", nil, nil},
	{"not a build", "not-a-version", nil, nil},
	{"empty", "", nil, nil},
}

func checkParse(t *testing.T, c parseCase) {
	t.Helper()
	// REQ-VER-001: distinguish invalid builds, release-only builds and builds with a patch.
	g, ok := ParseGame(c.Build)
	if ok != (c.Release != nil) {
		t.Fatalf("%s: ParseGame(%q) ok = %v", c.Description, c.Build, ok)
	}
	if !ok {
		return
	}
	wantPatch := ""
	if c.Patch != nil {
		wantPatch = *c.Patch
	}
	gotPatch := ""
	if g.Patch != nil {
		gotPatch = *g.Patch
	}
	if g.Release != *c.Release || gotPatch != wantPatch || (g.Patch != nil) != (c.Patch != nil) || g.Build != c.Build {
		t.Errorf("%s: ParseGame(%q) = %+v, want %s %q", c.Description, c.Build, g, *c.Release, wantPatch)
	}
}

func TestParseGame(t *testing.T) {
	for _, c := range parseCases {
		checkParse(t, c)
	}
}

func TestParseSemVer(t *testing.T) {
	sv, ok := Parse("1.2.3-rc.1+build.42")
	if !ok {
		t.Fatal("Parse failed")
	}
	if sv.Major != 1 || sv.Minor != 2 || sv.Patch != 3 ||
		!slices.Equal(sv.Prerelease, []string{"rc", "1"}) ||
		!slices.Equal(sv.Build, []string{"build", "42"}) {
		t.Fatalf("unexpected SemVer: %+v", sv)
	}
	if _, ok := Parse("v1.2.3"); ok {
		t.Fatal("Parse accepted leading v")
	}
	if _, ok := Parse("1.2"); ok {
		t.Fatal("Parse accepted partial version")
	}
}

func TestConformanceParseGame(t *testing.T) {
	data, err := os.ReadFile(filepath.Join("..", "..", "..", "..", "tests", "sdk", "conformance", "versions", "game.json"))
	if err != nil {
		t.Fatal(err)
	}
	var f struct {
		Parse []parseCase `json:"parse"`
		Files []struct {
			Builds []parseCase `json:"builds"`
		} `json:"files"`
	}
	if err := json.Unmarshal(data, &f); err != nil {
		t.Fatal(err)
	}
	// REQ-VER-001, INV-SDK-001: apply the same rule to edge cases and real client/server builds.
	for _, c := range f.Parse {
		checkParse(t, c)
	}
	for _, file := range f.Files {
		for _, c := range file.Builds {
			checkParse(t, c)
		}
	}
}

func TestGameVersionSatisfies(t *testing.T) {
	for _, c := range []struct {
		build, rng string
		want       bool
	}{
		{"1.21.130.4", "1.21.130", true},
		{"1.21.130.4", ">=1.21.130 <1.21.140", true},
		{"1.21.130.4", "1.21.130-patch.4", true},
		{"1.21.130.4", "1.21.130-patch.3", false},
		{"1.21.124.2", ">=1.21.130", false},
		{"nope", "*", false},
	} {
		g, _ := ParseGame(c.build)
		if g.Build == "" {
			g = GameVersion{Build: c.build}
		}
		if got := g.Satisfies(c.rng); got != c.want {
			t.Errorf("%q satisfies %q = %v", c.build, c.rng, got)
		}
	}
}

func TestGamesEqual(t *testing.T) {
	if !GamesEqual("1.21.132.1", "1.21.132.01") {
		t.Error("expected equal")
	}
	if !GamesEqual("v1.21.50.07", "1.21.50.7") {
		t.Error("expected equal with leading v")
	}
	if GamesEqual("1.21.132.1", "1.21.132") {
		t.Error("expected unequal for different length")
	}
	if GamesEqual("bad", "bad") {
		t.Error("invalid game should not equal anything")
	}
}

func TestCompare(t *testing.T) {
	if Compare("1.21.130", "1.21.130-patch.4") <= 0 || Compare("1.2.0", "1.10.0") >= 0 || Compare("x", "1.0.0") >= 0 {
		t.Error("Compare")
	}
	if !IsPrerelease("1.0.0-rc.1") || IsPrerelease("1.0.0") || !IsStable("1.0.0") || IsStable("bad") {
		t.Error("IsPrerelease/IsStable")
	}
}

// INV-SDK-001: GameVersion.Satisfies matches tests/sdk/conformance/catalog/clientgame.json.
func TestConformanceClientGame(t *testing.T) {
	data, err := os.ReadFile(filepath.Join("..", "..", "..", "..", "tests", "sdk", "conformance", "catalog", "clientgame.json"))
	if err != nil {
		t.Fatal(err)
	}
	var f struct {
		Cases []struct {
			Description string `json:"description"`
			Game        string `json:"game"`
			Range       string `json:"range"`
			Satisfies   bool   `json:"satisfies"`
		} `json:"cases"`
	}
	if err := json.Unmarshal(data, &f); err != nil {
		t.Fatal(err)
	}
	if len(f.Cases) < 10 {
		t.Fatalf("only %d cases in clientgame.json", len(f.Cases))
	}
	for _, c := range f.Cases {
		g, _ := ParseGame(c.Game)
		if g.Build == "" {
			g = GameVersion{Build: c.Game}
		}
		if got := g.Satisfies(c.Range); got != c.Satisfies {
			t.Errorf("%s: %q satisfies %q = %v, want %v", c.Description, c.Game, c.Range, got, c.Satisfies)
		}
	}
}
