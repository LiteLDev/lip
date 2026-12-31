package engine_test

import (
	"archive/zip"
	"bytes"
	"context"
	"encoding/json"
	"errors"
	"fmt"
	"io"
	"io/fs"
	"maps"
	"math/rand/v2"
	"net/http"
	"os"
	"path"
	"path/filepath"
	"reflect"
	"slices"
	"strconv"
	"strings"
	"sync"
	"sync/atomic"
	"testing"
	"time"

	lip "github.com/LiteLDev/lip/sdk/go"
	"github.com/LiteLDev/lip/sdk/go/engine"
	"github.com/LiteLDev/lip/sdk/go/host"
	"github.com/LiteLDev/lip/sdk/go/internal/txn"
	"github.com/LiteLDev/lip/sdk/go/packagefile"
	"github.com/LiteLDev/lip/sdk/go/versions"
)

const concGame = "1.26.60.6"

// concTimeout bounds every wait of these tests.
const concTimeout = 20 * time.Second

type concPackage struct {
	Name     string   `json:"name"`
	Version  string   `json:"version"`
	Deps     []string `json:"deps"`
	Asset    string   `json:"asset"`
	Dest     string   `json:"dest"`
	Missing  bool     `json:"missing"`
	BadPlace bool     `json:"badPlace"`
	Hook     string   `json:"hook"`

	// Not fixture fields.
	ranges map[string]string // dependency ranges
	extra  string            // more TOML assets
	self   bool              // a "self" asset instead of a download
}

type concCall struct {
	Op       string   `json:"op"`
	Requests []string `json:"requests"`
	Cancel   bool     `json:"cancel"`
}

type concExpect struct {
	Outcomes       []string   `json:"outcomes"`
	Installed      []string   `json:"installed"`
	InstalledOneOf [][]string `json:"installedOneOf"`
	SameAsSerial   bool       `json:"sameAsSerial"`
}

type concCase struct {
	Name         string        `json:"name"`
	Requirements []string      `json:"requirements"`
	Concurrent   bool          `json:"concurrent"`
	SharedEngine bool          `json:"sharedEngine"`
	Barrier      []string      `json:"barrier"`
	Delay        []string      `json:"delay"`
	Installed    []concPackage `json:"installed"`
	Available    []concPackage `json:"available"`
	Calls        []concCall    `json:"calls"`
	Expect       concExpect    `json:"expect"`
}

func concID(name string) string { return "provided.example/" + name }

func (p concPackage) asset() string {
	if p.Asset != "" {
		return p.Asset
	}
	return p.Name
}

func (p concPackage) file() string {
	if p.Dest != "" {
		return p.Dest
	}
	return "pkgs/" + p.Name + "/data"
}

func (p concPackage) manifest() []byte {
	q := strconv.Quote
	var b strings.Builder
	fmt.Fprintf(&b, "format = 4\nid = %s\nversion = %s\n[[variants.\"\"]]\nside = \"server\"\nplatform = %s\n",
		q(concID(p.Name)), q(p.Version), q(fixturePlatform))
	var deps []string
	for _, d := range p.Deps {
		deps = append(deps, q(concID(d))+` = "*"`)
	}
	for _, d := range slices.Sorted(maps.Keys(p.ranges)) {
		k := d
		if d != "minecraft" {
			k = concID(d)
		}
		deps = append(deps, q(k)+" = "+q(p.ranges[d]))
	}
	if len(deps) > 0 {
		fmt.Fprintf(&b, "deps = { %s }\n", strings.Join(deps, ", "))
	}
	if p.Hook != "" {
		fmt.Fprintf(&b, "hooks = { post_install = [%s] }\n", q(p.Hook))
	}
	src := "data"
	if p.BadPlace {
		src = "absent"
	}
	asset := fmt.Sprintf(`{ type = "zip", urls = [%s], place = [{ src = %s, dest = %s }] }`,
		q("https://assets.example/"+p.asset()+".zip"), q(src), q(p.file()))
	if p.self {
		asset = fmt.Sprintf(`{ type = "self", place = [{ src = %s, dest = %s }] }`, q(src), q(p.file()))
	}
	fmt.Fprintf(&b, "assets = [%s%s]\n", asset, p.extra)
	return []byte(b.String())
}

// concHost is a thread-safe host of every interface.
type concHost struct {
	*fixtureHost
	cmu       sync.Mutex
	available []concPackage
	zips      map[string][]byte
	missing   map[string]bool
	fetched   []string
	// gate, when set, runs before an asset is served.
	gate func(req *http.Request, asset string) error
	// onProvide, when set, runs before the provider answers.
	onProvide func(location string) error
	onHook    func(command string)
	onPlan    func(ctx context.Context, req host.AssetPlanRequest) (*host.AssetPlanResult, error)
	archive   func(p concPackage) host.ArchiveReader
	local     *host.ProvidedPackage
	hostCalls []string
	bars      map[string]bool
}

func (h *concHost) with(f func()) {
	h.cmu.Lock()
	defer h.cmu.Unlock()
	f()
}

func (h *concHost) called(what string) { h.with(func() { h.hostCalls = append(h.hostCalls, what) }) }

func (h *concHost) calls() []string {
	h.cmu.Lock()
	defer h.cmu.Unlock()
	return slices.Clone(h.hostCalls)
}

func (h *concHost) fetches() []string {
	h.cmu.Lock()
	defer h.cmu.Unlock()
	return slices.Clone(h.fetched)
}

func (h *concHost) serve(pkgs ...concPackage) {
	h.with(func() {
		h.available = pkgs
		h.missing = map[string]bool{}
		for _, p := range pkgs {
			if p.Missing {
				h.missing[p.asset()] = true
			}
		}
	})
}

func (h *concHost) Transport() http.RoundTripper { return h }

func concResponse(req *http.Request, status int, body []byte) *http.Response {
	return &http.Response{StatusCode: status, Status: fmt.Sprintf("%d %s", status, http.StatusText(status)),
		Proto: "HTTP/1.1", ProtoMajor: 1, ProtoMinor: 1, Header: http.Header{},
		Body: io.NopCloser(bytes.NewReader(body)), ContentLength: int64(len(body)), Request: req}
}

