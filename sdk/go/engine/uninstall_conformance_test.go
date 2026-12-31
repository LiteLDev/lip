package engine_test

import (
	"archive/zip"
	"bytes"
	"context"
	"crypto/sha256"
	"encoding/hex"
	"encoding/json"
	"errors"
	"fmt"
	"io"
	"maps"
	"math/rand/v2"
	"net/http"
	"net/url"
	"os"
	"path"
	"path/filepath"
	"reflect"
	"runtime"
	"slices"
	"strconv"
	"strings"
	"sync"
	"testing"

	lip "github.com/LiteLDev/lip/sdk/go"
	"github.com/LiteLDev/lip/sdk/go/engine"
	"github.com/LiteLDev/lip/sdk/go/host"
	"github.com/LiteLDev/lip/sdk/go/ids"
	"github.com/LiteLDev/lip/sdk/go/packagefile"
	"github.com/LiteLDev/lip/sdk/go/versions"
)

const fixturePlatform = "win-x64"

var fixtureDir = filepath.Join("..", "..", "..", "tests", "sdk", "conformance")

type fixturePackage struct {
	ID       string            `json:"id"`
	Version  string            `json:"version"`
	Variant  string            `json:"variant"`
	Deps     map[string]string `json:"deps"`
	Assets   []string          `json:"assets"`
	Hook     string            `json:"hook"`
	Explicit bool              `json:"explicit"`
	Source   string            `json:"source"`
	Ref      string            `json:"ref"`
	Commit   string            `json:"commit"`

	// dest overrides where the "self" asset places data (not a fixture field).
	dest string
}

type fixtureState struct {
	Identity string `json:"identity"`
	Version  string `json:"version"`
	Explicit bool   `json:"explicit"`
}

type fixturePlan struct {
	Identity string `json:"identity"`
	Version  string `json:"version"`
	Action   string `json:"action"`
}

type fixtureExpect struct {
	Error      string         `json:"error"`
	Packages   []fixtureState `json:"packages"`
	Unordered  bool           `json:"unordered"`
	Offline    bool           `json:"offline"`
	NoNetwork  bool           `json:"noNetwork"`
	Queried    []string       `json:"queried"`
	NotQueried []string       `json:"notQueried"`
	Plan       []fixturePlan  `json:"plan"`
	NoAssets   bool           `json:"noAssets"`
	AssetsUsed bool           `json:"assetsUsed"`
	Reports    string         `json:"reports"`
}

type fixtureCase struct {
	Name               string           `json:"name"`
	Requirements       []string         `json:"requirements"`
	Side               string           `json:"side"`
	LegacyRoleVariants bool             `json:"legacyRoleVariants"`
	Game               json.RawMessage  `json:"game"`
	ReportedGame       json.RawMessage  `json:"reportedGame"`
	Available          []fixturePackage `json:"available"`
	Installed          []fixturePackage `json:"installed"`
	DryRun             bool             `json:"dryRun"`
	NoDependencies     bool             `json:"noDependencies"`
	Operation          string           `json:"operation"`
	Requests           []string         `json:"requests"`
	Expect             fixtureExpect    `json:"expect"`
}

func (p fixturePackage) name() string     { return path.Base(p.ID) }
func (p fixturePackage) identity() string { return ids.Identity(p.ID, p.Variant) }
func (p fixturePackage) file() string {
	if p.dest != "" {
		return p.dest
	}
	return "pkgs/" + p.name() + "/data"
}

type fixtureAsset struct {
	typ, url, dest string
}

func (p fixturePackage) assets() []fixtureAsset {
	out := []fixtureAsset{{typ: "self", dest: p.file()}}
	for _, typ := range p.Assets {
		a := fixtureAsset{typ: typ, url: "https://assets.example/" + p.name() + "-" + typ + ".zip"}
		if typ == "zip" {
			a.dest = "pkgs/" + p.name() + "/zip"
		}
		out = append(out, a)
	}
	return out
}

func (p fixturePackage) manifestJSON(side string) map[string]any {
	var assets []any
	for _, a := range p.assets() {
		m := map[string]any{"type": a.typ}
		if a.url != "" {
			m["urls"] = []any{a.url}
		}
		if a.dest != "" {
			m["place"] = []any{map[string]any{"src": "data", "dest": a.dest}}
		}
		assets = append(assets, m)
	}
	entry := map[string]any{"side": side, "platform": fixturePlatform, "assets": assets}
	if len(p.Deps) > 0 {
		deps := map[string]any{}
		for k, v := range p.Deps {
			deps[k] = v
		}
		entry["deps"] = deps
	}
	if p.Hook != "" {
		entry["hooks"] = map[string]any{"post_install": []any{p.Hook}}
	}
	return map[string]any{"format": 4, "id": p.ID, "version": p.Version,
		"variants": map[string]any{p.Variant: []any{entry}}}
}

func (p fixturePackage) manifestTOML(side string) []byte {
	q := strconv.Quote
	var b strings.Builder
	fmt.Fprintf(&b, "format = 4\nid = %s\nversion = %s\n[[variants.%s]]\nside = %s\nplatform = %s\n",
		q(p.ID), q(p.Version), q(p.Variant), q(side), q(fixturePlatform))
	if len(p.Deps) > 0 {
		var deps []string
		for _, k := range slices.Sorted(maps.Keys(p.Deps)) {
			deps = append(deps, q(k)+" = "+q(p.Deps[k]))
		}
		fmt.Fprintf(&b, "deps = { %s }\n", strings.Join(deps, ", "))
	}
	if p.Hook != "" {
		fmt.Fprintf(&b, "hooks = { post_install = [%s] }\n", q(p.Hook))
	}
	var assets []string
	for _, a := range p.assets() {
		fields := []string{"type = " + q(a.typ)}
		if a.url != "" {
			fields = append(fields, "urls = ["+q(a.url)+"]")
		}
		if a.dest != "" {
			fields = append(fields, `place = [{ src = "data", dest = `+q(a.dest)+` }]`)
		}
		assets = append(assets, "{ "+strings.Join(fields, ", ")+" }")
	}
	fmt.Fprintf(&b, "assets = [%s]\n", strings.Join(assets, ", "))
	return []byte(b.String())
}

