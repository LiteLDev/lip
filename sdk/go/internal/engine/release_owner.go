package engine

import (
	"context"
	"runtime"
	"slices"
	"strings"

	"github.com/LiteLDev/lip/sdk/go/internal/install"
	"github.com/LiteLDev/lip/sdk/go/internal/liperr"
	"github.com/LiteLDev/lip/sdk/go/internal/pkgfile"
	"github.com/LiteLDev/lip/sdk/go/internal/pkgmodel"
	"github.com/LiteLDev/lip/sdk/go/internal/ref"
)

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

// normalizePathPrefix validates and normalizes pathPrefix per
// protocol/lip-sdk.3.scd, "Local package ownership": must be non-empty, relative,
// without "..", '\' or U+0000, and must not target ".lip". Returns the
// normalized prefix ending with "/".
func normalizePathPrefix(pathPrefix string) (string, bool) {
	if pathPrefix == "" || strings.ContainsAny(pathPrefix, "\\\x00") {
		return "", false
	}
	if strings.HasPrefix(pathPrefix, "/") {
		return "", false
	}
	// Reject Windows drive prefix like "C:..."
	if len(pathPrefix) >= 2 && ((pathPrefix[0] >= 'a' && pathPrefix[0] <= 'z') || (pathPrefix[0] >= 'A' && pathPrefix[0] <= 'Z')) && pathPrefix[1] == ':' {
		return "", false
	}
	trimmed := strings.TrimSuffix(pathPrefix, "/")
	if trimmed == "" {
		return "", false
	}
	segments := strings.Split(trimmed, "/")
	for _, s := range segments {
		if s == "" || s == "." || s == ".." {
			return "", false
		}
	}
	if asciiEqualFold(segments[0], pkgmodel.MetaDir) {
		return "", false
	}
	return trimmed + "/", true
}

// withoutLocalOwner returns a copy of lf without the single droppable local
// package owning files under prefix, lf itself when no package owns any file
// under prefix, or nil when files under prefix belong to more than one package
// or to an owner that may not be dropped (protocol/lip-sdk.3.scd, "Local package
// ownership").
func (e *Engine) withoutLocalOwner(lf *pkgmodel.LockFile, prefix string) *pkgmodel.LockFile {
	fold := runtime.GOOS == "windows" || isWindowsPlatform(lf.Platform)
	below := func(file string) bool {
		file = strings.ReplaceAll(file, `\`, "/")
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
	if !p.Explicit {
		return nil
	}
	if source, err := parseRecordedSource(p); err != nil || source.Kind != ref.KindFile {
		return nil
	}
	entry, err := lockedEntry(p, env)
	if err != nil || len(entry.Deps) != 0 || entry.Game != "" ||
		entry.Hooks.HasCommands() || len(entry.Preserve) != 0 || len(entry.Purge) != 0 {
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

// ReleaseLocalOwner drops the state record of a droppable locally-sourced
// package owning files under pathPrefix without touching workspace files
// (protocol/lip-sdk.3.scd, "Local package ownership").
func (e *Engine) ReleaseLocalOwner(ctx context.Context, pathPrefix string) (bool, error) {
	if ctx != nil {
		if err := ctx.Err(); err != nil {
			return false, &liperr.Error{Code: liperr.CodeTaskCancelled, Message: err.Error(), Err: err}
		}
	}
	prefix, ok := normalizePathPrefix(pathPrefix)
	if !ok {
		return false, nil
	}
	release, err := e.beginOperation(ctx, operation{})
	if err != nil {
		return false, toLipError(err)
	}
	defer release()

	lf, exists, err := pkgfile.LoadWorkspace(e.dir)
	if err != nil {
		return false, toLipError(err)
	}
	if !exists {
		env, err := e.determineEnvironment(nil)
		if err != nil {
			return false, toLipError(err)
		}
		lf, err = e.readToothLock(ctx, e.dir, env, nil, false)
		if err != nil {
			return false, toLipError(err)
		}
		if lf == nil {
			e.pruneLocal(nil)
			return true, nil
		}
	} else if lf.Side != e.host.Profile.Side || lf.Platform != e.host.Profile.Platform {
		return false, nil
	}

	next := e.withoutLocalOwner(lf, prefix)
	if next == nil {
		return false, nil
	}
	if next != lf {
		if err := pkgfile.SaveWorkspace(e.dir, next); err != nil {
			return false, toLipError(err)
		}
	}
	e.pruneLocal(next)
	return true, nil
}