func (h *concHost) RoundTrip(req *http.Request) (*http.Response, error) {
	u := req.URL.String()
	if u == "https://levimc.org/api/v5/mc/bds/versions/index.json" {
		return concResponse(req, 200, h.builds), nil
	}
	name, ok := strings.CutPrefix(u, "https://assets.example/")
	if !ok {
		return nil, errors.New("offline: " + u)
	}
	asset := strings.TrimSuffix(name, ".zip")
	h.cmu.Lock()
	h.fetched = append(h.fetched, asset)
	gate, missing, body := h.gate, h.missing[asset], h.zips[asset]
	h.cmu.Unlock()
	if gate != nil {
		if err := gate(req, asset); err != nil {
			return nil, err
		}
	}
	if missing {
		return concResponse(req, 404, nil), nil
	}
	if body == nil {
		body = h.assetZip
	}
	return concResponse(req, 200, body), nil
}

func (h *concHost) provided(location string) ([]concPackage, error) {
	h.cmu.Lock()
	hook, all := h.onProvide, h.available
	h.cmu.Unlock()
	if hook != nil {
		if err := hook(location); err != nil {
			return nil, err
		}
	}
	var out []concPackage
	for _, p := range all {
		if concID(p.Name) == location {
			out = append(out, p)
		}
	}
	return out, nil
}

func (h *concHost) ListVersions(_ context.Context, q host.SourceQuery) ([]host.ProvidedVersion, error) {
	pkgs, err := h.provided(q.Location)
	if err != nil {
		return nil, err
	}
	out := []host.ProvidedVersion{}
	for _, p := range pkgs {
		out = append(out, host.ProvidedVersion{Version: p.Version})
	}
	return out, nil
}

func (h *concHost) ReadPackage(_ context.Context, q host.SourceQuery, version string) (*host.ProvidedPackage, error) {
	pkgs, err := h.provided(q.Location)
	if err != nil {
		return nil, err
	}
	for _, p := range pkgs {
		if p.Version == version {
			out := &host.ProvidedPackage{Manifest: p.manifest()}
			if h.archive != nil {
				out.Archive = h.archive(p)
			} else if p.self {
				out.Archive = fixtureArchive{"data": []byte(p.Name + "@" + p.Version)}
			}
			return out, nil
		}
	}
	return nil, nil
}

func (h *concHost) ReadLocal(context.Context, string, string, string) (*host.ProvidedPackage, error) {
	return h.local, nil
}

func (h *concHost) Handles(assetType string) bool {
	h.called("Handles")
	return assetType == "mcpack"
}

func (h *concHost) PlanInstall(ctx context.Context, req host.AssetPlanRequest) (*host.AssetPlanResult, error) {
	h.called("PlanInstall")
	if h.onPlan != nil {
		return h.onPlan(ctx, req)
	}
	return &host.AssetPlanResult{}, nil
}

func (h *concHost) FinalizeAssets(context.Context, host.AssetFinalizeRequest) ([]host.FileWrite, error) {
	h.called("FinalizeAssets")
	return nil, nil
}

func (h *concHost) ScanUnowned(context.Context, host.UnownedScanRequest) ([]host.AdoptedContent, error) {
	h.called("ScanUnowned")
	return nil, nil
}

func (h *concHost) ConfirmHooks(context.Context, []host.HookConfirmation) (bool, error) {
	h.called("ConfirmHooks")
	return true, nil
}

func (h *concHost) ConfirmGame(context.Context, *versions.GameVersion, versions.GameVersion) (bool, error) {
	h.called("ConfirmGame")
	return true, nil
}

func (h *concHost) Run(_ context.Context, _, command string, _ map[string]string, _ host.Reporter) (int, error) {
	h.called("Run")
	if h.onHook != nil {
		h.onHook(command)
	}
	if command == "fail" {
		return 1, nil
	}
	return 0, nil
}

func (h *concHost) Install(context.Context, string, versions.GameVersion, string, host.Reporter) error {
	h.called("GameProvider.Install")
	return nil
}

func (h *concHost) Progress(p host.Progress) {
	h.with(func() {
		if p.Done {
			delete(h.bars, p.ID)
		} else {
			h.bars[p.ID] = true
		}
	})
}

type concWorkspace struct {
	*fixtureWorkspace
	ch *concHost
}

var (
	concOnce   sync.Once
	concBuilds []byte
	concZip    []byte
)

func newConcWorkspace(t *testing.T) *concWorkspace {
	t.Helper()
	concOnce.Do(func() {
		var err error
		if concBuilds, err = os.ReadFile(filepath.Join(fixtureDir, "server", "bds-versions.json")); err != nil {
			t.Fatal(err)
		}
		concZip = fixtureZip(t, map[string][]byte{"data": []byte("asset")})
	})
	base := t.TempDir()
	root := filepath.Join(base, "ws")
	g, _ := versions.ParseGame(concGame)
	g.BuildHint = "windows"
	fh := &fixtureHost{side: "server", cache: filepath.Join(base, "host"), game: &g, assetZip: concZip, builds: concBuilds}
	fixtureWrite(t, filepath.Join(root, packagefile.StateFileName), []byte(`{"format":4,"side":"server",`+
		`"platform":"win-x64","game":{"build":"1.26.60.6","build_hint":"windows"},"packages":[]}`))
	return &concWorkspace{fixtureWorkspace: &fixtureWorkspace{root: root, host: fh, game: concGame},
		ch: &concHost{fixtureHost: fh, zips: map[string][]byte{}, bars: map[string]bool{}}}
}

func (w *concWorkspace) open(t *testing.T, concurrent bool) *engine.Engine {
	t.Helper()
	h := w.ch
	e, err := engine.Open(w.root, engine.EngineOptions{Side: "server", Platform: fixturePlatform, Concurrent: concurrent},
		host.Host{GameProvider: h, CommandRunner: h, Reporter: h, Confirmer: h, AssetHandler: h,
			SourceProvider: h, Environment: h})
	if err != nil {
		t.Fatal(err)
	}
	t.Cleanup(func() { e.Close() })
	return e
}

// preinstall installs pkgs and forgets their downloads.
func (w *concWorkspace) preinstall(t *testing.T, pkgs ...concPackage) {
	t.Helper()
	if len(pkgs) == 0 {
		return
	}
	w.ch.serve(pkgs...)
	e := w.open(t, false)
	var reqs []string
	for _, p := range pkgs {
		reqs = append(reqs, concID(p.Name))
	}
	if err := e.Install(t.Context(), reqs, engine.OperationOptions{}); err != nil {
		t.Fatalf("installing beforehand: %v", err)
	}
	if err := e.CacheClean(t.Context()); err != nil {
		t.Fatal(err)
	}
	w.ch.with(func() { w.ch.fetched, w.ch.hostCalls = nil, nil })
}