func fixtureZip(t *testing.T, files map[string][]byte) []byte {
	t.Helper()
	var buf bytes.Buffer
	w := zip.NewWriter(&buf)
	for _, name := range slices.Sorted(maps.Keys(files)) {
		f, err := w.Create(name)
		if err != nil {
			t.Fatal(err)
		}
		if _, err := f.Write(files[name]); err != nil {
			t.Fatal(err)
		}
	}
	if err := w.Close(); err != nil {
		t.Fatal(err)
	}
	return buf.Bytes()
}

func fixtureWrite(t *testing.T, file string, content []byte) {
	t.Helper()
	if err := os.MkdirAll(filepath.Dir(file), 0o755); err != nil {
		t.Fatal(err)
	}
	if err := os.WriteFile(file, content, 0o644); err != nil {
		t.Fatal(err)
	}
}

func fixtureFileURI(file string) string {
	p := filepath.ToSlash(file)
	if !strings.HasPrefix(p, "/") {
		p = "/" + p
	}
	return (&url.URL{Scheme: "file", Path: p}).String()
}

type fixtureArchive map[string][]byte

func (a fixtureArchive) Files() []string { return slices.Sorted(maps.Keys(a)) }
func (a fixtureArchive) Open(_ context.Context, file string) ([]byte, error) {
	b, ok := a[file]
	if !ok {
		return nil, &lip.Error{Code: lip.CodeNotFound, Message: file + " not found"}
	}
	return b, nil
}
func (a fixtureArchive) Close() error { return nil }

// fixtureHost implements every host interface of an engine and records what
// the engine asks of it.
type fixtureHost struct {
	mu        sync.Mutex
	side      string
	cache     string
	game      *versions.GameVersion
	available []fixturePackage
	assetZip  []byte
	builds    []byte
	// allowGame lets the game change (not for fixture cases).
	allowGame bool

	requests     []string
	queried      []string
	planInstalls int
	gameCalls    int
	messages     []string
}

func (h *fixtureHost) record(f func()) {
	h.mu.Lock()
	defer h.mu.Unlock()
	f()
}

func (h *fixtureHost) RoundTrip(req *http.Request) (*http.Response, error) {
	u := req.URL.String()
	h.record(func() { h.requests = append(h.requests, u) })
	var body []byte
	switch {
	case strings.HasPrefix(u, "https://assets.example/"):
		body = h.assetZip
	case h.builds != nil && u == "https://levimc.org/api/v5/mc/bds/versions/index.json":
		body = h.builds
	default:
		return nil, errors.New("offline: " + u)
	}
	return &http.Response{StatusCode: 200, Status: "200 OK", Proto: "HTTP/1.1", ProtoMajor: 1, ProtoMinor: 1,
		Header: http.Header{}, Body: io.NopCloser(bytes.NewReader(body)), ContentLength: int64(len(body)),
		Request: req}, nil
}

func (h *fixtureHost) HandlesLocation(location string) bool {
	return strings.HasPrefix(location, "provided.example/")
}

func (h *fixtureHost) ListVersions(_ context.Context, q host.SourceQuery) ([]host.ProvidedVersion, error) {
	h.record(func() { h.queried = append(h.queried, q.Location) })
	out := []host.ProvidedVersion{}
	for _, p := range h.available {
		if p.ID == q.Location {
			out = append(out, host.ProvidedVersion{Version: p.Version})
		}
	}
	return out, nil
}

func (h *fixtureHost) ReadPackage(_ context.Context, q host.SourceQuery, version string) (*host.ProvidedPackage, error) {
	h.record(func() { h.queried = append(h.queried, q.Location) })
	for _, p := range h.available {
		if p.ID == q.Location && p.Version == version {
			return &host.ProvidedPackage{Manifest: p.manifestTOML(h.side),
				Archive: fixtureArchive{"data": []byte(p.ID + "@" + p.Version)}}, nil
		}
	}
	return nil, nil
}

func (h *fixtureHost) ReadLocal(context.Context, string, string, string) (*host.ProvidedPackage, error) {
	return nil, nil
}

func (h *fixtureHost) Handles(assetType string) bool { return assetType == "mcpack" }

func (h *fixtureHost) PlanInstall(context.Context, host.AssetPlanRequest) (*host.AssetPlanResult, error) {
	h.record(func() { h.planInstalls++ })
	return &host.AssetPlanResult{}, nil
}

func (h *fixtureHost) FinalizeAssets(context.Context, host.AssetFinalizeRequest) ([]host.FileWrite, error) {
	return nil, nil
}

func (h *fixtureHost) ScanUnowned(context.Context, host.UnownedScanRequest) ([]host.AdoptedContent, error) {
	return nil, nil
}

func (h *fixtureHost) ConfirmHooks(context.Context, []host.HookConfirmation) (bool, error) {
	return true, nil
}

func (h *fixtureHost) ConfirmGame(context.Context, *versions.GameVersion, versions.GameVersion) (bool, error) {
	h.record(func() { h.gameCalls++ })
	return h.allowGame, nil
}

func (h *fixtureHost) Run(context.Context, string, string, map[string]string, host.Reporter) (int, error) {
	return 0, nil
}

func (h *fixtureHost) Installed(context.Context, string) (*versions.GameVersion, error) {
	if h.game == nil {
		return nil, nil
	}
	g := *h.game
	return &g, nil
}

func (h *fixtureHost) Install(context.Context, string, versions.GameVersion, string, host.Reporter) error {
	h.record(func() { h.gameCalls++ })
	return nil
}

