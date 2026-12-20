package install

import (
	"context"
	"errors"
	"path/filepath"
	"runtime"
	"strings"

	"github.com/LiteLDev/lip/sdk/go/internal/pkgmodel"
)

// Error reports that installing or uninstalling a package failed
// (protocol/lip-workspace.7.scd, "Installing and uninstalling"). Error() is the
// user-facing message; the cause, if any, is reachable through errors.Unwrap. A
// failure detected while planning leaves the workspace untouched.
type Error struct {
	Msg string
	Err error
	// Code is the error code of the failure (lip.Code*), "" when the cause
	// tells it (engine.CodeOf).
	Code string
}

func (e *Error) Error() string { return e.Msg }
func (e *Error) Unwrap() error { return e.Err }

// HostError wraps an error returned directly by a host interface (such as
// host.AssetHandler) so engine.toLipError preserves it untouched.
type HostError struct {
	Err error
}

func (e *HostError) Error() string { return e.Err.Error() }
func (e *HostError) Unwrap() error { return e.Err }

// isCancel reports whether err is a cancellation, which is
// never wrapped in an *Error.
func isCancel(err error) bool {
	return errors.Is(err, context.Canceled) || errors.Is(err, context.DeadlineExceeded)
}

var onWindows = runtime.GOOS == "windows"

// pathKey is a path as WorkspaceLayout.PathComparer compares it: ignoring
// case on Windows, ordinal elsewhere (as txn compares paths).
func pathKey(p string) string {
	if onWindows {
		return strings.ToUpper(p)
	}
	return p
}

func pathsEqual(a, b string) bool { return pathKey(a) == pathKey(b) }

func hasPathPrefix(p, prefix string) bool {
	return len(p) >= len(prefix) && pathsEqual(p[:len(prefix)], prefix)
}