func concRun(ctx context.Context, e *engine.Engine, c concCall) error {
	var reqs []string
	for _, r := range c.Requests {
		reqs = append(reqs, concID(r))
	}
	var o engine.OperationOptions
	switch c.Op {
	case "install":
		return e.Install(ctx, reqs, o)
	case "update":
		return e.Update(ctx, reqs, o)
	case "uninstall":
		return e.Uninstall(ctx, reqs, o)
	case "setup":
		game := concGame
		return e.Setup(ctx, engine.SetupRequest{Game: &game, ExtraRequests: reqs}, o)
	case "adopt":
		_, err := e.Adopt(ctx)
		return err
	case "recover":
		return e.Recover(ctx)
	case "releaseLocalOwner":
		_, err := e.ReleaseLocalOwner(ctx, "pkgs/x")
		return err
	}
	return fmt.Errorf("unknown op %q", c.Op)
}

func concOutcome(err error) string {
	if err == nil {
		return "ok"
	}
	return lip.CodeOf(err)
}

func (w *concWorkspace) installedSet(t *testing.T) []string {
	t.Helper()
	_, s := w.read(t)
	out := []string{}
	for _, r := range s.Packages {
		st := recordState(r)
		out = append(out, path.Base(st.Identity)+"@"+st.Version)
	}
	slices.Sort(out)
	return out
}

func (w *concWorkspace) pkgFiles(t *testing.T) map[string]string {
	t.Helper()
	out := map[string]string{}
	err := filepath.WalkDir(filepath.Join(w.root, "pkgs"), func(p string, d fs.DirEntry, err error) error {
		if err != nil {
			if errors.Is(err, fs.ErrNotExist) {
				return nil
			}
			return err
		}
		if d.IsDir() {
			return nil
		}
		b, err := os.ReadFile(p)
		rel, _ := filepath.Rel(w.root, p)
		out[filepath.ToSlash(rel)] = string(b)
		return err
	})
	if err != nil {
		t.Fatal(err)
	}
	return out
}

func concWait[T any](t *testing.T, ch <-chan T, what string) T {
	t.Helper()
	select {
	case v := <-ch:
		return v
	case <-time.After(concTimeout):
		t.Fatalf("timed out waiting for %s", what)
		panic("unreachable")
	}
}

// REQ-WKS-006, REQ-WKS-007, REQ-WKS-008, REQ-WKS-009: every case of
// tests/sdk/conformance/engine/concurrency.json.
func TestConformanceConcurrency(t *testing.T) {
	data, err := os.ReadFile(filepath.Join(fixtureDir, "engine", "concurrency.json"))
	if err != nil {
		t.Fatal(err)
	}
	var fixture struct {
		Cases []concCase `json:"cases"`
	}
	dec := json.NewDecoder(bytes.NewReader(data))
	dec.DisallowUnknownFields()
	if err := dec.Decode(&fixture); err != nil {
		t.Fatal(err)
	}
	if len(fixture.Cases) == 0 {
		t.Fatal("engine/concurrency.json has no cases")
	}
	for _, c := range fixture.Cases {
		t.Run(c.Name, func(t *testing.T) {
			t.Parallel()
			runConcCase(t, c)
		})
	}
}

func runConcCase(t *testing.T, c concCase) {
	w := newConcWorkspace(t)
	w.preinstall(t, c.Installed...)
	w.ch.serve(c.Available...)

	var mu sync.Mutex
	arrived, answered := map[string]bool{}, map[string]bool{}
	reached, released, othersDone := make(chan struct{}), make(chan struct{}), make(chan struct{})
	var others []string
	for _, p := range c.Available {
		if !slices.Contains(c.Delay, p.asset()) && !slices.Contains(others, p.asset()) {
			others = append(others, p.asset())
		}
	}
	if len(others) == 0 {
		close(othersDone)
	}
	hold := func(req *http.Request, ch chan struct{}, what string) error {
		select {
		case <-ch:
			return nil
		case <-req.Context().Done():
			return req.Context().Err()
		case <-time.After(concTimeout):
			t.Errorf("timed out: %s", what)
			return errors.New("timed out")
		}
	}
	w.ch.gate = func(req *http.Request, asset string) error {
		if slices.Contains(c.Barrier, asset) {
			mu.Lock()
			if !arrived[asset] {
				arrived[asset] = true
				if len(arrived) == len(c.Barrier) {
					close(reached)
				}
			}
			mu.Unlock()
			if err := hold(req, released, "barrier for "+asset); err != nil {
				return err
			}
		}
		if slices.Contains(c.Delay, asset) {
			return hold(req, othersDone, "delay of "+asset)
		}
		mu.Lock()
		if slices.Contains(others, asset) && !answered[asset] {
			answered[asset] = true
			if len(answered) == len(others) {
				close(othersDone)
			}
		}
		mu.Unlock()
		return nil
	}

	shared := w.open(t, c.Concurrent)
	start := make(chan struct{})
	errs := make([]error, len(c.Calls))
	cancels := make([]context.CancelFunc, len(c.Calls))
	done := make([]chan struct{}, len(c.Calls))
	for i, call := range c.Calls {
		e := shared
		if !c.SharedEngine {
			e = w.open(t, c.Concurrent)
		}
		ctx, cancel := context.WithCancel(t.Context())
		defer cancel()
		cancels[i], done[i] = cancel, make(chan struct{})
		go func() {
			defer close(done[i])
			<-start
			errs[i] = concRun(ctx, e, call)
		}()
	}
	close(start)
	if len(c.Barrier) > 0 {
		select {
		case <-reached:
			for i, call := range c.Calls {
				if call.Cancel {
					cancels[i]()
					select {
					case <-done[i]:
					case <-time.After(concTimeout):
						t.Errorf("cancelled call %d did not return", i)
					}
				}
			}
		case <-time.After(concTimeout):
			t.Errorf("barrier %v not reached", c.Barrier)
		}
	}
	close(released)
	var outcomes []string
	for i := range c.Calls {
		concWait(t, done[i], fmt.Sprintf("call %d", i))
		outcomes = append(outcomes, concOutcome(errs[i]))
	}
	slices.Sort(outcomes)

	want := slices.Clone(c.Expect.Outcomes)
	if c.Expect.SameAsSerial {
		s := newConcWorkspace(t)
		s.preinstall(t, c.Installed...)
		s.ch.serve(c.Available...)
		first := c.Calls[0]
		first.Requests = first.Requests[:1]
		serial := concOutcome(concRun(t.Context(), s.open(t, c.Concurrent), first))
		if serial == "ok" {
			t.Fatal("the first request alone succeeds")
		}
		for i := range want {
			if want[i] == "*" {
				want[i] = serial
			}
		}
	}
	slices.Sort(want)
	if !slices.Equal(outcomes, want) {
		t.Errorf("outcomes = %v, want %v (%v)", outcomes, want, errs)
	}

	got := w.installedSet(t)
	options := c.Expect.InstalledOneOf
	if options == nil {
		options = [][]string{c.Expect.Installed}
	}
	if !slices.ContainsFunc(options, func(o []string) bool {
		o = slices.Clone(o)
		slices.Sort(o)
		return slices.Equal(o, got)
	}) {
		t.Errorf("installed = %v, want one of %v", got, options)
	}
	all := append(slices.Clone(c.Installed), c.Available...)
	expected := map[string]bool{}
	for _, g := range got {
		name, version, _ := strings.Cut(g, "@")
		for _, p := range all {
			if p.Name == name && p.Version == version {
				expected[p.file()] = true
				if !w.exists(p.file()) {
					t.Errorf("%s of %s is missing", p.file(), g)
				}
			}
		}
	}
	for f := range w.pkgFiles(t) {
		if !expected[f] {
			t.Errorf("unexpected file %s", f)
		}
	}
	if w.exists(".lip/journal") {
		t.Error("journal left")
	}
}

