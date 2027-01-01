package install

import (
	"bytes"
	"context"
	"encoding/json"
	"errors"
	"fmt"
	"io"
	"path/filepath"
	"slices"
	"sort"
	"strconv"
	"strings"
	"sync"
	"sync/atomic"

	"github.com/LiteLDev/lip/sdk/go/internal/archive"
	"github.com/LiteLDev/lip/sdk/go/internal/doc"
	"github.com/LiteLDev/lip/sdk/go/internal/host"
	"github.com/LiteLDev/lip/sdk/go/internal/hoststream"
	"github.com/LiteLDev/lip/sdk/go/internal/liperr"
	"github.com/LiteLDev/lip/sdk/go/internal/pathglob"
	"github.com/LiteLDev/lip/sdk/go/internal/pkgmodel"
	"github.com/LiteLDev/lip/sdk/go/internal/ref"
	"github.com/LiteLDev/lip/sdk/go/internal/report"
	"github.com/LiteLDev/lip/sdk/go/internal/txn"
)

// Installer installs and uninstalls packages (protocol/lip-workspace.7.scd,
// "Installing and uninstalling").
//
// Built-in asset types are "self" and "zip" only. Every other asset type is
// delegated to AssetHandler. ProtectedDirs are never matched by purge globs or
// deleted by empty-directory cleanup.
//
// An Installer may be used for several operations, one at a time.
type Installer struct {
	// Reporter receives the dry-run plan (Info), the output of hook commands
	// (Info, line by line) and measured progress. nil discards them.
	Reporter host.Reporter
	// Runner runs hook commands (the host's shell); with none, a hook command
	// fails without running.
	Runner host.CommandRunner
	// AssetHandler handles non-built-in asset types (any type other than
	// "self" and "zip").
	AssetHandler host.AssetHandler
	// ProtectedDirs names workspace-relative root directories that purge globs
	// and empty-directory cleanup never delete.
	ProtectedDirs []string
	// AppName is the host application name in messages; "" means "lip".
	AppName string
	// WindowsNames: the platform of the environment is a Windows platform,
	// so the names Windows cannot hold are refused off Windows too, as the
	// files are used through Wine there.
	WindowsNames bool
	// Storage, when set, holds large extracted archives on disk.
	Storage *archive.Storage

	shared *Installer
	barSeq atomic.Int64
	// caseInsensitive caches whether the file system of each workspace root
	// ignores case (ignoresCase), once known.
	caseInsensitive sync.Map
}

// ForOperation returns an Installer of its own for one operation, which
// shares the numbering of progress bars with in.
func (in *Installer) ForOperation(windowsNames bool, storage *archive.Storage) *Installer {
	return &Installer{Reporter: in.Reporter, Runner: in.Runner, AssetHandler: in.AssetHandler,
		ProtectedDirs: in.ProtectedDirs, AppName: in.AppName, WindowsNames: windowsNames,
		Storage: storage, shared: in}
}

// Options is what InstallContext carries besides the environment.
type Options struct {
	// Root is the workspace root.
	Root string
	// Installed are the packages of the state file as the changes
	// planned before this one leave it (InstallContext.Lock.Packages): their
	// files are owned by them.
	Installed []pkgmodel.LockedPackage
	// Owners, when set, are the owners of the files as the changes planned
	// before this one leave them, kept by the caller for the whole
	// operation; Installed is then not read.
	Owners *FileOwners
	// DryRun reports the plan and fetches no content.
	DryRun bool
	// IgnoreScripts drops the hooks of the package.
	IgnoreScripts bool
	// SkipHooks drops the hook commands of the package only, as for a
	// package whose hook commands the user did not let run; unlike
	// IgnoreScripts, the operation still runs the hook commands of other
	// packages, so the deletions an uninstall plans still run.
	SkipHooks bool
	// OverridableOwners are the folded identities (ref.Fold) of the
	// installed packages whose files the package may override: its strict
	// transitive dependencies (protocol/lip-workspace.7.scd, "Installing and
	// uninstalling").
	OverridableOwners map[string]bool
}

// Package is the candidate to install: a package
// with its selected entry, the archive it is in, and how to obtain its other
// assets.
type Package struct {
	ID      string
	Variant string
	Version string
	// Entry is the selected entry (protocol/lip-package.7.scd, "Resolution" step
	// 2).
	Entry *pkgmodel.Entry
	// Archive is the archive of the package, the asset of type "self".
	Archive archive.Source
	// SelfErr, when set, is why the package has no asset of type "self",
	// e.g. a package read from a local package file alone.
	SelfErr error
	// OpenAsset obtains a non-embedded, non-self asset from the first of its
	// URLs that can be obtained. It fails with *archive.UnavailableError when
	// none can.
	OpenAsset func(urls []string) (archive.Source, error)
}

// Identity is Package.Identity.
func (p *Package) Identity() string { return ref.Identity(p.ID, p.Variant) }

// Prefetcher is implemented by sources that fetch the content of files in
// batches (ISource.Prefetch; a git tree source). Other sources read files
// when they are opened.
type Prefetcher interface {
	Prefetch(ctx context.Context, keys []string) error
}

// LockedIdentity is LockedPackage.Identity: the "id" of the recorded
// package file, then '#' and the variant when that is not "".
func LockedIdentity(p *pkgmodel.LockedPackage) string {
	return ref.Identity(stringMember(p.Manifest, "id"), p.Variant)
}

// LockedVersion is LockedPackage.Version: the "version" of the recorded
// package file.
func LockedVersion(p *pkgmodel.LockedPackage) string { return stringMember(p.Manifest, "version") }

func stringMember(manifest any, name string) string {
	if obj, ok := manifest.(*doc.Object); ok {
		if v, ok := obj.Get(name); ok {
			if s, ok := v.(string); ok {
				return s
			}
		}
	}
	return ""
}

// sourceReader adapts archive.Source to host.ArchiveReader while retaining its
// mounted asset index so writes from the same archive still benefit from batch
// prefetching.
type sourceReader struct {
	src        archive.Source
	assetIndex int
}

func (r *sourceReader) Files() []string {
	keys := r.src.Keys()
	out := make([]string, len(keys))
	copy(out, keys)
	return out
}

func (r *sourceReader) Open(ctx context.Context, file string) ([]byte, error) {
	if ctx != nil {
		if err := ctx.Err(); err != nil {
			return nil, &liperr.Error{Code: liperr.CodeTaskCancelled, Message: err.Error(), Err: err}
		}
	}
	rc, err := r.src.Open(file)
	if err != nil {
		if errors.Is(err, archive.ErrNoFile) {
			return nil, &liperr.Error{Code: liperr.CodeNotFound, Message: err.Error(), Err: err}
		}
		return nil, &liperr.Error{Code: liperr.CodeOperationFailed, Message: err.Error(), Err: err}
	}
	defer rc.Close()
	data, err := io.ReadAll(rc)
	if err != nil {
		if ctx != nil && ctx.Err() != nil {
			return nil, &liperr.Error{Code: liperr.CodeTaskCancelled, Message: ctx.Err().Error(), Err: ctx.Err()}
		}
		return nil, &liperr.Error{Code: liperr.CodeOperationFailed, Message: err.Error(), Err: err}
	}
	return data, nil
}

