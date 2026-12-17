package dirs

import (
	"path/filepath"
	"testing"

	"github.com/LiteLDev/lip/sdk/go/internal/hosttest"
)

func TestCacheDirIsTheHosts(t *testing.T) {
	if got := CacheDir(); got != "" {
		t.Fatalf("CacheDir() without a host = %q, want \"\"", got)
	}
	custom := filepath.Join(t.TempDir(), PackagesDirName)
	hosttest.Set(t, &hosttest.Env{Cache: " " + custom + " "})
	if got := CacheDir(); got != custom {
		t.Fatalf("CacheDir() = %q, want %q", got, custom)
	}
	hosttest.Set(t, &hosttest.Env{Cache: " "})
	if got := CacheDir(); got != "" {
		t.Fatalf("CacheDir() with a blank one = %q, want \"\"", got)
	}
}