// holdLock takes the workspace lock as another process does.
func (w *concWorkspace) holdLock(t *testing.T) func() {
	t.Helper()
	m, err := txn.Lock(w.root)
	if err != nil {
		t.Fatal(err)
	}
	var once sync.Once
	release := func() { once.Do(func() { m.Close() }) }
	t.Cleanup(release)
	return release
}

func (w *concWorkspace) leaveJournal(t *testing.T) {
	t.Helper()
	tx, err := txn.Begin(w.root, txn.Options{})
	if err != nil {
		t.Fatal(err)
	}
	if err := tx.WriteFile("interrupted.txt", strings.NewReader("x")); err != nil {
		t.Fatal(err)
	}
	tx.Close()
}

func concAsync(ctx context.Context, e *engine.Engine, c concCall) <-chan error {
	ch := make(chan error, 1)
	go func() { ch <- concRun(ctx, e, c) }()
	return ch
}

func concStillWaiting(t *testing.T, ch <-chan error) {
	t.Helper()
	select {
	case err := <-ch:
		t.Fatalf("returned while the lock was held: %v", err)
	case <-time.After(150 * time.Millisecond):
	}
}

func concCached(w *concWorkspace) bool {
	entries, _ := os.ReadDir(w.ch.CacheDir())
	for _, e := range entries {
		if strings.HasPrefix(e.Name(), "http-") && !strings.HasSuffix(e.Name(), ".meta") {
			return true
		}
	}
	return false
}

func concEventually(t *testing.T, what string, cond func() bool) {
	t.Helper()
	deadline := time.Now().Add(concTimeout)
	for !cond() {
		if time.Now().After(deadline) {
			t.Fatalf("timed out waiting for %s", what)
		}
		time.Sleep(5 * time.Millisecond)
	}
}

// REQ-WKS-006: with the journal of an interrupted operation, nothing is
// downloaded before the lock is held and the journal recovered.
func TestConcurrentPreparationSkippedWithJournal(t *testing.T) {
	w := newConcWorkspace(t)
	w.ch.serve(concPackage{Name: "a", Version: "1.0.0"})
	w.leaveJournal(t)
	w.ch.gate = func(*http.Request, string) error {
		if w.exists(".lip/journal") || w.exists("interrupted.txt") {
			t.Error("download before recovery")
		}
		return nil
	}
	release := w.holdLock(t)
	ch := concAsync(t.Context(), w.open(t, true), concCall{Op: "install", Requests: []string{"a"}})
	concStillWaiting(t, ch)
	if f := w.ch.fetches(); len(f) > 0 {
		t.Errorf("fetched %v before the lock", f)
	}
	release()
	if err := concWait(t, ch, "install"); err != nil {
		t.Fatal(err)
	}
}

// REQ-WKS-006: preparing downloads into the cache, writes nothing in the
// workspace and calls no Confirmer, AssetHandler or GameProvider.Install.
func TestConcurrentPreparationIsReadOnly(t *testing.T) {
	for _, op := range []string{"install", "update", "setup"} {
		t.Run(op, func(t *testing.T) {
			t.Parallel()
			w := newConcWorkspace(t)
			if op == "update" {
				w.preinstall(t, concPackage{Name: "a", Version: "1.0.0"})
			}
			w.ch.serve(concPackage{Name: "a", Version: "1.1.0", Hook: "echo",
				ranges: map[string]string{"minecraft": "1.26.70"},
				extra:  `, { type = "mcpack", urls = ["https://assets.example/pack.zip"] }`})
			if op == "setup" {
				w.ch.serve(concPackage{Name: "a", Version: "1.1.0", Hook: "echo",
					extra: `, { type = "mcpack", urls = ["https://assets.example/pack.zip"] }`})
			}
			snapshot := func() map[string]string {
				out := map[string]string{}
				filepath.WalkDir(w.root, func(p string, d fs.DirEntry, err error) error {
					if err != nil {
						return err
					}
					rel, _ := filepath.Rel(w.root, p)
					rel = filepath.ToSlash(rel)
					if rel == ".lip/lock" {
						return nil
					}
					if d.IsDir() {
						out[rel] = "<dir>"
					} else {
						b, _ := os.ReadFile(p)
						out[rel] = string(b)
					}
					return nil
				})
				return out
			}
			release := w.holdLock(t)
			before := snapshot()
			e := w.open(t, true)
			ch := make(chan error, 1)
			go func() {
				switch op {
				case "install":
					ch <- e.Install(t.Context(), []string{"minecraft@1.26.70", concID("a")}, engine.OperationOptions{})
				case "update":
					ch <- e.Update(t.Context(), []string{"minecraft@1.26.70", concID("a")}, engine.OperationOptions{})
				default:
					game := "1.26.70"
					ch <- e.Setup(t.Context(), engine.SetupRequest{Game: &game, ExtraRequests: []string{concID("a")}},
						engine.OperationOptions{})
				}
			}()
			concEventually(t, "downloads", func() bool {
				select {
				case err := <-ch:
					t.Fatalf("returned early: %v", err)
				default:
				}
				return len(w.ch.fetches()) == 2 && concCached(w)
			})
			concStillWaiting(t, ch)
			if calls := w.ch.calls(); len(calls) > 0 {
				t.Errorf("host calls while preparing: %v", calls)
			}
			if after := snapshot(); !reflect.DeepEqual(before, after) {
				t.Errorf("workspace changed while preparing: %v", after)
			}
			release()
			if err := concWait(t, ch, op); err != nil {
				t.Fatal(err)
			}
			for _, c := range []string{"ConfirmGame", "ConfirmHooks", "PlanInstall", "GameProvider.Install"} {
				if !slices.Contains(w.ch.calls(), c) {
					t.Errorf("%s not called under the lock: %v", c, w.ch.calls())
				}
			}
			if f := w.ch.fetches(); len(f) != 2 {
				t.Errorf("fetched %v, want each asset once", f)
			}
		})
	}
}

