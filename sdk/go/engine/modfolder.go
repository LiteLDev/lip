package engine

import (
	"context"
	"io/fs"
	"os"
	"path"
	"path/filepath"
	"runtime"
	"slices"
	"strings"

	"github.com/LiteLDev/lip/sdk/go/internal/install"
	"github.com/LiteLDev/lip/sdk/go/internal/pkgfile"
	"github.com/LiteLDev/lip/sdk/go/internal/pkgmodel"
	"github.com/LiteLDev/lip/sdk/go/internal/ref"
	"github.com/LiteLDev/lip/sdk/go/internal/txn"
)

// The mod folders that a host treats as mods that the user put there
// (prot/lip-sdk.3.scd, "Mod folders").

// validModFolder reports whether folder is one name: not empty, not "." or
// "..", and without '/', '\\' or U+0000.
func validModFolder(folder string) bool {
	return folder != "" && folder != "." && folder != ".." && !strings.ContainsAny(folder, "/\\\x00")
}

// asciiEqualFold reports whether a and b are equal with A-Z equal to a-z.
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

// withoutModFolderOwner is the state file without the record of the owner of
// mods/<folder>/: the one installed package that owns files below it,
// compared as paths of the workspace are (case-insensitively for a Windows
// platform). It is lf itself when no package owns any, and nil when the files
// belong to more than one package, or to an owner that may not be dropped:
// one that is not an explicitly installed content package of a local mod
// (levimc.internal/mcmod/..., from a local path) whose entry has one "mcmod"
// asset, no dependency, no hook command, no preserve or purge, that owns no
// file outside mods/<folder>/, or that another installed package needs.
func (e *Engine) withoutModFolderOwner(lf *pkgmodel.LockFile, folder string) *pkgmodel.LockFile {
	prefix := "mods/" + folder + "/"
	fold := runtime.GOOS == "windows" || isWindowsPlatform(lf.Platform)
	below := func(file string) bool {
		if len(file) < len(prefix) {
			return false
		}
		if fold {
			return asciiEqualFold(file[:len(prefix)], prefix)
		}
		return file[:len(prefix)] == prefix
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
	mcmodPrefix := pkgmodel.ContentPackageID(pkgmodel.AssetMcmod, "")
	id := stringMember(p.Manifest, "id")
	if !p.Explicit || len(id) <= len(mcmodPrefix) || !asciiEqualFold(id[:len(mcmodPrefix)], mcmodPrefix) {
		return nil
	}
	if source, err := parseRecordedSource(p); err != nil || source.Kind != ref.KindFile {
		return nil
	}
	entry, err := lockedEntry(p, env)
	if err != nil || len(entry.Deps) != 0 || entry.Game != "" || len(entry.Assets) != 1 ||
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

// loadForModFolder is the state file of the workspace, under the lock, for
// ImportModFolder and ReleaseModFolder: .lip/state.json, else the one that
// prot/lip-compatibility.7.scd, "tooth_lock.json" derives from a
// tooth_lock.json (with the commits of its packages when resolveCommits,
// as it is written then), else nil. other reports a state file of another
// side or platform than the engine's.
func (e *Engine) loadForModFolder(ctx context.Context, resolveCommits bool) (lf *pkgmodel.LockFile,
	other bool, err error) {
	lf, exists, err := pkgfile.LoadWorkspace(e.dir)
	if err != nil {
		return nil, false, err
	}
	if exists {
		return lf, lf.Side != e.side || (e.opts.Platform != "" && lf.Platform != e.opts.Platform), nil
	}
	env, err := e.determineEnvironment(nil)
	if err != nil {
		return nil, false, err
	}
	var p archiveProvider
	if resolveCommits {
		p = e.newProvider()
	}
	lf, err = e.readToothLock(ctx, e.dir, env, p, resolveCommits)
	return lf, false, err
}

// ImportModFolder copies every file below the directory source to
// mods/<folder>/<relative path> (prot/lip-sdk.3.scd, "Mod folders"). A file
// that exists there is replaced only when replace answers true for its
// relative path, written with '/' (nil answers false). When
// mods/<folder>/manifest.json.close exists, the mod stays disabled: the
// manifest.json of source is written as manifest.json.close, which it always
// replaces, and mods/<folder>/manifest.json is deleted. In the same
// transaction the state file is written without the record of the owner of
// the folder (withoutModFolderOwner), or, without a state file, a new one of
// the side and platform of the engine; the files of the folder then belong
// to no package. False, changing nothing, when folder is not one name, the
// state file is that of another side or platform, or the owner may not be
// dropped.
func (e *Engine) ImportModFolder(ctx context.Context, folder, source string, replace func(string) bool) (
	bool, error) {
	if !validModFolder(folder) {
		return false, nil
	}
	release, err := e.beginOperation(operation{})
	if err != nil {
		return false, err
	}
	defer release()
	lf, other, err := e.loadForModFolder(ctx, false)
	if err != nil || other {
		return false, err
	}
	if lf == nil {
		env, err := e.determineEnvironment(nil)
		if err != nil {
			return false, err
		}
		lf = &pkgmodel.LockFile{Format: pkgmodel.Format, Side: env.Side, Platform: env.Platform}
	}
	next := e.withoutModFolderOwner(lf, folder)
	if next == nil {
		return false, nil
	}
	if _, exists, err := pkgfile.LoadWorkspace(e.dir); err == nil && !exists && len(lf.Packages) > 0 {
		// The state file derived from tooth_lock.json is written with the
		// commits of its packages.
		if lf, _, err = e.loadForModFolder(ctx, true); err != nil {
			return false, err
		}
		if next = e.withoutModFolderOwner(lf, folder); next == nil {
			return false, nil
		}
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
	layout, err := install.PlanLayout(e.dir)
	if err != nil {
		return false, err
	}
	if err := install.CheckLayout(layout); err != nil {
		return false, err
	}

	commitStaged, discardStaged := pkgfile.WorkspaceStore{}.StagedHooks(e.dir)
	tx, err := txn.Begin(e.dir, txn.Options{Context: ctx, CommitStaged: commitStaged, DiscardStaged: discardStaged})
	if err != nil {
		return false, err
	}
	defer tx.Close()
	isFile := func(rel string) bool {
		info, err := os.Lstat(filepath.Join(e.dir, filepath.FromSlash(rel)))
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
	warnings, err := tx.Commit(func() error { return pkgfile.StageWorkspace(e.dir, next) })
	if err != nil {
		return false, err
	}
	for _, w := range warnings {
		e.warning(w.Error())
	}
	e.pruneLocal(next)
	return true, nil
}

// ReleaseModFolder writes the state file without the record of the owner of
// mods/<folder>/ (withoutModFolderOwner), before the user deletes the whole
// folder, and changes no file below mods/ (prot/lip-sdk.3.scd, "Mod
// folders"). True also when no package owns the folder or the workspace has
// no state file; then it writes nothing. False, changing nothing, as
// ImportModFolder says.
func (e *Engine) ReleaseModFolder(ctx context.Context, folder string) (bool, error) {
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
	// A state file derived from tooth_lock.json records no content package,
	// so it is never written here.
	lf, other, err := e.loadForModFolder(ctx, false)
	if err != nil || other {
		return false, err
	}
	if lf == nil {
		e.pruneLocal(nil)
		return true, nil
	}
	next := e.withoutModFolderOwner(lf, folder)
	if next == nil {
		return false, nil
	}
	if next != lf {
		if err := pkgfile.SaveWorkspace(e.dir, next); err != nil {
			return false, err
		}
	}
	e.pruneLocal(next)
	return true, nil
}
