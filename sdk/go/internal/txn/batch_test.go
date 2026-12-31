package txn

import (
	"context"
	"errors"
	"fmt"
	"io"
	"strings"
	"sync"
	"testing"
	"time"
)

func batchFiles(fail int) []FileWrite {
	paths := []string{"replace.txt", "dir/inner.txt", "new/a/b.txt", "new/a/c.txt", "new/d.txt", "top.txt"}
	var out []FileWrite
	for i, p := range paths {
		out = append(out, FileWrite{Path: p, Open: func() (io.ReadCloser, error) {
			if i == fail {
				return nil, errors.New("boom")
			}
			return io.NopCloser(strings.NewReader("new " + p)), nil
		}})
	}
	return out
}

func TestWriteFilesMatchesWriteFile(t *testing.T) {
	a, b := newFixture(t), newFixture(t)
	ta, tb := a.begin(Options{FS: OS}), b.begin(Options{FS: OS})
	if _, err := ta.WriteFiles(batchFiles(-1)); err != nil {
		t.Fatal(err)
	}
	for _, w := range batchFiles(-1) {
		r, _ := w.Open()
		must(t, tb.WriteFile(w.Path, r))
	}
	assertSnapshot(t, b.snapshot(), a.snapshot())
	if len(ta.entries) != len(tb.entries) {
		t.Fatalf("%d entries, want %d", len(ta.entries), len(tb.entries))
	}
	for i := range ta.entries {
		if ta.entries[i].op != tb.entries[i].op || relativePath(ta.root, ta.entries[i].path) != relativePath(tb.root, tb.entries[i].path) {
			t.Errorf("entry %d differs", i)
		}
	}
}

func TestWriteFilesRollsBack(t *testing.T) {
	for fail := range 6 {
		t.Run(fmt.Sprint(fail), func(t *testing.T) {
			f := newFixture(t)
			before := f.snapshot()
			tx := f.begin(Options{FS: OS})
			if i, err := tx.WriteFiles(batchFiles(fail)); err == nil || i != fail {
				t.Fatalf("got %d, %v", i, err)
			}
			if fail%2 == 0 {
				if errs := tx.Rollback(nil); len(errs) > 0 {
					t.Fatal(errs)
				}
			} else {
				tx.Close()
				f.recover(nil, nil)
			}
			assertSnapshot(t, before, f.snapshot())
		})
	}
}

func TestAcquireIsFIFOAndCancellable(t *testing.T) {
	root, _ := newLockRoot(t)
	release, err := Acquire(t.Context(), root)
	must(t, err)
	if !HeldInProcess(root) {
		t.Fatal("not held")
	}
	var busy *BusyError
	if _, err := TryAcquire(root); !errors.As(err, &busy) {
		t.Fatalf("TryAcquire = %v", err)
	}
	waiting := func(n int) {
		for {
			queues.Lock()
			got := len(queues.m[queueKey(root)].waiters)
			queues.Unlock()
			if got == n {
				return
			}
			time.Sleep(time.Millisecond)
		}
	}
	order := make(chan int, 5)
	var wg sync.WaitGroup
	for i := range 5 {
		wg.Go(func() {
			r, err := Acquire(t.Context(), root)
			if err != nil {
				t.Error(err)
				return
			}
			order <- i
			r()
		})
		waiting(i + 1)
		if i == 2 {
			ctx, cancel := context.WithCancel(t.Context())
			done := make(chan error)
			go func() { _, err := Acquire(ctx, root); done <- err }()
			waiting(4)
			cancel()
			if err := <-done; !errors.Is(err, context.Canceled) {
				t.Errorf("cancelled = %v", err)
			}
		}
	}
	release()
	wg.Wait()
	for i := range 5 {
		if got := <-order; got != i {
			t.Fatalf("got %d, want %d", got, i)
		}
	}
	if HeldInProcess(root) {
		t.Fatal("still held")
	}
}
