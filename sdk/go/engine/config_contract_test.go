package engine_test

import (
	"context"
	"encoding/json"
	"errors"
	"net/http"
	"os"
	"path/filepath"
	"sync"
	"testing"

	lip "github.com/LiteLDev/lip/sdk/go"
	"github.com/LiteLDev/lip/sdk/go/engine"
	"github.com/LiteLDev/lip/sdk/go/host"
	"github.com/LiteLDev/lip/sdk/go/internal/hosttest"
)

// refusing answers every request with 404 and keeps the hosts asked, in order.
type refusing struct {
	mu    sync.Mutex
	hosts []string
}

func (r *refusing) RoundTrip(req *http.Request) (*http.Response, error) {
	r.mu.Lock()
	r.hosts = append(r.hosts, req.URL.Hostname())
	r.mu.Unlock()
	return &http.Response{StatusCode: http.StatusNotFound, Status: "404 Not Found", Header: http.Header{},
		Body: http.NoBody, Request: req}, nil
}

// REQ-CFG-005, INV-SDK-001: the proxy of the GitHub requests of an operation, of the shared cases.
func TestGithubProxyConformance(t *testing.T) {
	data, err := os.ReadFile("../../../tests/sdk/conformance/config/cases.json")
	if err != nil {
		t.Fatal(err)
	}
	var fixture struct {
		GithubProxy []struct {
			Description    string
			Option, Stored *string
			Provider       bool
			TimeZone, Host string
		}
	}
	if err := json.Unmarshal(data, &fixture); err != nil {
		t.Fatal(err)
	}
	if len(fixture.GithubProxy) == 0 {
		t.Fatal("no cases")
	}
	for _, c := range fixture.GithubProxy {
		t.Run(c.Description, func(t *testing.T) {
			net := &refusing{}
			h := host.Host{Environment: &hosttest.Env{Zone: c.TimeZone, Cache: t.TempDir(), RoundTripper: net}}
			if c.Provider {
				values := map[string]string{}
				if c.Stored != nil {
					values["github_proxy"] = *c.Stored
				}
				h.ConfigProvider = hosttest.NewConfig(values)
			}
			e, err := engine.Open(t.TempDir(),
				engine.EngineOptions{Side: "client", Platform: "win-x64", GithubProxy: c.Option}, h)
			if err != nil {
				t.Fatal(err)
			}
			defer e.Close()
			if _, err := e.Plan(t.Context(), []string{"github.com/example/proxied@1.0.0"}, false); err == nil {
				t.Fatal("planned a package that does not exist")
			}
			if len(net.hosts) == 0 || net.hosts[0] != c.Host {
				t.Fatalf("hosts asked = %q, want %q first", net.hosts, c.Host)
			}
		})
	}
}

// REQ-CFG-005: an open engine reads the configuration for each operation.
func TestGithubProxyChangesBetweenOperations(t *testing.T) {
	net := &refusing{}
	config := hosttest.NewConfig(nil)
	e, err := engine.Open(t.TempDir(), engine.EngineOptions{Side: "client", Platform: "win-x64"}, host.Host{
		Environment: &hosttest.Env{Cache: t.TempDir(), RoundTripper: net}, ConfigProvider: config})
	if err != nil {
		t.Fatal(err)
	}
	defer e.Close()
	requests := []string{"github.com/example/changed@1.0.0"}
	for _, proxy := range []string{"first.example", "second.example", "third.example"} {
		if err := config.Set(t.Context(), nil, "github_proxy", "https://"+proxy+"/"); err != nil {
			t.Fatal(err)
		}
		net.hosts = nil
		if err := e.Install(t.Context(), requests, engine.OperationOptions{DryRun: true}); err == nil {
			t.Fatal("installed a package that does not exist")
		}
		if len(net.hosts) == 0 || net.hosts[0] != proxy {
			t.Fatalf("hosts asked = %q, want %q first", net.hosts, proxy)
		}
	}
}

