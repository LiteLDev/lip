package engine

import (
	"context"
	"crypto/sha1"
	"encoding/hex"
	"errors"
	"fmt"
	"strings"
	"sync"
	"sync/atomic"
	"testing"
	"time"

	"github.com/LiteLDev/lip/sdk/go/internal/archive"
	"github.com/LiteLDev/lip/sdk/go/internal/gitproto"
)

func (g *fakeGit) refsListed() int {
	g.mu.Lock()
	defer g.mu.Unlock()
	return len(g.listedRefs)
}

// gatedGit holds calls until n of them are in progress at once.
type gatedGit struct {
	*fakeGit
	refs, blobs *gate
	active      atomic.Int32
	block       string // a repository whose listing blocks until cancelled
}

type gate struct {
	mu   sync.Mutex
	n    int
	open chan struct{}
}

func newGate(n int) *gate { return &gate{n: n, open: make(chan struct{})} }

func (g *gate) pass(ctx context.Context) error {
	if g == nil {
		return nil
	}
	g.mu.Lock()
	if g.n--; g.n == 0 {
		close(g.open)
	}
	g.mu.Unlock()
	select {
	case <-g.open:
		return nil
	case <-ctx.Done():
		return ctx.Err()
	case <-time.After(10 * time.Second):
		return errors.New("calls did not overlap")
	}
}

func (g *gatedGit) ListRefs(ctx context.Context, repo string, prefixes []string) ([]gitproto.RemoteRef, error) {
	g.active.Add(1)
	defer g.active.Add(-1)
	if g.block != "" && strings.Contains(repo, g.block) {
		<-ctx.Done()
		return nil, ctx.Err()
	}
	if err := g.refs.pass(ctx); err != nil {
		return nil, err
	}
	return g.fakeGit.ListRefs(ctx, repo, prefixes)
}

type gatedTree struct {
	archive.Source
	g *gate
}

func (gatedTree) remoteFiles() {}
func (t gatedTree) Prefetch(ctx context.Context, _ []string) error {
	return t.g.pass(ctx)
}

func (g *gatedGit) OpenTree(ctx context.Context, repo, commit, key string) (archive.Source, error) {
	src, err := g.fakeGit.OpenTree(ctx, repo, commit, key)
	if err != nil || g.blobs == nil {
		return src, err
	}
	return gatedTree{src, g.blobs}, nil
}

func addMods(h *harness, n int) []string {
	var ids []string
	for i := range n {
		id := fmt.Sprintf("example.com/m%d", i)
		h.addTag(id, "1.0.0", "lip.toml", pkgJSON(id, "1.0.0", selfAsset("f", fmt.Sprintf("m%d", i))), "f", id)
		ids = append(ids, id)
	}
	return ids
}

// REQ-WKS-009
func TestRequestsResolveInParallel(t *testing.T) {
	h := newHarness(t)
	ids := addMods(h, 3)
	h.e.git = &gatedGit{fakeGit: h.git, refs: newGate(3)}
	h.must(h.install(ids...))
}

// REQ-WKS-009
func TestGitFilesOfPackagesAreFetchedInParallel(t *testing.T) {
	h := newHarness(t)
	ids := addMods(h, 3)
	h.e.git = &gatedGit{fakeGit: h.git, blobs: newGate(3)}
	h.must(h.install(ids...))
}

// REQ-WKS-009: reads ahead end before the operation returns.
func TestReadsAheadAreJoined(t *testing.T) {
	h := newHarness(t)
	ids := addMods(h, 2)
	g := &gatedGit{fakeGit: h.git, block: "slow"}
	h.e.git = g
	if err := h.install("example.com/missing", "example.com/slow", ids[0]); err == nil || isContextError(err) {
		t.Fatalf("err = %v", err)
	}
	if n := g.active.Load(); n != 0 {
		t.Errorf("%d reads still active", n)
	}
}