// normalizedProtectedDirs returns the configured ProtectedDirs normalized to
// '/'-separated relative paths without leading or trailing '/'.
func (in *Installer) normalizedProtectedDirs() []string {
	if in == nil || len(in.ProtectedDirs) == 0 {
		return nil
	}
	out := make([]string, 0, len(in.ProtectedDirs))
	for _, d := range in.ProtectedDirs {
		d = strings.Trim(strings.ReplaceAll(d, `\`, "/"), "/")
		if d != "" && d != "." && !strings.Contains(d, "..") {
			out = append(out, d)
		}
	}
	return out
}

// isProtectedDir reports whether a workspace-relative path equals one of
// EngineOptions.ProtectedDirs.
func (in *Installer) isProtectedDir(path string) bool {
	trimmed := strings.TrimRight(path, "/")
	if trimmed == "" {
		return false
	}
	for _, d := range in.normalizedProtectedDirs() {
		if pathsEqual(trimmed, d) {
			return true
		}
	}
	return false
}

// protectedMinSegments returns the minimum segment depth required for a glob
// to match a path below a protected directory (so matching the protected
// directory itself never cascades to its children), or 0 if path is not below
// any protected directory.
func (in *Installer) protectedMinSegments(path string) int {
	minSeg := 0
	for _, d := range in.normalizedProtectedDirs() {
		if hasPathPrefix(path, d+"/") {
			segs := strings.Count(d, "/") + 2
			if segs > minSeg {
				minSeg = segs
			}
		}
	}
	return minSeg
}

// IsMetaPath reports whether a workspace-relative path is .lip or below it,
// where the package engine keeps its own files: packages never write
// there, and purge never matches it.
func IsMetaPath(path string) bool {
	return pathsEqual(strings.TrimRight(path, "/"), pkgmodel.MetaDir) ||
		hasPathPrefix(path, pkgmodel.MetaDir+"/")
}

// isMetaFullPath reports whether an absolute path targets <root>/.lip or
// anything below it.
func isMetaFullPath(root, full string) bool {
	rel, err := filepath.Rel(root, full)
	if err != nil || rel == ".." || strings.HasPrefix(rel, ".."+string(filepath.Separator)) || filepath.IsAbs(rel) {
		return false
	}
	return IsMetaPath(filepath.ToSlash(rel))
}

// fullPath is McmodInstaller.ToFullPath: the absolute path of a
// workspace-relative path ("" or "/"-only is the root), or an already-absolute
// path cleaned for OS use.
func fullPath(root, relative string) string {
	relative = strings.TrimRight(relative, "/")
	if relative == "" {
		return root
	}
	if isAbsoluteSlash(relative) {
		return filepath.Clean(filepath.FromSlash(relative))
	}
	p := filepath.Join(root, filepath.FromSlash(relative))
	if abs, err := filepath.Abs(p); err == nil {
		return abs
	}
	return p
}

// trimEndingSeparator is Path.TrimEndingDirectorySeparator.
func trimEndingSeparator(p string) string {
	if len(p) > 1 && isSeparator(p[len(p)-1]) && len(p) > len(filepath.VolumeName(p))+1 {
		return p[:len(p)-1]
	}
	return p
}

func isSeparator(c byte) bool { return c == '/' || c == filepath.Separator }

// isInside is whether path is strictly below directory. A root, such as
// "C:\" or "/", already ends with a separator.
func isInside(directory, path string) bool {
	prefix := trimEndingSeparator(directory)
	if prefix == "" || !isSeparator(prefix[len(prefix)-1]) {
		prefix += string(filepath.Separator)
	}
	return len(path) > len(prefix) && hasPathPrefix(path, prefix)
}

// parentDir is Path.GetDirectoryName of a full path; false at a root.
func parentDir(p string) (string, bool) {
	d := filepath.Dir(p)
	if d == p || d == "." || d == "" {
		return "", false
	}
	return d, true
}

// relativePath is Path.GetRelativePath(root, path), '/'-separated; a path
// outside the workspace is returned as its absolute '/'-separated path.
func relativePath(root, path string) string {
	rel, err := filepath.Rel(root, path)
	if err != nil || rel == ".." || strings.HasPrefix(rel, ".."+string(filepath.Separator)) {
		return filepath.ToSlash(path)
	}
	return strings.ReplaceAll(rel, string(filepath.Separator), "/")
}

// isAbsoluteSlash reports whether a '/'-separated path is absolute.
func isAbsoluteSlash(p string) bool {
	return p != "" && filepath.IsAbs(filepath.FromSlash(p))
}

// cleanAbsoluteTarget validates and normalizes an absolute path returned by a
// host AssetHandler, rejecting ".." segments, invalid Windows segments, or
// paths targeting <root>/.lip.
func (in *Installer) cleanAbsoluteTarget(root, target string) (string, bool) {
	if !isAbsoluteSlash(target) || strings.Contains(target, `\`) {
		return "", false
	}
	for _, s := range strings.Split(target, "/") {
		if s == ".." {
			return "", false
		}
	}
	cleaned := filepath.Clean(filepath.FromSlash(target))
	if isMetaFullPath(root, cleaned) {
		return "", false
	}
	slash := filepath.ToSlash(cleaned)
	// Check Windows-invalid segments on the path part after volume/root.
	checkPart := slash
	if vol := filepath.ToSlash(filepath.VolumeName(cleaned)); vol != "" {
		checkPart = strings.TrimPrefix(checkPart, vol)
	}
	checkPart = strings.TrimLeft(checkPart, "/")
	if checkPart != "" && in.aliasesOnWindows(checkPart) {
		return "", false
	}
	return slash, true
}

// show is WorkspaceErrors.Show: a path relative to the workspace root and
// '/'-separated when it is in the workspace, else as it is.
func show(root, path string) string {
	rel, err := filepath.Rel(root, path)
	if err != nil || rel == ".." || strings.HasPrefix(rel, ".."+string(filepath.Separator)) ||
		filepath.IsAbs(rel) || filepath.VolumeName(rel) != "" {
		return path
	}
	return strings.ReplaceAll(rel, `\`, "/")
}

// normalizeRelative is McmodInstaller.NormalizeRelative: a recorded path,
// "a/./b" being "a/b" as when it was recorded, '\' read as '/'.
func normalizeRelative(path string) string {
	segments := strings.Split(strings.ReplaceAll(path, `\`, "/"), "/")
	kept := segments[:0]
	for _, s := range segments {
		if s != "." {
			kept = append(kept, s)
		}
	}
	return strings.Join(kept, "/")
}

// isSafeRelativePath is McmodInstaller.IsSafeRelativePath: a non-empty
// '/'-separated relative path as lip.schema.toml #/definitions/path allows
// it: without empty or ".." segments, backslashes, or a leading ASCII letter
// and ':'.
func isSafeRelativePath(path string) bool {
	if path == "" || strings.Contains(path, `\`) || startsWithDrive(path) {
		return false
	}
	for _, s := range strings.Split(path, "/") {
		if s == "" || s == ".." {
			return false
		}
	}
	return true
}

// startsWithDrive reports whether a path starts with an ASCII letter and
// ':', a drive on Windows.
func startsWithDrive(path string) bool {
	return len(path) >= 2 && ((path[0] >= 'a' && path[0] <= 'z') || (path[0] >= 'A' && path[0] <= 'Z')) &&
		path[1] == ':'
}

// aliasesOnWindows reports whether, on Windows or for a Windows platform
// (Installer.WindowsNames), a '/'-separated path has a name that ends with
// '.' or a space, or contains ':': Windows drops trailing dots and spaces,
// which would alias another path, and takes ':' for an alternate data
// stream. Elsewhere it is false.
func (in *Installer) aliasesOnWindows(path string) bool {
	if !onWindows && !in.WindowsNames {
		return false
	}
	for _, s := range strings.Split(strings.TrimRight(path, "/"), "/") {
		if strings.HasSuffix(s, ".") || strings.HasSuffix(s, " ") || strings.Contains(s, ":") {
			return true
		}
	}
	return false
}
