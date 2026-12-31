package engine

import (
	"context"
	"sync"

	"github.com/LiteLDev/lip/sdk/go/internal/archive"
	"github.com/LiteLDev/lip/sdk/go/internal/graph"
	"github.com/LiteLDev/lip/sdk/go/internal/par"
	"github.com/LiteLDev/lip/sdk/go/internal/pkgmodel"
	"github.com/LiteLDev/lip/sdk/go/internal/ref"
)

// Reading ahead (graph.SpeculativeResolver): while a search runs, the
// resolver reads in the background what the search is about to ask for, so
// that independent reads overlap instead of following one another. Reading
// ahead changes no result: what is read ahead is what the resolver would
// read when asked, kept in the caches it reads from (whose failures are not
// kept, so a read ahead that fails is read again when asked). It reads ahead
// only remote repositories, whose reads show the user nothing: never URLs,
// local paths or assets.
const (
	// maxLookahead is how many archives that follow the one a candidate
	// sequence is at are read ahead at most, once the sequence has moved
	// past its first archive; the window doubles with each archive passed.
	maxLookahead = 16
	// maxLookaheadFiles: archives are read ahead only in a repository whose
	// last archive opened has at most this many files, since the file list
	// of a commit is downloaded whole.
	maxLookaheadFiles = 2000
	// maxPrefetches is how many first candidates are read ahead at once.
	maxPrefetches = 16
)

// speculation is the state of the resolver's reading ahead.
type speculation struct {
	mu         sync.Mutex
	scopes     int
	stop       chan struct{} // closed when the last scope ends; nil outside one
	prefetched map[string]bool
	slots      chan struct{}
	// ctx ends with the reads ahead when the phase of the call ends.
	ctx    context.Context
	cancel context.CancelFunc
	wg     sync.WaitGroup
	ended  bool
}

// background runs fn in the background until stopSpeculation.
func (r *resolver) background(fn func(ctx context.Context)) {
	sp := &r.spec
	sp.mu.Lock()
	defer sp.mu.Unlock()
	if sp.ended {
		return
	}
	if sp.ctx == nil {
		sp.ctx, sp.cancel = context.WithCancel(r.ctx)
	}
	ctx := sp.ctx
	sp.wg.Go(func() {
		_ = par.Safe(func() error { fn(ctx); return nil })
	})
}

// stopSpeculation cancels the reads ahead and waits for them.
func (r *resolver) stopSpeculation() {
	sp := &r.spec
	sp.mu.Lock()
	sp.ended = true
	if sp.cancel != nil {
		sp.cancel()
	}
	sp.mu.Unlock()
	sp.wg.Wait()
}

// mayReadAhead reports whether source may be read in the background: a
// remote repository, or, with Concurrent, a source of the SourceProvider.
func (r *resolver) mayReadAhead(source ref.Ref) bool {
	if source.Kind != ref.KindSpec || isGameID(source.Target) || pkgmodel.IsInternalID(source.Target) {
		return false
	}
	return r.parallelHost || !r.provider.IsProvided(source.Target)
}

// quietKey marks a context whose git reads report no progress.
type quietKey struct{}

func quiet(ctx context.Context) context.Context { return context.WithValue(ctx, quietKey{}, true) }

func isQuiet(ctx context.Context) bool { v, _ := ctx.Value(quietKey{}).(bool); return v }

// BeginSpeculation implements graph.SpeculativeResolver.
func (r *resolver) BeginSpeculation() func() {
	sp := &r.spec
	sp.mu.Lock()
	if sp.scopes == 0 {
		sp.stop = make(chan struct{})
		sp.prefetched = map[string]bool{}
		if sp.slots == nil {
			sp.slots = make(chan struct{}, maxPrefetches)
		}
	}
	sp.scopes++
	sp.mu.Unlock()
	var once sync.Once
	return func() {
		once.Do(func() {
			sp.mu.Lock()
			defer sp.mu.Unlock()
			if sp.scopes--; sp.scopes == 0 {
				// Reads under way go on, since the search may be waiting for
				// them too; no new one starts.
				close(sp.stop)
				sp.stop = nil
			}
		})
	}
}

// stopped is the channel closed when the current scope ends, or nil outside
// one.
func (r *resolver) stopped() chan struct{} {
	r.spec.mu.Lock()
	defer r.spec.mu.Unlock()
	return r.spec.stop
}

func (r *resolver) speculating() bool { return r.stopped() != nil }

func isClosed(ch chan struct{}) bool {
	select {
	case <-ch:
		return true
	default:
		return false
	}
}

// Prefetch implements graph.SpeculativeResolver: reads ahead the first
// candidate of the source in the range and, transitively, the first
// candidates of its dependencies. It does nothing outside a scope.
func (r *resolver) Prefetch(source graph.Ref, rng graph.Constraint) {
	if !source.Spec || source.Compat != "" {
		return
	}
	stop := r.stopped()
	if stop == nil {
		return
	}
	s, err := r.sourceOf(source)
	if err != nil {
		return
	}
	r.prefetchSource(s, rng, stop)
}