// OpenStream implements host.StreamArchiveReader.
func (r *sourceReader) OpenStream(ctx context.Context, file string) (io.ReadCloser, error) {
	wrap := func(err error) error {
		if ctx != nil && ctx.Err() != nil {
			return &liperr.Error{Code: liperr.CodeTaskCancelled, Message: ctx.Err().Error(), Err: ctx.Err()}
		}
		return &liperr.Error{Code: liperr.CodeOperationFailed, Message: err.Error(), Err: err}
	}
	if ctx != nil && ctx.Err() != nil {
		return nil, wrap(ctx.Err())
	}
	rc, err := r.src.Open(file)
	if err != nil {
		if errors.Is(err, archive.ErrNoFile) {
			return nil, &liperr.Error{Code: liperr.CodeNotFound, Message: err.Error(), Err: err}
		}
		return nil, &liperr.Error{Code: liperr.CodeOperationFailed, Message: err.Error(), Err: err}
	}
	return hoststream.Stream(ctx, rc, wrap), nil
}

var _ host.StreamArchiveReader = (*sourceReader)(nil)

func (r *sourceReader) Close() error { return nil }

// plannedWrite is one resolved file write during PlanInstall.
type plannedWrite struct {
	target       string
	source       int                // >= 0 when backed by mounted asset i; -1 otherwise
	reader       host.ArchiveReader // non-nil when backed by custom ArchiveReader
	bytes        []byte             // used when source < 0 && reader == nil
	key          string
	fullPath     string
	keep         bool
	skipIfExists bool
	unowned      bool
}

// mounted is the assets of a package mounted at their indexes.
type mounted struct {
	sources []archive.Source
	mount   archive.Source
}

func (m *mounted) resolve(key string) (int, string) {
	i := strings.IndexByte(key, '/')
	n, _ := strconv.Atoi(key[:i])
	return n, key[i+1:]
}

// prefetch is MountSource.Prefetch: the keys grouped by asset, in order of
// first appearance.
func (m *mounted) prefetch(ctx context.Context, keys []string) error {
	var order []int
	groups := map[int][]string{}
	for _, k := range keys {
		i, inner := m.resolve(k)
		if _, ok := groups[i]; !ok {
			order = append(order, i)
		}
		groups[i] = append(groups[i], inner)
	}
	for _, i := range order {
		src := m.sources[i]
		if d, ok := src.(interface {
			Load() (archive.Source, error)
		}); ok {
			loaded, err := d.Load()
			if err != nil {
				return err
			}
			src = loaded
		}
		if p, ok := src.(Prefetcher); ok {
			if err := p.Prefetch(ctx, groups[i]); err != nil {
				return err
			}
		}
	}
	return nil
}

func label(identity, version string) string { return identity + " " + version }

// describeAsset is McmodInstaller.DescribeAsset: an asset of an entry for
// messages.
func describeAsset(entry *pkgmodel.Entry, i int) string {
	if i >= len(entry.Assets) {
		return "unknown"
	}
	asset := entry.Assets[i]
	if asset.Embedded() {
		return fmt.Sprintf("type \"%s\", the file '%s' of the archive of the package", asset.Type, asset.Src)
	}
	if asset.Type == pkgmodel.AssetSelf || len(asset.URLs) == 0 {
		return fmt.Sprintf("type \"%s\", the archive of the package itself", asset.Type)
	}
	return fmt.Sprintf("type \"%s\", from %s", asset.Type, strings.Join(asset.URLs, " or "))
}

func assetHint(asset pkgmodel.Asset) string {
	if asset.Embedded() {
		return asset.Src
	}
	if len(asset.URLs) > 0 {
		return asset.URLs[0]
	}
	return ""
}

func entryAssetTypes(entry *pkgmodel.Entry) []string {
	out := []string{}
	if entry == nil {
		return out
	}
	for _, a := range entry.Assets {
		t := string(a.Type)
		if !slices.Contains(out, t) {
			out = append(out, t)
		}
	}
	return out
}

func cloneAssetData(in map[string]json.RawMessage) map[string]json.RawMessage {
	if len(in) == 0 {
		return nil
	}
	out := make(map[string]json.RawMessage, len(in))
	for k, v := range in {
		out[k] = append(json.RawMessage(nil), v...)
	}
	return out
}

func compileAll(patterns []string) ([]*pathglob.Glob, error) {
	globs := make([]*pathglob.Glob, 0, len(patterns))
	for _, p := range patterns {
		g, err := pathglob.Compile(p)
		if err != nil {
			return nil, err
		}
		globs = append(globs, g)
	}
	return globs, nil
}

func matchesAny(globs []*pathglob.Glob, path string) bool {
	for _, g := range globs {
		if g.IsMatch(path) {
			return true
		}
	}
	return false
}

func (in *Installer) info(msg string) { orNop(in.Reporter).Info(msg) }

// CheckAssets fails with ERR_PKG_UNSUPPORTED_ASSET when an asset type of
// the entry of a package is neither built in nor handled.
func (in *Installer) CheckAssets(identity, version string, entry *pkgmodel.Entry) error {
	if entry == nil {
		return nil
	}
	for _, asset := range entry.Assets {
		if asset.Type != pkgmodel.AssetSelf && asset.Type != pkgmodel.AssetZip {
			if in.AssetHandler == nil || !in.AssetHandler.Handles(string(asset.Type)) {
				return &Error{
					Msg: fmt.Sprintf("Cannot install %s: asset type %q is not supported by this host.",
						label(identity, version), asset.Type),
					Code: liperr.CodeUnsupportedAsset,
				}
			}
		}
	}
	return nil
}

