// Package dirs holds where the package manager keeps its files outside the
// workspaces: its download cache.
package dirs

import (
	"os"
	"path/filepath"
	"runtime"
	"strings"
	"sync"
)

// PackagesDirName is the name of the package cache directory that an
// application keeps below its own cache directory (LeviLauncher's
// <cache>/Packages, set with SetCacheDirProvider). The default CacheDir does
// not use it.
const PackagesDirName = "Packages"

var (
	mu               sync.RWMutex
	cacheDirProvider func() string
)

// SetCacheDirProvider overrides CacheDir with fn (nil restores the default).
// An application sets this to place the package cache inside its own cache
// directory. It is process-wide: set it once at startup.
func SetCacheDirProvider(fn func() string) {
	mu.Lock()
	cacheDirProvider = fn
	mu.Unlock()
}

// CacheDir is the package cache (downloaded archives and git objects), data
// that can be deleted without losing anything. By default it is lip's cache
// directory (protocol/lip-userspace.md, "Directories"), shared with lip:
//
//   - on Windows, %LOCALAPPDATA%\lip\Cache;
//   - on other systems, macOS included, $XDG_CACHE_HOME/lip, where an
//     XDG_CACHE_HOME that is unset, empty or not an absolute path is
//     $HOME/.cache.
//
// Only when neither the variable nor the home directory is known does it
// fall back to <temporary directory>/lip, which the protocol does not define.
func CacheDir() string {
	mu.RLock()
	fn := cacheDirProvider
	mu.RUnlock()
	if fn != nil {
		if d := strings.TrimSpace(fn()); d != "" {
			return d
		}
	}
	if d := defaultCacheDir(runtime.GOOS, os.Getenv, os.UserHomeDir); d != "" {
		return d
	}
	return filepath.Join(os.TempDir(), "lip")
}

// defaultCacheDir is lip's cache directory on goos, or "" when it is not
// known.
func defaultCacheDir(goos string, getenv func(string) string, home func() (string, error)) string {
	if goos == "windows" {
		if local := getenv("LOCALAPPDATA"); local != "" {
			return filepath.Join(local, "lip", "Cache")
		}
		return ""
	}
	if xdg := getenv("XDG_CACHE_HOME"); xdg != "" && isAbs(xdg) {
		return filepath.Join(xdg, "lip")
	}
	h, err := home()
	if err != nil || h == "" {
		return ""
	}
	return filepath.Join(h, ".cache", "lip")
}

// isAbs is filepath.IsAbs for a path of a system other than Windows (an XDG
// variable): it starts with "/".
func isAbs(p string) bool { return strings.HasPrefix(p, "/") }
