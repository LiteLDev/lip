package engine

import (
	"context"
	"errors"
	"sync"

	"github.com/LiteLDev/lip/sdk/go/internal/archive"
	"github.com/LiteLDev/lip/sdk/go/internal/install"
	"github.com/LiteLDev/lip/sdk/go/internal/par"
	"github.com/LiteLDev/lip/sdk/go/internal/pkgmodel"
	"github.com/LiteLDev/lip/sdk/go/internal/ref"
)

// fetchesPerOperation bounds the assets one operation fetches at once.
const fetchesPerOperation = 6

// processFetches bounds the assets all operations of the process fetch
// ahead at once. Holders never wait for another slot of it.
var processFetches = par.NewSemaphore(24)

type fetchTask struct {
	change int // index in the change set
	run    func(ctx context.Context)
	// settle hands the outcome to the asset, on the goroutine of the
	// operation.
	settle func()
	done   chan struct{}
}

// fetcher fetches the assets of the changes ahead, in the background and
// in installation order. The operation still plans one change after
// another and meets each outcome where it would have fetched it.
type fetcher struct {
	tasks  []*fetchTask
	cancel context.CancelFunc
	wg     sync.WaitGroup
	next   int
}

// startFetching begins fetching the assets of cs. With strict, only assets
// that the installer would obtain are fetched, and failures are kept.
func (e *Engine) startFetching(ctx context.Context, ws *workspace, cs changeSet, strict, content bool) *fetcher {
	p, ok := ws.provider.(*provider)
	if !ok || p.session == nil {
		return &fetcher{cancel: func() {}}
	}
	work, cancel := context.WithCancel(ctx)
	f := &fetcher{cancel: cancel}
	if strict {
		n := 0
		for _, c := range cs.changes {
			if c.kind == installChange && c.candidate.entry != nil {
				n += len(c.candidate.entry.Assets)
			}
		}
		if n < 2 {
			return f
		}
	}
	for ci, c := range cs.changes {
		if c.kind != installChange || c.candidate.entry == nil {
			continue
		}
		cand := c.candidate
		if strict && e.inst.CheckAssets(cand.Identity(), cand.version.String(), cand.entry) != nil {
			break // planning fails here
		}
		for i, asset := range cand.entry.Assets {
			if i >= len(cand.assets) {
				break
			}
			if t := e.fetchTask(p, cand, asset, cand.assets[i], strict, content); t != nil {
				t.change, t.done = ci, make(chan struct{})
				f.tasks = append(f.tasks, t)
			}
		}
	}
	if strict && len(f.tasks) < 2 {
		f.tasks = nil
	}
	queue := make(chan *fetchTask, len(f.tasks))
	for _, t := range f.tasks {
		queue <- t
	}
	close(queue)
	for range min(len(f.tasks), fetchesPerOperation) {
		f.wg.Go(func() {
			for t := range queue {
				if work.Err() == nil && processFetches.Acquire(work) == nil {
					if err := par.Safe(func() error { t.run(work); return nil }); err != nil {
						t.settle = nil
					}
					processFetches.Release()
				} else {
					t.settle = nil
				}
				close(t.done)
			}
		})
	}
	return f
}

// wait waits for the assets of change ci and hands them over.
func (f *fetcher) wait(ci int) {
	for ; f.next < len(f.tasks) && f.tasks[f.next].change <= ci; f.next++ {
		t := f.tasks[f.next]
		<-t.done
		if t.settle != nil {
			t.settle()
		}
	}
}

func (f *fetcher) waitAll() { f.wait(int(^uint(0) >> 1)) }

// stop cancels what is left and waits for it to end.
func (f *fetcher) stop() {
	f.cancel()
	f.wg.Wait()
}

func (e *Engine) fetchTask(p *provider, cand *candidate, asset pkgmodel.Asset, h *assetHandle, strict, content bool) *fetchTask {
	if !h.self {
		var src archive.Source
		var err error
		return &fetchTask{
			run: func(ctx context.Context) {
				src, err = p.OpenAsset(ctx, h.urls)
				if err == nil && content {
					extractAhead(ctx, asset, src)
				}
			},
			settle: func() {
				var pe *par.PanicError
				if err != nil && (isContextError(err) || errors.As(err, &pe)) {
					return
				}
				h.settle(src, err)
			},
		}
	}
	a := cand.archive
	if a == nil || a.selfErr() != nil {
		return nil
	}
	src := a.Source
	if d, deferred := src.(*archive.DeferredSource); deferred {
		// Only what needs no host is opened ahead.
		if a.Commit == "" && cand.source.Kind != ref.KindURL && !p.parallelHost {
			return nil
		}
		if strict && !content {
			return nil
		}
		return &fetchTask{run: func(ctx context.Context) {
			if loaded, err := d.Load(); err == nil && content {
				extractAhead(ctx, asset, loaded)
			}
		}}
	}
	if !content {
		return nil
	}
	switch src.(type) {
	case interface{ remoteFiles() }:
	case *archive.ZipSource:
		if !strict {
			return nil
		}
	default:
		return nil
	}
	return &fetchTask{run: func(ctx context.Context) { extractAhead(ctx, asset, src) }}
}

// extractAhead fetches or extracts the files an asset places. Failures are
// left for planning to meet.
func extractAhead(ctx context.Context, asset pkgmodel.Asset, src archive.Source) {
	pf, ok := src.(install.Prefetcher)
	if !ok {
		return
	}
	keys := install.PlacedKeys(asset, src)
	if asset.Embedded() {
		keys = []string{asset.Src}
	}
	if len(keys) > 0 {
		_ = pf.Prefetch(ctx, keys)
	}
}