// PlanInstall plans installing the package into the workspace as the view shows
// it, and adds the planned writes to the view. It validates asset support and
// obtains every asset first, and, unless DryRun, fetches the content of the
// files to write, so that a failure changes nothing; a dry run reports the
// plan instead.
func (in *Installer) PlanInstall(ctx context.Context, view *View, opts Options, pkg *Package) (*Plan, error) {
	entry := pkg.Entry
	name := pkg.Identity()
	lbl := label(name, pkg.Version)
	root, err := filepath.Abs(opts.Root)
	if err != nil {
		return nil, err
	}

	// Early check: fail with ERR_PKG_UNSUPPORTED_ASSET before obtaining assets
	// or mutating anything if any non-built-in asset type has no handler.
	if err := in.CheckAssets(name, pkg.Version, entry); err != nil {
		return nil, err
	}

	// Every asset is obtained before anything is written or run.
	m := &mounted{}
	for i, asset := range entry.Assets {
		var src archive.Source
		if asset.Type == pkgmodel.AssetSelf {
			src, err = pkg.Archive, pkg.SelfErr
		} else if asset.Embedded() {
			if err = pkg.SelfErr; err == nil {
				src, err = in.Storage.OpenEmbeddedZip(pkg.Archive, asset.Src)
			}
		} else {
			src, err = pkg.OpenAsset(asset.URLs)
		}
		if err != nil {
			var unavailable *archive.UnavailableError
			if errors.As(err, &unavailable) {
				return nil, &Error{Msg: fmt.Sprintf("Cannot install %s: the package manager could not obtain asset %d"+
					" (%s) of the package, so nothing was changed.", lbl, i, describeAsset(entry, i)), Err: err,
					Code: liperr.CodeDownloadFailed}
			}
			return nil, err
		}
		m.sources = append(m.sources, src)
	}
	m.mount = archive.Mount(m.sources...)

	plan, assetData, err := in.plan(ctx, pkg, m, root, opts, view)
	if err != nil {
		return nil, err
	}
	for _, w := range plan {
		view.AddFile(w.fullPath)
	}
	preserve, err := compileAll(entry.Preserve)
	if err != nil {
		return nil, err
	}

	if opts.DryRun {
		for _, w := range plan {
			if w.keep {
				in.info(fmt.Sprintf("Would keep %s (preserved)", w.target))
			} else {
				in.info(fmt.Sprintf("Would write %s", w.target))
			}
		}
	} else {
		// Fetch content now for mounted archive writes, so that a fetch failure
		// changes nothing.
		var keys []string
		seen := map[string]bool{}
		for _, w := range plan {
			if w.source < 0 {
				continue
			}
			k := strconv.Itoa(w.source) + "/" + w.key
			if !seen[k] {
				seen[k] = true
				keys = append(keys, k)
			}
		}
		if err := m.prefetch(ctx, keys); err != nil {
			if isCancel(err) {
				return nil, err
			}
			return nil, &Error{Msg: fmt.Sprintf("Cannot install %s: the package manager could not get the files of the"+
				" package, so nothing was changed.", lbl), Err: err, Code: liperr.CodeDownloadFailed}
		}
	}

	// pre_install, the writes, post_install.
	var steps []Step
	if !opts.IgnoreScripts && !opts.SkipHooks && len(entry.Hooks.PreInstall) > 0 {
		steps = append(steps, &ScriptStep{Stage: "pre_install", Commands: entry.Hooks.PreInstall})
	}
	owned := []string{}
	for _, w := range plan {
		ws := &WriteStep{
			Target:       w.target,
			FullPath:     w.fullPath,
			Preserve:     preserve,
			PlannedKeep:  w.keep,
			SkipIfExists: w.skipIfExists,
			Unowned:      w.unowned,
		}
		if w.source >= 0 {
			ws.Source = m.mount
			ws.Key = strconv.Itoa(w.source) + "/" + w.key
		} else if w.reader != nil {
			ws.Reader = w.reader
			ws.Key = w.key
		} else {
			ws.Bytes = w.bytes
		}
		steps = append(steps, ws)
		if !w.keep && !w.unowned {
			owned = append(owned, w.target)
		}
	}
	if !opts.IgnoreScripts && !opts.SkipHooks && len(entry.Hooks.PostInstall) > 0 {
		steps = append(steps, &ScriptStep{Stage: "post_install", Commands: entry.Hooks.PostInstall})
	}

	return &Plan{
		Name:              name,
		Version:           pkg.Version,
		Root:              root,
		OwnedFiles:        owned,
		Steps:             steps,
		AssetTypes:        entryAssetTypes(entry),
		AssetData:         assetData,
		OverridableOwners: opts.OverridableOwners,
	}, nil
}