func (h *fixtureHost) say(m string)                 { h.record(func() { h.messages = append(h.messages, m) }) }
func (h *fixtureHost) Info(m string)                { h.say(m) }
func (h *fixtureHost) Success(m string)             { h.say(m) }
func (h *fixtureHost) Warning(m string)             { h.say(m) }
func (h *fixtureHost) Error(m string)               { h.say(m) }
func (h *fixtureHost) Progress(host.Progress)       {}
func (h *fixtureHost) AppName() string              { return "lip-test" }
func (h *fixtureHost) UserAgent() string            { return "lip-test" }
func (h *fixtureHost) Platform() string             { return fixturePlatform }
func (h *fixtureHost) ConfigDir() string            { return filepath.Join(h.cache, "config") }
func (h *fixtureHost) CacheDir() string             { return filepath.Join(h.cache, "cache") }
func (h *fixtureHost) DataDir() string              { return filepath.Join(h.cache, "data") }
func (h *fixtureHost) StateDir() string             { return filepath.Join(h.cache, "state") }
func (h *fixtureHost) TimeZone() string             { return "UTC" }
func (h *fixtureHost) Locales() []string            { return []string{"en"} }
func (h *fixtureHost) GetEnv(string) (string, bool) { return "", false }
func (h *fixtureHost) Transport() http.RoundTripper { return h }
func (h *fixtureHost) ProxyFor(*url.URL) (*url.URL, error) {
	return nil, nil
}

type fixtureWorkspace struct {
	root   string
	host   *fixtureHost
	engine *engine.Engine
	game   string
}

// fixtureGame is the build that a game member of a case names: "" for null,
// otherwise when the case has no such member.
func fixtureGame(t *testing.T, member json.RawMessage, otherwise string) string {
	t.Helper()
	if len(member) == 0 {
		return otherwise
	}
	var game *string
	if err := json.Unmarshal(member, &game); err != nil {
		t.Fatal(err)
	}
	if game == nil {
		return ""
	}
	return *game
}

// newFixtureWorkspace prepares the workspace of a case; edit, when not nil,
// may change each record before it is written.
func newFixtureWorkspace(t *testing.T, c fixtureCase, edit func(i int, record map[string]any)) *fixtureWorkspace {
	t.Helper()
	side := c.Side
	if side == "" {
		side = "server"
	}
	game := fixtureGame(t, c.Game, "1.26.60.6")
	reported := fixtureGame(t, c.ReportedGame, game)
	base := t.TempDir()
	root := filepath.Join(base, "ws")
	if err := os.MkdirAll(root, 0o755); err != nil {
		t.Fatal(err)
	}
	h := &fixtureHost{side: side, cache: filepath.Join(base, "host"), available: c.Available,
		assetZip: fixtureZip(t, map[string][]byte{"data": []byte("asset")})}
	if c.Operation == "planSetup" {
		builds, err := os.ReadFile(filepath.Join(fixtureDir, "server", "bds-versions.json"))
		if err != nil {
			t.Fatal(err)
		}
		h.builds = builds
	}
	state := map[string]any{"format": 4, "side": side, "platform": fixturePlatform}
	if reported != "" {
		g, ok := versions.ParseGame(reported)
		if !ok {
			t.Fatalf("bad game %q", reported)
		}
		if side == "server" {
			g.BuildHint = "windows"
		}
		h.game = &g
	}
	if game != "" {
		record := map[string]any{"build": game}
		if side == "server" {
			record["build_hint"] = "windows"
		}
		state["game"] = record
	}
	records := []any{}
	for i, p := range c.Installed {
		files := map[string][]byte{"lip.toml": p.manifestTOML(side), "data": []byte(p.ID + "@" + p.Version)}
		record := map[string]any{"manifest": p.manifestJSON(side), "variant": p.Variant,
			"explicit": p.Explicit, "files": []any{p.file()}}
		switch p.Source {
		case "git":
			record["ref"] = p.identity()
			if p.Ref != "" {
				record["ref"] = p.Ref
			}
			record["commit"] = p.Commit
		case "provided":
			record["ref"] = p.identity()
		case "url":
			record["ref"] = "https://files.example/" + p.name() + ".zip"
		case "local":
			dir := filepath.Join(base, "local", p.name())
			for name, content := range files {
				fixtureWrite(t, filepath.Join(dir, name), content)
			}
			record["ref"] = fixtureFileURI(dir)
		case "store":
			z := fixtureZip(t, files)
			sum := sha256.Sum256(z)
			file := filepath.Join(root, ".lip", "local", hex.EncodeToString(sum[:]))
			fixtureWrite(t, file, z)
			record["ref"] = fixtureFileURI(file)
		default:
			t.Fatalf("unknown source %q", p.Source)
		}
		if edit != nil {
			edit(i, record)
		}
		fixtureWrite(t, filepath.Join(root, filepath.FromSlash(p.file())), files["data"])
		records = append(records, record)
	}
	state["packages"] = records
	data, err := json.Marshal(state)
	if err != nil {
		t.Fatal(err)
	}
	fixtureWrite(t, filepath.Join(root, packagefile.StateFileName), data)
	e, err := engine.Open(root, engine.EngineOptions{Side: side, Platform: fixturePlatform,
		LegacyRoleVariants: c.LegacyRoleVariants}, host.Host{GameProvider: h, CommandRunner: h, Reporter: h,
		Confirmer: h, AssetHandler: h, SourceProvider: h, Environment: h})
	if err != nil {
		t.Fatal(err)
	}
	t.Cleanup(func() { e.Close() })
	return &fixtureWorkspace{root: root, host: h, engine: e, game: game}
}

type fixtureStateFile struct {
	Game     any              `json:"game"`
	Packages []map[string]any `json:"packages"`
}

func (w *fixtureWorkspace) read(t *testing.T) ([]byte, fixtureStateFile) {
	t.Helper()
	data, err := os.ReadFile(filepath.Join(w.root, packagefile.StateFileName))
	if err != nil {
		t.Fatal(err)
	}
	var s fixtureStateFile
	if err := json.Unmarshal(data, &s); err != nil {
		t.Fatal(err)
	}
	return data, s
}

func recordState(r map[string]any) fixtureState {
	m := r["manifest"].(map[string]any)
	return fixtureState{Identity: ids.Identity(m["id"].(string), r["variant"].(string)),
		Version: m["version"].(string), Explicit: r["explicit"].(bool)}
}

