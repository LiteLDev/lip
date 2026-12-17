package localcontent

import (
	"archive/zip"
	"errors"
	"io"
	"os"
	"path/filepath"
	"strings"

	"github.com/LiteLDev/lip/sdk/go/internal/archive"
	"github.com/LiteLDev/lip/sdk/go/internal/compat"
	"github.com/LiteLDev/lip/sdk/go/internal/install"
	"github.com/LiteLDev/lip/sdk/go/internal/pkgfile"
	"github.com/LiteLDev/lip/sdk/go/internal/pkgmodel"
)

// The errors of LocalPackageArgument. Their texts are stable error codes.
var (
	// ErrLocalNotFound: the local path names nothing.
	ErrLocalNotFound = errors.New("ERR_PKG_LOCAL_NOT_FOUND")
	// ErrNotAPackage: the local path is no LeviMC package. It may be content
	// (Content), which an application installs as a content package.
	ErrNotAPackage = errors.New("ERR_PKG_LOCAL_NOT_A_PACKAGE")
	// ErrNotAModpack: a modpack file (.mcmodpack) that is no modpack.
	ErrNotAModpack = errors.New("ERR_NOT_A_MODPACK")
)

// maxPackageFileSize bounds the lip.toml that IsModpackFile reads.
const maxPackageFileSize = 8 << 20

// hasSuffixFold reports whether name ends with suffix, compared ASCII
// case-insensitively.
func hasSuffixFold(name, suffix string) bool {
	return len(name) >= len(suffix) && asciiEqualFold(name[len(name)-len(suffix):], suffix)
}

func asciiEqualFold(a, b string) bool {
	if len(a) != len(b) {
		return false
	}
	for i := 0; i < len(a); i++ {
		x, y := a[i], b[i]
		if 'A' <= x && x <= 'Z' {
			x += 'a' - 'A'
		}
		if 'A' <= y && y <= 'Z' {
			y += 'a' - 'A'
		}
		if x != y {
			return false
		}
	}
	return true
}

// IsPackageFileName reports whether a local file of that name is a local
// package file (prot/lip-package.7.scd, "Local paths"): the name ends with
// ".toml", compared ASCII case-insensitively, whatever comes before it. Such
// a file is read as the lip.toml of a package.
func IsPackageFileName(name string) bool {
	return hasSuffixFold(name, ".toml")
}

// IsModpackFileName reports whether a local file of that name is a modpack
// file: the name ends with ".mcmodpack", compared ASCII case-insensitively.
func IsModpackFileName(name string) bool {
	return hasSuffixFold(name, ".mcmodpack")
}

// ContentTypeOfFileName is the asset type of the content package that a
// local file of that name names by its extension alone (prot/lip-package.7.scd,
// "Local paths"): "mcpack", "mcaddon" or "mcworld"; "" for any other name,
// including ".mcmod", whose file may be a LeviMC package.
func ContentTypeOfFileName(name string) pkgmodel.AssetType {
	for _, t := range []pkgmodel.AssetType{pkgmodel.AssetMcpack, pkgmodel.AssetMcaddon, pkgmodel.AssetMcworld} {
		if hasSuffixFold(name, "."+string(t)) {
			return t
		}
	}
	return ""
}

// isPackageRoot reports whether a path of an archive is a file that makes it
// a LeviMC package at its root: lip.toml, or tooth.json of format 3 and
// earlier (prot/lip-package.7.scd, "Local paths", rule 1).
func isPackageRoot(name string) bool {
	return name == pkgmodel.PackageFileName || name == compat.ToothFileName
}

// ZipIsPackage reports whether the file at path is a ZIP archive that is a
// LeviMC package: it has lip.toml or tooth.json at its root
// (prot/lip-package.7.scd, "Local paths", rule 1). Entries are matched by
// their exact paths, as the engine reads the archive: "./lip.toml" or
// "pkg/lip.toml" is not at the root. A file that is not a ZIP archive is no
// package.
func ZipIsPackage(path string) bool {
	r, err := zip.OpenReader(path)
	if err != nil && !errors.Is(err, zip.ErrInsecurePath) {
		return false
	}
	defer r.Close()
	return ZipReaderIsPackage(&r.Reader)
}