// plan computes the writes of step 2 of installing a package
// (protocol/lip-workspace.7.scd, "Installing and uninstalling").
func (in *Installer) plan(ctx context.Context, pkg *Package, m *mounted, root string,
	opts Options, view *View) ([]plannedWrite, map[string]json.RawMessage, error) {
	entry := pkg.Entry
	lbl := label(pkg.Identity(), pkg.Version)

	type targetSpec struct {
		target       string
		asset        int
		reader       host.ArchiveReader
		bytes        []byte
		key          string
		unowned      bool
		skipIfExists bool
		allowAbs     bool
	}
	var order []string           // pathKeys, first seen first
	first := map[string]string{} // pathKey -> the target as first spelled
	targets := map[string]targetSpec{}
	names := make(spellingCache)

	addSpec := func(spec targetSpec) error {
		target := spec.target
		if spec.allowAbs && isAbsoluteSlash(target) {
			cleaned, ok := in.cleanAbsoluteTarget(root, target)
			if !ok {
				return &Error{Msg: fmt.Sprintf("Cannot install %s: it places a file at '%s', which is not a"+
					" valid path. Report this to the author of the package.", lbl, target), Code: liperr.CodeFileConflict}
			}
			spec.target = cleaned
			k := pathKey(cleaned)
			if _, ok := targets[k]; !ok {
				order = append(order, k)
				first[k] = cleaned
			}
			targets[k] = spec
			return nil
		}
		var segments []string
		if isSafeRelativePath(target) {
			for _, s := range strings.Split(target, "/") {
				if s != "." {
					segments = append(segments, s)
				}
			}
		}
		if len(segments) == 0 {
			return &Error{Msg: fmt.Sprintf("Cannot install %s: its package file places a file at '%s',"+
				" which is not a valid path inside the workspace (a relative path with '/' separators"+
				" and without '..'). Report this to the author of the package.", lbl, target),
				Code: liperr.CodeFileConflict}
		}
		if in.aliasesOnWindows(strings.Join(segments, "/")) {
			return &Error{Msg: fmt.Sprintf("Cannot install %s: its package file places a file at"+
				" '%s', which is not a valid path on Windows (a name in it ends with '.' or a"+
				" space, or contains ':'). Report this to the author of the package.", lbl, target),
				Code: liperr.CodeFileConflict}
		}
		long, ok := in.resolveName(root, strings.Join(segments, "/"), names)
		if !ok {
			return &Error{Msg: fmt.Sprintf("Cannot install %s: the package manager cannot tell which file '%s' names, as"+
				" it cannot read the long name of a short name in it.", lbl, target)}
		}
		target = long
		if IsMetaPath(target) {
			return &Error{Msg: fmt.Sprintf("Cannot install %s: its package file places a file at '%s',"+
				" inside %s, which is reserved for the package manager. Report this to the author of the package.",
				lbl, target, pkgmodel.MetaDir), Code: liperr.CodeFileConflict}
		}
		spec.target = target
		k := pathKey(target)
		if _, ok := targets[k]; !ok {
			order = append(order, k)
			first[k] = target
		}
		targets[k] = spec
		return nil
	}

	assetData := map[string]json.RawMessage{}

	keys, err := archive.ListKeys(m.mount)
	if err != nil {
		return nil, nil, err
	}
	for i, asset := range entry.Assets {
		if asset.Type != pkgmodel.AssetSelf && asset.Type != pkgmodel.AssetZip {
			assetType := string(asset.Type)
			reader := &sourceReader{src: m.sources[i], assetIndex: i}
			req := host.AssetPlanRequest{
				Workspace:       root,
				PackageIdentity: pkg.Identity(),
				PackageVersion:  pkg.Version,
				AssetType:       assetType,
				AssetHint:       assetHint(asset),
				Archive:         reader,
				ExistingState:   assetData[assetType],
			}
			res, err := in.AssetHandler.PlanInstall(ctx, req)
			if err != nil {
				if ctx != nil && ctx.Err() != nil {
					return nil, nil, ctx.Err()
				}
				return nil, nil, &HostError{Err: err}
			}
			if res != nil {
				if len(res.State) > 0 {
					assetData[assetType] = append(json.RawMessage(nil), res.State...)
				}
				for _, pw := range res.Writes {
					spec := targetSpec{
						target:       pw.Dest,
						asset:        -1,
						unowned:      !pw.Owned,
						skipIfExists: pw.SkipIfExists,
						allowAbs:     true,
					}
					if pw.SourceKey != nil {
						spec.key = *pw.SourceKey
						if pw.SourceArchive == nil || pw.SourceArchive == reader {
							spec.asset = i
						} else if sr, ok := pw.SourceArchive.(*sourceReader); ok {
							spec.asset = sr.assetIndex
						} else {
							spec.reader = pw.SourceArchive
						}
					} else {
						spec.bytes = pw.Content
					}
					if err := addSpec(spec); err != nil {
						return nil, nil, err
					}
				}
			}
			continue
		}

		prefix := strconv.Itoa(i) + "/"
		var files []assetFile
		for _, k := range keys {
			if strings.HasPrefix(k, prefix) {
				files = append(files, assetFile{path: k[len(prefix):]})
			}
		}

		// The package file of the package is never written
		// (protocol/lip-workspace.7.scd, "Installing and uninstalling" step 2):
		// its lip.toml, or, for an archive without one, the tooth.json it is
		// read from.
		if asset.Type == pkgmodel.AssetSelf {
			packageFile := archive.ToothFileName
			for _, f := range files {
				if f.path == archive.PackageFileName {
					packageFile = archive.PackageFileName
					break
				}
			}
			kept := files[:0]
			for _, f := range files {
				if f.path != packageFile {
					kept = append(kept, f)
				}
			}
			files = kept
		}

		for _, placement := range asset.Place {
			if err := planPlacement(lbl, i, placement, files, func(target, key string) error {
				return addSpec(targetSpec{target: target, asset: i, key: key})
			}); err != nil {
				return nil, nil, err
			}
		}
	}

	identity := pkg.Identity()
	owners := opts.Owners
	if owners == nil {
		owners = in.Owners(root, opts.Installed)
	}
	ownerOf := func(k string) (string, bool) { return owners.ownerOfKey(k, identity) }

	var conflicts []string
	for _, k := range order {
		if targets[k].unowned {
			continue
		}
		if owner, ok := ownerOf(k); ok && !opts.OverridableOwners[ref.Fold(owner)] {
			conflicts = append(conflicts, fmt.Sprintf("%s (owned by %s)", first[k], owner))
		}
	}
	if len(conflicts) > 0 {
		return nil, nil, &Error{Msg: fmt.Sprintf("Cannot install %s: it would overwrite files that belong"+
			" to other installed packages: %s. Uninstall those packages first, or ask the authors"+
			" of the packages to resolve the conflict.", lbl, strings.Join(conflicts, ", ")),
			Code: liperr.CodeFileConflict}
	}

	preserve, err := compileAll(entry.Preserve)
	if err != nil {
		return nil, nil, err
	}
	var plan []plannedWrite
	checkedDirectories := map[string]bool{}
	for _, k := range order {
		s := targets[k]
		full := fullPath(root, s.target)
		isAbsTarget := isAbsoluteSlash(s.target)
		if !isAbsTarget && !isInside(root, full) {
			return nil, nil, &Error{Msg: fmt.Sprintf("Cannot install %s: its package file places a file at"+
				" '%s', which is outside the workspace. Report this to the author of the package.",
				lbl, s.target), Code: liperr.CodeFileConflict}
		}
		if view.DirectoryExists(full) {
			return nil, nil, &Error{Msg: fmt.Sprintf("Cannot install %s: it writes the file '%s', but a"+
				" directory of that name is in the way. Move or delete that directory, then try"+
				" again.", lbl, s.target)}
		}
		if !isAbsTarget {
			for parent, ok := parentDir(full); ok && isInside(root, parent) &&
				!checkedDirectories[pathKey(parent)]; parent, ok = parentDir(parent) {
				checkedDirectories[pathKey(parent)] = true
				if view.FileExists(parent) {
					return nil, nil, &Error{Msg: fmt.Sprintf("Cannot install %s: it writes the file '%s', but"+
						" '%s' is a file, not a directory. Move or delete that file, then try again.",
						lbl, s.target, show(root, parent))}
				}
			}
		}

		// A file this package overrides is written even if it matches preserve.
		_, isOverride := ownerOf(k)
		isOverride = isOverride && !s.unowned
		keep := !isOverride && view.FileExists(full) && (s.skipIfExists || matchesAny(preserve, s.target))
		plan = append(plan, plannedWrite{
			target:       s.target,
			source:       s.asset,
			reader:       s.reader,
			bytes:        s.bytes,
			key:          s.key,
			fullPath:     full,
			keep:         keep,
			skipIfExists: s.skipIfExists,
			unowned:      s.unowned,
		})
	}
	if len(assetData) == 0 {
		assetData = nil
	}
	return plan, assetData, nil
}

// assetFile is a file of an asset: its path in the asset.
type assetFile struct{ path string }

// planPlacement is McmodInstaller.PlanPlacement: the writes of one placement
// of a "self" or "zip" asset (protocol/lip-workspace.7.scd, "Installing and
// uninstalling" step 2).
func planPlacement(lbl string, asset int, placement pkgmodel.Placement, files []assetFile,
	add func(target, key string) error) error {
	switch placement.Form() {
	case pkgmodel.PlacementFile:
		for _, f := range files {
			if f.path == placement.Src {
				return add(placement.Dest, f.path)
			}
		}
		return &Error{Msg: fmt.Sprintf("Cannot install %s: its package file places the file '%s' of"+
			" asset %d, but the asset has no such file. Report this to the author of the package.",
			lbl, placement.Src, asset), Code: liperr.CodeInvalidPackage}

	case pkgmodel.PlacementDirectory:
		matched := 0
		for _, f := range files {
			if strings.HasPrefix(f.path, placement.Src) {
				matched++
				if err := add(placement.Dest+f.path[len(placement.Src):], f.path); err != nil {
					return err
				}
			}
		}
		if matched == 0 {
			return &Error{Msg: fmt.Sprintf("Cannot install %s: its package file places the directory"+
				" '%s' of asset %d, but the asset has no file below it. Report this to the author of"+
				" the package.", lbl, placement.Src, asset), Code: liperr.CodeInvalidPackage}
		}

	case pkgmodel.PlacementGlob:
		glob, err := pathglob.Compile(placement.Src)
		if err != nil {
			return err
		}
		fixedPrefix := pathglob.FixedPrefix(placement.Src)
		for _, f := range files {
			if glob.IsMatch(f.path) {
				if err := add(placement.Dest+f.path[len(fixedPrefix):], f.path); err != nil {
					return err
				}
			}
		}
	}
	return nil
}

