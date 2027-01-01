package lip_test

import (
	"context"
	"encoding/json"
	"errors"
	"net/http"
	"net/url"
	"os"
	"path/filepath"
	"strings"
	"sync"
	"testing"

	lip "github.com/LiteLDev/lip/sdk/go"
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

// configCases are the cases of tests/sdk/conformance/config/cases.json.
type configCases struct {
	GithubProxy []struct {
		Description string
		Config      *lip.Config
		Host, Error string
	}
	IgnoreScripts []struct {
		Description string
		Config      *lip.Config
		Option, Run bool
	}
}

func readConfigCases(t *testing.T) configCases {
	t.Helper()
	data, err := os.ReadFile(filepath.Join(fixtureDir, "config", "cases.json"))
	if err != nil {
		t.Fatal(err)
	}
	var cases configCases
	if err := json.Unmarshal(data, &cases); err != nil {
		t.Fatal(err)
	}
	if len(cases.GithubProxy) == 0 || len(cases.IgnoreScripts) == 0 {
		t.Fatal("no cases")
	}
	return cases
}

// clientProfile is the profile of a launcher on Windows.
var clientProfile = lip.Profile{Side: "client", Platform: "win-x64"}

// configOf is the configuration that a case gives, the defaults for none.
func configOf(c *lip.Config) lip.Config {
	if c == nil {
		return lip.Config{}
	}
	return *c
}

// REQ-CFG-005, REQ-CFG-008, INV-SDK-001: the GitHub proxy of the host, of the shared cases.
func TestGithubProxyConformance(t *testing.T) {
	for _, c := range readConfigCases(t).GithubProxy {
		t.Run(c.Description, func(t *testing.T) {
			net := &refusing{}
			l, err := lip.New(lip.Host{Config: configOf(c.Config), Profile: clientProfile,
				Environment: lip.Environment{CacheDir: t.TempDir(), Transport: net}})
			if c.Error != "" {
				if lip.CodeOf(err) != c.Error {
					t.Fatalf("New = %v (%s), want %s", err, lip.CodeOf(err), c.Error)
				}
				return
			}
			if err != nil {
				t.Fatal(err)
			}
			if _, err := l.Plan(t.Context(), t.TempDir(), []string{"github.com/example/proxied@1.0.0"}, false); err == nil {
				t.Fatal("planned a package that does not exist")
			}
			if len(net.hosts) == 0 || net.hosts[0] != c.Host {
				t.Fatalf("hosts asked by Plan = %q, want %q first", net.hosts, c.Host)
			}
			net.hosts = nil
			u := &url.URL{Scheme: "https", Host: "github.com", Path: "/example/listed.git"}
			if _, err := l.ListRefs(t.Context(), u, nil); lip.CodeOf(err) != lip.CodeDownloadFailed {
				t.Fatalf("ListRefs = %v (%s)", err, lip.CodeOf(err))
			}
			if len(net.hosts) == 0 || net.hosts[0] != c.Host {
				t.Fatalf("hosts asked by ListRefs = %q, want %q first", net.hosts, c.Host)
			}
		})
	}
}

// REQ-CFG-008: the value, which may hold credentials, is not in the message.
func TestInvalidGithubProxyIsNotShown(t *testing.T) {
	_, err := lip.New(lip.Host{Environment: offline(t), Profile: clientProfile,
		Config: lip.Config{GithubProxy: "//user:secret@example.com/"}})
	if lip.CodeOf(err) != lip.CodeInvalidGithubProxy || strings.Contains(err.Error(), "secret") {
		t.Fatalf("New = %v (%s)", err, lip.CodeOf(err))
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

func (r *countingRunner) Run(_ context.Context, _, command string, _ map[string]string, _ lip.Reporter) (int, error) {
	r.commands = append(r.commands, command)
	return 0, nil
}

// REQ-CFG-006, INV-SDK-001: whether hook commands run, of the shared cases.
func TestIgnoreScriptsConformance(t *testing.T) {
	for _, c := range readConfigCases(t).IgnoreScripts {
		t.Run(c.Description, func(t *testing.T) {
			root, runner := t.TempDir(), &countingRunner{}
			l := mustNew(t, lip.Host{Environment: offline(t), Profile: lip.Profile{Side: "server", Platform: "win-x64"},
				Config: configOf(c.Config), Confirmer: lip.Unattended, CommandRunner: runner})
			if err := l.Install(t.Context(), root, []string{hookPackage(t)}, lip.OperationOptions{IgnoreScripts: c.Option}); err != nil {
				t.Fatal(err)
			}
			if _, err := os.Stat(filepath.Join(root, "data")); err != nil {
				t.Fatal(err)
			}
			if ran := len(runner.commands) > 0; ran != c.Run {
				t.Fatalf("commands run = %q, want any = %v", runner.commands, c.Run)
			}
		})
	}
}

// REQ-CFG-006: the configuration turns the hook commands off in every operation and plan.
func TestIgnoreScriptsOfEveryOperation(t *testing.T) {
	game := concGame
	for _, ignore := range []bool{true, false} {
		w, src, runner := newConcWorkspace(t), hookPackage(t), &countingRunner{}
		h := w.ch
		e := &boundLip{root: w.root, Lip: mustNew(t, lip.Host{
			Environment:  h.environment(h),
			Profile:      lip.Profile{Side: "server", Platform: fixturePlatform},
			Config:       lip.Config{IgnoreScripts: ignore},
			GameProvider: h, CommandRunner: runner, Reporter: h, Confirmer: h})}
		setup := lip.SetupRequest{Game: &game, ExtraRequests: []string{src}}
		const hooked = "example.com/hooked"
		for _, step := range []struct {
			name string
			run  func() error
			want string // the hook command that runs or is announced
		}{
			{"plan", func() error { _, err := e.Plan(t.Context(), []string{src}, false); return err }, "installed"},
			{"planSetup", func() error { _, err := e.PlanSetup(t.Context(), setup); return err }, "installed"},
			{"setup", func() error { return e.Setup(t.Context(), setup, lip.OperationOptions{}) }, "installed"},
			{"update", func() error {
				manifest := filepath.Join(src, "lip.toml")
				old, err := os.ReadFile(manifest)
				if err != nil {
					return err
				}
				next := strings.Replace(string(old), "1.0.0", "1.1.0", 1)
				if err := os.WriteFile(manifest, []byte(next), 0o644); err != nil {
					return err
				}
				return e.Update(t.Context(), []string{src}, lip.OperationOptions{})
			}, "installed"},
			{"uninstall", func() error {
				return e.Uninstall(t.Context(), []string{hooked}, lip.OperationOptions{})
			}, "removed"},
		} {
			runner.commands = nil
			h.record(func() { h.messages = nil })
			if err := step.run(); err != nil {
				t.Fatalf("%s: %v", step.name, err)
			}
			seen := runner.commands
			if strings.HasPrefix(step.name, "plan") {
				for _, m := range h.messages {
					if strings.Contains(m, "hook commands") {
						seen = append(seen, m)
					}
				}
			}
			if got := strings.Contains(strings.Join(seen, "\n"), step.want); got == ignore {
				t.Errorf("%s with IgnoreScripts %v: hook commands = %q", step.name, ignore, seen)
			}
		}
	}
}