// ZipReaderIsPackage is ZipIsPackage of an open ZIP archive.
func ZipReaderIsPackage(r *zip.Reader) bool {
	for _, f := range r.File {
		if isPackageRoot(f.Name) {
			return true
		}
	}
	return false
}

// DirIsPackage reports whether a directory is a LeviMC package: lip.toml or
// tooth.json at its root is a regular file.
func DirIsPackage(dir string) bool {
	for _, name := range []string{pkgmodel.PackageFileName, compat.ToothFileName} {
		if info, err := os.Stat(filepath.Join(dir, name)); err == nil && info.Mode().IsRegular() {
			return true
		}
	}
	return false
}

// IsModpackFile reports whether the file at path is what a modpack file must
// be (prot/lip-package.7.scd, "Local paths" and "Resolution"): a ZIP
// archive whose lip.toml at its root is a package file whose entry of the
// variant "" for the environment (side, platform) is that of a modpack (it
// has the virtual dependency "@modpack") with a game dependency. A launcher
// passes the side "client" and the platform of its instances.
func IsModpackFile(path, side, platform string) bool {
	r, err := zip.OpenReader(path)
	if err != nil && !errors.Is(err, zip.ErrInsecurePath) {
		return false
	}
	defer r.Close()
	for _, f := range r.File {
		if f.Name != pkgmodel.PackageFileName {
			continue
		}
		rc, err := f.Open()
		if err != nil {
			return false
		}
		data, err := io.ReadAll(io.LimitReader(rc, maxPackageFileSize+1))
		rc.Close()
		if err != nil || len(data) > maxPackageFileSize {
			return false
		}
		d, err := pkgfile.ParseTOML(data)
		if err != nil {
			return false
		}
		e := d.SelectEntry("", side, platform)
		return e != nil && e.Modpack && e.Game != ""
	}
	return false
}

// LocalPackageArgument returns the package argument of a local path that is a
// LeviMC package (prot/lip-package.7.scd, "Local paths"): its absolute path.
// The path is a local package file (a name ending with ".toml"), a modpack
// file that is a modpack for (side, platform) (IsModpackFile), a directory
// that is a package (DirIsPackage), or another file that is a ZIP archive
// that is one (ZipIsPackage), such as a .zip or a .mcmod.
//
// The error is ErrLocalNotFound when the path names nothing, ErrNotAModpack
// for a modpack file that is not a modpack, and ErrNotAPackage for anything
// else: a .mcpack, .mcaddon or .mcworld file, or a file or directory that is
// not a package, which may be content that the caller installs as a content
// package (Read). The path is used as given: a caller that takes it from
// user input trims it first.
func LocalPackageArgument(path, side, platform string) (string, error) {
	if path == "" {
		return "", ErrLocalNotFound
	}
	abs, err := filepath.Abs(path)
	if err != nil {
		return "", ErrLocalNotFound
	}
	info, err := os.Stat(abs)
	if err != nil {
		return "", ErrLocalNotFound
	}
	name := filepath.Base(abs)
	switch {
	case info.IsDir():
		if DirIsPackage(abs) {
			return abs, nil
		}
	case IsPackageFileName(name):
		return abs, nil
	case IsModpackFileName(name):
		if IsModpackFile(abs, side, platform) {
			return abs, nil
		}
		return "", ErrNotAModpack
	case ContentTypeOfFileName(name) != "":
		// Content by its extension.
	default:
		if ZipIsPackage(abs) {
			return abs, nil
		}
	}
	return "", ErrNotAPackage
}