// PlanUninstall plans uninstalling the installed package from the workspace as
// the view shows it, and adds the planned deletions to the view. A dry run
// reports the plan.
func (in *Installer) PlanUninstall(ctx context.Context, view *View, opts Options,
	pkg *pkgmodel.LockedPackage, entry *pkgmodel.Entry) (*Plan, error) {
	identity := LockedIdentity(pkg)
	root, err := filepath.Abs(opts.Root)
	if err != nil {
		return nil, err
	}
	preserve, err := compileAll(entry.Preserve)
	if err != nil {
		return nil, err
	}
	purge, err := compileAll(entry.Purge)
	if err != nil {
		return nil, err
	}

	activeOwners := opts.Owners
	if activeOwners == nil {
		activeOwners = in.Owners(root, opts.Installed)
	}
	ownedByAnother := func(path string) bool {
		owner, ok := activeOwners.OwnerOf(path)
		return ok && !ref.NamesEqual(owner, identity)
	}
	names := make(spellingCache)
	overrideByPath := map[string]pkgmodel.FileOverride{}
	for _, o := range pkg.Overrides {
		file := normalizeRelative(o.Path)
		if !isAbsoluteSlash(file) {
			if long, ok := in.resolveName(root, file, names); ok {
				file = long
			}
		}
		overrideByPath[pathKey(file)] = o
	}

	// 2. Owned files not matching preserve: the files it overrode are
	// restored, the others deleted.
	var files []string
	fileSet := map[string]bool{}
	type restore struct {
		path string
		o    pkgmodel.FileOverride
	}
	var restores []restore
	restoreSet := map[string]bool{}
	ownedToDelete := []string{}
	for _, recorded := range pkg.Files {
		file := normalizeRelative(recorded)
		if isAbsoluteSlash(file) {
			cleaned, ok := in.cleanAbsoluteTarget(root, file)
			if !ok || ownedByAnother(cleaned) {
				continue
			}
			file = cleaned
		} else {
			// A path whose long name cannot be read is not deleted: it might name
			// .lip.
			long, ok := in.resolveName(root, file, names)
			if !ok {
				continue
			}
			file = long
			if !isSafeRelativePath(file) || in.aliasesOnWindows(file) || IsMetaPath(file) ||
				ownedByAnother(file) {
				continue
			}
		}
		if matchesAny(preserve, file) {
			continue
		}
		if o, ok := overrideByPath[pathKey(file)]; ok {
			if !restoreSet[pathKey(file)] {
				restoreSet[pathKey(file)] = true
				restores = append(restores, restore{file, o})
			}
			continue
		}
		ownedToDelete = append(ownedToDelete, file)
		if view.FileExists(fullPath(root, file)) && !fileSet[pathKey(file)] {
			fileSet[pathKey(file)] = true
			files = append(files, file)
		}
	}

	// 3. Paths matching purge that no other package owns.
	var directories []string
	directorySet := map[string]bool{}
	for _, glob := range purge {
		matches, err := in.enumerateMatches(ctx, root, glob, view)
		if err != nil {
			return nil, err
		}
		for _, match := range matches {
			if match.isDirectory {
				if !in.isProtectedDir(match.path) && !directorySet[pathKey(match.path)] {
					directorySet[pathKey(match.path)] = true
					directories = append(directories, match.path)
				}
			} else if !ownedByAnother(match.path) && !restoreSet[pathKey(match.path)] &&
				!fileSet[pathKey(match.path)] {
				fileSet[pathKey(match.path)] = true
				files = append(files, match.path)
			}
		}
	}

	if opts.DryRun {
		for _, r := range restores {
			in.info("Would restore " + r.path + " (owned by " + r.o.Owner + ")")
		}
		for _, f := range files {
			in.info("Would delete " + f)
		}
		for _, d := range directories {
			in.info("Would delete " + d + "/ (if empty after deletion)")
		}
	}

	var steps []Step
	if !opts.IgnoreScripts && !opts.SkipHooks && len(entry.Hooks.PreUninstall) > 0 {
		steps = append(steps, &ScriptStep{Stage: "pre_uninstall", Commands: entry.Hooks.PreUninstall})
	}

	for _, r := range restores {
		steps = append(steps, &RestoreFileStep{Target: r.path, FullPath: fullPath(root, r.path),
			Owner: r.o.Owner, Backup: r.o.Backup, Executable: r.o.Executable})
	}

	for _, f := range files {
		full := fullPath(root, f)
		view.DeleteFile(full)
		steps = append(steps, &DeleteFileStep{FullPath: full})
	}

	// Directory patterns delete whole directories, except what other
	// packages own. Deepest first, so that a matched directory containing
	// matched directories empties bottom-up.
	ordered := append([]string(nil), directories...)
	sort.SliceStable(ordered, func(i, j int) bool {
		return strings.Count(ordered[i], "/") > strings.Count(ordered[j], "/")
	})
	for _, d := range ordered {
		full := fullPath(root, d)
		if !view.DirectoryExists(full) {
			continue
		}
		empty, err := view.IsEmpty(full)
		if err != nil {
			return nil, err
		}
		if empty {
			view.DeleteDirectory(full)
			steps = append(steps, &DeleteDirectoryStep{FullPath: full})
		}
	}

	// 4. Directories that became empty because of the deletions above. The
	// walk starts once from each parent directory; an ancestor found not
	// empty is checked again when a directory below it is deleted later.
	checked := map[string]bool{}
	for _, path := range append(append([]string(nil), files...), directories...) {
		full := fullPath(root, path)
		if parent, ok := parentDir(full); ok {
			if checked[pathKey(parent)] {
				continue
			}
			checked[pathKey(parent)] = true
		}
		for dir, ok := parentDir(full); ok && isInside(root, dir); dir, ok = parentDir(dir) {
			if !view.DirectoryExists(dir) {
				break
			}
			empty, err := view.IsEmpty(dir)
			if err != nil {
				return nil, err
			}
			if !empty || in.isProtectedDir(relativePath(root, dir)) {
				break
			}
			view.DeleteDirectory(dir)
			steps = append(steps, &DeleteDirectoryStep{FullPath: dir})
		}
	}

	// Without hook commands, the workspace is as planned when the deletions
	// run; Apply skips the step until one has run.
	if !opts.IgnoreScripts {
		steps = append(steps, &DeleteMatchesStep{OwnedFiles: ownedToDelete, Purge: purge})
	}

	if !opts.IgnoreScripts && !opts.SkipHooks && len(entry.Hooks.PostUninstall) > 0 {
		steps = append(steps, &ScriptStep{Stage: "post_uninstall", Commands: entry.Hooks.PostUninstall})
	}

	return &Plan{
		Name:       identity,
		Version:    LockedVersion(pkg),
		Root:       root,
		OwnedFiles: slices.Clone(pkg.Files),
		Steps:      steps,
		AssetTypes: entryAssetTypes(entry),
		AssetData:  cloneAssetData(pkg.AssetData),
	}, nil
}