func TestTagListsOfAPlanServeTheNextOperation(t *testing.T) {
	h := newHarness(t)
	ids := addMods(h, 1)
	if _, err := h.e.Plan(t.Context(), ids, false); err != nil {
		t.Fatal(err)
	}
	h.must(h.install(ids...))
	if n := h.git.refsListed(); n != 1 {
		t.Errorf("%d listings, want 1", n)
	}
	h.must(h.update(ids...))
	if n := h.git.refsListed(); n != 2 {
		t.Errorf("%d listings, want 2", n)
	}
}

// REQ-SDK-004: a plan serves only its own workspace, and an operation on another
// one between the two takes nothing from it.
func TestTagListsOfAPlanServeOnlyItsWorkspace(t *testing.T) {
	h := newHarness(t)
	ids := addMods(h, 1)
	other := engineAt(t, t.TempDir(), h.e)
	plan := func(e *Engine) {
		t.Helper()
		if _, err := e.Plan(t.Context(), ids, false); err != nil {
			t.Fatal(err)
		}
	}
	listed := func(want int, install *Engine) {
		t.Helper()
		before := h.git.refsListed()
		h.must(install.Install(t.Context(), ids, OperationOptions{}))
		if n := h.git.refsListed() - before; n != want {
			t.Errorf("%d listings, want %d", n, want)
		}
	}
	plan(h.e)
	listed(1, other)
	listed(0, h.e)

	// Only the most recent plan is kept.
	first, second := engineAt(t, t.TempDir(), h.e), engineAt(t, t.TempDir(), h.e)
	plan(first)
	plan(second)
	listed(1, first)
	listed(0, second)
}

// REQ-WKS-007: the locked phase reuses what preparing read.
func TestConcurrentOperationReadsOnce(t *testing.T) {
	h := newHarness(t)
	h.e.host.Profile.Concurrent = true
	h.addLibAndApp(true, false)
	h.must(h.install(appID))
	if n := h.git.refsListed(); n != 2 {
		t.Errorf("%d listings, want 2", n)
	}
	url := "https://example.com/u.zip"
	h.addDownload(url, zipOf("lip.toml", pkgJSON("example.com/u", "1.0.0", selfAsset("f", "u")), "f", "1"))
	h.must(h.install(url))
	h.addDownload(url, zipOf("lip.toml", pkgJSON("example.com/u", "1.1.0", selfAsset("f", "u")), "f", "2"))
	h.must(h.update(url))
	if h.read("u") != "2" || len(h.requested) != 2 {
		t.Errorf("u = %q after %v", h.read("u"), h.requested)
	}
}

func TestSetupReadsKeptPackagesAhead(t *testing.T) {
	h, _ := setupHarness(t)
	ids := addMods(h, 3)
	h.must(h.install(ids...))
	h.e.git = &gatedGit{fakeGit: h.git, refs: newGate(3)}
	game := "1.21.130.4"
	h.must(h.e.Setup(t.Context(), SetupRequest{Game: &game}, OperationOptions{}))
}

func TestSharedManifestCache(t *testing.T) {
	cache := gitproto.NewObjectCache(1 << 20)
	c := &gitproto.RemoteClient{Objects: cache, TempDir: t.TempDir()}
	commit := strings.Repeat("a", 40)
	repo := gitproto.RepoKey("https://example.com/x.git")
	data := []byte(tomlFixture("lip.toml", pkgJSON("example.com/x", "1.0.0", "")))
	sum := sha1.Sum(append(fmt.Appendf(nil, "blob %d\x00", len(data)), data...))
	blob := hex.EncodeToString(sum[:])
	cache.AddTree(repo, commit, []gitproto.TreeEntry{{Path: "lip.toml", Mode: 100644, ObjectID: blob}})
	cache.AddBlob(repo, blob, data)
	read := func() *packageDocument {
		g := &remoteGit{client: c, ids: newGUID}
		src, err := g.OpenTree(t.Context(), "https://example.com/x.git", commit, "example.com/x@1.0.0")
		if err != nil {
			t.Fatal(err)
		}
		d, err := readArchive(&archiveHandle{Key: "example.com/x@1.0.0", Source: src, Commit: commit})
		if err != nil {
			t.Fatal(err)
		}
		return d
	}
	if a, b := read(), read(); a != b {
		t.Error("manifest parsed twice")
	}
}
