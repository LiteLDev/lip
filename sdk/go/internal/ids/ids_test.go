package ids

import (
	"encoding/json"
	"os"
	"path/filepath"
	"strings"
	"testing"

	"github.com/LiteLDev/lip/sdk/go/internal/liperr"
)

func readFixture(t *testing.T, group, name string, dst any) {
	t.Helper()
	data, err := os.ReadFile(filepath.Join("..", "..", "..", "..", "tests", "sdk", "conformance", group, name))
	if err != nil {
		t.Fatal(err)
	}
	if err := json.Unmarshal(data, dst); err != nil {
		t.Fatal(err)
	}
}

func TestConformancePackageIDs(t *testing.T) {
	var f struct{ Valid, Invalid []string }
	readFixture(t, "package-id", "cases.json", &f)
	// REQ-PKG-001, INV-SDK-001: the Go validation API reports acceptance as a boolean.
	for _, id := range f.Valid {
		if !IsValidID(id) {
			t.Errorf("rejected valid package ID %q", id)
		}
	}
	for _, id := range f.Invalid {
		if IsValidID(id) {
			t.Errorf("accepted invalid package ID %q", id)
		}
	}
}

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
	var f struct {
		Cases   []kindCase `json:"cases"`
		Invalid []struct {
			Description string `json:"description"`
			Key         string `json:"key"`
			Value       string `json:"value"`
		} `json:"invalid"`
	}
	readFixture(t, "ids", "depkinds.json", &f)
	// REQ-PKG-002, INV-SDK-001: expansion, classification and invalid keys share one fixture.
	for _, c := range f.Cases {
		checkKind(t, c)
	}
	for _, c := range f.Invalid {
		_, err := ClassifyDependency(c.Key, c.Value)
		if err == nil {
			t.Errorf("%s: ClassifyDependency(%q, %q) expected error", c.Description, c.Key, c.Value)
		} else if liperr.CodeOf(err) != liperr.CodeInvalidArgument {
			t.Errorf("%s: code = %q, want %q", c.Description, liperr.CodeOf(err), liperr.CodeInvalidArgument)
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
	if got, err := dl.Format(); err != nil || got != raw {
		t.Errorf("Format = %q, %v, want %q", got, err, raw)
	}
	if _, err := ParseLink("http://invalid"); liperr.CodeOf(err) != liperr.CodeInvalidArgument {
		t.Errorf("invalid link code = %q", liperr.CodeOf(err))
	}
}

func TestConformanceDeepLinks(t *testing.T) {
	type linkCase struct {
		DeepLink
		Description, URI, PackageArgument string
	}
	var f struct {
		MaxLength              int
		Valid, Invalid, Format []linkCase
	}
	readFixture(t, "deeplink", "cases.json", &f)
	// REQ-URI-001, INV-SDK-001: read shared links as supplied, including surrounding whitespace.
	for _, c := range f.Valid {
		got, err := ParseLink(c.URI)
		if err != nil || got != c.DeepLink || got.PackageArgument() != c.PackageArgument {
			t.Errorf("%s: ParseLink(%q) = %+v, %v; argument %q", c.Description, c.URI, got, err, got.PackageArgument())
		}
	}
	for _, c := range f.Invalid {
		if _, err := ParseLink(c.URI); liperr.CodeOf(err) != liperr.CodeInvalidArgument {
			t.Errorf("%s: ParseLink(%q) error = %v", c.Description, c.URI, err)
		}
	}
	// INV-URI-001: canonical formatting must preserve the full tuple on parsing.
	for _, c := range f.Format {
		c.Action = "install"
		raw, err := c.DeepLink.Format()
		if err != nil || raw != c.URI {
			t.Errorf("%s: Format = %q, %v, want %q", c.Description, raw, err, c.URI)
		}
		if got, err := ParseLink(raw); err != nil || got != c.DeepLink {
			t.Errorf("%s: round trip = %+v, %v; want %+v", c.Description, got, err, c.DeepLink)
		}
	}
	if f.MaxLength != 2048 {
		t.Fatalf("fixture maxLength = %d, want 2048", f.MaxLength)
	}
	const prefix = "levimc://install/example.com/"
	atLimit := prefix + strings.Repeat("x", f.MaxLength-len(prefix))
	got, err := ParseLink(atLimit)
	if err != nil {
		t.Fatal(err)
	}
	if raw, err := got.Format(); err != nil || raw != atLimit {
		t.Errorf("2048-character link did not round-trip: %v", err)
	}
	if _, err := ParseLink(atLimit + "x"); liperr.CodeOf(err) != liperr.CodeInvalidArgument {
		t.Errorf("2049-character link error = %v", err)
	}
}

func TestFormatRejectsInvalidOrLossyLinks(t *testing.T) {
	// REQ-URI-001, REQ-SDK-001: check the length after percent encoding as well.
	path := "example.com/" + strings.Repeat("x", 2048-len("levimc://install/example.com/"))
	for _, link := range []DeepLink{
		{ModulePath: path + "x"},
		{ModulePath: path[:len(path)-12], Variant: "a/b"},
		{ModulePath: " example.com/a"},
		{ModulePath: "example.com/a "},
		{ModulePath: "example.com/a/"},
	} {
		if raw, err := link.Format(); raw != "" || liperr.CodeOf(err) != liperr.CodeInvalidArgument {
			t.Errorf("%+v.Format() = %q, %v", link, raw, err)
		}
	}
}
