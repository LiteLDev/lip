package versions

import (
	"encoding/json"
	"errors"
	"io/fs"
	"os"
	"path/filepath"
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
	{"empty", "", nil, nil},
}

func checkParse(t *testing.T, c parseCase) {
	t.Helper()
	g, ok := ParseGame(c.Build)
	if ok != (c.Release != nil) {
		t.Fatalf("%s: ParseGame(%q) ok = %v", c.Description, c.Build, ok)
	}
	if !ok {
		return
	}
	patch := ""
	if c.Patch != nil {
		patch = *c.Patch
	}
	if g.Release != *c.Release || g.Patch != patch || g.Build != c.Build {
		t.Errorf("%s: ParseGame(%q) = %+v, want %s %s", c.Description, c.Build, g, *c.Release, patch)
	}
}

func TestParseGame(t *testing.T) {
	for _, c := range parseCases {
		checkParse(t, c)
	}
}

// TestConformanceParseGame reads the cases "parse" of
// conformance/versions/game.json, when the checkout has it.
func TestConformanceParseGame(t *testing.T) {
	data, err := os.ReadFile(filepath.Join("..", "..", "..", "conformance", "versions", "game.json"))
	if errors.Is(err, fs.ErrNotExist) {
		t.Skip("conformance/versions/game.json is not in this checkout")
	}
	if err != nil {
		t.Fatal(err)
	}
	var f struct {
		Parse []parseCase `json:"parse"`
	}
	if err := json.Unmarshal(data, &f); err != nil {
		t.Fatal(err)
	}
	for _, c := range f.Parse {
		checkParse(t, c)
	}
}

func TestGameSatisfies(t *testing.T) {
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
		if got := GameSatisfies(c.build, c.rng); got != c.want {
			t.Errorf("GameSatisfies(%q, %q) = %v", c.build, c.rng, got)
		}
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