func (r *resolver) prefetchSource(source ref.Ref, rng graph.Constraint, stop chan struct{}) {
	if !r.mayReadAhead(source) {
		return
	}
	// A dependency that an installed package satisfies is not read.
	if rng != nil && source.GitRef == nil {
		if v, ok := r.localDeps[ref.Fold(ref.Identity(source.Target, source.Variant))]; ok && rng.Contains(v) {
			return
		}
	}
	key := source.String() + " "
	if rng != nil {
		key += rng.Key()
	}
	r.spec.mu.Lock()
	if r.spec.stop != stop || r.spec.prefetched[key] {
		r.spec.mu.Unlock()
		return
	}
	r.spec.prefetched[key] = true
	slots := r.spec.slots
	r.spec.mu.Unlock()
	r.background(func(ctx context.Context) { r.prefetchFirst(ctx, source, rng, stop, slots) })
}

func (r *resolver) prefetchFirst(ctx context.Context, source ref.Ref, rng graph.Constraint, stop, slots chan struct{}) {
	select {
	case slots <- struct{}{}:
	case <-stop:
		return
	case <-ctx.Done():
		return
	}
	var first *candidate
	func() {
		defer func() { <-slots }()
		if isClosed(stop) {
			return
		}
		seq := &sequence{r: r, w: walk{source: source, rng: rng, speculative: true, ctx: quiet(ctx), stop: stop}}
		c, err := seq.nextCandidate(ctx)
		if err != nil || c == nil {
			return
		}
		first = c
	}()
	if first == nil {
		return
	}
	for _, d := range first.deps {
		if d.Source.Compat != "" {
			continue
		}
		if s, err := r.sourceOf(d.Source); err == nil {
			r.prefetchSource(s, d.Range, stop)
		}
	}
}

// prefetchTag reads ahead, in the background, the archive of a version tag
// and its package file.
func (r *resolver) prefetchTag(spec, variant string, v specVersion) {
	stop := r.stopped()
	if stop == nil {
		return
	}
	if !r.parallelHost && r.provider.IsProvided(spec) {
		return
	}
	r.background(func(ctx context.Context) {
		ctx = quiet(ctx)
		if isClosed(stop) {
			return
		}
		archKey := spec + "@" + v.Tag
		if r.provider.IsProvided(spec) && variant != "" {
			archKey = spec + "#" + variant + "@" + v.Tag
		}
		a, err := r.archives.doCtx(ctx, archKey, func() (*archiveHandle, error) {
			return r.provider.OpenVersion(ctx, spec, variant, v)
		})
		if err != nil || isClosed(stop) {
			return
		}
		_, _ = r.documents.doCtx(ctx, a.Key, func() (*packageDocument, error) {
			if f := r.onRead.Load(); f != nil {
				(*f)(a.Key)
			}
			return readArchive(a)
		})
	})
}

// readAhead starts reading the first candidates of independent sources in
// parallel, so that resolving them one after another finds them read. The
// returned function ends it.
func (r *resolver) readAhead(sources []ref.Ref) func() {
	var todo []ref.Ref
	for _, s := range sources {
		if s.Kind == ref.KindURL {
			if p, ok := r.provider.(*provider); ok && p.session != nil {
				todo = append(todo, s)
			}
		} else if r.mayReadAhead(s) {
			todo = append(todo, s)
		}
	}
	if len(todo) < 2 {
		return func() {}
	}
	end := r.BeginSpeculation()
	stop := r.stopped()
	r.spec.mu.Lock()
	slots := r.spec.slots
	r.spec.mu.Unlock()
	for _, s := range todo {
		if s.Kind == ref.KindURL {
			r.background(func(ctx context.Context) {
				select {
				case slots <- struct{}{}:
				case <-stop:
					return
				case <-ctx.Done():
					return
				}
				defer func() { <-slots }()
				seq := &sequence{r: r, w: walk{source: s, speculative: true, ctx: quiet(ctx), stop: stop}}
				_, _ = seq.nextCandidate(ctx)
			})
			continue
		}
		r.prefetchSource(s, nil, stop)
	}
	return end
}

// lookAhead reads ahead the archives that follow the one a sequence of a
// remote repository is at, once it has moved past its first one and the
// last archive opened was small.
func (r *resolver) lookAhead(s *sequence, position int) {
	if position == 0 || !s.lastArchiveSmall {
		return
	}
	window := min(maxLookahead, 1<<min(position, 4))
	if s.prefetchedUpTo < position+1 {
		s.prefetchedUpTo = position + 1
	}
	for ; s.prefetchedUpTo < min(len(s.matching), position+1+window); s.prefetchedUpTo++ {
		r.prefetchTag(s.w.source.Target, s.w.source.Variant, s.matching[s.prefetchedUpTo])
	}
}

// smallArchive reports whether an archive has at most maxLookaheadFiles
// files.
func smallArchive(src archive.Source) bool { return len(src.Keys()) <= maxLookaheadFiles }