// REQ-WKS-006: preparing creates no .lip directory.
func TestConcurrentPreparationCreatesNoMetaDir(t *testing.T) {
	w := newConcWorkspace(t)
	if err := os.RemoveAll(filepath.Join(w.root, ".lip")); err != nil {
		t.Fatal(err)
	}
	w.ch.serve(concPackage{Name: "a", Version: "1.0.0"})
	seen := make(chan bool, 1)
	w.ch.gate = func(req *http.Request, _ string) error {
		seen <- w.exists(".lip")
		<-req.Context().Done()
		return req.Context().Err()
	}
	ctx, cancel := context.WithCancel(t.Context())
	ch := concAsync(ctx, w.open(t, true), concCall{Op: "install", Requests: []string{"a"}})
	if concWait(t, seen, "download") {
		t.Error(".lip exists while preparing")
	}
	cancel()
	if got := concOutcome(concWait(t, ch, "install")); got != lip.CodeTaskCancelled {
		t.Errorf("outcome = %s", got)
	}
	if w.exists(".lip") {
		t.Error(".lip created by a cancelled preparation")
	}
}

// REQ-WKS-007: every operation that takes the lock waits for it.
func TestConcurrentCallsWaitForLock(t *testing.T) {
	for _, op := range []string{"install", "update", "uninstall", "setup", "adopt", "recover", "releaseLocalOwner"} {
		t.Run(op, func(t *testing.T) {
			t.Parallel()
			w := newConcWorkspace(t)
			w.preinstall(t, concPackage{Name: "old", Version: "1.0.0"})
			w.ch.serve(concPackage{Name: "old", Version: "1.1.0"}, concPackage{Name: "a", Version: "1.0.0"})
			call := concCall{Op: op, Requests: []string{"a"}}
			if op == "update" || op == "uninstall" {
				call.Requests = []string{"old"}
			}
			if op == "recover" {
				w.leaveJournal(t)
			}
			release := w.holdLock(t)
			ch := concAsync(t.Context(), w.open(t, true), call)
			concStillWaiting(t, ch)
			release()
			if err := concWait(t, ch, op); err != nil {
				t.Fatal(err)
			}
			if op == "recover" && w.exists(".lip/journal") {
				t.Error("journal not recovered")
			}
			if op == "adopt" && !slices.Contains(w.ch.calls(), "ScanUnowned") {
				t.Error("adopt did not scan")
			}
		})
	}
}

// holdInProcess starts an install that holds the lock inside its hook.
func (w *concWorkspace) holdInProcess(t *testing.T, order *[]string, mu *sync.Mutex) func() {
	t.Helper()
	entered, free := make(chan struct{}), make(chan struct{})
	w.ch.onHook = func(cmd string) {
		if cmd == "hold" {
			close(entered)
			<-free
			return
		}
		if order != nil {
			mu.Lock()
			*order = append(*order, cmd)
			mu.Unlock()
		}
	}
	ch := concAsync(t.Context(), w.open(t, true), concCall{Op: "install", Requests: []string{"holder"}})
	concWait(t, entered, "holder")
	var once sync.Once
	release := func() {
		once.Do(func() {
			close(free)
			if err := <-ch; err != nil {
				t.Errorf("holder: %v", err)
			}
		})
	}
	t.Cleanup(release)
	return release
}

// REQ-WKS-006, REQ-WKS-007: calls prepare and queue while another call of
// the process holds the lock with its journal open.
func TestConcurrentQueueBehindRunningOperation(t *testing.T) {
	w := newConcWorkspace(t)
	pkgs := []concPackage{{Name: "holder", Version: "1.0.0", Hook: "hold"}}
	names := []string{"q1", "q2", "q3", "q4"}
	for _, n := range names {
		pkgs = append(pkgs, concPackage{Name: n, Version: "1.0.0", Hook: n})
	}
	w.ch.serve(pkgs...)
	var mu sync.Mutex
	var order []string
	release := w.holdInProcess(t, &order, &mu)
	var chans []<-chan error
	for _, n := range names {
		chans = append(chans, concAsync(t.Context(), w.open(t, true), concCall{Op: "install", Requests: []string{n}}))
		concEventually(t, "download of "+n, func() bool { return slices.Contains(w.ch.fetches(), n) })
	}
	release()
	for _, ch := range chans {
		if err := concWait(t, ch, "install"); err != nil {
			t.Fatal(err)
		}
	}
	slices.Sort(order)
	if !slices.Equal(order, names) {
		t.Errorf("ran %v, want %v", order, names)
	}
}

// REQ-WKS-007: cancelling a waiting call fails it and changes nothing.
func TestConcurrentCancelWhileWaiting(t *testing.T) {
	for _, op := range []string{"install", "uninstall", "adopt", "releaseLocalOwner"} {
		for _, inProcess := range []bool{false, true} {
			t.Run(fmt.Sprintf("%s inProcess=%v", op, inProcess), func(t *testing.T) {
				t.Parallel()
				w := newConcWorkspace(t)
				w.preinstall(t, concPackage{Name: "old", Version: "1.0.0"})
				w.ch.serve(concPackage{Name: "a", Version: "1.0.0"}, concPackage{Name: "holder", Version: "1.0.0", Hook: "hold"})
				var release func()
				if inProcess {
					release = w.holdInProcess(t, nil, nil)
				} else {
					release = w.holdLock(t)
				}
				before, _ := w.read(t)
				call := concCall{Op: op, Requests: []string{"a"}}
				if op == "uninstall" {
					call.Requests = []string{"old"}
				}
				ctx, cancel := context.WithCancel(t.Context())
				defer cancel()
				ch := concAsync(ctx, w.open(t, true), call)
				concStillWaiting(t, ch)
				cancel()
				if got := concOutcome(concWait(t, ch, op)); got != lip.CodeTaskCancelled {
					t.Errorf("outcome = %s", got)
				}
				if after, _ := w.read(t); !bytes.Equal(before, after) {
					t.Error("state changed")
				}
				release()
				// The queue still works afterwards.
				if err := concRun(t.Context(), w.open(t, true), concCall{Op: "install", Requests: []string{"a"}}); err != nil {
					t.Fatal(err)
				}
			})
		}
	}
}

