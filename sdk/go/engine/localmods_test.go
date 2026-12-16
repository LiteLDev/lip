package engine

import (
	"context"
	"os"
	"path/filepath"
	"testing"
)

func TestRecoverAndHasJournalWithoutJournal(t *testing.T) {
	h := newHarness(t)
	if h.e.HasJournal() {
		t.Fatal("journal in a new workspace")
	}
	recovered, err := h.e.Recover(context.Background())
	if err != nil || recovered {
		t.Fatalf("Recover = %v, %v", recovered, err)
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
	h := newHarness(t)
	src := filepath.Join(t.TempDir(), "Foo")
	h.writeOutside(filepath.Join(src, "manifest.json"), `{"name":"Foo"}`)
	h.writeOutside(filepath.Join(src, "lib", "foo.dll"), "new")
	h.addFile("mods/Foo/lib/foo.dll", "old")
	h.addFile("mods/Foo/manifest.json.close", "{}")

	ok, err := h.e.ImportLocalMod(context.Background(), "Foo", src, func(string) bool { return false })
	if err != nil || !ok {
		t.Fatalf("ImportLocalMod = %v, %v", ok, err)
	}
	if got := h.read("mods/Foo/lib/foo.dll"); got != "old" {
		t.Fatalf("replaced a file it was told to keep: %q", got)
	}
	if got := h.read("mods/Foo/manifest.json.close"); got != `{"name":"Foo"}` {
		t.Fatalf("the disabled manifest is %q", got)
	}
	if h.exists("mods/Foo/manifest.json") {
		t.Fatal("enabled a disabled mod")
	}
	if h.e.HasJournal() {
		t.Fatal("left a journal")
	}
	for _, bad := range []string{"", ".", "..", "a/b", `a\b`} {
		if ok, err := h.e.ImportLocalMod(context.Background(), bad, src, nil); ok || err != nil {
			t.Fatalf("%q: %v, %v", bad, ok, err)
		}
	}

	// A folder of a package that is no content package is not released.
	h.addTag("example.com/owner", "1.0.0", "lip.toml", pkgJSON("example.com/owner", "1.0.0",
		selfAsset("m.txt", "mods/Bar/m.txt")), "m.txt", "m")
	h.must(h.install("example.com/owner"))
	if ok, err := h.e.ReleaseLocalMod(context.Background(), "Bar"); ok || err != nil {
		t.Fatalf("ReleaseLocalMod = %v, %v", ok, err)
	}
	if ok, err := h.e.ImportLocalMod(context.Background(), "Bar", src, nil); ok || err != nil {
		t.Fatalf("ImportLocalMod over a package = %v, %v", ok, err)
	}
	if ok, err := h.e.ReleaseLocalMod(context.Background(), "Foo"); !ok || err != nil {
		t.Fatalf("ReleaseLocalMod of a folder nobody owns = %v, %v", ok, err)
	}
	if _, err := os.Stat(h.path("mods/Foo/lib/foo.dll")); err != nil {
		t.Fatal("ReleaseLocalMod deleted files")
	}
}
