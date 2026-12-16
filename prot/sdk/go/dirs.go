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
// workspaces: its download cache. The host computes the directories; the SDK
// computes none (host.Environment).
package dirs // import "github.com/LiteLDev/lip/sdk/go/dirs"

import (
	"errors"
)

// PackagesDirName is the name of the package cache directory that an
// application keeps below its own cache directory (LeviLauncher's
// <cache>/Packages), which its Environment then gives as CacheDir.
const PackagesDirName = "Packages"

// ErrNoCacheDir is the failure of an operation that needs the cache
// directory when CacheDir is "".
var ErrNoCacheDir = errors.New("the cache directory is not known: the host gives none")

// CacheDir is the package cache (downloaded archives and git objects), data
// that can be deleted without losing anything: the cache directory of the
// Environment of the host (host.Env().CacheDir(); lip's is the one of
// prot/lip-userspace.7.scd, "Directories"), trimmed.
//
// When the host gives none, CacheDir is "": there is no cache, and a caller
// that needs one fails with ErrNoCacheDir. The system temporary directory is
// never used instead (prot/lip-userspace.7.scd).
func CacheDir() string { panic("stub") }
