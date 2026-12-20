package pkgfile

import (
	"fmt"
	"os"
	"path/filepath"
	"runtime"
	"strings"

	"github.com/LiteLDev/lip/sdk/go/internal/pkgmodel"
	"github.com/LiteLDev/lip/sdk/go/internal/ref"
)

// LocalDir is the directory, below the workspace root, of the archives of
// content packages (protocol/lip-workspace.7.scd, "Content packages").
const LocalDir = pkgmodel.MetaDir + "/local"

// PruneLocal deletes each file of <root>/.lip/local that no package of the
// state file records as its source, and the directory once it is empty
// (protocol/lip-workspace.7.scd, "Content packages"): what an operation does
// when it completes. It is best effort and returns what could not be
// deleted.
func PruneLocal(root string, lf *pkgmodel.LockFile) []error {
	abs, err := filepath.Abs(root)
	if err != nil {
		return []error{err}
	}
	dir := filepath.Join(abs, filepath.FromSlash(LocalDir))
	entries, err := os.ReadDir(dir)
	if os.IsNotExist(err) {
		return nil
	}
	if err != nil {
		return []error{fmt.Errorf("Cannot clean the archives of content packages in '%s': %w", dir, err)}
	}
	key := func(p string) string {
		p = filepath.Clean(p)
		if runtime.GOOS == "windows" {
			p = strings.ToLower(p)
		}
		return p
	}
	recorded := map[string]bool{}
	if lf != nil {
		for i := range lf.Packages {
			source, _, ok := ref.TryParse(lf.Packages[i].Ref, true)
			if !ok || source.Kind != ref.KindFile {
				continue
			}
			if path, err := source.LocalPath(); err == nil {
				recorded[key(path)] = true
			}
		}
	}
	var errs []error
	left := 0
	for _, entry := range entries {
		path := filepath.Join(dir, entry.Name())
		if entry.IsDir() || recorded[key(path)] {
			left++
			continue
		}
		if err := os.Remove(path); err != nil {
			left++
			errs = append(errs, fmt.Errorf("Cannot delete the archive of a content package '%s': %w", path, err))
		}
	}
	if left == 0 {
		if err := os.Remove(dir); err != nil && !os.IsNotExist(err) {
			errs = append(errs, fmt.Errorf("Cannot delete '%s': %w", dir, err))
		}
	}
	return errs
}
