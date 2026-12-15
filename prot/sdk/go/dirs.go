// The public API of the Go SDK of lip: this file is normative. It declares
// every exported identifier of this package that the SDK promises, with its
// exact signature; an identifier of the package that is not declared here is
// not part of the API. What the declarations do is defined by the other pages
// of prot/, which the doc comments name.
//
// This is an interface stub, not code: every function and method body is
// { panic("stub") }, struct types list only their exported fields, and this
// file is not part of any Go build (prot/ has no go.mod).

// Package dirs holds where the package manager keeps its files outside the
// workspaces: its download cache.
package dirs // import "github.com/LiteLDev/lip/sdk/go/dirs"

import (
	"errors"
)

// PackagesDirName is the name of the package cache directory that an
// application keeps below its own cache directory (LeviLauncher's
// <cache>/Packages, set with SetCacheDirProvider). The default CacheDir does
// not use it.
const PackagesDirName = "Packages"

// ErrNoCacheDir is the failure of an operation that needs the cache
// directory when CacheDir is "".
var ErrNoCacheDir = errors.New("the cache directory is not known: on Windows, set LOCALAPPDATA;" +
	" on other systems, set XDG_CACHE_HOME to an absolute path, or HOME")

// SetCacheDirProvider overrides CacheDir with fn (nil restores the default).
// An application sets this to place the package cache inside its own cache
// directory. It is process-wide: set it once at startup.
func SetCacheDirProvider(fn func() string) { panic("stub") }

// CacheDir is the package cache (downloaded archives and git objects), data
// that can be deleted without losing anything. By default it is lip's cache
// directory (prot/lip-userspace.7.scd, "Directories"), shared with lip:
//
//   - on Windows, %LOCALAPPDATA%\lip\Cache;
//   - on other systems, macOS included, $XDG_CACHE_HOME/lip, where an
//     XDG_CACHE_HOME that is unset, empty or not an absolute path is
//     $HOME/.cache.
//
// When it is not known (on Windows, LOCALAPPDATA is not set; elsewhere,
// neither XDG_CACHE_HOME nor the home directory is known), CacheDir is "":
// there is no cache, and a caller that needs one fails with ErrNoCacheDir.
// The system temporary directory is never used instead
// (prot/lip-userspace.7.scd).
func CacheDir() string { panic("stub") }
