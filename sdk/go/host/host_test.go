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

type namedEnv struct{ none }

func (namedEnv) AppName() string   { return "Launcher" }
func (namedEnv) UserAgent() string { return "Launcher/2" }
func (namedEnv) Platform() string  { return "linux-x64" }

func TestEnvironment(t *testing.T) {
	t.Cleanup(func() { SetEnvironment(nil); SetAppName("") })
	if Env() == nil || UserAgent() != DefaultUserAgent || Platform() != DefaultPlatform {
		t.Fatalf("default: UserAgent %q, Platform %q", UserAgent(), Platform())
	}
	t.Setenv("LIP_HOST_TEST", "x")
	if v, ok := Env().Getenv("LIP_HOST_TEST"); !ok || v != "x" {
		t.Fatalf("the default Environment does not read the environment: %q", v)
	}
	if Env().CacheDir() != "" || Env().ConfigDir() != "" || Env().TimeZone() != "" || Env().Locales() != nil {
		t.Fatal("the default Environment computes a directory, a time zone or locales")
	}
	SetEnvironment(namedEnv{})
	if AppName() != "Launcher" || UserAgent() != "Launcher/2" || Platform() != "linux-x64" {
		t.Fatalf("AppName %q, UserAgent %q, Platform %q", AppName(), UserAgent(), Platform())
	}
	SetAppName("Other")
	if AppName() != "Other" {
		t.Fatalf("SetAppName does not win over the Environment: %q", AppName())
	}
}
