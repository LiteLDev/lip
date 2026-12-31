package config

import (
	"context"
	"encoding/json"
	"errors"
	"net/url"
	"os"
	"path/filepath"
	"reflect"
	"strings"
	"testing"

	lip "github.com/LiteLDev/lip/sdk/go"
	"github.com/LiteLDev/lip/sdk/go/host"
	"github.com/LiteLDev/lip/sdk/go/internal/hosttest"
)

func strPtr(s string) *string { return &s }

// storeCase is a case of "store" of tests/sdk/conformance/config/cases.json.
type storeCase struct {
	Description string
	Stored      map[string]map[string]string
	Operation   string
	Scope       Scope
	Key, Value  string
	NoWorkspace bool
	Result      json.RawMessage
	Error       string
	Warnings    []string
	After       map[string]map[string]string
}

// REQ-CFG-001, REQ-CFG-002, REQ-CFG-003, REQ-CFG-004, INV-SDK-001: the shared cases.
func TestStoreConformance(t *testing.T) {
	data, err := os.ReadFile("../../../tests/sdk/conformance/config/cases.json")
	if err != nil {
		t.Fatal(err)
	}
	var fixture struct{ Store []storeCase }
	if err := json.Unmarshal(data, &fixture); err != nil {
		t.Fatal(err)
	}
	if len(fixture.Store) == 0 {
		t.Fatal("no cases")
	}
	for _, c := range fixture.Store {
		t.Run(c.Description, func(t *testing.T) {
			t.Chdir(t.TempDir())
			ws, err := filepath.Abs("ws")
			if err != nil {
				t.Fatal(err)
			}
			rep := &hosttest.Reporter{}
			h := host.Host{Environment: &hosttest.Env{}, Reporter: rep}
			var p *hosttest.Config
			if c.Stored != nil {
				p = hosttest.NewConfig(c.Stored["user"])
				p.SetWorkspace(ws, c.Stored["workspace"])
				h.ConfigProvider = p
			}
			relative := "ws"
			workspace := &relative
			if c.NoWorkspace {
				workspace = nil
			}
			s := Open(h, workspace)
			var got any
			switch c.Operation {
			case "get":
				got, err = s.Get(t.Context(), c.Scope, c.Key)
			case "list":
				var list []Setting
				list, err = s.List(t.Context(), c.Scope)
				values := map[string]*string{}
				for _, setting := range list {
					values[setting.Key] = setting.Value
				}
				got = values
			case "set":
				err = s.Set(t.Context(), c.Scope, c.Key, c.Value)
			case "delete":
				err = s.Delete(t.Context(), c.Scope, c.Key)
			default:
				t.Fatalf("unknown operation %q", c.Operation)
			}

			if lip.CodeOf(err) != c.Error {
				t.Fatalf("error = %v (%s), want %q", err, lip.CodeOf(err), c.Error)
			}
			if c.Error != "" && p != nil && p.Calls() != 0 {
				t.Errorf("the provider was called %d times", p.Calls())
			}
			if c.Error == "" && got != nil {
				var gotValue, want any
				data, err := json.Marshal(got)
				if err != nil {
					t.Fatal(err)
				}
				if err := errors.Join(json.Unmarshal(data, &gotValue), json.Unmarshal(c.Result, &want)); err != nil {
					t.Fatal(err)
				}
				if !reflect.DeepEqual(gotValue, want) {
					t.Errorf("result = %s, want %s", data, c.Result)
				}
			}
			warnings := rep.Warnings()
			if len(warnings) != len(c.Warnings) {
				t.Fatalf("warnings = %q, want one for each of %q", warnings, c.Warnings)
			}
			for i, key := range c.Warnings {
				if !strings.Contains(warnings[i], key) {
					t.Errorf("the warning %q does not name %s", warnings[i], key)
				}
			}
			if p != nil {
				after := c.After
				if after == nil {
					after = c.Stored
				}
				if got := p.Values(nil); !reflect.DeepEqual(got, after["user"]) {
					t.Errorf("user values = %v, want %v", got, after["user"])
				}
				if got := p.Values(&ws); !reflect.DeepEqual(got, after["workspace"]) {
					t.Errorf("workspace values = %v, want %v", got, after["workspace"])
				}
			}
			if entries, err := os.ReadDir("."); err != nil || len(entries) != 0 {
				t.Errorf("the SDK made files: %v, %v", entries, err)
			}
		})
	}
}

// REQ-CFG-001: the configuration file of lip in the workspace says nothing to the SDK.
func TestConfigurationFilesAreNotRead(t *testing.T) {
	ws := t.TempDir()
	path := filepath.Join(ws, ".lip", "config.toml")
	const text = "format = 4\nrestart = \"on-failure\"\n"
	if err := errors.Join(os.Mkdir(filepath.Dir(path), 0o755), os.WriteFile(path, []byte(text), 0o644)); err != nil {
		t.Fatal(err)
	}
	s := Open(host.Host{ConfigProvider: hosttest.NewConfig(nil)}, &ws)
	if v, err := s.Get(t.Context(), ScopeWorkspace, Restart); err != nil || v == nil || *v != "never" {
		t.Fatalf("restart = %v, %v", v, err)
	}
	if err := s.Set(t.Context(), ScopeWorkspace, Restart, "never"); err != nil {
		t.Fatal(err)
	}
	if got, err := os.ReadFile(path); err != nil || string(got) != text {
		t.Fatalf("config.toml = %q, %v", got, err)
	}
}

// REQ-CFG-007: the error of the host reaches the caller.
func TestFailureOfTheProvider(t *testing.T) {
	p := hosttest.NewConfig(nil)
	p.Err = &lip.Error{Code: "ERR_HOST_CONFIG", Message: "no settings"}
	s := Open(host.Host{ConfigProvider: p}, nil)
	_, getErr := s.Get(t.Context(), ScopeUser, Language)
	_, listErr := s.List(t.Context(), ScopeUser)
	for operation, err := range map[string]error{
		"get":    getErr,
		"list":   listErr,
		"set":    s.Set(t.Context(), ScopeUser, Language, "en"),
		"delete": s.Delete(t.Context(), ScopeUser, Language),
	} {
		if !errors.Is(err, p.Err) || lip.CodeOf(err) != "ERR_HOST_CONFIG" {
			t.Errorf("%s: error = %v (%s)", operation, err, lip.CodeOf(err))
		}
	}
}

func TestCancelledStoreCallsNoProvider(t *testing.T) {
	p := hosttest.NewConfig(nil)
	s := Open(host.Host{ConfigProvider: p}, nil)
	ctx, cancel := context.WithCancel(t.Context())
	cancel()
	if err := s.Set(ctx, ScopeUser, Language, "en"); lip.CodeOf(err) != lip.CodeTaskCancelled {
		t.Fatalf("Set = %v", err)
	}
	if p.Calls() != 0 {
		t.Fatal("the provider was called")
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
