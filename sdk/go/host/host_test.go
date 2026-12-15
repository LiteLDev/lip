package host

import "testing"

func TestAppName(t *testing.T) {
	t.Cleanup(func() { SetAppName("") })
	if got := AppName(); got != DefaultAppName {
		t.Fatalf("AppName() = %q, want %q", got, DefaultAppName)
	}
	SetAppName("LeviLauncher")
	if got := AppName(); got != "LeviLauncher" {
		t.Fatalf("AppName() = %q, want %q", got, "LeviLauncher")
	}
	SetAppName("  ")
	if got := AppName(); got != DefaultAppName {
		t.Fatalf("AppName() after SetAppName(blank) = %q, want %q", got, DefaultAppName)
	}
}
