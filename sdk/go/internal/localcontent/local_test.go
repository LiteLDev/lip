package localcontent

import (
	"archive/zip"
	"errors"
	"os"
	"path/filepath"
	"strings"
	"testing"

	"github.com/LiteLDev/lip/sdk/go/internal/pkgmodel"
)

func writeZipFile(t *testing.T, path string, files map[string]string) {
	t.Helper()
	f, err := os.Create(path)
	if err != nil {
		t.Fatal(err)
	}
	zw := zip.NewWriter(f)
	for name, content := range files {
		w, err := zw.Create(name)
		if err != nil {
			t.Fatal(err)
		}
		if _, err := w.Write([]byte(content)); err != nil {
			t.Fatal(err)
		}
	}
	if err := zw.Close(); err != nil {
		t.Fatal(err)
	}
	if err := f.Close(); err != nil {
		t.Fatal(err)
	}
}

func TestLocalPackageArgument(t *testing.T) {
	dir := t.TempDir()
	pkgZip := filepath.Join(dir, "pkg.zip")
	writeZipFile(t, pkgZip, map[string]string{"lip.toml": "format = 4", "a.dll": "x"})
	// tooth.json at the root makes a LeviMC package too (rule 1).
	legacyZip := filepath.Join(dir, "legacy.ZIP")
	writeZipFile(t, legacyZip, map[string]string{"tooth.json": "{}"})
	modZip := filepath.Join(dir, "mod.zip")
	writeZipFile(t, modZip, map[string]string{"manifest.json": "{}"})
	nestedZip := filepath.Join(dir, "nested.zip")
	writeZipFile(t, nestedZip, map[string]string{"pkg/lip.toml": "format = 4"})
	// "./lip.toml" is not the entry lip.toml at the root, which the engine
	// reads.
	dotZip := filepath.Join(dir, "dot.zip")
	writeZipFile(t, dotZip, map[string]string{"./lip.toml": "format = 4"})
	// Any other file name is read by its content.
	otherExt := filepath.Join(dir, "pkg.bin")
	writeZipFile(t, otherExt, map[string]string{"lip.toml": "format = 4"})
	textFile := filepath.Join(dir, "notes.txt")
	os.WriteFile(textFile, []byte("not a zip"), 0o644)
	pkgDir := filepath.Join(dir, "src")
	os.MkdirAll(pkgDir, 0o755)
	os.WriteFile(filepath.Join(pkgDir, "lip.toml"), []byte("format = 4"), 0o644)
	legacyDir := filepath.Join(dir, "legacy")
	os.MkdirAll(legacyDir, 0o755)
	os.WriteFile(filepath.Join(legacyDir, "tooth.json"), []byte("{}"), 0o644)
	plainDir := filepath.Join(dir, "plain")
	os.MkdirAll(plainDir, 0o755)
	dirNamedLipToml := filepath.Join(dir, "odd")
	os.MkdirAll(filepath.Join(dirNamedLipToml, "lip.toml"), 0o755)
	// A .mcmod LeviMC package installs like a .zip one; a .mcmod mod is no
	// package.
	pkgMcmod := filepath.Join(dir, "pkg.MCMOD")
	writeZipFile(t, pkgMcmod, map[string]string{"lip.toml": "format = 4", "a.dll": "x"})
	modMcmod := filepath.Join(dir, "mod.mcmod")
	writeZipFile(t, modMcmod, map[string]string{"manifest.json": "{}"})
	// A .mcpack, .mcaddon or .mcworld is content by its extension, even
	// with a lip.toml.
	pack := filepath.Join(dir, "pack.McPack")
	writeZipFile(t, pack, map[string]string{"lip.toml": "format = 4"})
	// A .mcmodpack must be a modpack.
	modpackToml := "format = 4\nid = \"modpack.local/p\"\nversion = \"1.0.0\"\n" +
		"[[variants.\"\"]]\nside = \"client\"\nplatform = \"win-x64\"\n" +
		"[variants.\"\".deps]\n\"@modpack\" = \"*\"\n\"github.com/LiteLDev/minecraft\" = \"1.21.130\"\n"
	modpack := filepath.Join(dir, "pack.mcmodpack")
	writeZipFile(t, modpack, map[string]string{"lip.toml": modpackToml})
	legacyModpack := filepath.Join(dir, "legacy.mcmodpack")
	writeZipFile(t, legacyModpack, map[string]string{"lip.toml": strings.Replace(modpackToml, "\"github.com/LiteLDev/minecraft\" = \"1.21.130\"\n", "", 1)})
	notModpack := filepath.Join(dir, "plain.mcmodpack")
	writeZipFile(t, notModpack, map[string]string{"lip.toml": "format = 4"})
	noLipModpack := filepath.Join(dir, "nolip.mcmodpack")
	writeZipFile(t, noLipModpack, map[string]string{"manifest.json": "{}"})
	toothModpack := filepath.Join(dir, "tooth.mcmodpack")
	writeZipFile(t, toothModpack, map[string]string{"tooth.json": "{}"})
	notZipModpack := filepath.Join(dir, "text.mcmodpack")
	os.WriteFile(notZipModpack, []byte("not a zip"), 0o644)

	for _, tc := range []struct {
		in, want string
		err      error
	}{
		{pkgZip, pkgZip, nil},
		{legacyZip, legacyZip, nil},
		{filepath.Join(pkgDir, "lip.toml"), filepath.Join(pkgDir, "lip.toml"), nil},
		{filepath.Join(legacyDir, "tooth.json"), "", ErrNotAPackage},
		{legacyDir, legacyDir, nil},
		{pkgDir, pkgDir, nil},
		{modZip, "", ErrNotAPackage},
		{nestedZip, "", ErrNotAPackage},
		{dotZip, "", ErrNotAPackage},
		{otherExt, otherExt, nil},
		{textFile, "", ErrNotAPackage},
		{plainDir, "", ErrNotAPackage},
		{dirNamedLipToml, "", ErrNotAPackage},
		{pkgMcmod, pkgMcmod, nil},
		{modMcmod, "", ErrNotAPackage},
		{pack, "", ErrNotAPackage},
		{modpack, modpack, nil},
		{notModpack, "", ErrNotAModpack},
		{legacyModpack, "", ErrNotAModpack},
		{noLipModpack, "", ErrNotAModpack},
		{toothModpack, "", ErrNotAModpack},
		{notZipModpack, "", ErrNotAModpack},
		{filepath.Join(dir, "missing.mcmodpack"), "", ErrLocalNotFound},
		{filepath.Join(dir, "missing.zip"), "", ErrLocalNotFound},
		{"", "", ErrLocalNotFound},
	} {
		got, err := LocalPackageArgument(tc.in, pkgmodel.SideClient, "win-x64")
		if got != tc.want || !errors.Is(err, tc.err) || (tc.err == nil) != (err == nil) {
			t.Errorf("LocalPackageArgument(%q) = %q, %v; want %q, %v", tc.in, got, err, tc.want, tc.err)
		}
	}

	// The modpack is one for its environment only.
	if _, err := LocalPackageArgument(modpack, pkgmodel.SideServer, "win-x64"); !errors.Is(err, ErrNotAModpack) {
		t.Errorf("server modpack: %v", err)
	}
	// A relative path is made absolute.
	t.Chdir(dir)
	if got, err := LocalPackageArgument("pkg.zip", pkgmodel.SideClient, "win-x64"); err != nil || got != pkgZip {
		t.Errorf("relative path: %q, %v", got, err)
	}
	// The error texts are the stable codes.
	for err, code := range map[error]string{
		ErrLocalNotFound: "ERR_PKG_LOCAL_NOT_FOUND",
		ErrNotAPackage:   "ERR_PKG_LOCAL_NOT_A_PACKAGE",
		ErrNotAModpack:   "ERR_NOT_A_MODPACK",
	} {
		if err.Error() != code {
			t.Errorf("%v != %s", err, code)
		}
	}
}

