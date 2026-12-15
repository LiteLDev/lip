package localcontent

import (
	"archive/zip"
	"errors"
	"io"
	"os"
	"path/filepath"

	"github.com/LiteLDev/lip/sdk/go/compat"
	"github.com/LiteLDev/lip/sdk/go/pkgfile"
	"github.com/LiteLDev/lip/sdk/go/pkgmodel"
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
// package file (protocol/lip-package.md, "Local paths"): the name ends with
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
// local file of that name names by its extension alone (protocol/lip-package.md,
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
// earlier (protocol/lip-package.md, "Local paths", rule 1).
func isPackageRoot(name string) bool {
	return name == pkgmodel.PackageFileName || name == compat.ToothFileName
}

// ZipIsPackage reports whether the file at path is a ZIP archive that is a
// LeviMC package: it has lip.toml or tooth.json at its root
// (protocol/lip-package.md, "Local paths", rule 1). Entries are matched by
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
// be (protocol/lip-package.md, "Local paths" and "Resolution"): a ZIP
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
// LeviMC package (protocol/lip-package.md, "Local paths"): its absolute path.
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
