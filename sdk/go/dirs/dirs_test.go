package dirs

import (
	"errors"
	"os"
	"path/filepath"
	"runtime"
	"testing"
)

func TestCacheDirOverride(t *testing.T) {
	t.Cleanup(func() { SetCacheDirProvider(nil) })
	SetCacheDirProvider(nil)
	if got, want := CacheDir(), defaultCacheDir(runtime.GOOS, getenvOS, homeOS); want != "" && got != want {
		t.Fatalf("CacheDir() = %q, want %q", got, want)
	}
	custom := filepath.Join(t.TempDir(), "custom-cache")
	SetCacheDirProvider(func() string { return custom })
	if got := CacheDir(); got != custom {
		t.Fatalf("CacheDir() with provider = %q, want %q", got, custom)
	}
	SetCacheDirProvider(func() string { return " " })
	if got, want := CacheDir(), defaultCacheDir(runtime.GOOS, getenvOS, homeOS); want != "" && got != want {
		t.Fatalf("CacheDir() with a blank provider = %q, want the default %q", got, want)
	}
}

func TestCacheDirIsLipsCacheDirectory(t *testing.T) {
	// prot/lip-userspace.7.scd, "Directories": %LOCALAPPDATA%\lip\Cache on
	// Windows, $XDG_CACHE_HOME/lip elsewhere (macOS included), with the XDG
	// default $HOME/.cache; no "Packages" level.
	env := func(vars map[string]string) func(string) string {
		return func(k string) string { return vars[k] }
	}
	home := func() (string, error) { return "/home/u", nil }
	noHome := func() (string, error) { return "", errors.New("no home") }
	cases := []struct {
		goos string
		vars map[string]string
		home func() (string, error)
		want string
	}{
		{"windows", map[string]string{"LOCALAPPDATA": `C:\Users\u\AppData\Local`, "XDG_CACHE_HOME": "/x"}, home,
			filepath.Join(`C:\Users\u\AppData\Local`, "lip", "Cache")},
		{"windows", nil, home, ""},
		{"linux", map[string]string{"XDG_CACHE_HOME": "/xdg/cache", "LOCALAPPDATA": "/l"}, home,
			filepath.Join("/xdg/cache", "lip")},
		{"darwin", map[string]string{"XDG_CACHE_HOME": "/xdg/cache"}, home, filepath.Join("/xdg/cache", "lip")},
		{"darwin", nil, home, filepath.Join("/home/u", ".cache", "lip")},
		{"linux", map[string]string{"XDG_CACHE_HOME": ""}, home, filepath.Join("/home/u", ".cache", "lip")},
		{"linux", map[string]string{"XDG_CACHE_HOME": "relative/cache"}, home, filepath.Join("/home/u", ".cache", "lip")},
		{"linux", nil, noHome, ""},
		{"linux", map[string]string{"XDG_CACHE_HOME": "/xdg"}, noHome, filepath.Join("/xdg", "lip")},
	}
	for _, c := range cases {
		if got := defaultCacheDir(c.goos, env(c.vars), c.home); got != c.want {
			t.Errorf("%s %v: defaultCacheDir = %q, want %q", c.goos, c.vars, got, c.want)
		}
	}
}

func TestCacheDirReadsTheEnvironment(t *testing.T) {
	t.Cleanup(func() { SetCacheDirProvider(nil) })
	SetCacheDirProvider(nil)
	dir := t.TempDir()
	if runtime.GOOS == "windows" {
		t.Setenv("LOCALAPPDATA", dir)
		if got, want := CacheDir(), filepath.Join(dir, "lip", "Cache"); got != want {
			t.Fatalf("CacheDir() = %q, want %q", got, want)
		}
		return
	}
	t.Setenv("XDG_CACHE_HOME", dir)
	if got, want := CacheDir(), filepath.Join(dir, "lip"); got != want {
		t.Fatalf("CacheDir() = %q, want %q", got, want)
	}
}

var (
	getenvOS = os.Getenv
	homeOS   = os.UserHomeDir
)

func TestCacheDirUnknownIsEmpty(t *testing.T) {
	// prot/lip-userspace.7.scd: never the system temporary directory.
	t.Cleanup(func() { SetCacheDirProvider(nil) })
	SetCacheDirProvider(nil)
	if runtime.GOOS == "windows" {
		t.Setenv("LOCALAPPDATA", "")
	} else {
		t.Setenv("XDG_CACHE_HOME", "")
		t.Setenv("HOME", "")
	}
	if got := CacheDir(); got != "" {
		t.Fatalf("CacheDir() = %q, want \"\"", got)
	}
}