// REQ-WKS-007: without concurrent, a held lock fails at once; dry runs and
// plans take no lock.
func TestDefaultModeFailsFast(t *testing.T) {
	w := newConcWorkspace(t)
	w.ch.serve(concPackage{Name: "a", Version: "1.0.0"})
	defer w.holdLock(t)()
	for _, op := range []string{"install", "update", "uninstall", "setup", "adopt", "releaseLocalOwner"} {
		if got := concOutcome(concRun(t.Context(), w.open(t, false), concCall{Op: op, Requests: []string{"a"}})); got != lip.CodeWorkspaceLocked {
			t.Errorf("%s = %s", op, got)
		}
	}
	e := w.open(t, true)
	if err := e.Install(t.Context(), []string{concID("a")}, engine.OperationOptions{DryRun: true}); err != nil {
		t.Errorf("dry run: %v", err)
	}
	if _, err := e.Plan(t.Context(), []string{concID("a")}, false); err != nil {
		t.Errorf("plan: %v", err)
	}
}

// REQ-WKS-007: errors seen while preparing are discarded.
func TestConcurrentPreparationErrorsDiscarded(t *testing.T) {
	t.Run("provider", func(t *testing.T) {
		w := newConcWorkspace(t)
		w.ch.serve(concPackage{Name: "a", Version: "1.0.0"})
		var n atomic.Int32
		w.ch.onProvide = func(string) error {
			if n.Add(1) == 1 {
				return errors.New("transient")
			}
			return nil
		}
		if err := concRun(t.Context(), w.open(t, true), concCall{Op: "install", Requests: []string{"a"}}); err != nil {
			t.Fatal(err)
		}
	})
	t.Run("download", func(t *testing.T) {
		w := newConcWorkspace(t)
		w.ch.serve(concPackage{Name: "a", Version: "1.0.0"})
		var n atomic.Int32
		w.ch.gate = func(*http.Request, string) error {
			if n.Add(1) == 1 {
				return errors.New("transient")
			}
			return nil
		}
		if err := concRun(t.Context(), w.open(t, true), concCall{Op: "install", Requests: []string{"a"}}); err != nil {
			t.Fatal(err)
		}
	})
	t.Run("stale state", func(t *testing.T) {
		w := newConcWorkspace(t)
		w.ch.serve(concPackage{Name: "a", Version: "1.0.0"})
		other := newConcWorkspace(t)
		other.preinstall(t, concPackage{Name: "a", Version: "1.0.0"})
		state, _ := other.read(t)
		release := w.holdLock(t)
		ch := concAsync(t.Context(), w.open(t, true), concCall{Op: "update", Requests: []string{"a"}})
		concStillWaiting(t, ch)
		fixtureWrite(t, filepath.Join(w.root, packagefile.StateFileName), state)
		fixtureWrite(t, filepath.Join(w.root, "pkgs", "a", "data"), []byte("asset"))
		release()
		if err := concWait(t, ch, "update"); err != nil {
			t.Fatal(err)
		}
	})
}

// REQ-WKS-008: cancelling either of two calls sharing a download leaves the
// other one working, with one download.
func TestConcurrentSharedDownloadSurvivesCancellation(t *testing.T) {
	for _, victim := range []int{0, 1} {
		t.Run(strconv.Itoa(victim), func(t *testing.T) {
			t.Parallel()
			w := newConcWorkspace(t)
			w.ch.serve(concPackage{Name: "a", Version: "1.0.0", Asset: "same"}, concPackage{Name: "b", Version: "1.0.0", Asset: "same"})
			entered, free := make(chan struct{}, 4), make(chan struct{})
			w.ch.gate = func(req *http.Request, _ string) error {
				entered <- struct{}{}
				select {
				case <-free:
					return nil
				case <-req.Context().Done():
					return req.Context().Err()
				}
			}
			var chans [2]<-chan error
			var cancels [2]context.CancelFunc
			for i, n := range []string{"a", "b"} {
				ctx, cancel := context.WithCancel(t.Context())
				defer cancel()
				cancels[i] = cancel
				chans[i] = concAsync(ctx, w.open(t, true), concCall{Op: "install", Requests: []string{n}})
				if i == 0 {
					concWait(t, entered, "download")
				}
			}
			time.Sleep(150 * time.Millisecond)
			cancels[victim]()
			if got := concOutcome(concWait(t, chans[victim], "victim")); got != lip.CodeTaskCancelled {
				t.Errorf("victim = %s", got)
			}
			close(free)
			if err := concWait(t, chans[1-victim], "survivor"); err != nil {
				t.Fatal(err)
			}
			if f := w.ch.fetches(); len(f) != 1 {
				t.Errorf("fetches = %v, want one", f)
			}
		})
	}
}

// REQ-WKS-009: when an earlier package fails, later downloads in progress
// are cancelled and joined, and every progress bar ends.
func TestParallelFetchJoinsBackgroundWork(t *testing.T) {
	w := newConcWorkspace(t)
	w.ch.serve(concPackage{Name: "a", Version: "1.0.0", BadPlace: true}, concPackage{Name: "b", Version: "1.0.0"})
	bStarted := make(chan struct{})
	var active atomic.Int32
	w.ch.gate = func(req *http.Request, asset string) error {
		active.Add(1)
		defer active.Add(-1)
		if asset == "b" {
			close(bStarted)
			select {
			case <-req.Context().Done():
				return req.Context().Err()
			case <-time.After(concTimeout):
				return errors.New("not cancelled")
			}
		}
		select {
		case <-bStarted:
			return nil
		case <-time.After(concTimeout):
			t.Error("b was not fetched in parallel")
			return nil
		}
	}
	err := concRun(t.Context(), w.open(t, false), concCall{Op: "install", Requests: []string{"a", "b"}})
	if err == nil || lip.CodeOf(err) == lip.CodeTaskCancelled {
		t.Errorf("err = %v", err)
	}
	if n := active.Load(); n != 0 {
		t.Errorf("%d downloads still active", n)
	}
	w.ch.with(func() {
		if len(w.ch.bars) > 0 {
			t.Errorf("unfinished bars: %v", w.ch.bars)
		}
	})
	entries, _ := os.ReadDir(w.ch.CacheDir())
	for _, e := range entries {
		if strings.HasSuffix(e.Name(), ".tmp") {
			t.Errorf("left %s", e.Name())
		}
	}
}

