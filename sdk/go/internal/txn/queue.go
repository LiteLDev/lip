package txn

import (
	"context"
	"errors"
	"os"
	"path/filepath"
	"runtime"
	"slices"
	"strings"
	"sync"
	"time"
)

// queues coordinate the operations of this process on each workspace.
var queues = struct {
	sync.Mutex
	m map[string]*queue
}{m: map[string]*queue{}}

type queue struct {
	key     string
	held    bool // an operation of this process holds the lock or is taking it
	locked  bool // and has the file lock
	waiters []chan struct{}
}

// queueKey names a workspace canonically.
func queueKey(root string) string {
	abs, err := filepath.Abs(root)
	if err != nil {
		abs = filepath.Clean(root)
	}
	// The workspace itself may not exist yet: resolve what exists.
	rest := ""
	for dir := abs; ; {
		if real, err := filepath.EvalSymlinks(dir); err == nil {
			abs = filepath.Join(real, rest)
			break
		}
		parent := filepath.Dir(dir)
		if parent == dir {
			break
		}
		rest = filepath.Join(filepath.Base(dir), rest)
		dir = parent
	}
	if runtime.GOOS == "windows" || runtime.GOOS == "darwin" {
		abs = strings.ToLower(abs)
	}
	return abs
}

func enter(key string) *queue {
	q := queues.m[key]
	if q == nil {
		q = &queue{key: key}
		queues.m[key] = q
	}
	return q
}

// leave hands the turn to the next waiter. queues is locked.
func (q *queue) leave() {
	q.locked = false
	if len(q.waiters) > 0 {
		next := q.waiters[0]
		q.waiters = q.waiters[1:]
		close(next)
		return
	}
	q.held = false
	delete(queues.m, q.key)
}

func (q *queue) release(m *Mutex) func() {
	var once sync.Once
	return func() {
		once.Do(func() {
			m.Close()
			queues.Lock()
			q.leave()
			queues.Unlock()
		})
	}
}

// HeldInProcess reports whether an operation of this process holds the
// lock of root.
func HeldInProcess(root string) bool {
	key := queueKey(root)
	queues.Lock()
	defer queues.Unlock()
	q := queues.m[key]
	return q != nil && q.locked
}

// TryAcquire is Lock, known to the operations that wait in this process.
func TryAcquire(root string) (release func(), err error) {
	key := queueKey(root)
	queues.Lock()
	q := enter(key)
	if q.held {
		queues.Unlock()
		abs, _ := normalizeRoot(root)
		return nil, &BusyError{Path: filepath.Join(abs, MetaDirectory, MutexFile), Root: abs}
	}
	q.held = true
	queues.Unlock()
	m, err := Lock(root)
	if err != nil {
		q.release(nil)()
		return nil, err
	}
	queues.Lock()
	q.locked = true
	queues.Unlock()
	return q.release(m), nil
}

// Acquire takes the workspace lock of root, waiting while another
// operation holds it: in arrival order within this process, and polling
// while another process holds it. It fails with ctx.Err() when ctx ends
// first.
func Acquire(ctx context.Context, root string) (release func(), err error) {
	if ctx == nil {
		ctx = context.Background()
	}
	if err := ctx.Err(); err != nil {
		return nil, err
	}
	key := queueKey(root)
	queues.Lock()
	q := enter(key)
	if !q.held {
		q.held = true
		queues.Unlock()
	} else {
		turn := make(chan struct{})
		q.waiters = append(q.waiters, turn)
		queues.Unlock()
		select {
		case <-turn:
		case <-ctx.Done():
			queues.Lock()
			if i := slices.Index(q.waiters, turn); i >= 0 {
				q.waiters = slices.Delete(q.waiters, i, i+1)
			} else {
				q.leave() // the turn came meanwhile
			}
			queues.Unlock()
			return nil, ctx.Err()
		}
	}
	delay := 5 * time.Millisecond
	for {
		if err := ctx.Err(); err != nil {
			q.release(nil)()
			return nil, err
		}
		m, err := Lock(root)
		if err == nil {
			queues.Lock()
			q.locked = true
			queues.Unlock()
			return q.release(m), nil
		}
		var busy *BusyError
		if !errors.As(err, &busy) {
			q.release(nil)()
			return nil, err
		}
		t := time.NewTimer(delay)
		select {
		case <-t.C:
		case <-ctx.Done():
			t.Stop()
		}
		delay = min(delay*2, 200*time.Millisecond)
	}
}

// stateGuard keeps readers of this process from holding a state file open
// while it is replaced, which Windows refuses.
var stateGuard sync.RWMutex

// ReadState runs read, which reads a state file without the workspace lock.
func ReadState(read func()) {
	stateGuard.RLock()
	defer stateGuard.RUnlock()
	read()
}

func guardedRename(from, to string) error {
	stateGuard.Lock()
	defer stateGuard.Unlock()
	return os.Rename(from, to)
}

func replaceState(fsys FS, from, to string) error {
	if _, real := fsys.(osFS); !real {
		return fsys.Rename(from, to)
	}
	err := guardedRename(from, to)
	if runtime.GOOS != "windows" {
		return err
	}
	// A reader of another process holds the file only briefly.
	for i := 0; err != nil && i < 20 && !notFound(err); i++ {
		time.Sleep(10 * time.Millisecond)
		err = guardedRename(from, to)
	}
	return err
}