func (w *fixtureWorkspace) exists(file string) bool {
	_, err := os.Stat(filepath.Join(w.root, filepath.FromSlash(file)))
	return err == nil
}

// REQ-WKS-002, REQ-WKS-003, REQ-WKS-004, REQ-WKS-005, INV-SDK-001: every case
// of tests/sdk/conformance/engine/uninstall.json.
func TestConformanceUninstall(t *testing.T) {
	data, err := os.ReadFile(filepath.Join(fixtureDir, "engine", "uninstall.json"))
	if err != nil {
		t.Fatal(err)
	}
	var fixture struct {
		Cases []fixtureCase `json:"cases"`
	}
	dec := json.NewDecoder(bytes.NewReader(data))
	dec.DisallowUnknownFields()
	if err := dec.Decode(&fixture); err != nil {
		t.Fatal(err)
	}
	if len(fixture.Cases) == 0 {
		t.Fatal("engine/uninstall.json has no cases")
	}
	for _, c := range fixture.Cases {
		t.Run(c.Name, func(t *testing.T) {
			t.Parallel()
			runFixtureCase(t, c)
		})
	}
}

func runFixtureCase(t *testing.T, c fixtureCase) {
	w := newFixtureWorkspace(t, c, nil)
	beforeRaw, before := w.read(t)
	ctx := t.Context()
	opts := engine.OperationOptions{DryRun: c.DryRun, NoDependencies: c.NoDependencies}
	var planned []engine.PlannedPackage
	var err error
	isPlan := false
	switch c.Operation {
	case "install":
		err = w.engine.Install(ctx, c.Requests, opts)
	case "update":
		err = w.engine.Update(ctx, c.Requests, opts)
	case "uninstall":
		err = w.engine.Uninstall(ctx, c.Requests, opts)
	case "plan", "planUpdate":
		isPlan = true
		planned, err = w.engine.Plan(ctx, c.Requests, c.Operation == "planUpdate")
	case "planSetup":
		isPlan = true
		req := engine.SetupRequest{ExtraRequests: c.Requests}
		if w.game != "" {
			req.Game = &w.game
		}
		var sp *engine.SetupPlan
		if sp, err = w.engine.PlanSetup(ctx, req); err == nil {
			planned = sp.Packages
		}
	default:
		t.Fatalf("unknown operation %q", c.Operation)
	}
	afterRaw, after := w.read(t)
	x := c.Expect
	h := w.host
	h.mu.Lock()
	defer h.mu.Unlock()

	if x.Error != "" {
		if got := lip.CodeOf(err); err == nil || got != x.Error {
			t.Errorf("error = %v (%s), want %s", err, got, x.Error)
		}
		if !bytes.Equal(beforeRaw, afterRaw) {
			t.Errorf("state changed after an error: %s", afterRaw)
		}
	} else {
		if err != nil {
			t.Fatalf("%s: %v (requests %v, queried %v)", c.Operation, err, h.requests, h.queried)
		}
		got := []fixtureState{}
		present := map[string]bool{}
		for _, r := range after.Packages {
			s := recordState(r)
			got = append(got, s)
			present[s.Identity] = true
		}
		want := append([]fixtureState{}, x.Packages...)
		if c.Operation != "uninstall" || x.Unordered {
			cmp := func(a, b fixtureState) int { return strings.Compare(a.Identity, b.Identity) }
			slices.SortFunc(got, cmp)
			slices.SortFunc(want, cmp)
		}
		if !slices.Equal(got, want) {
			t.Errorf("packages = %+v, want %+v", got, want)
		}
		for _, p := range c.Installed {
			if !present[p.identity()] && w.exists(p.file()) {
				t.Errorf("file %s of removed package %s remains", p.file(), p.identity())
			}
		}
		if !reflect.DeepEqual(before.Game, after.Game) {
			t.Errorf("game = %v, want %v", after.Game, before.Game)
		}
		if isPlan {
			gotPlan := []fixturePlan{}
			for _, p := range planned {
				gotPlan = append(gotPlan, fixturePlan{p.Identity, p.Version, p.Action})
			}
			if !slices.Equal(gotPlan, x.Plan) {
				t.Errorf("plan = %+v, want %+v", gotPlan, x.Plan)
			}
		}
	}
	if (x.Offline || x.NoNetwork) && len(h.requests) > 0 {
		t.Errorf("unexpected network requests: %v", h.requests)
	}
	if x.Offline && len(h.queried) > 0 {
		t.Errorf("unexpected SourceProvider queries: %v", h.queried)
	}
	for _, q := range x.Queried {
		if !slices.Contains(h.queried, q) {
			t.Errorf("%s was not queried (queried %v)", q, h.queried)
		}
	}
	for _, q := range x.NotQueried {
		if slices.Contains(h.queried, q) {
			t.Errorf("%s was queried", q)
		}
	}
	assets := slices.ContainsFunc(h.requests, func(u string) bool { return strings.HasPrefix(u, "https://assets.example/") })
	if x.NoAssets && (assets || h.planInstalls > 0) {
		t.Errorf("assets used: requests %v, planInstall calls %d", h.requests, h.planInstalls)
	}
	if x.AssetsUsed && (!assets || h.planInstalls == 0) {
		t.Errorf("assets not used: requests %v, planInstall calls %d", h.requests, h.planInstalls)
	}
	if x.Reports != "" && !slices.ContainsFunc(h.messages, func(m string) bool { return strings.Contains(m, x.Reports) }) {
		t.Errorf("no report contains %q: %v", x.Reports, h.messages)
	}
	if c.Operation == "uninstall" && h.gameCalls > 0 {
		t.Errorf("uninstall called confirmGame or GameProvider.install %d times", h.gameCalls)
	}
}

func fixtureCommit(i int) string { return fmt.Sprintf("%040x", i+1) }

