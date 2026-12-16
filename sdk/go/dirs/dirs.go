// Package dirs holds where the package manager keeps its files outside the
// workspaces: its download cache. The host computes the directories; the SDK
// computes none (host.Environment).
package dirs

import (
	"errors"
	"strings"

	"github.com/LiteLDev/lip/sdk/go/host"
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
func CacheDir() string {
	return strings.TrimSpace(host.Env().CacheDir())
}
