package ids

import (
	"encoding/json"
	"errors"
	"io/fs"
	"os"
	"path/filepath"
	"testing"

	lip "github.com/LiteLDev/lip/sdk/go"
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

func ptrEqual(a, b *string) bool {
	if a == nil && b == nil {
		return true
	}
	if a == nil || b == nil {
		return false
	}
	return *a == *b
}

func checkKind(t *testing.T, c kindCase) {
	t.Helper()
	d, err := ClassifyDependency(c.Key, c.Value)
	if err != nil {
		t.Fatalf("%s: ClassifyDependency(%q, %q) unexpected error: %v", c.Description, c.Key, c.Value, err)
	}
	if d.Key != c.Key || d.Kind != c.Kind || d.Short != c.Short || d.Expanded != c.Expanded {
		t.Errorf("%s: ClassifyDependency(%q, %q) = %+v, want kind=%s short=%v expanded=%q",
			c.Description, c.Key, c.Value, d, c.Kind, c.Short, c.Expanded)
	}
	if !ptrEqual(d.ID, c.ID) || !ptrEqual(d.Variant, c.Variant) ||
		!ptrEqual(d.BuildHint, c.BuildHint) || !ptrEqual(d.Canonical, c.Canonical) {
		t.Errorf("%s: ClassifyDependency(%q, %q) ptrs mismatch: got %+v", c.Description, c.Key, c.Value, d)
	}
}

func TestConformanceDependencyKinds(t *testing.T) {
	data, err := os.ReadFile(filepath.Join("..", "..", "..", "tests", "sdk", "conformance", "ids", "depkinds.json"))
	if errors.Is(err, fs.ErrNotExist) {
		t.Skip("tests/sdk/conformance/ids/depkinds.json is not in this checkout")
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
		_, err := ClassifyDependency(c.Key, c.Value)
		if err == nil {
			t.Errorf("%s: ClassifyDependency(%q, %q) expected error", c.Description, c.Key, c.Value)
		} else if lip.CodeOf(err) != lip.CodeInvalidArgument {
			t.Errorf("%s: code = %q, want %q", c.Description, lip.CodeOf(err), lip.CodeInvalidArgument)
		}
	}
}

func TestIDHelpers(t *testing.T) {
	if !IsValidID("github.com/LiteLDev/LeviLamina") || IsValidID("bad") {
		t.Error("IsValidID")
	}
	if !IsValidVariant("client") || !IsValidVariant("client/arm64") || IsValidVariant("Bad") {
		t.Error("IsValidVariant")
	}
	if PackageKey("GitHub.com/LiteLDev/LeviLamina") != "github.com/liteldev/levilamina" {
		t.Error("PackageKey")
	}
	if Identity("github.com/LiteLDev/LeviLamina", "") != "github.com/LiteLDev/LeviLamina" ||
		Identity("github.com/LiteLDev/LeviLamina", "client") != "github.com/LiteLDev/LeviLamina#client" {
		t.Error("Identity")
	}
	if DisplayID("levimc.internal/mcmod/foo") != "mcmod/foo" ||
		DisplayID("LEVIMC.INTERNAL/mcworld/bar") != "mcworld/bar" ||
		DisplayID("github.com/LiteLDev/LeviLamina") != "github.com/LiteLDev/LeviLamina" {
		t.Errorf("DisplayID unexpected result")
	}
	sp, ok := ParseSpec("LeviLamina#client@1.0.0")
	if !ok || sp.ID != "github.com/LiteLDev/LeviLamina" || sp.Variant != "client" || sp.Version == nil || *sp.Version != "1.0.0" {
		t.Errorf("ParseSpec short: got %+v, %v", sp, ok)
	}
	sp2, ok := ParseSpec("github.com/LiteLDev/LeviLamina")
	if !ok || sp2.ID != "github.com/LiteLDev/LeviLamina" || sp2.Variant != "" || sp2.Version != nil {
		t.Errorf("ParseSpec full: got %+v, %v", sp2, ok)
	}
	if _, ok := ParseSpec("not a spec"); ok {
		t.Error("ParseSpec accepted invalid spec")
	}
}

func TestLinks(t *testing.T) {
	raw := "levimc://install/github.com/LiteLDev/Arke?version=0.1.6&side=client"
	if !IsLink(raw) || IsLink("https://example.com") {
		t.Error("IsLink")
	}
	if got, ok := LinkFromArgs([]string{"--uri", raw}); !ok || got != raw {
		t.Errorf("LinkFromArgs = %q, %v", got, ok)
	}
	dl, err := ParseLink(raw)
	if err != nil {
		t.Fatalf("ParseLink: %v", err)
	}
	if dl.ModulePath != "github.com/LiteLDev/Arke" || dl.Version != "0.1.6" || dl.Side != "client" {
		t.Errorf("ParseLink = %+v", dl)
	}
	if dl.PackageArgument() != "github.com/LiteLDev/Arke@0.1.6" {
		t.Errorf("PackageArgument = %q", dl.PackageArgument())
	}
	if FormatLink(dl) != raw {
		t.Errorf("FormatLink = %q, want %q", FormatLink(dl), raw)
	}
	if _, err := ParseLink("http://invalid"); lip.CodeOf(err) != lip.CodeInvalidArgument {
		t.Errorf("invalid link code = %q", lip.CodeOf(err))
	}
}
