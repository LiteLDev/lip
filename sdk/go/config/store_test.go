package config

import (
	"context"
	"net/url"
	"os"
	"path/filepath"
	"reflect"
	"testing"

	lip "github.com/LiteLDev/lip/sdk/go"
	"github.com/LiteLDev/lip/sdk/go/host"
	"github.com/LiteLDev/lip/sdk/go/internal/hosttest"
)

func strPtr(s string) *string { return &s }

func newTestStore(t *testing.T) (*ConfigStore, string, string) {
	t.Helper()
	cfgDir := filepath.Join(t.TempDir(), "config")
	wsDir := t.TempDir()
	h := host.Host{Environment: &hosttest.Env{Config: cfgDir}}
	return Open(h, &wsDir), cfgDir, wsDir
}

func readFile(t *testing.T, path string) string {
	t.Helper()
	b, err := os.ReadFile(path)
	if err != nil {
		t.Fatal(err)
	}
	return string(b)
}

func TestMissingFilesGiveTheDefaults(t *testing.T) {
	ctx := context.Background()
	s, cfgDir, _ := newTestStore(t)
	list, err := s.List(ctx, ScopeUser)
	if err != nil {
		t.Fatal(err)
	}
	want := []Setting{
		{Key: GithubProxy, Value: nil},
		{Key: Language, Value: nil},
		{Key: RunHooks, Value: strPtr("true")},
	}
	if !reflect.DeepEqual(list, want) {
		t.Fatalf("List = %+v, want %+v", list, want)
	}
	if v, err := s.Get(ctx, ScopeWorkspace, Restart); err != nil || v == nil || *v != "never" {
		t.Fatalf("Restart = %v, %v", v, err)
	}
	if _, err := os.Stat(cfgDir); !os.IsNotExist(err) {
		t.Fatalf("reading created config dir: %v", err)
	}
}

func TestSetAndDelete(t *testing.T) {
	ctx := context.Background()
	s, cfgDir, wsDir := newTestStore(t)
	if err := s.Set(ctx, ScopeUser, GithubProxy, "https://proxy.example/"); err != nil {
		t.Fatal(err)
	}
	if err := s.Set(ctx, ScopeUser, RunHooks, "false"); err != nil {
		t.Fatal(err)
	}
	if err := s.Set(ctx, ScopeUser, Language, "zh-Hans"); err != nil {
		t.Fatal(err)
	}
	path := filepath.Join(cfgDir, fileName)
	want := "format = 4\ngithub_proxy = \"https://proxy.example/\"\nlanguage = \"zh-Hans\"\nrun_hooks = false\n"
	if got := readFile(t, path); got != want {
		t.Fatalf("config.toml =\n%s\nwant\n%s", got, want)
	}
	if err := s.Set(ctx, ScopeUser, RunHooks, "true"); err != nil {
		t.Fatal(err)
	}
	if err := s.Delete(ctx, ScopeUser, Language); err != nil {
		t.Fatal(err)
	}
	if got := readFile(t, path); got != "format = 4\ngithub_proxy = \"https://proxy.example/\"\n" {
		t.Fatalf("config.toml =\n%s", got)
	}
	if err := s.Set(ctx, ScopeWorkspace, Restart, "on-failure"); err != nil {
		t.Fatal(err)
	}
	if v, err := s.Get(ctx, ScopeWorkspace, Restart); err != nil || v == nil || *v != "on-failure" {
		t.Fatalf("Restart = %v, %v", v, err)
	}
	if _, err := os.Stat(filepath.Join(wsDir, ".lip", fileName)); err != nil {
		t.Fatal(err)
	}
	if err := s.Set(ctx, ScopeUser, GithubProxy, "not a url"); lip.CodeOf(err) != lip.CodeInvalidGithubProxy {
		t.Fatalf("invalid github_proxy code = %q", lip.CodeOf(err))
	}
	if err := s.Set(ctx, ScopeUser, "unknown", "x"); lip.CodeOf(err) != lip.CodeInvalidArgument {
		t.Fatalf("unknown key code = %q", lip.CodeOf(err))
	}
}

func TestLiprcMigration(t *testing.T) {
	ctx := context.Background()
	s, cfgDir, _ := newTestStore(t)
	if err := os.MkdirAll(cfgDir, 0o755); err != nil {
		t.Fatal(err)
	}
	liprc := filepath.Join(cfgDir, liprcFileName)
	if err := os.WriteFile(liprc, []byte(`{"format_version": 3, "github_proxy": "https://p.example/"}`), 0o644); err != nil {
		t.Fatal(err)
	}
	v, err := s.Get(ctx, ScopeUser, GithubProxy)
	if err != nil || v == nil || *v != "https://p.example/" {
		t.Fatalf("Get after liprc migration = %v, %v", v, err)
	}
	if _, err := os.Stat(liprc); !os.IsNotExist(err) {
		t.Fatal("liprc.json should have been deleted")
	}
}

func TestGithubProxyHelpers(t *testing.T) {
	got, err := NormalizeGithubProxy("  https://gh-proxy.org/  ")
	if err != nil || got != "https://gh-proxy.org" {
		t.Fatalf("NormalizeGithubProxy = %q, %v", got, err)
	}
	if _, err := NormalizeGithubProxy("ftp://example.com"); lip.CodeOf(err) != lip.CodeInvalidGithubProxy {
		t.Fatalf("invalid proxy code = %q", lip.CodeOf(err))
	}
	if !IsValidGithubProxy("") || !IsValidGithubProxy("https://example.com/") || IsValidGithubProxy("not a url") {
		t.Fatal("IsValidGithubProxy")
	}
	if got := DescribeGithubProxy(nil, false); got != "(not configured)" {
		t.Fatalf("DescribeGithubProxy(nil, false) = %q", got)
	}
	if got := DescribeGithubProxy(strPtr("https://u:pw@example.com/secret?token=1"), true); got != "https://example.com/..." {
		t.Fatalf("DescribeGithubProxy = %q", got)
	}
	if got := EffectiveGithubProxy(nil, false, true); got != automaticProxy {
		t.Fatalf("EffectiveGithubProxy china = %q", got)
	}
	if got := EffectiveGithubProxy(strPtr(""), true, true); got != "" {
		t.Fatalf("EffectiveGithubProxy direct = %q", got)
	}
	u, _ := url.Parse("https://github.com/a/b.git")
	if rw := Rewrite(automaticProxy, u); rw == nil || rw.String() != "https://gh-proxy.org/https://github.com/a/b.git" {
		t.Fatalf("Rewrite = %v", rw)
	}
	if rw := Rewrite("", u); rw != nil {
		t.Fatalf("Rewrite empty proxy = %v", rw)
	}
}

func TestProxyFromEnvironment(t *testing.T) {
	env := &hosttest.Env{Vars: map[string]string{
		"https_proxy": "http://proxy.local:8080",
		"no_proxy":    "internal.example",
	}}
	u1, _ := url.Parse("https://github.com/a/b")
	if p := ProxyFromEnvironment(u1, env); p == nil || p.String() != "http://proxy.local:8080" {
		t.Fatalf("ProxyFromEnvironment = %v", p)
	}
	u2, _ := url.Parse("https://internal.example/a")
	if p := ProxyFromEnvironment(u2, env); p != nil {
		t.Fatalf("ProxyFromEnvironment bypassed = %v", p)
	}
	if p := ProxyFromEnvironment(u1, nil); p != nil {
		t.Fatalf("ProxyFromEnvironment nil env = %v", p)
	}
}
