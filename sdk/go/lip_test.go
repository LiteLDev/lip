package lip_test

import (
	"bytes"
	"context"
	"fmt"
	"io"
	"maps"
	"net/http"
	"net/url"
	"os"
	"path/filepath"
	"slices"
	"strings"
	"sync"
	"testing"

	lip "github.com/LiteLDev/lip/sdk/go"
)

// REQ-SDK-005: a Lip is created only of a host with a cache directory, a
// transport, a side and a platform.
func TestInvalidHostIsRejected(t *testing.T) {
	valid := lip.Host{
		Environment: lip.Environment{CacheDir: t.TempDir(), Transport: &refusing{}},
		Profile:     lip.Profile{Side: "server", Platform: "win-x64"},
	}
	mustNew(t, valid)
	for name, spoil := range map[string]func(*lip.Host){
		"no environment":   func(h *lip.Host) { h.Environment = lip.Environment{} },
		"no profile":       func(h *lip.Host) { h.Profile = lip.Profile{} },
		"no cacheDir":      func(h *lip.Host) { h.Environment.CacheDir = "" },
		"no transport":     func(h *lip.Host) { h.Environment.Transport = nil },
		"no side":          func(h *lip.Host) { h.Profile.Side = "" },
		"an unknown side":  func(h *lip.Host) { h.Profile.Side = "desktop" },
		"side in capitals": func(h *lip.Host) { h.Profile.Side = "Server" },
		"no platform":      func(h *lip.Host) { h.Profile.Platform = "" },
	} {
		h := valid
		spoil(&h)
		if l, err := lip.New(h); l != nil || lip.CodeOf(err) != lip.CodeInvalidArgument {
			t.Errorf("%s: New = %v, %v (%s)", name, l, err, lip.CodeOf(err))
		}
	}
}

// twoWorkspaces are two server workspaces that one Lip serves.
func twoWorkspaces(t *testing.T) (l *lip.Lip, first, second *concWorkspace) {
	t.Helper()
	first = newConcWorkspace(t)
	root := filepath.Join(t.TempDir(), "other")
	state, err := os.ReadFile(filepath.Join(first.root, lip.StateFileName))
	if err != nil {
		t.Fatal(err)
	}
	fixtureWrite(t, filepath.Join(root, lip.StateFileName), state)
	second = &concWorkspace{fixtureWorkspace: &fixtureWorkspace{root: root, host: first.host, game: first.game}, ch: first.ch}
	return first.open(t, false).Lip, first, second
}

// REQ-SDK-004: an operation on another workspace between a plan and the
// operation that it was made for changes neither.
func TestTwoWorkspacesInTurn(t *testing.T) {
	l, first, second := twoWorkspaces(t)
	first.ch.serve(concPackage{Name: "a", Version: "1.0.0"}, concPackage{Name: "b", Version: "1.0.0"},
		concPackage{Name: "c", Version: "1.0.0"})
	install := func(w *concWorkspace, name string) {
		t.Helper()
		if err := l.Install(t.Context(), w.root, []string{concID(name)}, lip.OperationOptions{}); err != nil {
			t.Fatal(err)
		}
	}
	install(first, "c")
	plan, err := l.Plan(t.Context(), first.root, []string{concID("a")}, false)
	if err != nil || len(plan) != 1 || plan[0].Identity != concID("a") {
		t.Fatalf("Plan = %+v, %v", plan, err)
	}
	install(second, "b")
	install(first, "a")
	for _, c := range []struct {
		w    *concWorkspace
		want []string
	}{{first, []string{"a@1.0.0", "c@1.0.0"}}, {second, []string{"b@1.0.0"}}} {
		if got := c.w.installedSet(t); !slices.Equal(got, c.want) {
			t.Errorf("installed = %q, want %q", got, c.want)
		}
		list, err := l.List(t.Context(), c.w.root)
		if err != nil || len(list.Explicit) != len(c.want) {
			t.Errorf("List = %+v, %v", list, err)
		}
		if files := c.w.pkgFiles(t); len(files) != len(c.want) {
			t.Errorf("files = %v", files)
		}
	}
}

