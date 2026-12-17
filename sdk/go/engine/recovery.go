package engine

import (
	"context"
	"errors"
	"io/fs"
	"path/filepath"

	"github.com/LiteLDev/lip/sdk/go/dirs"
	"github.com/LiteLDev/lip/sdk/go/txn"
)

// The operations of the workspace besides install, update and uninstall:
// recovery and the size of the cache.

// HasJournal reports whether an interrupted operation left its journal in
// the workspace, which the next operation (or Recover) finishes or undoes.
func (e *Engine) HasJournal() bool { return txn.HasJournal(e.Dir) }

// Recover takes the workspace lock and finishes or undoes what an
// interrupted operation left in the journal (prot/journal.5.scd,
// "Recovery"); false when there was none.
func (e *Engine) Recover(ctx context.Context) (bool, error) {
	if err := ctx.Err(); err != nil {
		return false, err
	}
	if !txn.HasJournal(e.Dir) {
		return false, nil
	}
	release, err := e.beginOperation(operation{})
	if err != nil {
		return false, err
	}
	release()
	return true, nil
}

// CacheSize is the number of bytes of the regular files in the package cache
// (prot/lip-cache.1.scd); 0 when the cache does not exist.
func (e *Engine) CacheSize(ctx context.Context) (int64, error) {
	root := e.cache.Root
	if root == "" {
		return 0, dirs.ErrNoCacheDir
	}
	var size int64
	err := filepath.WalkDir(root, func(_ string, d fs.DirEntry, err error) error {
		if err != nil {
			if errors.Is(err, fs.ErrNotExist) {
				return nil
			}
			return err
		}
		if err := ctx.Err(); err != nil {
			return err
		}
		if d.Type().IsRegular() {
			if info, err := d.Info(); err == nil {
				size += info.Size()
			}
		}
		return nil
	})
	return size, err
}