// REQ-WKS-009: in default mode the SourceProvider is called serially.
func TestDefaultModeCallsProviderSerially(t *testing.T) {
	w := newConcWorkspace(t)
	var pkgs []concPackage
	var reqs []string
	for i := range 6 {
		n := fmt.Sprintf("p%d", i)
		pkgs = append(pkgs, concPackage{Name: n, Version: "1.0.0", self: true})
		reqs = append(reqs, n)
	}
	w.ch.serve(pkgs...)
	var active, peak atomic.Int32
	w.ch.onProvide = func(string) error {
		n := active.Add(1)
		defer active.Add(-1)
		for {
			p := peak.Load()
			if n <= p || peak.CompareAndSwap(p, n) {
				break
			}
		}
		time.Sleep(2 * time.Millisecond)
		return nil
	}
	if err := concRun(t.Context(), w.open(t, false), concCall{Op: "install", Requests: reqs}); err != nil {
		t.Fatal(err)
	}
	if peak.Load() != 1 {
		t.Errorf("%d provider calls at once", peak.Load())
	}
}

// streamOnlyArchive fails every Open, so only OpenStream works.
type streamOnlyArchive struct {
	files          fixtureArchive
	opened, closed atomic.Int32
	plain          atomic.Int32
}

type countedStream struct {
	io.Reader
	a    *streamOnlyArchive
	once sync.Once
}

func (s *countedStream) Close() error { s.once.Do(func() { s.a.closed.Add(1) }); return nil }

func (a *streamOnlyArchive) Files() []string { return a.files.Files() }
func (a *streamOnlyArchive) Close() error    { return nil }
func (a *streamOnlyArchive) Open(context.Context, string) ([]byte, error) {
	a.plain.Add(1)
	return nil, errors.New("Open must not be used")
}
func (a *streamOnlyArchive) OpenStream(_ context.Context, file string) (io.ReadCloser, error) {
	b, ok := a.files[file]
	if !ok {
		return nil, &lip.Error{Code: lip.CodeNotFound, Message: file}
	}
	a.opened.Add(1)
	return &countedStream{Reader: bytes.NewReader(b), a: a}, nil
}

func (a *streamOnlyArchive) check(t *testing.T) {
	t.Helper()
	if a.plain.Load() != 0 || a.opened.Load() == 0 || a.opened.Load() != a.closed.Load() {
		t.Errorf("Open %d, OpenStream %d, closed %d", a.plain.Load(), a.opened.Load(), a.closed.Load())
	}
}

// REQ-SDK-003: the engine reads a host's StreamArchiveReader through
// OpenStream.
func TestHostStreamArchiveReader(t *testing.T) {
	content := bytes.Repeat([]byte("streamed "), 20000)
	t.Run("provided", func(t *testing.T) {
		w := newConcWorkspace(t)
		a := &streamOnlyArchive{files: fixtureArchive{"data": content}}
		w.ch.archive = func(concPackage) host.ArchiveReader { return a }
		w.ch.serve(concPackage{Name: "a", Version: "1.0.0", self: true})
		if err := concRun(t.Context(), w.open(t, false), concCall{Op: "install", Requests: []string{"a"}}); err != nil {
			t.Fatal(err)
		}
		if w.content("pkgs/a/data") != string(content) {
			t.Error("wrong content")
		}
		a.check(t)
	})
	t.Run("planned write", func(t *testing.T) {
		w := newConcWorkspace(t)
		a := &streamOnlyArchive{files: fixtureArchive{"k": content}}
		w.ch.onPlan = func(context.Context, host.AssetPlanRequest) (*host.AssetPlanResult, error) {
			k := "k"
			return &host.AssetPlanResult{Writes: []host.PlannedWrite{{Dest: "out", SourceArchive: a, SourceKey: &k, Owned: true}}}, nil
		}
		w.ch.serve(concPackage{Name: "a", Version: "1.0.0", extra: `, { type = "mcpack", urls = ["https://assets.example/p.zip"] }`})
		if err := concRun(t.Context(), w.open(t, false), concCall{Op: "install", Requests: []string{"a"}}); err != nil {
			t.Fatal(err)
		}
		if w.content("out") != string(content) {
			t.Error("wrong content")
		}
		a.check(t)
	})
	t.Run("local store", func(t *testing.T) {
		w := newConcWorkspace(t)
		inner := fixtureZip(t, map[string][]byte{"x": []byte("y")})
		a := &streamOnlyArchive{files: fixtureArchive{"data": content, "inner.zip": inner, "tiny": []byte("P")}}
		w.ch.local = &host.ProvidedPackage{Manifest: concPackage{Name: "l", Version: "1.0.0", self: true}.manifest(),
			Archive: a, LocalStore: true}
		file := filepath.Join(t.TempDir(), "thing.bin")
		fixtureWrite(t, file, []byte("not a zip"))
		e := w.open(t, false)
		pkg, err := e.ReadLocal(t.Context(), file)
		if err != nil {
			t.Fatal(err)
		}
		stored, err := e.Store(t.Context(), pkg)
		if err != nil {
			t.Fatal(err)
		}
		z, err := zip.OpenReader(stored)
		if err != nil {
			t.Fatal(err)
		}
		defer z.Close()
		for name, want := range a.files {
			b, err := fs.ReadFile(z, name)
			if err != nil || !bytes.Equal(b, want) {
				t.Errorf("%s: %v", name, err)
			}
		}
		if err := e.Install(t.Context(), []string{file}, engine.OperationOptions{}); err != nil {
			t.Fatal(err)
		}
		if w.content("pkgs/l/data") != string(content) {
			t.Error("wrong content")
		}
		a.check(t)
	})
}

