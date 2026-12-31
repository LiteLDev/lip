// Package par holds the concurrency helpers of the SDK: shared in-flight
// work, bounded parallel loops and panic recovery for background work.
package par

import (
	"context"
	"errors"
	"fmt"
	"runtime"
	"sync"
	"sync/atomic"
)

// PanicError is a panic recovered in background work.
type PanicError struct{ Value any }

func (e *PanicError) Error() string { return fmt.Sprintf("internal error: %v", e.Value) }

// Safe runs fn, turning a panic into a *PanicError.
func Safe(fn func() error) (err error) {
	defer func() {
		if r := recover(); r != nil {
			err = &PanicError{Value: r}
		}
	}()
	return fn()
}

// Workers is how many goroutines CPU or disk bound work uses.
func Workers() int { return min(max(runtime.GOMAXPROCS(0), 2), 8) }

// ForEach runs fn(i) for every i in [0, n), at most limit at once, and
// returns the error of the lowest i that failed. Work after a failure may
// be skipped; work before it always runs.
func ForEach(n, limit int, fn func(i int) error) error {
	if n <= 0 {
		return nil
	}
	if n == 1 || limit <= 1 {
		for i := range n {
			if err := fn(i); err != nil {
				return err
			}
		}
		return nil
	}
	errs := make([]error, n)
	var next, failed atomic.Int64
	failed.Store(int64(n))
	var wg sync.WaitGroup
	for range min(n, limit) {
		wg.Go(func() {
			for {
				i := next.Add(1) - 1
				if i >= failed.Load() {
					return
				}
				if err := Safe(func() error { return fn(int(i)) }); err != nil {
					errs[i] = err
					for {
						f := failed.Load()
						if i >= f || failed.CompareAndSwap(f, i) {
							break
						}
					}
				}
			}
		})
	}
	wg.Wait()
	for _, err := range errs {
		if err != nil {
			return err
		}
	}
	return nil
}

// Semaphore bounds how many holders run at once.
type Semaphore chan struct{}

// NewSemaphore returns a semaphore of n holders.
func NewSemaphore(n int) Semaphore { return make(Semaphore, n) }

// Acquire takes a slot, or fails when ctx ends first.
func (s Semaphore) Acquire(ctx context.Context) error {
	select {
	case s <- struct{}{}:
		return nil
	default:
	}
	select {
	case s <- struct{}{}:
		return nil
	case <-ctx.Done():
		return ctx.Err()
	}
}

// TryAcquire takes a slot when one is free.
func (s Semaphore) TryAcquire() bool {
	select {
	case s <- struct{}{}:
		return true
	default:
		return false
	}
}

// Release frees a slot.
func (s Semaphore) Release() { <-s }

// Group shares the work in flight for one key among concurrent callers.
// The work runs with a context of its own, which ends only when every
// caller waiting for it has given up. The zero value is ready.
type Group[K comparable, V any] struct {
	mu    sync.Mutex
	calls map[K]*Call[K, V]
}

// Call is work in flight.
type Call[K comparable, V any] struct {
	g       *Group[K, V]
	key     K
	done    chan struct{}
	cancel  context.CancelFunc
	batch   *batch
	waiters int
	val     V
	err     error
}

// Start joins the work in flight for key, or starts fn when there is none.
// The caller must then call Wait exactly once. leader reports whether fn
// was started for this caller.
func (g *Group[K, V]) Start(ctx context.Context, key K, fn func(ctx context.Context) (V, error)) (c *Call[K, V], leader bool) {
	g.mu.Lock()
	defer g.mu.Unlock()
	if c = g.calls[key]; c != nil {
		c.join()
		return c, false
	}
	return g.startLocked(ctx, key, fn), true
}

func (g *Group[K, V]) startLocked(ctx context.Context, key K, fn func(ctx context.Context) (V, error)) *Call[K, V] {
	if g.calls == nil {
		g.calls = map[K]*Call[K, V]{}
	}
	work, cancel := context.WithCancel(context.WithoutCancel(ctx))
	c := &Call[K, V]{g: g, key: key, done: make(chan struct{}), cancel: cancel, waiters: 1}
	g.calls[key] = c
	go func() {
		c.err = Safe(func() (err error) {
			c.val, err = fn(work)
			return err
		})
		g.mu.Lock()
		if g.calls[key] == c {
			delete(g.calls, key)
		}
		g.mu.Unlock()
		cancel()
		close(c.done)
	}()
	return c
}

// Join joins the work in flight for key, if any.
func (g *Group[K, V]) Join(key K) *Call[K, V] {
	g.mu.Lock()
	defer g.mu.Unlock()
	c := g.calls[key]
	if c != nil {
		c.join()
	}
	return c
}