// match is a path enumerateMatches found.
type match struct {
	path        string
	isDirectory bool
}

// enumerateMatches returns the workspace paths matching glob, as
// (workspace-relative path, is directory); everything below a matched
// directory is included. Only the glob's literal leading directory is walked,
// only as deep as the pattern can reach, and never through links.
func (in *Installer) enumerateMatches(ctx context.Context, root string, glob *pathglob.Glob, view *View) ([]match, error) {
	pattern := glob.Pattern()
	segments := strings.Split(strings.TrimRight(pattern, "/"), "/")
	for _, s := range segments {
		if s == "." || s == ".." {
			return nil, nil
		}
	}
	if startsWithDrive(pattern) || in.aliasesOnWindows(pattern) {
		return nil, nil
	}

	literal := 0
	for literal < len(segments) && !pathglob.HasMeta(segments[literal]) {
		literal++
	}

	if literal == len(segments) && !glob.MatchesDirectories() {
		if file, ok := in.longName(root, pattern); ok && !IsMetaPath(file) &&
			view.FileExists(fullPath(root, file)) {
			return []match{{file, false}}, nil
		}
		return nil, nil
	}

	var start string
	for _, s := range segments[:literal] {
		start += s + "/"
	}
	longStart, ok := in.longName(root, start)
	if !ok {
		return nil, nil
	}
	startFull := fullPath(root, longStart)
	if (start != "" && !isInside(root, startFull)) || !view.DirectoryExists(startFull) ||
		IsMetaPath(longStart) {
		return nil, nil
	}

	maxDepth := len(segments) - literal // 0: unlimited
	for _, s := range segments[literal:] {
		if s == "**" {
			maxDepth = 0
		}
	}

	var result []match
	var walk func(directory string, all bool, depth int) error
	walk = func(directory string, all bool, depth int) error {
		if err := ctx.Err(); err != nil {
			return err
		}
		entries, err := view.Enumerate(directory)
		if err != nil {
			return err
		}
		for _, e := range entries {
			path := relativePath(root, e.FullName)
			if IsMetaPath(path) {
				continue
			}
			spelled := path
			if longStart != start && hasPathPrefix(path, longStart) {
				spelled = start + path[len(longStart):]
			}
			suffix := ""
			if e.IsDirectory {
				suffix = "/"
			}
			// A protected directory never matches, and a path below a protected
			// directory does not match only because the protected directory does
			// (protocol/lip-workspace.7.scd, "Installing and uninstalling").
			if e.IsDirectory && in.isProtectedDir(path) {
				if !e.IsLink && (maxDepth == 0 || depth < maxDepth) {
					if err := walk(e.FullName, false, depth+1); err != nil {
						return err
					}
				}
				continue
			}
			minSegments := in.protectedMinSegments(path)
			matched := all || glob.IsMatchBelow(spelled+suffix, minSegments)
			if matched {
				result = append(result, match{path, e.IsDirectory})
			}
			if e.IsDirectory && !e.IsLink && (matched || maxDepth == 0 || depth < maxDepth) {
				if err := walk(e.FullName, matched, depth+1); err != nil {
					return err
				}
			}
		}
		return nil
	}

	if literal == len(segments) {
		// A literal directory path: protected directories are never matched,
		// so a pattern naming one removes nothing below it either.
		if in.isProtectedDir(longStart) {
			return nil, nil
		}
		result = append(result, match{strings.TrimRight(longStart, "/"), true})
		if err := walk(startFull, true, 1); err != nil {
			return nil, err
		}
		return result, nil
	}

	if err := walk(startFull, false, 1); err != nil {
		return nil, err
	}
	return result, nil
}

