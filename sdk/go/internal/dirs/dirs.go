// Package dirs holds where the package manager keeps its files outside the
// workspaces: its download cache. The host computes the directories; the SDK
// computes none (host.Environment).
package dirs

import (
	"errors"

	"github.com/LiteLDev/lip/sdk/go/internal/host"
	"github.com/LiteLDev/lip/sdk/go/internal/hostenv"
)

// PackagesDirName is the name of the package cache directory that an
// application keeps below its own cache directory.
const PackagesDirName = "Packages"

// ErrNoCacheDir is the failure of an operation that needs the cache
// directory when CacheDir is "".
var ErrNoCacheDir = errors.New("the cache directory is not known: the host gives none")

// CacheDir returns the trimmed cache directory from env, or "".
func CacheDir(env host.Environment) string {
	return hostenv.CacheDir(env)
}
