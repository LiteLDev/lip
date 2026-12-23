package engine_test

import (
	"context"
	"os"
	"path/filepath"
	"testing"

	lip "github.com/LiteLDev/lip/sdk/go"
	"github.com/LiteLDev/lip/sdk/go/engine"
	"github.com/LiteLDev/lip/sdk/go/host"
	"github.com/LiteLDev/lip/sdk/go/packagefile"
)

type failingHook func()

func (f failingHook) Run(context.Context, string, string, map[string]string, host.Reporter) (int, error) {
	f()
	return 1, nil
}

func TestInstallRollbackAndAtomicRetry(t *testing.T) {
	const original = `{"format":4,"side":"server","platform":"win-x64","game":{"build":"1.21.90.03"},"packages":[]}`
	const manifest = `format = 4
id = "example.com/demo"
version = "1.0.0"
[[variants.""]]
side = "server"
platform = "win-x64"
hooks = { post_install = ["fail"] }
[[variants."".assets]]
type = "self"
place = [{src = "data", dest = "existing"}, {src = "data", dest = "new"}]
`
	root, src := t.TempDir(), t.TempDir()
	state := filepath.Join(root, packagefile.StateFileName)
	journal := filepath.Join(root, packagefile.JournalFileName)
	existing, created := filepath.Join(root, "existing"), filepath.Join(root, "new")
	if err := os.Mkdir(filepath.Dir(state), 0o755); err != nil {
		t.Fatal(err)
	}
	for path, content := range map[string]string{
		state:                          original,
		existing:                       "old",
		filepath.Join(src, "lip.toml"): manifest,
		filepath.Join(src, "data"):     "installed",
	} {
		if err := os.WriteFile(path, []byte(content), 0o644); err != nil {
			t.Fatal(err)
		}
	}
	checkFile := func(path, want string) {
		t.Helper()
		if got, err := os.ReadFile(path); err != nil || string(got) != want {
			t.Errorf("read %s = %q, %v; want %q", path, got, err, want)
		}
	}
	checkAbsent := func(path string) {
		t.Helper()
		if _, err := os.Stat(path); !os.IsNotExist(err) {
			t.Errorf("expected %s to be absent, stat error = %v", path, err)
		}
	}
	ran := false
	hook := failingHook(func() {
		ran = true
		checkFile(existing, "installed")
		checkFile(created, "installed")
		checkFile(state, original)
		if _, err := os.Stat(journal); err != nil {
			t.Errorf("journal during post-install: %v", err)
		}
	})
	e, err := engine.Open(root, engine.EngineOptions{Side: "server", Platform: "win-x64"},
		host.Host{Confirmer: host.Unattended, CommandRunner: hook})
	if err != nil {
		t.Fatal(err)
	}
	defer e.Close()

	// REQ-WKS-001: fail after both placements, then check the old files and state byte for byte.
	err = e.Install(t.Context(), []string{src}, engine.OperationOptions{})
	if !ran || lip.CodeOf(err) != lip.CodeHookFailed {
		t.Fatalf("post-install ran = %v, Install error = %v (%s)", ran, err, lip.CodeOf(err))
	}
	checkFile(existing, "old")
	checkAbsent(created)
	checkFile(state, original)
	checkAbsent(state + ".tmp")
	checkAbsent(journal)

	// INV-WKS-001: pin the old state so an in-place write would be visible through both names.
	snapshot := filepath.Join(root, "old-state")
	if err := os.Link(state, snapshot); err != nil {
		t.Fatal(err)
	}
	if err := e.Install(t.Context(), []string{src}, engine.OperationOptions{IgnoreScripts: true}); err != nil {
		t.Fatal(err)
	}
	checkFile(snapshot, original)
	checkFile(existing, "installed")
	checkFile(created, "installed")
	checkAbsent(state + ".tmp")
	checkAbsent(journal)
	got, err := packagefile.ReadState(root)
	if err != nil || got == nil || len(got.Packages) != 1 || got.Packages[0].Manifest == nil ||
		got.Packages[0].Manifest.ID != "example.com/demo" {
		t.Fatalf("committed state = %+v, %v", got, err)
	}
}