// INV-WKS-002: an uninstall decided from recorded state keeps exactly the
// reachable packages, with their records unchanged and in the same order.
func TestUninstallPreservesRecordsProperty(t *testing.T) {
	rng := rand.New(rand.NewPCG(571, 2026))
	sources := []string{"git", "git", "provided", "url", "local", "store"}
	for trial := range 120 {
		n := 2 + rng.IntN(9)
		pkgs := make([]fixturePackage, n)
		deps := make([][]int, n)
		for i := range pkgs {
			p := fixturePackage{ID: fmt.Sprintf("example.com/p%d", i), Version: fmt.Sprintf("1.%d.0", rng.IntN(5)),
				Source: sources[rng.IntN(len(sources))], Commit: fixtureCommit(i), Explicit: rng.IntN(2) == 0,
				Deps: map[string]string{}}
			if p.Source == "provided" {
				p.ID = fmt.Sprintf("provided.example/p%d", i)
			}
			if p.Source == "git" && rng.IntN(3) == 0 {
				p.Ref = p.ID + "@branch:main"
			}
			for j := range i {
				if rng.IntN(3) == 0 {
					deps[i] = append(deps[i], j)
					p.Deps[pkgs[j].ID] = []string{"*", "^1.0.0", pkgs[j].Version}[rng.IntN(3)]
				}
			}
			pkgs[i] = p
		}
		pkgs[n-1].Explicit = true
		var targets []string
		target := map[int]bool{}
		for i, p := range pkgs {
			if p.Explicit && rng.IntN(2) == 0 {
				target[i] = true
				targets = append(targets, p.ID)
			}
		}
		if len(targets) == 0 {
			target[n-1] = true
			targets = append(targets, pkgs[n-1].ID)
		}
		kept := map[int]bool{}
		for i := n - 1; i >= 0; i-- {
			if pkgs[i].Explicit && !target[i] {
				kept[i] = true
			}
			if kept[i] {
				for _, j := range deps[i] {
					kept[j] = true
				}
			}
		}
		order := rng.Perm(n)
		installed := make([]fixturePackage, n)
		for k, i := range order {
			installed[k] = pkgs[i]
		}
		w := newFixtureWorkspace(t, fixtureCase{Installed: installed}, func(k int, r map[string]any) {
			r["manifest"].(map[string]any)["info"] = map[string]any{"name": "Package " + installed[k].name()}
			if k%2 == 0 {
				r["asset_data"] = map[string]any{"mcpack": map[string]any{"k": "v"}}
			} else {
				r["hooks_confirmed"] = strings.Repeat("ab", 32)
			}
		})
		_, before := w.read(t)
		want := []map[string]any{}
		for k, i := range order {
			if kept[i] {
				r := maps.Clone(before.Packages[k])
				if target[i] {
					r["explicit"] = false
				}
				want = append(want, r)
			}
		}
		if err := w.engine.Uninstall(t.Context(), targets, engine.OperationOptions{}); err != nil {
			t.Fatalf("trial %d: %v", trial, err)
		}
		_, after := w.read(t)
		if len(after.Packages) != len(want) || (len(want) > 0 && !reflect.DeepEqual(after.Packages, want)) {
			t.Fatalf("trial %d: packages = %v, want %v", trial, after.Packages, want)
		}
		w.host.mu.Lock()
		calls := len(w.host.requests) + len(w.host.queried)
		w.host.mu.Unlock()
		if calls > 0 {
			t.Fatalf("trial %d: %d network or provider calls", trial, calls)
		}
	}
}

// REQ-WKS-002: a locally reused package whose overridden owner is replaced
// reads its archive lazily and overrides the new owner's file again.
func TestLocallyReusedOverriderIsReinstalled(t *testing.T) {
	lib := fixturePackage{ID: "provided.example/lib", Version: "1.0.0", Source: "provided", dest: "shared"}
	app := fixturePackage{ID: "provided.example/app", Version: "1.0.0", Explicit: true, Source: "provided",
		Deps: map[string]string{lib.ID: "^1.0.0"}, dest: "shared"}
	newer := fixturePackage{ID: "provided.example/new", Version: "1.0.0", Deps: map[string]string{lib.ID: "^1.1.0"}}
	lib2 := lib
	lib2.Version = "1.1.0"
	w := newFixtureWorkspace(t, fixtureCase{Available: []fixturePackage{lib2, lib, app, newer}}, nil)
	ctx := t.Context()
	if err := w.engine.Install(ctx, []string{app.ID}, engine.OperationOptions{}); err != nil {
		t.Fatal(err)
	}
	if err := w.engine.Install(ctx, []string{newer.ID}, engine.OperationOptions{}); err != nil {
		t.Fatal(err)
	}
	got, _ := os.ReadFile(filepath.Join(w.root, "shared"))
	if string(got) != app.ID+"@1.0.0" {
		t.Errorf("shared = %q, want the overrider's content", got)
	}
	_, s := w.read(t)
	if !slices.ContainsFunc(s.Packages, func(r map[string]any) bool {
		return recordState(r).Identity == lib.ID && recordState(r).Version == "1.1.0"
	}) || !slices.ContainsFunc(s.Packages, func(r map[string]any) bool {
		return recordState(r).Identity == app.ID && r["overrides"] != nil
	}) {
		t.Errorf("unexpected state: %v", s.Packages)
	}
}

// REQ-WKS-003, INV-WKS-002: removing an overridden owner without replacing it
// keeps the overrider installed and drops the override entry.
func TestRemovingOverriddenOwnerKeepsOverrider(t *testing.T) {
	lib := fixturePackage{ID: "example.com/lib", Version: "1.0.0", Explicit: true, Source: "git", Commit: fixtureCommit(1)}
	app := fixturePackage{ID: "example.com/app", Version: "1.0.0", Explicit: true, Source: "git",
		Commit: fixtureCommit(2), Deps: map[string]string{lib.ID: "*"}}
	backup := strings.Repeat("cd", 32)
	w := newFixtureWorkspace(t, fixtureCase{Installed: []fixturePackage{lib, app}}, func(i int, r map[string]any) {
		if i == 1 {
			r["overrides"] = []any{map[string]any{"path": app.file(), "owner": lib.ID, "backup": backup}}
		}
	})
	fixtureWrite(t, filepath.Join(w.root, ".lip", "overrides", backup), []byte("old"))
	_, before := w.read(t)
	want := maps.Clone(before.Packages[1])
	delete(want, "overrides")
	if err := w.engine.Uninstall(t.Context(), []string{lib.ID}, engine.OperationOptions{NoDependencies: true}); err != nil {
		t.Fatal(err)
	}
	_, after := w.read(t)
	if len(after.Packages) != 1 || !reflect.DeepEqual(after.Packages[0], want) {
		t.Errorf("packages = %v, want %v", after.Packages, want)
	}
	if got, _ := os.ReadFile(filepath.Join(w.root, app.file())); string(got) != app.ID+"@1.0.0" {
		t.Errorf("overrider's file = %q", got)
	}
}

