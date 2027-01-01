package engine

import (
	"context"
	"strings"
	"sync"
	"time"

	"github.com/LiteLDev/lip/sdk/go/internal/archive"
	"github.com/LiteLDev/lip/sdk/go/internal/githubproxy"
	"github.com/LiteLDev/lip/sdk/go/internal/gitproto"
	"github.com/LiteLDev/lip/sdk/go/internal/host"
	"github.com/LiteLDev/lip/sdk/go/internal/par"
	"github.com/LiteLDev/lip/sdk/go/internal/report"
	"github.com/LiteLDev/lip/sdk/go/internal/txn"
)

// session is what one call of an operation keeps: what it fetched, shared
// by its preparation and its locked phase, and the files it holds open.
type session struct {
	ctx     context.Context
	storage *archive.Storage
	// refs are the tag and branch lists read.
	refs memo[[]gitproto.RemoteRef]
	// trees are the git trees opened, by repository and commit.
	trees memo[*treeSource]
	// zips are the downloads opened, by their URLs.
	zips memo[archive.Source]
	// provided are the answers of the SourceProvider, kept only to carry
	// them from the preparation to the locked phase.
	provided *providedMemo
	docs     memo[[]byte]

	mu        sync.Mutex
	forgotten map[string]bool
	resolvers []*resolver
}

type providedMemo struct {
	versions memo[[]specVersion]
	packages memo[*archiveHandle]
}

// engineState is the mutable state shared by the engines of one Lip and their
// calls.
type engineState struct {
	mu sync.Mutex
	// planned are the tag lists that the last plan read, for the operation
	// that follows it on the same workspace, plannedFor.
	planned    map[string][]gitproto.RemoteRef
	plannedFor string
	plannedAt  time.Time
	idMu       sync.Mutex
}

// plannedRefsTTL bounds how long tag lists of a plan serve the next
// operation.
const plannedRefsTTL = 2 * time.Minute

func (s *engineState) takePlanned(dir string) map[string][]gitproto.RemoteRef {
	s.mu.Lock()
	defer s.mu.Unlock()
	if s.plannedFor != dir {
		return nil
	}
	refs := s.planned
	s.planned = nil
	if time.Since(s.plannedAt) > plannedRefsTTL {
		return nil
	}
	return refs
}

func (s *engineState) keepPlanned(dir string, refs map[string][]gitproto.RemoteRef) {
	s.mu.Lock()
	defer s.mu.Unlock()
	s.planned, s.plannedFor, s.plannedAt = refs, dir, time.Now()
}

// progressOnly passes progress on and drops messages.
type progressOnly struct {
	report.Nop
	rep host.Reporter
}

func (p progressOnly) Progress(r host.Progress) { p.rep.Progress(r) }

// forCall returns a copy of the engine for one call.
func (e *Engine) forCall(s *session, rep host.Reporter) *Engine {
	c := *e
	c.session = s
	c.rep = rep
	cache := *e.cache
	cache.Reporter = rep
	cache.Shared = true
	c.cache = &cache
	c.levimc = &levimcClient{client: e.levimc.client, docs: &s.docs}
	if g, ok := e.git.(*remoteGit); ok {
		c.git = &remoteGit{client: g.client, rep: rep, ids: g.ids}
	}
	return &c
}

// run carries out one operation. With Concurrent, an operation that
// prepares resolves and downloads before it waits for the workspace lock
// (protocol/lip-sdk.3.scd, "Concurrent operations").
func (e *Engine) run(ctx context.Context, op operation, prepare bool, body func(e *Engine, ctx context.Context, op operation) error) error {
	if ctx == nil {
		ctx = context.Background()
	}
	op.ignoreScripts = op.ignoreScripts || e.host.Config.IgnoreScripts
	ctx = githubproxy.WithState(ctx)
	s := &session{ctx: ctx}
	if e.cache.Root != "" {
		s.storage = archive.NewStorage(e.cache.CreateTemp)
		defer s.storage.Close()
	}
	defer s.join()

	isPlan := op.onPlan != nil
	planned := e.state.takePlanned(e.dir)
	if !isPlan {
		for k, v := range planned {
			s.refs.put(k, v)
		}
	}
	call := e.forCall(s, e.rep)

	if e.host.Profile.Concurrent && prepare && !op.dryRun && !isPlan {
		if err := ctx.Err(); err != nil {
			return err
		}
		if !txn.HasJournal(e.dir) || txn.HeldInProcess(e.dir) {
			s.provided = &providedMemo{}
			prep := e.forCall(s, progressOnly{rep: e.rep})
			prep.host.Confirmer, prep.host.AssetHandler, prep.host.CommandRunner = nil, nil, nil
			pop := op
			pop.prepare = true
			_ = par.Safe(func() error { return body(prep, ctx, pop) })
			s.join()
			if err := ctx.Err(); err != nil {
				return err
			}
		}
	}

	release, err := call.beginOperation(ctx, op)
	if err != nil {
		return err
	}
	defer release()
	defer s.join()
	err = body(call, ctx, op)
	if isPlan && err == nil {
		s.join()
		e.state.keepPlanned(e.dir, s.refs.snapshot())
	}
	return err
}

func (s *session) track(r *resolver) {
	s.mu.Lock()
	s.resolvers = append(s.resolvers, r)
	s.mu.Unlock()
}

// join ends the background reads of the session and waits for them.
func (s *session) join() {
	s.mu.Lock()
	rs := s.resolvers
	s.resolvers = nil
	s.mu.Unlock()
	for _, r := range rs {
		r.stopSpeculation()
	}
}

// lock takes the workspace lock: waiting for it with Concurrent, failing
// at once otherwise.
func (e *Engine) lock(ctx context.Context) (func(), error) {
	if e.host.Profile.Concurrent {
		return txn.Acquire(ctx, e.dir)
	}
	return txn.TryAcquire(e.dir)
}

func refsKey(repo string, prefixes []string) string {
	return repo + " " + strings.Join(prefixes, " ")
}

// sessionGit reads each ref list and each tree once per call.
type sessionGit struct {
	gitRemote
	s *session
}

func (g sessionGit) ListRefs(ctx context.Context, repo string, prefixes []string) ([]gitproto.RemoteRef, error) {
	return g.s.refs.doCtx(ctx, refsKey(repo, prefixes), func() ([]gitproto.RemoteRef, error) {
		return g.gitRemote.ListRefs(ctx, repo, prefixes)
	})
}

func (g sessionGit) OpenTree(ctx context.Context, repo, commit, key string) (archive.Source, error) {
	if _, ok := g.gitRemote.(*remoteGit); !ok {
		return g.gitRemote.OpenTree(ctx, repo, commit, key)
	}
	t, err := g.s.trees.doCtx(ctx, gitproto.RepoKey(repo)+"@"+strings.ToLower(commit), func() (*treeSource, error) {
		src, err := g.gitRemote.OpenTree(ctx, repo, commit, key)
		if err != nil {
			return nil, err
		}
		t := src.(*treeSource)
		// The tree outlives a background read: it reads with the context
		// of the call.
		t.TreeSource = t.TreeSource.WithContext(g.s.ctx)
		return t, nil
	})
	if err != nil {
		return nil, err
	}
	if t.key != key {
		return &treeSource{TreeSource: t.TreeSource, key: key, git: t.git}, nil
	}
	return t, nil
}
