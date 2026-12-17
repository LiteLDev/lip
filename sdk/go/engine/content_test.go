package engine

import (
	"context"
	"path/filepath"
	"testing"

	"github.com/LiteLDev/lip/sdk/go/host"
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

func TestImportAndReleaseLocalMod(t *testing.T) {
	ctx := context.Background()
	h := newHarness(t)
	src := filepath.Join(t.TempDir(), "Foo")
	manifest := func(version string) string {
		return `{"name":"Foo","entry":"foo.dll","version":"` + version + `","type":"native"}`
	}
	h.writeOutside(filepath.Join(src, "manifest.json"), manifest("1.0.0"))
	h.writeOutside(filepath.Join(src, "foo.dll"), "v1")

	p, err := ReadLocal(ctx, src, "server", "win-x64")
	if err != nil || p.ID != "levimc.internal/mcmod/Foo" || p.Version != "1.0.0" || p.Name != "Foo" ||
		p.Type != "mcmod" || len(p.Manifest) == 0 {
		t.Fatalf("ReadLocal = %+v, %v", p, err)
	}
	id, err := h.e.ImportLocalMod(ctx, src)
	if err != nil || id != "levimc.internal/mcmod/Foo" {
		t.Fatalf("ImportLocalMod = %q, %v", id, err)
	}
	if got := h.read("mods/Foo/foo.dll"); got != "v1" {
		t.Fatalf("foo.dll = %q", got)
	}
	equal(t, h.summary(), []string{id + "@1.0.0 explicit"})

	// Importing it again replaces it.
	h.writeOutside(filepath.Join(src, "manifest.json"), manifest("1.1.0"))
	h.writeOutside(filepath.Join(src, "foo.dll"), "v2")
	if _, err := h.e.ImportLocalMod(ctx, src); err != nil {
		t.Fatal(err)
	}
	equal(t, h.summary(), []string{id + "@1.1.0 explicit"})
	if got := h.read("mods/Foo/foo.dll"); got != "v2" {
		t.Fatalf("foo.dll = %q", got)
	}

	if err := h.e.ReleaseLocalMod(ctx, id); err != nil {
		t.Fatal(err)
	}
	if len(h.packages()) != 0 || h.exists("mods/Foo/foo.dll") {
		t.Fatalf("left %v", h.summary())
	}

	// A LeviMC package is not content.
	pkg := filepath.Join(t.TempDir(), "pkg")
	h.writeOutside(filepath.Join(pkg, "lip.toml"), "format = 4\n")
	if _, err := ReadLocal(ctx, pkg, "server", "win-x64"); err == nil {
		t.Fatal("read a package as content")
	}
	if _, err := h.e.ImportLocalMod(ctx, filepath.Join(t.TempDir(), "missing")); err == nil {
		t.Fatal("imported nothing")
	}
}

func TestAdoptOnTheServerAdoptsNothing(t *testing.T) {
	h := newHarness(t)
	h.addFile("mods/Bar/manifest.json", `{"name":"Bar","entry":"a.dll","version":"1.0.0","type":"native"}`)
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

func TestOpenTakesTheEnvironmentAndTheHost(t *testing.T) {
	if _, err := Open(t.TempDir(), EngineOptions{Side: "both"}, host.Host{}); err == nil {
		t.Fatal("opened a workspace of the side \"both\"")
	}
	dir := t.TempDir()
	game := &stubGame{build: "1.21.130.4"}
	e, err := Open(dir, EngineOptions{Side: "server", Platform: "win-x64"}, host.Host{GameProvider: game,
		Confirmer: host.Unattended})
	if err != nil || e.dir != dir || e.side != "server" || e.opts.Confirmer != host.Unattended {
		t.Fatalf("Open = %+v, %v", e, err)
	}
	g, err := e.Game(context.Background())
	if err != nil || g == nil || g.Build != "1.21.130.4" {
		t.Fatalf("Game = %+v, %v", g, err)
	}
}