// REQ-SDK-004: installations in two workspaces overlap: each is downloading,
// holding the lock of its workspace, while the other one is.
func TestTwoWorkspacesAtTheSameTime(t *testing.T) {
	l, first, second := twoWorkspaces(t)
	first.ch.serve(concPackage{Name: "a", Version: "1.0.0"}, concPackage{Name: "b", Version: "1.0.0"})
	ctx, cancel := context.WithTimeout(t.Context(), concTimeout)
	defer cancel()
	var both sync.WaitGroup
	both.Add(2)
	arrived := make(chan struct{})
	go func() { both.Wait(); close(arrived) }()
	first.ch.with(func() {
		first.ch.gate = func(*http.Request, string) error {
			both.Done()
			select {
			case <-arrived:
				return nil
			case <-ctx.Done():
				return ctx.Err()
			}
		}
	})
	a := concAsync(ctx, &boundLip{l, first.root}, concCall{Op: "install", Requests: []string{"a"}})
	b := concAsync(ctx, &boundLip{l, second.root}, concCall{Op: "install", Requests: []string{"b"}})
	for _, ch := range []<-chan error{a, b} {
		if err := concWait(t, ch, "install"); err != nil {
			t.Fatal(err)
		}
	}
	if x, y := first.installedSet(t), second.installedSet(t); !slices.Equal(x, []string{"a@1.0.0"}) || !slices.Equal(y, []string{"b@1.0.0"}) {
		t.Errorf("installed = %q and %q", x, y)
	}
}

type roundTripFunc func(*http.Request) (*http.Response, error)

func (f roundTripFunc) RoundTrip(req *http.Request) (*http.Response, error) { return f(req) }

// ListRefs gives the refs with one of the prefixes, an annotated tag with the
// commit that it names, and sends the User-Agent of git requests.
func TestListRefs(t *testing.T) {
	commit, tag := strings.Repeat("a", 40), strings.Repeat("b", 40)
	var agents []string
	l := mustNew(t, lip.Host{Profile: clientProfile, Environment: lip.Environment{
		AppName: "TestHost", UserAgent: "TestHost/1", CacheDir: t.TempDir(),
		Transport: roundTripFunc(func(req *http.Request) (*http.Response, error) {
			agents = append(agents, req.Header.Get("User-Agent"))
			var body bytes.Buffer
			for _, line := range []string{
				commit + " refs/heads/main\n",
				commit + " refs/tags/v1.0.0\n",
				tag + " refs/tags/v1.1.0 peeled:" + commit + "\n",
			} {
				fmt.Fprintf(&body, "%04x%s", len(line)+4, line)
			}
			body.WriteString("0000")
			return &http.Response{StatusCode: 200, Status: "200 OK", Request: req, Body: io.NopCloser(&body),
				Header: http.Header{"Content-Type": {"application/x-git-upload-pack-result"}}}, nil
		}),
	}})
	u := &url.URL{Scheme: "https", Host: "github.com", Path: "/a/b.git"}
	got, err := l.ListRefs(t.Context(), u, []string{"refs/tags/"})
	want := map[string]string{"refs/tags/v1.0.0": commit, "refs/tags/v1.1.0": commit}
	if err != nil || !maps.Equal(got, want) {
		t.Errorf("ListRefs = %v, %v, want %v", got, err, want)
	}
	if !slices.Equal(agents, []string{"git/2.0 (TestHost)"}) {
		t.Errorf("User-Agents = %q", agents)
	}
	if got, err := l.ListRefs(t.Context(), u, nil); err != nil || len(got) != 0 {
		t.Errorf("ListRefs without a prefix = %v, %v, want none", got, err)
	}
	if _, err := l.ListRefs(t.Context(), nil, nil); lip.CodeOf(err) != lip.CodeInvalidArgument {
		t.Errorf("ListRefs without a URL = %v", err)
	}
	ctx, cancel := context.WithCancel(t.Context())
	cancel()
	if _, err := l.ListRefs(ctx, u, nil); lip.CodeOf(err) != lip.CodeTaskCancelled {
		t.Errorf("cancelled ListRefs = %v", err)
	}
}