func TestLocalFileNames(t *testing.T) {
	for name, want := range map[string]bool{"lip.toml": true, "A.TOML": true, ".toml": true, "a.toml.zip": false, "toml": false} {
		if got := IsPackageFileName(name); got != want {
			t.Errorf("IsPackageFileName(%q) = %v", name, got)
		}
	}
	for name, want := range map[string]bool{"a.mcmodpack": true, "A.McModPack": true, "a.mcmod": false} {
		if got := IsModpackFileName(name); got != want {
			t.Errorf("IsModpackFileName(%q) = %v", name, got)
		}
	}
	for name, want := range map[string]pkgmodel.AssetType{
		"a.mcpack": pkgmodel.AssetMcpack, "A.MCADDON": pkgmodel.AssetMcaddon, "w.mcworld": pkgmodel.AssetMcworld,
		"m.mcmod": "", "a.zip": "", "a.mcmodpack": "",
	} {
		if got := ContentTypeOfFileName(name); got != want {
			t.Errorf("ContentTypeOfFileName(%q) = %q, want %q", name, got, want)
		}
	}
}

func TestReadPathByNameAndByContent(t *testing.T) {
	dir := t.TempDir()
	manifest := func(uuid, module string) string {
		return `{"format_version":2,"header":{"name":"P","uuid":"` + uuid + `","version":[1,0,0]},` +
			`"modules":[{"type":"` + module + `","uuid":"11111111-2222-3333-4444-555555555555","version":[1,0,0]}]}`
	}
	writeFile := func(rel, content string) {
		p := filepath.Join(dir, filepath.FromSlash(rel))
		if err := os.MkdirAll(filepath.Dir(p), 0o755); err != nil {
			t.Fatal(err)
		}
		if err := os.WriteFile(p, []byte(content), 0o644); err != nil {
			t.Fatal(err)
		}
	}
	writeFile("addon/BP/manifest.json", manifest("aaaaaaaa-0000-0000-0000-000000000001", "data"))
	writeFile("addon/RP/manifest.json", manifest("aaaaaaaa-0000-0000-0000-000000000002", "resources"))
	writeFile("pack/manifest.json", manifest("aaaaaaaa-0000-0000-0000-000000000003", "resources"))
	writeFile("mod/manifest.json", `{"name":"M","entry":"a.dll","version":"1.0.0","type":"native"}`)
	writeFile("world/level.dat", "l")
	writeFile("pkg/lip.toml", "format = 4\n")
	for name, want := range map[string]pkgmodel.AssetType{"addon": pkgmodel.AssetMcaddon,
		"pack": pkgmodel.AssetMcpack, "mod": pkgmodel.AssetMcmod, "world": pkgmodel.AssetMcworld} {
		p, err := ReadPath(filepath.Join(dir, name), pkgmodel.SideServer, "win-x64")
		if err != nil || p.Type != want {
			t.Errorf("%s: %+v, %v; want %s", name, p, err, want)
		}
	}
	if _, err := ReadPath(filepath.Join(dir, "pkg"), pkgmodel.SideServer, "win-x64"); !errors.Is(err, ErrNotAPackage) {
		t.Errorf("a package: %v", err)
	}
	// A .mcpack is a pack by its name, also with a tooth.json at its root.
	mcpack := filepath.Join(dir, "x.mcpack")
	writeZipFile(t, mcpack, map[string]string{"tooth.json": "{}",
		"manifest.json": manifest("aaaaaaaa-0000-0000-0000-000000000004", "resources")})
	if p, err := ReadPath(mcpack, pkgmodel.SideServer, "win-x64"); err != nil || p.Type != pkgmodel.AssetMcpack {
		t.Errorf("x.mcpack: %+v, %v", p, err)
	}
	if _, err := ReadPath(filepath.Join(dir, "missing"), pkgmodel.SideServer, "win-x64"); !errors.Is(err, ErrLocalNotFound) {
		t.Errorf("missing: %v", err)
	}
}