// Wait waits for the work. When ctx ends first, the caller leaves with
// ctx.Err(); the last caller to leave cancels the work and waits for it to
// end.
func (c *Call[K, V]) Wait(ctx context.Context) (V, error) {
	select {
	case <-c.done:
		return c.result(ctx)
	case <-ctx.Done():
	}
	c.Leave()
	var zero V
	return zero, ctx.Err()
}

func (c *Call[K, V]) result(ctx context.Context) (V, error) {
	if c.err != nil && ctx.Err() != nil {
		var zero V
		return zero, ctx.Err()
	}
	return c.val, c.err
}

// Leave gives up waiting.
func (c *Call[K, V]) Leave() {
	c.g.mu.Lock()
	c.waiters--
	last := c.waiters == 0
	if last && c.g.calls[c.key] == c {
		delete(c.g.calls, c.key)
	}
	if b := c.batch; b != nil {
		b.waiters--
		last = b.waiters == 0
		if last {
			b.abandon()
		}
		c.g.mu.Unlock()
		if last {
			b.cancel()
			<-b.done
		}
		return
	}
	c.g.mu.Unlock()
	if last {
		c.cancel()
		<-c.done
	}
}

// Do runs fn once for all concurrent callers of key. A caller that joined
// work which failed with a cancellation that is not its own runs it again.
func (g *Group[K, V]) Do(ctx context.Context, key K, fn func(ctx context.Context) (V, error)) (V, error) {
	for {
		if err := ctx.Err(); err != nil {
			var zero V
			return zero, err
		}
		c, leader := g.Start(ctx, key, fn)
		v, err := c.Wait(ctx)
		if err != nil && !leader && ctx.Err() == nil && IsCancel(err) {
			continue
		}
		return v, err
	}
}

// IsCancel reports whether err is a cancellation or an expired deadline.
func IsCancel(err error) bool {
	return errors.Is(err, context.Canceled) || errors.Is(err, context.DeadlineExceeded)
}

func (c *Call[K, V]) join() {
	c.waiters++
	if c.batch != nil {
		c.batch.waiters++
	}
}

type batch struct {
	waiters int
	cancel  context.CancelFunc
	done    chan struct{}
	abandon func()
}

// Batch claims keys: those in flight are joined, the others are started
// together in one call of fn, which delivers each value through put. The
// caller must call Settle once.
func (g *Group[K, V]) Batch(ctx context.Context, keys []K, fn func(ctx context.Context, keys []K, put func(K, V)) error) []*Call[K, V] {
	g.mu.Lock()
	defer g.mu.Unlock()
	if g.calls == nil {
		g.calls = map[K]*Call[K, V]{}
	}
	out := make([]*Call[K, V], len(keys))
	var mine []K
	var b *batch
	var work context.Context
	started := map[K]*Call[K, V]{}
	for i, k := range keys {
		if c := g.calls[k]; c != nil {
			c.join()
			out[i] = c
			continue
		}
		if b == nil {
			var cancel context.CancelFunc
			work, cancel = context.WithCancel(context.WithoutCancel(ctx))
			b = &batch{cancel: cancel, done: make(chan struct{})}
			b.abandon = func() {
				for k, c := range g.calls {
					if c.batch == b {
						delete(g.calls, k)
					}
				}
			}
		}
		c := &Call[K, V]{g: g, key: k, done: make(chan struct{}), batch: b}
		c.join()
		g.calls[k] = c
		started[k] = c
		mine = append(mine, k)
		out[i] = c
	}
	if b == nil {
		return out
	}
	go func() {
		defer close(b.done)
		defer b.cancel()
		var mu sync.Mutex
		finish := func(k K, v V, err error) {
			mu.Lock()
			c := started[k]
			delete(started, k)
			mu.Unlock()
			if c == nil {
				return
			}
			c.val, c.err = v, err
			g.mu.Lock()
			if g.calls[k] == c {
				delete(g.calls, k)
			}
			g.mu.Unlock()
			close(c.done)
		}
		err := Safe(func() error { return fn(work, mine, func(k K, v V) { finish(k, v, nil) }) })
		if err == nil {
			err = ErrMissing
		}
		var zero V
		for _, k := range mine {
			finish(k, zero, err)
		}
	}()
	return out
}

// Settle waits for the calls of a Batch in order, passing each result to
// each, and stops at the first error each returns or when ctx ends.
func Settle[K comparable, V any](ctx context.Context, calls []*Call[K, V], each func(i int, v V, err error) error) error {
	defer func() {
		for _, c := range calls {
			c.Leave()
		}
	}()
	for i, c := range calls {
		select {
		case <-c.done:
		case <-ctx.Done():
			return ctx.Err()
		}
		if err := each(i, c.val, c.err); err != nil {
			return err
		}
	}
	return nil
}

// ErrMissing is the error of a batch item that fn did not deliver.
var ErrMissing = errors.New("par: no result")