// REQ-WKS-003: an owner removed by a resolved operation leaves its overrider
// installed without that override.
func TestResolvedRemovalOfOwnerKeepsOverrider(t *testing.T) {
	lib := fixturePackage{ID: "example.com/lib", Version: "1.0.0", Source: "git", Commit: fixtureCommit(1)}
	app := fixturePackage{ID: "example.com/app", Version: "1.0.0", Explicit: true, Source: "git", Commit: fixtureCommit(2)}
	newer := fixturePackage{ID: "provided.example/new", Version: "1.0.0"}
	w := newFixtureWorkspace(t, fixtureCase{Installed: []fixturePackage{lib, app}, Available: []fixturePackage{newer}},
		func(i int, r map[string]any) {
			if i == 1 {
				r["overrides"] = []any{map[string]any{"path": app.file(), "owner": lib.ID, "backup": strings.Repeat("cd", 32)}}
			}
		})
	_, before := w.read(t)
	want := maps.Clone(before.Packages[1])
	delete(want, "overrides")
	if err := w.engine.Install(t.Context(), []string{newer.ID}, engine.OperationOptions{}); err != nil {
		t.Fatal(err)
	}
	_, after := w.read(t)
	if len(after.Packages) != 2 || !reflect.DeepEqual(after.Packages[0], want) || len(w.host.requests) > 0 {
		t.Errorf("packages = %v, requests %v", after.Packages, w.host.requests)
	}
}

// REQ-WKS-002: a dependency on a content package is satisfied from the state
// file without reading its archive.
func TestContentDependencyComesFromState(t *testing.T) {
	base := fixturePackage{ID: "levimc.internal/mcpack/base", Version: "1.0.0", Explicit: true, Source: "store"}
	newer := fixturePackage{ID: "provided.example/new", Version: "1.0.0", Deps: map[string]string{base.ID: "^1.0.0"}}
	w := newFixtureWorkspace(t, fixtureCase{Side: "client", LegacyRoleVariants: true,
		Installed: []fixturePackage{base}, Available: []fixturePackage{newer}}, nil)
	if err := os.RemoveAll(filepath.Join(w.root, ".lip", "local")); err != nil {
		t.Fatal(err)
	}
	_, before := w.read(t)
	if err := w.engine.Install(t.Context(), []string{newer.ID}, engine.OperationOptions{}); err != nil {
		t.Fatal(err)
	}
	_, after := w.read(t)
	if len(after.Packages) != 2 || !reflect.DeepEqual(after.Packages[0], before.Packages[0]) {
		t.Errorf("packages = %v", after.Packages)
	}
}

// REQ-WKS-005: planning checks no file conflict, which a dry run still does.
func TestPlanChecksNoFileConflict(t *testing.T) {
	lib := fixturePackage{ID: "example.com/lib", Version: "1.0.0", Explicit: true, Source: "git", Commit: fixtureCommit(1)}
	newer := fixturePackage{ID: "provided.example/new", Version: "1.0.0", dest: lib.file()}
	w := newFixtureWorkspace(t, fixtureCase{Installed: []fixturePackage{lib}, Available: []fixturePackage{newer}}, nil)
	planned, err := w.engine.Plan(t.Context(), []string{newer.ID}, false)
	if err != nil || len(planned) != 1 || planned[0].Identity != newer.ID {
		t.Fatalf("plan = %+v, %v", planned, err)
	}
	if !slices.ContainsFunc(w.host.messages, func(m string) bool { return strings.Contains(m, "would install") }) {
		t.Errorf("no preview message in %v", w.host.messages)
	}
	err = w.engine.Install(t.Context(), []string{newer.ID}, engine.OperationOptions{DryRun: true})
	if lip.CodeOf(err) != lip.CodeFileConflict {
		t.Errorf("dry run error = %v", err)
	}
}

func (w *fixtureWorkspace) content(file string) string {
	b, _ := os.ReadFile(filepath.Join(w.root, filepath.FromSlash(file)))
	return string(b)
}

// overridesOf are the overrides that the state file records for a package.
func (w *fixtureWorkspace) overridesOf(t *testing.T, identity string) []map[string]any {
	t.Helper()
	_, s := w.read(t)
	for _, r := range s.Packages {
		if recordState(r).Identity != identity {
			continue
		}
		var out []map[string]any
		list, _ := r["overrides"].([]any)
		for _, o := range list {
			out = append(out, o.(map[string]any))
		}
		return out
	}
	t.Fatalf("%s is not installed: %v", identity, s.Packages)
	return nil
}

// overrideChain prepares n packages that all write the file "shared", each
// overriding the one before it. Every package is installed explicitly.
func overrideChain(t *testing.T, n int) (*fixtureWorkspace, []fixturePackage) {
	t.Helper()
	pkgs := make([]fixturePackage, n)
	for i := range pkgs {
		pkgs[i] = fixturePackage{ID: fmt.Sprintf("provided.example/layer%d", i), Version: "1.0.0", Explicit: true,
			Source: "provided", dest: "shared", Deps: map[string]string{}}
		if i > 0 {
			pkgs[i].Deps[pkgs[i-1].ID] = "*"
		}
	}
	w := newFixtureWorkspace(t, fixtureCase{Installed: pkgs, Available: pkgs}, func(i int, r map[string]any) {
		if i == 0 {
			return
		}
		saved := []byte(pkgs[i-1].ID + "@1.0.0")
		sum := sha256.Sum256(saved)
		backup := hex.EncodeToString(sum[:])
		o := map[string]any{"path": "shared", "owner": pkgs[i-1].ID, "backup": backup}
		if i == 1 {
			o["executable"] = true
		}
		r["overrides"] = []any{o}
	})
	for i := range n - 1 {
		saved := []byte(pkgs[i].ID + "@1.0.0")
		sum := sha256.Sum256(saved)
		fixtureWrite(t, filepath.Join(w.root, ".lip", "overrides", hex.EncodeToString(sum[:])), saved)
	}
	return w, pkgs
}

