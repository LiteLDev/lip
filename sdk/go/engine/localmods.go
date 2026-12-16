package engine

import (
	"context"
	"errors"
	"io/fs"
	"os"
	"path"
	"path/filepath"
	"slices"
	"strings"

	"github.com/LiteLDev/lip/sdk/go/compat"
	"github.com/LiteLDev/lip/sdk/go/dirs"
	"github.com/LiteLDev/lip/sdk/go/host"
	"github.com/LiteLDev/lip/sdk/go/install"
	"github.com/LiteLDev/lip/sdk/go/pkgfile"
	"github.com/LiteLDev/lip/sdk/go/pkgmodel"
	"github.com/LiteLDev/lip/sdk/go/ref"
	"github.com/LiteLDev/lip/sdk/go/txn"
)

// The operations of the workspace besides install, update and uninstall:
// recovery, the size of the cache, and the mods that an application copies
// into mods/ itself.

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

// validModFolder reports whether folder is the name of one directory of
// mods/.
func validModFolder(folder string) bool {
	return folder != "" && folder != "." && folder != ".." && !strings.ContainsAny(folder, "/\\\x00")
}

// withoutLocalModOwner is the state file without the content package that
// owns the files of mods/<folder>/; lf itself when no package owns any, and
// nil when they are owned by another package, or by more than one, or by a
// content package that cannot be replaced: one that is not an explicitly
// installed mod of levimc.internal/mcmod/<folder> from a local archive, with
// one "mcmod" asset, no dependencies, hooks, preserve or purge, all of whose
// files are below mods/<folder>/, and on which no package depends.
func (e *Engine) withoutLocalModOwner(lf *pkgmodel.LockFile, folder string) *pkgmodel.LockFile {
	prefix := "mods/" + folder + "/"
	below := func(file string) bool {
		return len(file) >= len(prefix) && strings.EqualFold(file[:len(prefix)], prefix)
	}
	owner := -1
	for i := range lf.Packages {
		for _, f := range lf.Packages[i].Files {
			if !below(f) {
				continue
			}
			if owner >= 0 && owner != i {
				return nil
			}
			owner = i
		}
	}
	if owner < 0 {
		return lf
	}
	p := &lf.Packages[owner]
	env := environment{Side: lf.Side, Platform: lf.Platform}
	if !p.Explicit || p.Variant != "" ||
		!strings.EqualFold(stringMember(p.Manifest, "id"), pkgmodel.ContentPackageID(pkgmodel.AssetMcmod, folder)) {
		return nil
	}
	if source, err := parseRecordedSource(p); err != nil || source.Kind != ref.KindFile {
		return nil
	}
	entry, err := lockedEntry(p, env)
	if err != nil || entry.Modpack || len(entry.Deps) != 0 || entry.Game != "" || len(entry.Assets) != 1 ||
		entry.McmodAsset() != 0 || entry.Hooks.HasCommands() || len(entry.Preserve) != 0 || len(entry.Purge) != 0 {
		return nil
	}
	for _, f := range p.Files {
		if !below(f) {
			return nil
		}
	}
	identity := install.LockedIdentity(p)
	for i := range lf.Packages {
		if i == owner {
			continue
		}
		other, err := lockedEntry(&lf.Packages[i], env)
		if err != nil {
			return nil
		}
		for _, d := range other.Deps {
			if ref.NamesEqual(d.Key, identity) {
				return nil
			}
		}
	}
	next := *lf
	next.Packages = slices.Delete(slices.Clone(lf.Packages), owner, owner+1)
	return &next
}

// loadForLocalMod is the state file of the workspace, under the lock, for
// ImportLocalMod and ReleaseLocalMod; nil when it has none.
func (e *Engine) loadForLocalMod() (*pkgmodel.LockFile, error) {
	lf, exists, err := pkgfile.LoadWorkspace(e.Dir)
	if err != nil {
		return nil, err
	}
	if !exists {
		return nil, nil
	}
	if _, err := e.determineEnvironment(lf); err != nil {
		return nil, err
	}
	return lf, nil
}