// REQ-SDK-003: every archive the SDK gives implements StreamArchiveReader.
func TestSDKStreamArchiveReader(t *testing.T) {
	w := newConcWorkspace(t)
	files := map[string][]byte{"data": bytes.Repeat([]byte("abc"), 5000), "empty": {}, "dir/f": []byte("f")}
	inner := fixtureZip(t, files)
	w.ch.zips["remote"] = inner
	seen := 0
	w.ch.onPlan = func(ctx context.Context, req host.AssetPlanRequest) (*host.AssetPlanResult, error) {
		seen++
		s, ok := req.Archive.(host.StreamArchiveReader)
		if !ok {
			return nil, fmt.Errorf("%T is no StreamArchiveReader", req.Archive)
		}
		for _, f := range s.Files() {
			want, err := s.Open(ctx, f)
			if err != nil {
				return nil, err
			}
			r, err := s.OpenStream(ctx, f)
			if err != nil {
				return nil, err
			}
			got, err := io.ReadAll(r)
			r.Close()
			if err != nil || !bytes.Equal(got, want) {
				return nil, fmt.Errorf("%s differs: %v", f, err)
			}
		}
		if _, err := s.OpenStream(ctx, "nope"); err == nil {
			return nil, errors.New("missing file opened")
		}
		return &host.AssetPlanResult{}, nil
	}
	w.ch.archive = func(concPackage) host.ArchiveReader { return fixtureArchive{"inner.zip": inner} }
	w.ch.serve(concPackage{Name: "a", Version: "1.0.0", Asset: "remote",
		extra: `, { type = "mcpack", urls = ["https://assets.example/remote.zip"] }, { type = "mcpack", src = "inner.zip" }`})
	e := w.open(t, false)
	if err := concRun(t.Context(), e, concCall{Op: "install", Requests: []string{"a"}}); err != nil {
		t.Fatal(err)
	}
	dir := t.TempDir()
	fixtureWrite(t, filepath.Join(dir, "lip.toml"), concPackage{Name: "b", Version: "1.0.0", self: true,
		extra: `, { type = "mcpack", src = "inner.zip" }`}.manifest())
	fixtureWrite(t, filepath.Join(dir, "data"), []byte("d"))
	fixtureWrite(t, filepath.Join(dir, "inner.zip"), inner)
	if err := e.Install(t.Context(), []string{dir}, engine.OperationOptions{}); err != nil {
		t.Fatal(err)
	}
	if seen != 3 {
		t.Errorf("seen %d archives", seen)
	}
}

func concPermutations(n int) [][]int {
	var out [][]int
	var rec func(cur []int, used []bool)
	rec = func(cur []int, used []bool) {
		if len(cur) == n {
			out = append(out, slices.Clone(cur))
			return
		}
		for i := range n {
			if !used[i] {
				used[i] = true
				rec(append(cur, i), used)
				used[i] = false
			}
		}
	}
	rec(nil, make([]bool, n))
	return out
}

// INV-WKS-003: the outcome of concurrent operations is that of some serial
// order of them.
func TestConcurrentSerializableProperty(t *testing.T) {
	pkg := func(name, v string, deps map[string]string, dest string) concPackage {
		return concPackage{Name: name, Version: v, ranges: deps, Dest: dest, self: true}
	}
	lib1 := pkg("lib", "1.0.0", nil, "")
	lib2 := pkg("lib", "2.0.0", nil, "")
	a1 := pkg("a", "1.0.0", map[string]string{"lib": "*"}, "")
	a2 := pkg("a", "1.1.0", map[string]string{"lib": "*"}, "")
	b := pkg("b", "1.0.0", map[string]string{"lib": "^1.0.0"}, "")
	c := pkg("c", "1.0.0", map[string]string{"lib": "^2.0.0"}, "")
	d := pkg("d", "1.0.0", nil, "pkgs/shared")
	e := pkg("e", "1.0.0", nil, "pkgs/shared")
	available := []concPackage{lib2, lib1, a2, a1, b, c, d, e}
	names := []string{"a", "b", "c", "d", "e", "lib"}
	initials := [][]concPackage{nil, {a1, lib1}, {b, lib1, d}, {a1, b, lib1}}

	type key struct{ init, call string }
	var mu sync.Mutex
	memo := map[key][2]string{} // outcome, next state

	build := func(t *testing.T, state string) *concWorkspace {
		w := newConcWorkspace(t)
		if state != "" {
			var s struct {
				State []byte
				Files map[string]string
			}
			json.Unmarshal([]byte(state), &s)
			fixtureWrite(t, filepath.Join(w.root, packagefile.StateFileName), s.State)
			for f, v := range s.Files {
				fixtureWrite(t, filepath.Join(w.root, filepath.FromSlash(f)), []byte(v))
			}
		}
		w.ch.serve(available...)
		return w
	}
	capture := func(t *testing.T, w *concWorkspace) string {
		raw, _ := w.read(t)
		out, _ := json.Marshal(struct {
			State []byte
			Files map[string]string
		}{raw, w.pkgFiles(t)})
		return string(out)
	}
	normalize := func(state string) string {
		var s struct {
			State []byte
			Files map[string]string
		}
		json.Unmarshal([]byte(state), &s)
		var st any
		json.Unmarshal(s.State, &st)
		out, _ := json.Marshal([]any{st, s.Files})
		return string(out)
	}
	starts := make([]string, len(initials))
	for i, init := range initials {
		w := newConcWorkspace(t)
		w.preinstall(t, init...)
		starts[i] = capture(t, w)
	}
	step := func(t *testing.T, state string, call concCall) (string, string) {
		k := key{state, call.Op + " " + call.Requests[0]}
		mu.Lock()
		r, ok := memo[k]
		mu.Unlock()
		if ok {
			return r[0], r[1]
		}
		w := build(t, state)
		out := concOutcome(concRun(t.Context(), w.open(t, false), call))
		r = [2]string{out, state}
		if out == "ok" {
			r[1] = capture(t, w)
		}
		mu.Lock()
		memo[k] = r
		mu.Unlock()
		return r[0], r[1]
	}

	t.Run("trials", func(t *testing.T) {
		for trial := range 100 {
			t.Run(strconv.Itoa(trial), func(t *testing.T) {
				t.Parallel()
				rng := rand.New(rand.NewPCG(570, uint64(trial)))
				start := starts[rng.IntN(len(starts))]
				calls := make([]concCall, 2+rng.IntN(3))
				for i := range calls {
					op := []string{"install", "install", "install", "update", "uninstall"}[rng.IntN(5)]
					calls[i] = concCall{Op: op, Requests: []string{names[rng.IntN(len(names))]}}
				}
				w := build(t, start)
				shared := w.open(t, true)
				outcomes := make([]string, len(calls))
				gate := make(chan struct{})
				var wg sync.WaitGroup
				for i, call := range calls {
					eng := shared
					if trial%2 == 0 {
						eng = w.open(t, true)
					}
					wg.Go(func() {
						<-gate
						outcomes[i] = concOutcome(concRun(t.Context(), eng, call))
					})
				}
				close(gate)
				wg.Wait()
				if w.exists(".lip/journal") {
					t.Fatal("journal left")
				}
				got := normalize(capture(t, w))
				for _, perm := range concPermutations(len(calls)) {
					state, ok := start, true
					for _, i := range perm {
						var out string
						if out, state = step(t, state, calls[i]); out != outcomes[i] {
							ok = false
							break
						}
					}
					if ok && normalize(state) == got {
						return
					}
				}
				t.Fatalf("no serial order of %v gives %v and %s", calls, outcomes, got)
			})
		}
	})
}
