package packagefile_test

import (
	"fmt"
	"testing"

	"github.com/LiteLDev/lip/sdk/go/internal/liperr"
	"github.com/LiteLDev/lip/sdk/go/internal/packagefile"
)

func TestParsePackageIDAndDependencies(t *testing.T) {
	const manifest = `format = 4
id = %q
version = "1.0.0"
[[variants.""]]
side = "server"
platform = "win-x64"
deps = { %q = "^1.0.0" }
`
	const validID = "github.com/LiteLDev/LeviOptimize"
	// REQ-PKG-001, REQ-PKG-002: a canonical ID with a short dependency is valid.
	doc, err := packagefile.Parse([]byte(fmt.Sprintf(manifest, validID, "LeviLamina")))
	if err != nil || doc == nil || doc.ID != validID {
		t.Fatalf("valid package = %+v, %v", doc, err)
	}
	entry := doc.SelectEntry("", "server", "win-x64")
	want := packagefile.Dependency{Key: "github.com/LiteLDev/LeviLamina", Range: "^1.0.0"}
	if entry == nil || len(entry.Deps) != 1 || entry.Deps[0] != want {
		t.Fatalf("entry = %+v, want dependency %+v", entry, want)
	}
	for _, c := range []struct{ id, key string }{
		{"github.com/invalid id", "LeviLamina"},
		{"HTTPS://github.com/a/b", "LeviLamina"},
		{"github.com/a//b", "LeviLamina"},
		{validID, "@library"},
		{validID, "minecraft#android"},
	} {
		_, err := packagefile.Parse([]byte(fmt.Sprintf(manifest, c.id, c.key)))
		// REQ-SDK-001: malformed manifests use the canonical package error.
		if liperr.CodeOf(err) != liperr.CodeInvalidPackage {
			t.Errorf("id %q, dependency %q: got %v (%s), want %s", c.id, c.key, err, liperr.CodeOf(err), liperr.CodeInvalidPackage)
		}
	}
}
