package ref

import "testing"

func TestParsePackageSpec(t *testing.T) {
	tests := []struct {
		in   string
		want PackageSpec
		ok   bool
	}{
		{in: "github.com/LiteLDev/LeviLamina", want: PackageSpec{ID: "github.com/LiteLDev/LeviLamina"}, ok: true},
		{in: "github.com/LiteLDev/LeviLamina#client@1.2.3", want: PackageSpec{ID: "github.com/LiteLDev/LeviLamina", Variant: "client", Version: "1.2.3"}, ok: true},
		{in: "github.com/a/b@1.0.0-rc.1+build", want: PackageSpec{ID: "github.com/a/b", Version: "1.0.0-rc.1+build"}, ok: true},
		{in: "github.com/a/b#x/y@branch:main", want: PackageSpec{ID: "github.com/a/b", Variant: "x/y", Version: "branch:main"}, ok: true},
		// Not sources.
		{in: " github.com/LiteLDev/LeviLamina#client@1.2.3 ", ok: false},
		{in: "a/b#C@v1", ok: false},
		{in: "github.com/a/b#", ok: false},
		{in: "github.com/a/b@v1.0.0", ok: false},
		{in: "https://example.com/a.zip", ok: false},
		{in: "  ", ok: false},
		{in: "#x@1.0.0", ok: false},
	}
	for _, tt := range tests {
		got, ok := ParsePackageSpec(tt.in)
		if ok != tt.ok || got != tt.want {
			t.Errorf("ParsePackageSpec(%q) = %+v, %v; want %+v, %v", tt.in, got, ok, tt.want, tt.ok)
		}
	}
}

func TestParsePackageSpecLenient(t *testing.T) {
	tests := []struct {
		in   string
		want PackageSpec
		ok   bool
	}{
		{in: "github.com/LiteLDev/LeviLamina", want: PackageSpec{ID: "github.com/LiteLDev/LeviLamina"}, ok: true},
		{in: " github.com/LiteLDev/LeviLamina#client@1.2.3 ", want: PackageSpec{ID: "github.com/LiteLDev/LeviLamina", Variant: "client", Version: "1.2.3"}, ok: true},
		{in: "github.com/a/b@1.0.0-rc.1+build", want: PackageSpec{ID: "github.com/a/b", Version: "1.0.0-rc.1+build"}, ok: true},
		{in: "github.com/a/b#x/y@branch:main", want: PackageSpec{ID: "github.com/a/b", Variant: "x/y", Version: "branch:main"}, ok: true},
		// Lenient split of program output that is not a source.
		{in: "a/b#C@v1", want: PackageSpec{ID: "a/b", Variant: "C", Version: "v1"}, ok: true},
		{in: "a/b # C @ v1", want: PackageSpec{ID: "a/b", Variant: "C", Version: "v1"}, ok: true},
		{in: "  ", ok: false},
		{in: "#x@1.0.0", ok: false},
	}
	for _, tt := range tests {
		got, ok := ParsePackageSpecLenient(tt.in)
		if ok != tt.ok || got != tt.want {
			t.Errorf("ParsePackageSpecLenient(%q) = %+v, %v; want %+v, %v", tt.in, got, ok, tt.want, tt.ok)
		}
	}
	if id := (PackageSpec{ID: "a", Variant: "b"}).Identity(); id != "a#b" {
		t.Fatalf("Identity = %q", id)
	}
	if id := (PackageSpec{ID: "a"}).Identity(); id != "a" {
		t.Fatalf("Identity = %q", id)
	}
}

func TestPackageKey(t *testing.T) {
	if got := PackageKey(" GitHub.com/LiteLDev/LeviLamina "); got != "github.com/liteldev/levilamina" {
		t.Fatalf("PackageKey = %q", got)
	}
	// Only ASCII letters fold.
	if got := PackageKey("example.com/K"); got != "example.com/K" {
		t.Fatalf("PackageKey = %q", got)
	}
}
