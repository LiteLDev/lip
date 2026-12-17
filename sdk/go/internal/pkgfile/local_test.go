package pkgfile

import (
	"os"
	"path/filepath"
	"testing"

	"github.com/LiteLDev/lip/sdk/go/internal/pkgmodel"
	"github.com/LiteLDev/lip/sdk/go/internal/ref"
)

func TestPruneLocalKeepsOnlyRecordedSources(t *testing.T) {
	root := t.TempDir()
	dir := filepath.Join(root, filepath.FromSlash(LocalDir))
	if err := os.MkdirAll(filepath.Join(dir, "sub"), 0o755); err != nil {
		t.Fatal(err)
	}
	for _, name := range []string{"kept", "kept2", "stale"} {
		if err := os.WriteFile(filepath.Join(dir, name), []byte(name), 0o644); err != nil {
			t.Fatal(err)
		}
	}
	source := func(name, variant string) string {
		r, err := ref.FromFile(filepath.Join(dir, name), variant)
		if err != nil {
			t.Fatal(err)
		}
		return r.String()
	}
	lf := &pkgmodel.LockFile{Packages: []pkgmodel.LockedPackage{
		{Ref: source("kept", "")}, {Ref: source("kept2", "v")}, {Ref: "github.com/a/b"},
	}}
	if errs := PruneLocal(root, lf); len(errs) != 0 {
		t.Fatal(errs)
	}
	for name, want := range map[string]bool{"kept": true, "kept2": true, "stale": false, "sub": true} {
		if _, err := os.Stat(filepath.Join(dir, name)); (err == nil) != want {
			t.Errorf("%s exists: %v, want %v", name, err == nil, want)
		}
	}

	// Nothing recorded: the files go, and the directory once it is empty.
	if err := os.Remove(filepath.Join(dir, "sub")); err != nil {
		t.Fatal(err)
	}
	if errs := PruneLocal(root, nil); len(errs) != 0 {
		t.Fatal(errs)
	}
	if _, err := os.Stat(dir); !os.IsNotExist(err) {
		t.Fatalf(".lip/local is left: %v", err)
	}
	if errs := PruneLocal(root, nil); len(errs) != 0 {
		t.Fatal(errs)
	}
}
