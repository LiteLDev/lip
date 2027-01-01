package engine

import (
	"context"
	"errors"
	"io/fs"
	"os"
	"path/filepath"

	"github.com/LiteLDev/lip/sdk/go/internal/dirs"
	"github.com/LiteLDev/lip/sdk/go/internal/liperr"
	"github.com/LiteLDev/lip/sdk/go/internal/txn"
)

// HasJournal reports whether an interrupted operation left .lip/journal in the
// workspace (protocol/lip-workspace.7.scd, "Atomicity", rule 5).
func (e *Engine) HasJournal(ctx context.Context) (bool, error) {
	if ctx != nil {
		if err := ctx.Err(); err != nil {
			return false, &liperr.Error{Code: liperr.CodeTaskCancelled, Message: err.Error(), Err: err}
		}
	}
	return txn.HasJournal(e.dir), nil
}

// Recover acquires the workspace lock and recovers an interrupted operation
// (protocol/lip-workspace.7.scd, "Atomicity", rule 5).
func (e *Engine) Recover(ctx context.Context) error {
	if ctx != nil {
		if err := ctx.Err(); err != nil {
			return &liperr.Error{Code: liperr.CodeTaskCancelled, Message: err.Error(), Err: err}
		}
	}
	if !e.host.Profile.Concurrent && !txn.HasJournal(e.dir) {
		return nil
	}
	if e.host.Profile.Concurrent {
		if _, err := os.Stat(filepath.Join(e.dir, txn.MetaDirectory)); err != nil {
			return nil
		}
	}
	release, err := e.beginOperation(ctx, operation{})
	if err != nil {
		return toLipError(err)
	}
	release()
	return nil
}

// CacheSize returns the total size in bytes of files in the cache directory
// (protocol/lip-cache.1.scd).
func (e *Engine) CacheSize(ctx context.Context) (int64, error) {
	if ctx != nil {
		if err := ctx.Err(); err != nil {
			return 0, &liperr.Error{Code: liperr.CodeTaskCancelled, Message: err.Error(), Err: err}
		}
	}
	root := e.cache.Root
	if root == "" {
		return 0, toLipError(dirs.ErrNoCacheDir)
	}
	var size int64
	err := filepath.WalkDir(root, func(_ string, d fs.DirEntry, err error) error {
		if err != nil {
			if errors.Is(err, fs.ErrNotExist) {
				return nil
			}
			return err
		}
		if ctx != nil {
			if err := ctx.Err(); err != nil {
				return err
			}
		}
		if d.Type().IsRegular() {
			if info, err := d.Info(); err == nil {
				size += info.Size()
			}
		}
		return nil
	})
	return size, toLipError(err)
}
