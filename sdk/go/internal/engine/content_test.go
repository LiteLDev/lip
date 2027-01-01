package engine

import (
	"context"
	"path/filepath"
	"testing"

	"github.com/LiteLDev/lip/sdk/go/internal/host"
	"github.com/LiteLDev/lip/sdk/go/internal/liperr"
	"github.com/LiteLDev/lip/sdk/go/internal/pkgfile"
	"github.com/LiteLDev/lip/sdk/go/internal/pkgmodel"
)

func TestRecoverAndHasJournalWithoutJournal(t *testing.T) {
	h := newHarness(t)
	if has, err := h.e.HasJournal(context.Background()); err != nil || has {
		t.Fatalf("journal in a new workspace: %v, %v", has, err)
	}
	if err := h.e.Recover(context.Background()); err != nil {
		t.Fatalf("Recover = %v", err)
	}
}

func TestCacheSizeCountsRegularFiles(t *testing.T) {
	h := newHarness(t)
	if size, err := h.e.CacheSize(context.Background()); err != nil || size != 0 {
		t.Fatalf("empty cache: %d, %v", size, err)
	}
	h.writeOutside(filepath.Join(h.cacheDir, "a", "x"), "12345")
	h.writeOutside(filepath.Join(h.cacheDir, "y"), "123")
	if size, err := h.e.CacheSize(context.Background()); err != nil || size != 8 {
		t.Fatalf("size %d, %v", size, err)
	}
}

func TestReadLocalWithoutSourceProviderFails(t *testing.T) {
	ctx := context.Background()
	h := newHarness(t)
	src := filepath.Join(t.TempDir(), "something.bin")
	h.writeOutside(src, "data")

	if _, err := h.e.ReadLocal(ctx, src); liperr.CodeOf(err) != liperr.CodeLocalNotAPackage {
		t.Fatalf("ReadLocal without provider: %v (code %q)", err, liperr.CodeOf(err))
	}
	if _, err := h.e.ReadLocal(ctx, filepath.Join(t.TempDir(), "missing")); liperr.CodeOf(err) != liperr.CodeLocalNotFound {
		t.Fatalf("ReadLocal missing: %v (code %q)", err, liperr.CodeOf(err))
	}
}

func TestAdoptWithoutAssetHandlerAdoptsNothing(t *testing.T) {
	h := newHarness(t)
	h.addFile("mods/Bar/a.dll", "bin")
	ids, err := h.e.Adopt(context.Background())
	if err != nil || ids == nil || len(ids) != 0 || h.hasLock() {
		t.Fatalf("Adopt = %v, %v", ids, err)
	}
}

func TestGameWithoutProviderIsTheRecordedOne(t *testing.T) {
	h := newHarness(t)
	if g, err := h.e.Game(context.Background()); g != nil || err != nil {
		t.Fatalf("Game = %+v, %v", g, err)
	}
	lf := &pkgmodel.LockFile{Format: pkgmodel.Format, Side: "server", Platform: "win-x64",
		Game: &pkgmodel.LockedGame{Build: "1.21.130.4", BuildHint: "linux"}}
	if err := pkgfile.SaveWorkspace(h.e.dir, lf); err != nil {
		t.Fatal(err)
	}
	g, err := h.e.Game(context.Background())
	if err != nil || g == nil || g.Build != "1.21.130.4" || g.Release != "1.21.130" ||
		g.Patch == nil || *g.Patch != "1.21.130-patch.4" || g.BuildHint != "linux" {
		t.Fatalf("Game = %+v, %v", g, err)
	}
}

func TestNewTakesTheHost(t *testing.T) {
	dir := t.TempDir()
	game := &stubGame{build: "1.21.130.4"}
	protected := []string{"mods"}
	core, err := New(host.Host{
		Environment:  host.Environment{CacheDir: t.TempDir(), Transport: roundTripFunc(nil)},
		Profile:      host.Profile{Side: "server", Platform: "win-x64", ProtectedDirs: protected},
		GameProvider: game,
		Confirmer:    host.Unattended,
	})
	if err != nil {
		t.Fatal(err)
	}
	protected[0] = "changed"
	e := engineAt(t, dir, core)
	if e.dir != dir || e.host.Profile.Side != "server" || e.host.Confirmer != host.Unattended ||
		e.inst.ProtectedDirs[0] != "mods" || core.dir != "" {
		t.Fatalf("At = %+v", e)
	}
	g, err := e.Game(context.Background())
	if err != nil || g == nil || g.Build != "1.21.130.4" {
		t.Fatalf("Game = %+v, %v", g, err)
	}
}