func (w *fixtureWorkspace) backups() []string {
	entries, _ := os.ReadDir(filepath.Join(w.root, ".lip", "overrides"))
	var out []string
	for _, e := range entries {
		out = append(out, e.Name())
	}
	return out
}

// REQ-WKS-003, INV-WKS-002: removing packages in the middle of a chain of
// overrides hands the override of the lowest removed one to the overrider
// above them, with its saved copy.
func TestOverriderTakesOverOverrideOfRemovedOwner(t *testing.T) {
	for _, links := range []int{1, 3} {
		t.Run(fmt.Sprintf("%d removed", links), func(t *testing.T) {
			w, pkgs := overrideChain(t, links+2)
			top := pkgs[links+1].ID
			want := w.overridesOf(t, pkgs[1].ID)
			var removed []string
			for _, p := range pkgs[1 : links+1] {
				removed = append(removed, p.ID)
			}
			noDeps := engine.OperationOptions{NoDependencies: true}
			if err := w.engine.Uninstall(t.Context(), removed, noDeps); err != nil {
				t.Fatal(err)
			}
			if got := w.overridesOf(t, top); !reflect.DeepEqual(got, want) {
				t.Fatalf("overrides = %v, want %v", got, want)
			}
			if got := w.backups(); !slices.Equal(got, []string{want[0]["backup"].(string)}) {
				t.Errorf("saved copies = %v, want only %v", got, want[0]["backup"])
			}
			if got := w.content("shared"); got != top+"@1.0.0" {
				t.Errorf("shared = %q", got)
			}
			if err := w.engine.Uninstall(t.Context(), []string{top}, noDeps); err != nil {
				t.Fatal(err)
			}
			if got := w.content("shared"); got != pkgs[0].ID+"@1.0.0" {
				t.Errorf("restored shared = %q", got)
			}
			if runtime.GOOS != "windows" {
				if info, err := os.Stat(filepath.Join(w.root, "shared")); err != nil || info.Mode().Perm()&0o100 == 0 {
					t.Errorf("restored file lost its executable bit: %v, %v", info, err)
				}
			}
		})
	}
}

// REQ-WKS-003: when the lowest owner of a chain is removed too, the override
// is dropped.
func TestRemovingWholeLowerChainDropsOverride(t *testing.T) {
	w, pkgs := overrideChain(t, 3)
	err := w.engine.Uninstall(t.Context(), []string{pkgs[0].ID, pkgs[1].ID}, engine.OperationOptions{NoDependencies: true})
	if err != nil {
		t.Fatal(err)
	}
	if got := w.overridesOf(t, pkgs[2].ID); len(got) != 0 {
		t.Errorf("overrides = %v", got)
	}
	if got := w.backups(); len(got) != 0 {
		t.Errorf("saved copies = %v", got)
	}
	if got := w.content("shared"); got != pkgs[2].ID+"@1.0.0" {
		t.Errorf("shared = %q", got)
	}
}

// REQ-WKS-003: removing an overrider together with the owners in the middle
// of its chain restores the file of the lowest owner.
func TestRemovingOverriderWithMiddleOwnersRestoresLowerFile(t *testing.T) {
	w, pkgs := overrideChain(t, 4)
	if err := w.engine.Uninstall(t.Context(), []string{pkgs[1].ID, pkgs[2].ID, pkgs[3].ID},
		engine.OperationOptions{NoDependencies: true}); err != nil {
		t.Fatal(err)
	}
	if got := w.content("shared"); got != pkgs[0].ID+"@1.0.0" {
		t.Errorf("shared = %q", got)
	}
	if got := w.backups(); len(got) != 0 {
		t.Errorf("saved copies = %v", got)
	}
}

// REQ-WKS-002: a resolved operation that removes the middle owner of a chain
// and replaces the lowest one reinstalls the overrider over the new file.
func TestReplacingLowerOwnerThroughRemovedMiddleReinstallsOverrider(t *testing.T) {
	base := fixturePackage{ID: "provided.example/base", Version: "1.0.0", Source: "provided", dest: "shared"}
	mid := fixturePackage{ID: "provided.example/mid", Version: "1.0.0", Source: "provided", dest: "shared",
		Deps: map[string]string{base.ID: "^1.0.0"}}
	top := fixturePackage{ID: "provided.example/top", Version: "1.0.0", Explicit: true, Source: "provided",
		dest: "shared", Deps: map[string]string{base.ID: "^1.0.0"}}
	newer := fixturePackage{ID: "provided.example/new", Version: "1.0.0", Deps: map[string]string{base.ID: "^1.1.0"}}
	base2 := base
	base2.Version = "1.1.0"
	pkgs := []fixturePackage{base, mid, top}
	w := newFixtureWorkspace(t, fixtureCase{Installed: pkgs, Available: []fixturePackage{base2, base, mid, top, newer}},
		func(i int, r map[string]any) {
			if i > 0 {
				sum := sha256.Sum256([]byte(pkgs[i-1].ID + "@1.0.0"))
				r["overrides"] = []any{map[string]any{"path": "shared", "owner": pkgs[i-1].ID,
					"backup": hex.EncodeToString(sum[:])}}
			}
		})
	for _, p := range pkgs[:2] {
		saved := []byte(p.ID + "@1.0.0")
		sum := sha256.Sum256(saved)
		fixtureWrite(t, filepath.Join(w.root, ".lip", "overrides", hex.EncodeToString(sum[:])), saved)
	}
	if err := w.engine.Install(t.Context(), []string{newer.ID}, engine.OperationOptions{}); err != nil {
		t.Fatal(err)
	}
	sum := sha256.Sum256([]byte(base.ID + "@1.1.0"))
	want := []map[string]any{{"path": "shared", "owner": base.ID, "backup": hex.EncodeToString(sum[:])}}
	if got := w.overridesOf(t, top.ID); !reflect.DeepEqual(got, want) {
		t.Errorf("overrides = %v, want %v", got, want)
	}
	if got := w.content("shared"); got != top.ID+"@1.0.0" {
		t.Errorf("shared = %q", got)
	}
}