func hookPackage(t *testing.T) string {
	t.Helper()
	src := t.TempDir()
	const manifest = `format = 4
id = "example.com/hooked"
version = "1.0.0"
[[variants.""]]
side = "server"
platform = "win-x64"
hooks = { post_install = ["installed"], pre_uninstall = ["removed"] }
[[variants."".assets]]
type = "self"
place = [{src = "data", dest = "data"}]
`
	if err := errors.Join(os.WriteFile(filepath.Join(src, "lip.toml"), []byte(manifest), 0o644),
		os.WriteFile(filepath.Join(src, "data"), []byte("x"), 0o644)); err != nil {
		t.Fatal(err)
	}
	return src
}

type countingRunner struct{ commands []string }

func (r *countingRunner) Run(_ context.Context, _, command string, _ map[string]string, _ host.Reporter) (int, error) {
	r.commands = append(r.commands, command)
	return 0, nil
}

// REQ-CFG-006: run_hooks = false runs no hook command, for each operation anew.
func TestRunHooksTurnedOff(t *testing.T) {
	root, src := t.TempDir(), hookPackage(t)
	runner := &countingRunner{}
	config := hosttest.NewConfig(map[string]string{"run_hooks": "false"})
	e, err := engine.Open(root, engine.EngineOptions{Side: "server", Platform: "win-x64"},
		host.Host{Confirmer: host.Unattended, CommandRunner: runner, ConfigProvider: config})
	if err != nil {
		t.Fatal(err)
	}
	defer e.Close()
	if err := e.Install(t.Context(), []string{src}, engine.OperationOptions{}); err != nil {
		t.Fatal(err)
	}
	if _, err := os.Stat(filepath.Join(root, "data")); err != nil {
		t.Fatal(err)
	}
	if err := e.Uninstall(t.Context(), []string{"example.com/hooked"}, engine.OperationOptions{}); err != nil {
		t.Fatal(err)
	}
	if len(runner.commands) != 0 {
		t.Fatalf("commands run: %q", runner.commands)
	}
	if err := config.Set(t.Context(), nil, "run_hooks", "true"); err != nil {
		t.Fatal(err)
	}
	if err := e.Install(t.Context(), []string{src}, engine.OperationOptions{}); err != nil {
		t.Fatal(err)
	}
	if len(runner.commands) != 1 || runner.commands[0] != "installed" {
		t.Fatalf("commands run: %q", runner.commands)
	}
}

// REQ-CFG-007: an operation whose configuration cannot be read changes nothing.
func TestUnreadableConfigurationChangesNothing(t *testing.T) {
	root, src := t.TempDir(), hookPackage(t)
	config := hosttest.NewConfig(nil)
	config.Err = &lip.Error{Code: "ERR_HOST_CONFIG", Message: "no settings"}
	e, err := engine.Open(root, engine.EngineOptions{Side: "server", Platform: "win-x64"},
		host.Host{Confirmer: host.Unattended, CommandRunner: &countingRunner{}, ConfigProvider: config})
	if err != nil {
		t.Fatal(err)
	}
	defer e.Close()
	_, planErr := e.Plan(t.Context(), []string{src}, false)
	_, planSetupErr := e.PlanSetup(t.Context(), engine.SetupRequest{})
	for name, err := range map[string]error{
		"plan":      planErr,
		"planSetup": planSetupErr,
		"install":   e.Install(t.Context(), []string{src}, engine.OperationOptions{}),
		"update":    e.Update(t.Context(), nil, engine.OperationOptions{}),
		"uninstall": e.Uninstall(t.Context(), []string{"example.com/hooked"}, engine.OperationOptions{}),
		"setup":     e.Setup(t.Context(), engine.SetupRequest{}, engine.OperationOptions{}),
	} {
		if lip.CodeOf(err) != "ERR_HOST_CONFIG" {
			t.Errorf("%s: error = %v (%s)", name, err, lip.CodeOf(err))
		}
	}
	if entries, err := os.ReadDir(root); err != nil || len(entries) != 0 {
		t.Fatalf("workspace = %v, %v", entries, err)
	}
}
