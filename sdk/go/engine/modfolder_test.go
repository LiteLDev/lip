package engine

import (
	"context"
	"os"
	"path/filepath"
	"testing"

	"github.com/LiteLDev/lip/sdk/go/internal/pkgfile"
	"github.com/LiteLDev/lip/sdk/go/internal/pkgmodel"
)

func TestImportAndReleaseModFolder(t *testing.T) {
	h := newHarness(t)
	src := filepath.Join(t.TempDir(), "Foo")
	h.writeOutside(filepath.Join(src, "manifest.json"), `{"name":"Foo"}`)
	h.writeOutside(filepath.Join(src, "lib", "foo.dll"), "new")
	h.addFile("mods/Foo/lib/foo.dll", "old")
	h.addFile("mods/Foo/manifest.json.close", "{}")

	ok, err := h.e.ImportModFolder(context.Background(), "Foo", src, func(string) bool { return false })
	if err != nil || !ok {
		t.Fatalf("ImportModFolder = %v, %v", ok, err)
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
	if has, err := h.e.HasJournal(context.Background()); err != nil || has {
		t.Fatal("left a journal")
	}
	for _, bad := range []string{"", ".", "..", "a/b", `a\b`} {
		if ok, err := h.e.ImportModFolder(context.Background(), bad, src, nil); ok || err != nil {
			t.Fatalf("%q: %v, %v", bad, ok, err)
		}
	}

	// A folder of a package that is no content package is not released.
	h.addTag("example.com/owner", "1.0.0", "lip.toml", pkgJSON("example.com/owner", "1.0.0",
		selfAsset("m.txt", "mods/Bar/m.txt")), "m.txt", "m")
	h.must(h.install("example.com/owner"))
	if ok, err := h.e.ReleaseModFolder(context.Background(), "Bar"); ok || err != nil {
		t.Fatalf("ReleaseModFolder = %v, %v", ok, err)
	}
	if ok, err := h.e.ImportModFolder(context.Background(), "Bar", src, nil); ok || err != nil {
		t.Fatalf("ImportModFolder over a package = %v, %v", ok, err)
	}
	if ok, err := h.e.ReleaseModFolder(context.Background(), "Foo"); !ok || err != nil {
		t.Fatalf("ReleaseModFolder of a folder nobody owns = %v, %v", ok, err)
	}
	if _, err := os.Stat(h.path("mods/Foo/lib/foo.dll")); err != nil {
		t.Fatal("ReleaseModFolder deleted files")
	}
}

// A mod folder that ImportLocalMod installed as a content package is released
// by ImportModFolder, which keeps the files the user changed when told so, and
// by ReleaseModFolder; one that a package depends on is not.
func TestModFolderReleasesTheContentPackage(t *testing.T) {
	ctx := context.Background()
	h := newHarness(t)
	src := filepath.Join(t.TempDir(), "Foo")
	h.writeOutside(filepath.Join(src, "manifest.json"),
		`{"name":"Foo","entry":"foo.dll","version":"1.0.0","type":"native"}`)
	h.writeOutside(filepath.Join(src, "foo.dll"), "v1")
	id, err := h.e.ImportLocalMod(ctx, src)
	if err != nil {
		t.Fatal(err)
	}
	h.addFile("mods/Foo/settings.json", "user")

	update := filepath.Join(t.TempDir(), "update")
	h.writeOutside(filepath.Join(update, "foo.dll"), "v2")
	h.writeOutside(filepath.Join(update, "settings.json"), "default")
	ok, err := h.e.ImportModFolder(ctx, "Foo", update, func(p string) bool { return p != "settings.json" })
	if err != nil || !ok {
		t.Fatalf("ImportModFolder = %v, %v", ok, err)
	}
	if len(h.packages()) != 0 {
		t.Fatalf("kept %v", h.summary())
	}
	if h.read("mods/Foo/foo.dll") != "v2" || h.read("mods/Foo/settings.json") != "user" ||
		!h.exists("mods/Foo/manifest.json") {
		t.Fatal("wrong files after ImportModFolder")
	}

	if _, err := h.e.ImportLocalMod(ctx, src); err != nil {
		t.Fatal(err)
	}
	h.addTag("example.com/dependent", "1.0.0", "lip.toml", pkgJSON("example.com/dependent", "1.0.0",
		`"deps": { "`+id+`": "1.0.0" }`))
	h.must(h.install("example.com/dependent"))
	if ok, err := h.e.ReleaseModFolder(ctx, "Foo"); ok || err != nil {
		t.Fatalf("ReleaseModFolder of a required package = %v, %v", ok, err)
	}
	if ok, err := h.e.ImportModFolder(ctx, "Foo", update, nil); ok || err != nil {
		t.Fatalf("ImportModFolder of a required package = %v, %v", ok, err)
	}
	h.must(h.e.Uninstall(ctx, []string{"example.com/dependent"}, OperationOptions{}))
	if ok, err := h.e.ReleaseModFolder(ctx, "Foo"); !ok || err != nil {
		t.Fatalf("ReleaseModFolder = %v, %v", ok, err)
	}
	if len(h.packages()) != 0 || !h.exists("mods/Foo/foo.dll") {
		t.Fatalf("ReleaseModFolder left %v or deleted files", h.summary())
	}
}

// Without a state file ReleaseModFolder writes nothing; with the state file
// of another side both return false and change nothing.
func TestModFolderWithoutOrWithAnotherStateFile(t *testing.T) {
	ctx := context.Background()
	h := newHarness(t)
	if ok, err := h.e.ReleaseModFolder(ctx, "Foo"); !ok || err != nil || h.hasLock() {
		t.Fatalf("ReleaseModFolder = %v, %v", ok, err)
	}
	lf := &pkgmodel.LockFile{Format: pkgmodel.Format, Side: pkgmodel.SideClient, Platform: testPlatform}
	if err := pkgfile.SaveWorkspace(h.e.dir, lf); err != nil {
		t.Fatal(err)
	}
	src := filepath.Join(t.TempDir(), "Foo")
	h.writeOutside(filepath.Join(src, "foo.dll"), "v1")
	if ok, err := h.e.ImportModFolder(ctx, "Foo", src, nil); ok || err != nil || h.exists("mods/Foo/foo.dll") {
		t.Fatalf("ImportModFolder into a client workspace = %v, %v", ok, err)
	}
	if ok, err := h.e.ReleaseModFolder(ctx, "Foo"); ok || err != nil {
		t.Fatalf("ReleaseModFolder in a client workspace = %v, %v", ok, err)
	}
}

// When an operation completes, the files of .lip/local that the state file
// does not record as a source are deleted, and .lip/local once it is empty;
// a dry run and an operation that returns false keep them.
func TestOperationsDeleteUnrecordedLocalArchives(t *testing.T) {
	ctx := context.Background()
	h := newHarness(t)
	stray := ".lip/local/stray"
	src := filepath.Join(t.TempDir(), "Foo")
	h.writeOutside(filepath.Join(src, "manifest.json"),
		`{"name":"Foo","entry":"foo.dll","version":"1.0.0","type":"native"}`)
	h.writeOutside(filepath.Join(src, "foo.dll"), "v1")
	if _, err := h.e.ImportLocalMod(ctx, src); err != nil {
		t.Fatal(err)
	}
	archives := func() []string {
		entries, _ := os.ReadDir(h.path(".lip/local"))
		var names []string
		for _, e := range entries {
			names = append(names, e.Name())
		}
		return names
	}
	recorded := archives()
	if len(recorded) != 1 {
		t.Fatalf(".lip/local holds %v", recorded)
	}

	// An install keeps the recorded archive and deletes the stray file; a
	// dry run deletes nothing.
	h.addFile(stray, "x")
	h.addTag("example.com/other", "1.0.0", "lip.toml", pkgJSON("example.com/other", "1.0.0",
		selfAsset("m.txt", "other/m.txt")), "m.txt", "m")
	h.must(h.e.Install(ctx, []string{"example.com/other"}, OperationOptions{DryRun: true}))
	if !h.exists(stray) {
		t.Fatal("a dry run deleted a file of .lip/local")
	}
	h.must(h.install("example.com/other"))
	if h.exists(stray) || !h.exists(".lip/local/"+recorded[0]) {
		t.Fatalf("after an install .lip/local holds %v", archives())
	}

	// A mod-folder operation that returns false changes nothing.
	h.addFile(stray, "x")
	if ok, err := h.e.ReleaseModFolder(ctx, "a/b"); ok || err != nil || !h.exists(stray) {
		t.Fatalf("ReleaseModFolder = %v, %v", ok, err)
	}
	// ReleaseModFolder drops the content package, whose archive goes with
	// the stray file, and then .lip/local, which is empty.
	if ok, err := h.e.ReleaseModFolder(ctx, "Foo"); !ok || err != nil {
		t.Fatalf("ReleaseModFolder = %v, %v", ok, err)
	}
	if h.exists(".lip/local") {
		t.Fatalf("after ReleaseModFolder .lip/local holds %v", archives())
	}

	// So does ImportModFolder, and uninstalling a content package.
	for _, release := range []func() error{
		func() error {
			ok, err := h.e.ImportModFolder(ctx, "Foo", src, nil)
			if err == nil && !ok {
				t.Fatal("ImportModFolder returned false")
			}
			return err
		},
		func() error { return h.e.ReleaseLocalMod(ctx, "levimc.internal/mcmod/Foo") },
	} {
		h.must(os.RemoveAll(h.path("mods/Foo")))
		if _, err := h.e.ImportLocalMod(ctx, src); err != nil {
			t.Fatal(err)
		}
		h.addFile(stray, "x")
		h.must(release())
		if h.exists(".lip/local") {
			t.Fatalf(".lip/local holds %v", archives())
		}
	}
}
