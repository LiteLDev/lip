package catalog

import (
	"testing"
)

func TestLegacyClientNames(t *testing.T) {
	for name, want := range map[string]string{"client": "", "client_lua": "lua", "lua": "lua", "": "", "client_": "client_", "clientx": "clientx"} {
		if got := FoldVariantName(name); got != want {
			t.Errorf("FoldVariantName(%q) = %q, want %q", name, got, want)
		}
	}
	if LegacyClientVariant("") != "client" || LegacyClientVariant("lua") != "client_lua" {
		t.Error("LegacyClientVariant")
	}
	if !SameVariant("client_lua", "lua") || !SameVariant("client", "") || SameVariant("client", "lua") {
		t.Error("SameVariant")
	}
	for identity, want := range map[string]string{
		"github.com/a/b#client":     "github.com/a/b",
		"github.com/a/b#client_lua": "github.com/a/b#lua",
		"github.com/a/b#lua":        "github.com/a/b#lua",
		"github.com/a/b":            "github.com/a/b",
		"github.com/a/b#":           "github.com/a/b#",
		// levimc.internal is never shown.
		"levimc.internal/mcpack/0d6f8c2a": "mcpack/0d6f8c2a",
		"levimc.internal/mcmod/Chat":      "mcmod/Chat",
	} {
		if got := DisplayIdentity(identity); got != want {
			t.Errorf("DisplayIdentity(%q) = %q, want %q", identity, got, want)
		}
	}
}

// InstallVariant without a detail, or for a version the detail does not
// have, asks for the variant as named; the shared cases are in
// conformance/catalog/installvariant.json (TestConformanceInstallVariant).
func TestInstallVariantWithoutTheVersion(t *testing.T) {
	d := &Detail{ID: "github.com/a/b", Versions: []DetailVersion{{Version: "1.0.0",
		Variants: map[string][]Entry{"": {{Side: SideClient, Platform: "win-x64"}}}}}}
	for _, tc := range []struct {
		d                *Detail
		version, variant string
	}{
		{nil, "1.0.0", "lua"},
		{d, "3.0.0", "lua"},
		{d, "", ""},
	} {
		if got, fallback := InstallVariant(tc.d, tc.version, tc.variant); got != tc.variant || fallback {
			t.Errorf("InstallVariant(%v, %q, %q) = %q %v", tc.d != nil, tc.version, tc.variant, got, fallback)
		}
	}
	if got, fallback := InstallVariant(d, "v1.0.0", "lua"); got != "client_lua" || !fallback {
		t.Errorf("a version read from a tooth.json: %q %v", got, fallback)
	}
}

// "client_" followed by any text is a legacy client variant, "client_"
// alone is not (protocol/lip-catalog.md, "Legacy client variants").
func TestLegacyClientBase(t *testing.T) {
	if base, ok := LegacyClientBase("client_Lua"); !ok || base != "Lua" {
		t.Fatalf("LegacyClientBase(client_Lua) = %q, %v", base, ok)
	}
	if _, ok := LegacyClientBase("client_"); ok {
		t.Fatal("client_ is not a legacy client variant")
	}
}