// Apply runs the steps of a plan, making every file change through the
// transaction, and returns the files the package owns afterwards and the files
// of other packages it overrode.
func (in *Installer) Apply(ctx context.Context, tx *txn.Transaction, plan *Plan, owners *FileOwners) (*ApplyResult, error) {
	owned := []string{}
	ownedSet := map[string]bool{}
	var overrides []pkgmodel.FileOverride
	for _, p := range plan.WrittenPaths() {
		tx.Reserve(p)
	}
	pkg := plan.Name
	if plan.Version != "" {
		pkg += "@" + plan.Version
	}

	var place, remove *progressBar
	var counter *byteCounter
	placed, removed := 0, 0
	closeBars := func() {
		if place != nil {
			if counter != nil {
				place.doneAt(counter.cur)
			} else {
				place.doneAt(int64(placed))
			}
			place = nil
		}
		if remove != nil {
			remove.doneAt(int64(removed))
			remove = nil
		}
	}
	defer closeBars()

	names := make(spellingCache)
	for si := 0; si < len(plan.Steps); si++ {
		step := plan.Steps[si]
		if _, writing := step.(*WriteStep); !writing {
			clear(names)
		}
		if err := ctx.Err(); err != nil {
			return nil, err
		}
		switch s := step.(type) {
		case *ScriptStep:
			closeBars()
			if len(s.Commands) > 0 {
				if err := tx.Begin(); err != nil {
					return nil, err
				}
				owners.hooksRan = true
			}
			if err := in.runScripts(ctx, pkg, plan.Name, s.Stage, s.Commands, plan.Root); err != nil {
				return nil, err
			}

		case *WriteStep:
			if place == nil {
				place, counter = in.openPlaceBar(pkg, plan)
			}
			if batch := in.batchOf(plan, plan.Steps[si:], owners, names); batch != nil {
				var count func(int64)
				if counter != nil {
					counter.startFile(s.Target)
					count = counter.add
				} else {
					place.update(int64(placed), s.Target)
				}
				if i, err := writeBatch(ctx, tx, batch, count); err != nil {
					if isCancel(err) {
						return nil, err
					}
					return nil, &Error{Msg: fmt.Sprintf("Cannot install %s: the package manager cannot write '%s'.",
						plan.Name, batch[i].target), Err: err}
				}
				for _, b := range batch {
					names.written(plan.Root, b.target)
					placed++
					if b.step.Unowned {
						continue
					}
					owners.Add(b.target, plan.Name)
					if !ownedSet[pathKey(b.target)] {
						ownedSet[pathKey(b.target)] = true
						owned = append(owned, b.target)
					}
				}
				si += len(batch) - 1
				continue
			}
			target := s.Target
			if !isAbsoluteSlash(target) {
				var ok bool
				target, ok = in.resolveName(plan.Root, s.Target, names)
				if !ok {
					return nil, &Error{Msg: fmt.Sprintf("Cannot install %s: the package manager cannot tell which file '%s'"+
						" names, as it cannot read the long name of a short name in it, so it does not"+
						" write it.", plan.Name, s.Target)}
				}
				if IsMetaPath(target) {
					return nil, &Error{Msg: fmt.Sprintf("Cannot install %s: it writes '%s', inside %s, which"+
						" is reserved for the package manager. Report this to the author of the package.", plan.Name, target,
						pkgmodel.MetaDir), Code: liperr.CodeFileConflict}
				}
			} else if isMetaFullPath(plan.Root, fullPath(plan.Root, target)) {
				return nil, &Error{Msg: fmt.Sprintf("Cannot install %s: it writes '%s', inside %s, which"+
					" is reserved for the package manager.", plan.Name, target, pkgmodel.MetaDir),
					Code: liperr.CodeFileConflict}
			}
			overridden := ""
			if owner, ok := owners.OwnerOf(target); ok && !s.Unowned && !ref.NamesEqual(owner, plan.Name) {
				if !plan.OverridableOwners[ref.Fold(owner)] {
					return nil, &Error{Msg: fmt.Sprintf("Cannot install %s: it writes '%s', which belongs to"+
						" %s. Uninstall one of the packages first, or ask the authors of the packages to"+
						" resolve the conflict.", plan.Name, target, owner), Code: liperr.CodeFileConflict}
				}
				overridden = owner
			}

			var count func(int64)
			if counter != nil {
				counter.startFile(s.Target)
				count = counter.add
			} else {
				place.update(int64(placed), s.Target)
			}

			// An existing file matching preserve or SkipIfExists is kept unless
			// this write overrides a file of another package.
			full := fullPath(plan.Root, target)
			if overridden == "" && (s.SkipIfExists || matchesAny(s.Preserve, target)) && fileExists(full) {
				placed++
				continue
			}

			if overridden != "" && fileExists(full) {
				saved, err := saveOverrideBackup(plan.Root, target, full, overridden)
				if err != nil {
					return nil, &Error{Msg: fmt.Sprintf("Cannot install %s: the package manager cannot save a"+
						" copy of '%s', which it overrides.", plan.Name, target), Err: err}
				}
				kept := overrides[:0]
				for _, o := range overrides {
					if pathKey(o.Path) != pathKey(target) {
						kept = append(kept, o)
					}
				}
				overrides = append(kept, saved)
				in.info(fmt.Sprintf("%s overrides %s of %s.", plan.Name, target, overridden))
			}

			if err := writeFile(ctx, tx, s, full, count); err != nil {
				if isCancel(err) {
					return nil, err
				}
				return nil, &Error{Msg: fmt.Sprintf("Cannot install %s: the package manager cannot write '%s'.",
					plan.Name, target), Err: err}
			}
			if !isAbsoluteSlash(target) {
				names.written(plan.Root, target)
			}
			placed++
			if s.Unowned {
				continue
			}
			owners.Add(target, plan.Name)
			if !ownedSet[pathKey(target)] {
				ownedSet[pathKey(target)] = true
				owned = append(owned, target)
			}

		case *RestoreFileStep:
			if remove == nil {
				remove = in.openRemoveBar(pkg, plan)
			}
			remove.update(int64(removed), s.Target)
			if !in.ownedByAnother(plan, owners, s.FullPath) {
				if err := restoreOverride(tx, plan.Root, s); err != nil {
					if isCancel(err) || errors.Is(err, txn.ErrBug) {
						return nil, err
					}
					return nil, &Error{Msg: fmt.Sprintf("Cannot uninstall %s: the package manager cannot restore '%s'.",
						plan.Name, s.Target), Err: err}
				}
				owners.ReleasePath(s.Target, plan.Name)
			}
			removed++

		case *DeleteFileStep:
			if remove == nil {
				remove = in.openRemoveBar(pkg, plan)
			}
			remove.update(int64(removed), show(plan.Root, s.FullPath))
			if !in.ownedByAnother(plan, owners, s.FullPath) && fileExists(s.FullPath) {
				if err := tx.DeleteFile(s.FullPath); err != nil {
					if errors.Is(err, txn.ErrBug) {
						return nil, err
					}
					return nil, &Error{Msg: fmt.Sprintf("Cannot uninstall %s: the package manager cannot delete '%s'.",
						plan.Name, show(plan.Root, s.FullPath)), Err: err}
				}
			}
			removed++

		case *DeleteDirectoryStep:
			if remove == nil {
				remove = in.openRemoveBar(pkg, plan)
			}
			remove.update(int64(removed), show(plan.Root, s.FullPath))
			if err := tx.DeleteDirectoryOnCommit(s.FullPath); err != nil {
				if errors.Is(err, txn.ErrBug) {
					return nil, err
				}
				return nil, &Error{Msg: fmt.Sprintf("Cannot uninstall %s: the package manager cannot record that it deletes"+
					" the directory '%s'.", plan.Name, show(plan.Root, s.FullPath)), Err: err}
			}
			removed++

		case *DeleteMatchesStep:
			if !owners.hooksRan {
				continue
			}
			if err := in.deleteMatches(ctx, plan, s, tx, owners); err != nil {
				return nil, err
			}

		default:
			return nil, fmt.Errorf("The package manager planned a step it does not know (%T). This is a bug in %s.", step, in.appName())
		}
	}
	return &ApplyResult{OwnedFiles: owned, Overrides: overrides}, nil
}