// ImportLocalMod copies the directory source, a mod that is no package, into
// mods/<folder>/ in one transaction, releasing the content package of
// levimc.internal that owns that folder, if any (withoutLocalModOwner): the
// mod is then nobody's. A file that exists already is replaced only when
// replace(path) says so, path being '/'-separated and relative to source; a
// folder whose manifest.json is disabled (manifest.json.close) stays
// disabled: the manifest.json of source replaces manifest.json.close. False
// when folder is not one directory name, its files belong to a package that
// cannot be released, or the workspace has a tooth_lock.json and no state
// file yet.
func (e *Engine) ImportLocalMod(ctx context.Context, folder, source string, replace func(path string) bool) (
	bool, error) {
	if !validModFolder(folder) {
		return false, nil
	}
	release, err := e.beginOperation(operation{})
	if err != nil {
		return false, err
	}
	defer release()
	lf, err := e.loadForLocalMod()
	if err != nil {
		return false, err
	}
	if lf == nil {
		// A workspace with a tooth_lock.json is left to its first
		// operation, which migrates it.
		if _, ok := compat.ReadToothLock(e.Dir); ok {
			return false, nil
		}
		platform := e.opts.Platform
		if platform == "" {
			platform = host.Platform()
		}
		lf = &pkgmodel.LockFile{Format: pkgmodel.Format, Side: e.side, Platform: platform}
	}
	next := e.withoutLocalModOwner(lf, folder)
	if next == nil {
		return false, nil
	}
	var files []string
	err = filepath.WalkDir(source, func(p string, d fs.DirEntry, err error) error {
		if err != nil {
			return err
		}
		if d.Type().IsRegular() {
			rel, err := filepath.Rel(source, p)
			if err != nil {
				return err
			}
			files = append(files, filepath.ToSlash(rel))
		}
		return nil
	})
	if err != nil {
		return false, err
	}
	layout, err := install.PlanLayout(e.Dir)
	if err != nil {
		return false, err
	}
	if err := install.CheckLayout(layout); err != nil {
		return false, err
	}

	commitStaged, discardStaged := pkgfile.WorkspaceStore{}.StagedHooks(e.Dir)
	tx, err := txn.Begin(e.Dir, txn.Options{Context: ctx, CommitStaged: commitStaged, DiscardStaged: discardStaged})
	if err != nil {
		return false, err
	}
	defer tx.Close()
	isFile := func(rel string) bool {
		info, err := os.Lstat(filepath.Join(e.Dir, filepath.FromSlash(rel)))
		return err == nil && info.Mode().IsRegular()
	}
	prefix := "mods/" + folder + "/"
	manifest := prefix + "manifest.json"
	disabled := manifest + ".close"
	wasDisabled := isFile(disabled)
	err = func() error {
		if err := install.ApplyLayout(tx, layout); err != nil {
			return err
		}
		for _, f := range files {
			if err := ctx.Err(); err != nil {
				return err
			}
			dest := path.Clean(prefix + f)
			disabledManifest := wasDisabled && dest == manifest
			if disabledManifest {
				dest = disabled
			}
			if !disabledManifest && isFile(dest) && (replace == nil || !replace(f)) {
				continue
			}
			in, err := os.Open(filepath.Join(source, filepath.FromSlash(f)))
			if err != nil {
				return err
			}
			err = tx.WriteFile(dest, in)
			in.Close()
			if err != nil {
				return err
			}
		}
		if wasDisabled && isFile(manifest) {
			if err := tx.DeleteFile(manifest); err != nil {
				return err
			}
		}
		return nil
	}()
	if err != nil {
		for _, u := range tx.Rollback(nil) {
			e.warning(u.Error())
		}
		return false, err
	}
	warnings, err := tx.Commit(func() error { return pkgfile.StageWorkspace(e.Dir, next) })
	if err != nil {
		return false, err
	}
	for _, w := range warnings {
		e.warning(w.Error())
	}
	return true, nil
}

// ReleaseLocalMod drops the record of the content package that owns
// mods/<folder>/ (withoutLocalModOwner) from the state file, before the
// application deletes the whole folder; its files are left as they are.
// False when folder is not one directory name or its files belong to a
// package that cannot be released.
func (e *Engine) ReleaseLocalMod(ctx context.Context, folder string) (bool, error) {
	if !validModFolder(folder) {
		return false, nil
	}
	if err := ctx.Err(); err != nil {
		return false, err
	}
	release, err := e.beginOperation(operation{})
	if err != nil {
		return false, err
	}
	defer release()
	lf, err := e.loadForLocalMod()
	if err != nil || lf == nil {
		return lf == nil && err == nil, err
	}
	next := e.withoutLocalModOwner(lf, folder)
	if next == nil {
		return false, nil
	}
	if next != lf {
		if err := pkgfile.SaveWorkspace(e.Dir, next); err != nil {
			return false, err
		}
	}
	return true, nil
}
