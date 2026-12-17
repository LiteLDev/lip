package dirs

import (
	"path/filepath"
	"testing"

	"github.com/LiteLDev/lip/sdk/go/internal/hosttest"
)

func TestCacheDirIsTheHosts(t *testing.T) {
	if got := CacheDir(nil); got != "" {
		t.Fatalf("CacheDir(nil) = %q, want \"\"", got)
	}
	custom := filepath.Join(t.TempDir(), PackagesDirName)
	if got := CacheDir(&hosttest.Env{Cache: " " + custom + " "}); got != custom {
		t.Fatalf("CacheDir = %q, want %q", got, custom)
	}
	if got := CacheDir(&hosttest.Env{Cache: " "}); got != "" {
		t.Fatalf("CacheDir(blank) = %q, want \"\"", got)
	}
}