// WriteFinalizedFiles writes the journaled FileWrite outputs returned by
// host.AssetHandler.FinalizeAssets through the active transaction.
func (in *Installer) WriteFinalizedFiles(tx *txn.Transaction, root string, writes []host.FileWrite) error {
	absRoot, err := filepath.Abs(root)
	if err != nil {
		return err
	}
	for _, fw := range writes {
		p := strings.ReplaceAll(fw.Path, `\`, "/")
		var full string
		if isAbsoluteSlash(p) {
			cleaned, ok := in.cleanAbsoluteTarget(absRoot, p)
			if !ok {
				return &Error{
					Msg:  fmt.Sprintf("Cannot write finalized asset file '%s': invalid path.", fw.Path),
					Code: liperr.CodeFileConflict,
				}
			}
			full = fullPath(absRoot, cleaned)
		} else {
			if !isSafeRelativePath(p) || in.aliasesOnWindows(p) || IsMetaPath(p) {
				return &Error{
					Msg:  fmt.Sprintf("Cannot write finalized asset file '%s': invalid path.", fw.Path),
					Code: liperr.CodeFileConflict,
				}
			}
			long, ok := in.longName(absRoot, p)
			if !ok || IsMetaPath(long) {
				return &Error{
					Msg:  fmt.Sprintf("Cannot write finalized asset file '%s': invalid path.", fw.Path),
					Code: liperr.CodeFileConflict,
				}
			}
			full = fullPath(absRoot, long)
			if !isInside(absRoot, full) {
				return &Error{
					Msg:  fmt.Sprintf("Cannot write finalized asset file '%s': outside workspace.", fw.Path),
					Code: liperr.CodeFileConflict,
				}
			}
		}
		tx.Reserve(full)
		if err := tx.WriteFile(full, bytes.NewReader(fw.Content)); err != nil {
			if isCancel(err) || errors.Is(err, txn.ErrBug) {
				return err
			}
			return &Error{Msg: fmt.Sprintf("Cannot write finalized asset file '%s'.", fw.Path), Err: err}
		}
	}
	return nil
}

// deleteMatches deletes what uninstallation steps 2-4 match when it runs
// (protocol/lip-workspace.7.scd, "Atomicity" rule 4), beyond what the plan already
// deleted.
func (in *Installer) deleteMatches(ctx context.Context, plan *Plan, step *DeleteMatchesStep,
	tx *txn.Transaction, owners *FileOwners) error {
	now := NewView()
	files := append([]string(nil), step.OwnedFiles...)
	var directories []string
	for _, glob := range step.Purge {
		matches, err := in.enumerateMatches(ctx, plan.Root, glob, now)
		if err != nil {
			return err
		}
		for _, m := range matches {
			if m.isDirectory {
				if !in.isProtectedDir(m.path) {
					directories = append(directories, m.path)
				}
			} else {
				files = append(files, m.path)
			}
		}
	}

	var deleted []string
	distinct := map[string]bool{}
	for _, file := range files {
		if distinct[pathKey(file)] {
			continue
		}
		distinct[pathKey(file)] = true
		full := fullPath(plan.Root, file)
		if !fileExists(full) || in.ownedByAnother(plan, owners, full) {
			continue
		}
		if err := tx.DeleteFile(full); err != nil {
			if errors.Is(err, txn.ErrBug) {
				return err
			}
			return &Error{Msg: fmt.Sprintf("Cannot uninstall %s: the package manager cannot delete '%s'.",
				plan.Name, show(plan.Root, full)), Err: err}
		}
		deleted = append(deleted, file)
	}

	scheduled := map[string]bool{}
	schedule := func(full string) error {
		if scheduled[pathKey(full)] {
			return nil
		}
		scheduled[pathKey(full)] = true
		if !dirExists(full) {
			return nil
		}
		if err := tx.DeleteDirectoryOnCommit(full); err != nil {
			if errors.Is(err, txn.ErrBug) {
				return err
			}
			return &Error{Msg: fmt.Sprintf("Cannot uninstall %s: the package manager cannot record that it deletes the"+
				" directory '%s'.", plan.Name, show(plan.Root, full)), Err: err}
		}
		return nil
	}
	for _, d := range directories {
		if err := schedule(fullPath(plan.Root, d)); err != nil {
			return err
		}
	}
	walked := map[string]bool{}
	for _, path := range append(deleted, directories...) {
		full := fullPath(plan.Root, path)
		for dir, ok := parentDir(full); ok && isInside(plan.Root, dir); dir, ok = parentDir(dir) {
			if walked[pathKey(dir)] {
				break
			}
			walked[pathKey(dir)] = true
			if in.isProtectedDir(relativePath(plan.Root, dir)) {
				break
			}
			if err := schedule(dir); err != nil {
				return err
			}
		}
	}
	return nil
}

// ownedByAnother reports whether a package other than the one of the plan owns
// the file now.
func (in *Installer) ownedByAnother(plan *Plan, owners *FileOwners, full string) bool {
	owner, ok := owners.OwnerOf(relativePath(plan.Root, full))
	return ok && !ref.NamesEqual(owner, plan.Name)
}

// writeFile writes the file of a write step through the transaction, counting
// the bytes read from the source.
func writeFile(ctx context.Context, tx *txn.Transaction, s *WriteStep, full string, count func(int64)) error {
	if s.Source != nil {
		r, err := s.Source.Open(s.Key)
		if err != nil {
			return err
		}
		defer r.Close()
		return tx.WriteFile(full, &countingReader{ctx: ctx, r: r, add: count})
	}
	if s.Reader != nil {
		r, err := hoststream.Open(ctx, s.Reader, s.Key)
		if err != nil {
			return err
		}
		defer r.Close()
		return tx.WriteFile(full, &countingReader{ctx: ctx, r: r, add: count})
	}
	return tx.WriteFile(full, &countingReader{ctx: ctx, r: bytes.NewReader(s.Bytes), add: count})
}

// openPlaceBar opens the StagePlace bar of the writes of a plan.
func (in *Installer) openPlaceBar(pkg string, plan *Plan) (*progressBar, *byteCounter) {
	var total int64
	files := 0
	sized := true
	for _, step := range plan.Steps {
		if w, ok := step.(*WriteStep); ok {
			files++
			switch {
			case w.Source != nil:
				n, ok := w.Source.Size(w.Key)
				if !ok || n < 0 {
					sized = false
				}
				total += n
			case w.Reader != nil:
				sized = false
			default:
				total += int64(len(w.Bytes))
			}
		}
	}
	if sized && total > 0 {
		bar := in.newBar(pkg, report.StagePlace, report.UnitBytes, "Placing files", total)
		return bar, newByteCounter(bar, total)
	}
	return in.newBar(pkg, report.StagePlace, report.UnitFiles, "Placing files", int64(files)), nil
}

// openRemoveBar opens the StageRemove bar of the deletions of a plan.
func (in *Installer) openRemoveBar(pkg string, plan *Plan) *progressBar {
	n := 0
	for _, step := range plan.Steps {
		switch step.(type) {
		case *DeleteFileStep, *DeleteDirectoryStep:
			n++
		}
	}
	return in.newBar(pkg, report.StageRemove, report.UnitFiles, "Removing files", int64(n))
}

func (in *Installer) appName() string {
	if s := strings.TrimSpace(in.AppName); s != "" {
		return s
	}
	return "lip"
}

// runScripts runs the commands of a hook in turn in the workspace root.
func (in *Installer) runScripts(ctx context.Context, pkg, name, stage string, commands []string, root string) error {
	rep := orNop(in.Reporter)
	bar := in.newBar(pkg, report.StageScripts, report.UnitCommands,
		fmt.Sprintf("Running %s scripts", stage), int64(len(commands)))
	finished := 0
	defer func() { bar.doneAt(int64(finished)) }()
	for i, command := range commands {
		bar.update(int64(i), command)
		err := in.runCommand(ctx, root, command, rep)
		if err != nil {
			if ctxErr := ctx.Err(); ctxErr != nil && isCancel(err) {
				return ctxErr
			}
			return &Error{Msg: fmt.Sprintf("In the %s hook of %s, the command '%s' failed. The package manager undoes"+
				" the file changes of this operation, but not what hook commands changed.",
				stage, name, command), Err: err, Code: liperr.CodeHookFailed}
		}
		finished = i + 1
	}
	return nil
}

// runCommand runs one hook command through the host's CommandRunner.
func (in *Installer) runCommand(ctx context.Context, dir, command string, output host.Reporter) error {
	if err := ctx.Err(); err != nil {
		return err
	}
	if in.Runner == nil {
		return &CommandFailedError{Msg: fmt.Sprintf("%s gave the package manager no way to run hook commands.",
			in.appName()), Command: command, Dir: dir}
	}
	code, err := in.Runner.Run(ctx, dir, command, nil, output)
	if ctxErr := ctx.Err(); ctxErr != nil && (err != nil || code != 0) {
		return ctxErr
	}
	if err != nil {
		return &CommandFailedError{Msg: "Could not run the command.", Command: command, Dir: dir, Err: err}
	}
	if code != 0 {
		return &CommandFailedError{Msg: fmt.Sprintf("The command exited with code %d. Its output is shown above"+
			" and in the trace of the full report.", code), Command: command, Dir: dir, ExitCode: &code}
	}
	return nil
}