// The functions of the package do what their names say; what each does in
// detail is tested where it is carried out.
func TestFunctions(t *testing.T) {
	game, ok := lip.ParseGameVersion("1.21.130.4")
	link, linkErr := lip.ParseLink("levimc://install/github.com/a/b?version=1.0.0")
	text, formatErr := link.Format()
	spec, specOK := lip.ParseSpec("github.com/a/b#x@1.2.3")
	version, versionOK := lip.ParseVersion("1.2.3-rc.1")
	dependency, dependencyErr := lip.ClassifyDependency("github.com/a/b", "*")
	proxy, proxyErr := lip.NormalizeGithubProxy("https://proxy.example/")
	rewritten := lip.RewriteGithubURL(proxy, &url.URL{Scheme: "https", Host: "github.com", Path: "/a"})
	found, foundOK := lip.LinkFromArgs([]string{"--uri", "levimc://x"})
	for name, holds := range map[string]bool{
		"IsValidID":           lip.IsValidID("github.com/a/b") && !lip.IsValidID("a b"),
		"IsValidVariant":      lip.IsValidVariant("x") && !lip.IsValidVariant("a b"),
		"PackageKey":          lip.PackageKey("GitHub.com/A") == "github.com/a",
		"Identity":            lip.Identity("github.com/a/b", "x") == "github.com/a/b#x",
		"DisplayID":           lip.DisplayID("levimc.internal/mod/a") == "mod/a",
		"ParseSpec":           specOK && spec.Variant == "x" && *spec.Version == "1.2.3",
		"ClassifyDependency":  dependencyErr == nil && dependency.Kind == "normal",
		"ParseLink":           linkErr == nil && link.PackageArgument() == "github.com/a/b@1.0.0",
		"DeepLink.Format":     formatErr == nil && text == "levimc://install/github.com/a/b?version=1.0.0",
		"IsLink":              lip.IsLink("levimc://x") && !lip.IsLink("https://x"),
		"LinkFromArgs":        foundOK && found == "levimc://x",
		"ParseVersion":        versionOK && version.Minor == 2 && len(version.Prerelease) == 2,
		"CompareVersions":     lip.CompareVersions("1.0.0", "2.0.0") < 0,
		"IsPrerelease":        lip.IsPrerelease("1.0.0-a") && !lip.IsPrerelease("1.0.0"),
		"IsStable":            lip.IsStable("1.0.0") && !lip.IsStable("1.0.0-a"),
		"Satisfies":           lip.Satisfies("1.2.0", "^1.0.0") && !lip.Satisfies("1.2.0", "nonsense"),
		"ParseGameVersion":    ok && game.Release == "1.21.130",
		"Satisfies of a game": game.Satisfies("1.21.130") && !game.Satisfies("1.20.0"),
		"GamesEqual":          lip.GamesEqual("1.21.130.4", "v1.21.130.04") && !lip.GamesEqual("1.21.130.4", "1.21.130.5"),
		"IsValidGithubProxy":  lip.IsValidGithubProxy("") && !lip.IsValidGithubProxy("a b"),
		"RewriteGithubURL":    proxyErr == nil && rewritten != nil && rewritten.String() == "https://proxy.example/https://github.com/a",
		"IsMainlandChina":     lip.IsMainlandChina("Asia/Shanghai", nil) && !lip.IsMainlandChina("UTC", []string{"en-US"}),
	} {
		if !holds {
			t.Error(name)
		}
	}

	dir := t.TempDir()
	created, err := lip.InitPackage(t.Context(), dir, lip.InitOptions{ID: "github.com/a/b"})
	if err != nil || created.SelectEntry("", "server", "win-x64") == nil {
		t.Fatalf("InitPackage = %+v, %v", created, err)
	}
	if data, err := created.Serialize(); err != nil {
		t.Error(err)
	} else if parsed, err := lip.ParsePackageFile(data); err != nil || parsed.ID != "github.com/a/b" {
		t.Errorf("ParsePackageFile = %+v, %v", parsed, err)
	}
	archive, err := lip.OpenDirectory(dir)
	if err != nil || !slices.Equal(archive.Files(), []string{"lip.toml"}) {
		t.Errorf("OpenDirectory = %v", err)
	}
	if _, err := lip.OpenZip(filepath.Join(dir, "lip.toml")); err == nil {
		t.Error("OpenZip opened a TOML file")
	}
	if state, err := lip.ReadState(dir); state != nil || err != nil {
		t.Errorf("ReadState = %v, %v", state, err)
	}
	if _, err := lip.MigratePackage(t.Context(), dir, nil); err == nil {
		t.Error("MigratePackage without a tooth.json")
	}
}