// REQ-WKS-003: the fallback of an uninstall matches the other dependencies
// by identity, also when it has to choose versions again.
func TestUninstallFallbackMatchesByIdentity(t *testing.T) {
	lib := fixturePackage{ID: "example.com/lib", Version: "1.0.0", Source: "url"}
	other := fixturePackage{ID: "provided.example/other", Version: "1.0.0", Source: "provided"}
	other2 := fixturePackage{ID: other.ID, Version: "1.1.0"}
	missing := fixturePackage{ID: "provided.example/missing", Version: "1.0.0",
		Deps: map[string]string{other.ID: "^1.1.0", lib.ID: "*"}}
	app := fixturePackage{ID: "example.com/app", Version: "1.0.0", Explicit: true, Source: "git",
		Commit: fixtureCommit(1), Deps: map[string]string{lib.ID: "*", other.ID: "*", missing.ID: "*"}}
	target := fixturePackage{ID: "example.com/target", Version: "1.0.0", Explicit: true, Source: "git",
		Commit: fixtureCommit(2)}
	runFixtureCase(t, fixtureCase{Installed: []fixturePackage{lib, other, app, target},
		Available: []fixturePackage{other2, other, missing}, Operation: "uninstall", Requests: []string{target.ID},
		Expect: fixtureExpect{Unordered: true, NoNetwork: true, Packages: []fixtureState{
			{lib.ID, "1.0.0", false}, {other.ID, "1.1.0", false}, {missing.ID, "1.0.0", false}, {app.ID, "1.0.0", true}}}})
}

// REQ-WKS-002: an operation that chooses a game reuses an installed
// dependency locally only when that game satisfies its game dependencies.
func TestChosenGameLimitsLocalReuse(t *testing.T) {
	builds, err := os.ReadFile(filepath.Join(fixtureDir, "server", "bds-versions.json"))
	if err != nil {
		t.Fatal(err)
	}
	lib := fixturePackage{ID: "provided.example/lib", Version: "1.0.0", Source: "provided",
		Deps: map[string]string{"minecraft": "1.26.60"}}
	lib2 := fixturePackage{ID: lib.ID, Version: "1.1.0", Deps: map[string]string{"minecraft": "1.26.70"}}
	app := fixturePackage{ID: "provided.example/app", Version: "1.0.0", Explicit: true, Source: "provided",
		Deps: map[string]string{lib.ID: "^1.0.0"}}
	newer := fixturePackage{ID: "provided.example/new", Version: "1.0.0", Deps: map[string]string{lib.ID: "^1.0.0"}}
	ops := map[string]func(ctx context.Context, e *engine.Engine, game string) error{
		"install": func(ctx context.Context, e *engine.Engine, game string) error {
			return e.Install(ctx, []string{"minecraft@" + game, newer.ID}, engine.OperationOptions{})
		},
		"update": func(ctx context.Context, e *engine.Engine, game string) error {
			return e.Update(ctx, []string{"minecraft@" + game, app.ID}, engine.OperationOptions{})
		},
		"setup": func(ctx context.Context, e *engine.Engine, game string) error {
			return e.Setup(ctx, engine.SetupRequest{Game: &game}, engine.OperationOptions{})
		},
	}
	for name, op := range ops {
		for game, want := range map[string]string{"1.26.60": "1.0.0", "1.26.70": "1.1.0"} {
			t.Run(name+" "+game, func(t *testing.T) {
				w := newFixtureWorkspace(t, fixtureCase{Installed: []fixturePackage{lib, app},
					Available: []fixturePackage{lib2, lib, app, newer}}, nil)
				w.host.builds, w.host.allowGame = builds, true
				if err := op(t.Context(), w.engine, game); err != nil {
					t.Fatal(err)
				}
				_, s := w.read(t)
				if !slices.ContainsFunc(s.Packages, func(r map[string]any) bool {
					return recordState(r) == fixtureState{lib.ID, want, false}
				}) {
					t.Errorf("packages = %v, want %s %s", s.Packages, lib.ID, want)
				}
				if queried := slices.Contains(w.host.queried, lib.ID); queried != (want != lib.Version) {
					t.Errorf("queried %v", w.host.queried)
				}
			})
		}
	}
}

// REQ-WKS-003: the fallback of an uninstall matches a role variant
// dependency by identity too.
func TestUninstallFallbackMatchesRoleVariantByIdentity(t *testing.T) {
	lib := fixturePackage{ID: "example.com/lib", Version: "1.0.0", Source: "url"}
	missing := fixturePackage{ID: "provided.example/missing", Version: "1.0.0"}
	app := fixturePackage{ID: "example.com/app", Version: "1.0.0", Explicit: true, Source: "git",
		Commit: fixtureCommit(1), Deps: map[string]string{lib.ID + "#client": "*", missing.ID: "*"}}
	target := fixturePackage{ID: "example.com/target", Version: "1.0.0", Explicit: true, Source: "git",
		Commit: fixtureCommit(2)}
	runFixtureCase(t, fixtureCase{Side: "client", LegacyRoleVariants: true,
		Installed: []fixturePackage{lib, app, target}, Available: []fixturePackage{missing},
		Operation: "uninstall", Requests: []string{target.ID},
		Expect: fixtureExpect{Unordered: true, NoNetwork: true, Packages: []fixtureState{
			{lib.ID, "1.0.0", false}, {missing.ID, "1.0.0", false}, {app.ID, "1.0.0", true}}}})
}
