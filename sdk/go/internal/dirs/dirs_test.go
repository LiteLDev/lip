package dirs

import (
	"path/filepath"
	"testing"

	"github.com/LiteLDev/lip/sdk/go/internal/host"
)

func TestCacheDirIsTheHosts(t *testing.T) {
	if got := CacheDir(host.Environment{}); got != "" {
		t.Fatalf("CacheDir(host.Environment{}) = %q, want \"\"", got)
	}
	custom := filepath.Join(t.TempDir(), PackagesDirName)
	if got := CacheDir(host.Environment{CacheDir: " " + custom + " "}); got != custom {
		t.Fatalf("CacheDir = %q, want %q", got, custom)
	}
	if got := CacheDir(host.Environment{CacheDir: " "}); got != "" {
		t.Fatalf("CacheDir(blank) = %q, want \"\"", got)
	}
}