// ReadPath reads the content at the local path path, a file or a directory,
// as prot/lip-package.7.scd, "Local paths" reads it, and makes its content
// package with an entry for side and platform (ReadFor). The error is
// ErrLocalNotFound when the path names nothing, and ErrNotAPackage when it
// names a LeviMC package (a package file, a modpack file, or an archive with
// lip.toml or tooth.json at its root) or no content. Of a file or directory
// that is neither by its name, the content is a mod when its root has a mod
// manifest, a world when it has a level.dat, an add-on by the name
// ".mcaddon" only, and otherwise a pack when it has one.
func ReadPath(path, side, platform string) (*Package, error) {
	abs, err := filepath.Abs(path)
	if err != nil || path == "" {
		return nil, ErrLocalNotFound
	}
	info, err := os.Stat(abs)
	if err != nil {
		return nil, ErrLocalNotFound
	}
	name := filepath.Base(abs)
	if !info.IsDir() && (IsPackageFileName(name) || IsModpackFileName(name)) {
		return nil, ErrNotAPackage
	}
	byName := !info.IsDir() && ContentTypeOfFileName(name) != ""
	var src archive.Source
	if info.IsDir() {
		if DirIsPackage(abs) {
			return nil, ErrNotAPackage
		}
		if src, err = archive.NewDirectorySource(abs); err != nil {
			return nil, err
		}
	} else {
		// A .mcpack, .mcaddon or .mcworld file is content by its name.
		if !byName && ZipIsPackage(abs) {
			return nil, ErrNotAPackage
		}
		if src, err = archive.OpenLocalZip(abs); err != nil {
			return nil, err
		}
	}
	c := Content{Src: src, Name: name, Folder: info.IsDir()}
	switch {
	case byName:
		c.Type = ContentTypeOfFileName(name)
	case !info.IsDir() && hasSuffixFold(name, "."+string(pkgmodel.AssetMcmod)):
		c.Type = pkgmodel.AssetMcmod
	default:
		c.Type = sniffContent(src)
		if c.Type == "" {
			return nil, ErrNotAPackage
		}
	}
	return ReadFor(c, side, platform)
}

// sniffContent is the type of the content of an archive that its name does
// not tell, by the rules of prot/lip-package.7.scd, "Local paths": a mod (a
// mod manifest at its root), a world (a level.dat), a pack (the manifest.json
// at its root is one), an add-on (two or more packs, or a .mcpack file), a
// pack (one pack); "" for none.
func sniffContent(src archive.Source) pkgmodel.AssetType {
	if data, err := readFile(src, pkgmodel.ModManifestFileName); err == nil {
		if _, err := pkgfile.ReadModName(data, "the mod"); err == nil {
			return pkgmodel.AssetMcmod
		}
	}
	if _, _, ok, err := install.FindWorld(src); err == nil && ok {
		return pkgmodel.AssetMcworld
	}
	dir, header, err := install.FindPack(src)
	if err != nil || header == nil {
		return ""
	}
	if dir == "" {
		return pkgmodel.AssetMcpack
	}
	if keys, err := archive.ListKeys(src); err == nil && addonLike(keys) {
		return pkgmodel.AssetMcaddon
	}
	return pkgmodel.AssetMcpack
}

// addonLike reports whether the files of an archive hold a .mcpack file, or
// manifest.json files in two or more directories none of which is below
// another.
func addonLike(keys []string) bool {
	var dirs []string
	for _, k := range keys {
		if hasSuffixFold(k, ".mcpack") {
			return true
		}
		if k == "manifest.json" || strings.HasSuffix(k, "/manifest.json") {
			dirs = append(dirs, strings.TrimSuffix(strings.TrimSuffix(k, "manifest.json"), "/"))
		}
	}
	top := 0
	for _, d := range dirs {
		below := false
		for _, o := range dirs {
			if o != d && strings.HasPrefix(d, o+"/") {
				below = true
				break
			}
		}
		if !below {
			top++
		}
	}
	return top >= 2
}
