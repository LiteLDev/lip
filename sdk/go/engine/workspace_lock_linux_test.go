package engine_test

import (
	"bufio"
	"bytes"
	"context"
	"fmt"
	"io"
	"os"
	"os/exec"
	"path/filepath"
	"strings"
	"sync"
	"syscall"
	"testing"

	lip "github.com/LiteLDev/lip/sdk/go"
)

const lockHolderEnv = "LIP_TEST_HOLD_LOCK"

// TestLockHolderProcess is no test but the other process of the tests below. It
// takes the lock as the Java SDK does, with a record lock of the file that the
// environment names, says whether it got it, and holds it until its input ends.
func TestLockHolderProcess(t *testing.T) {
	path := os.Getenv(lockHolderEnv)
	if path == "" {
		t.Skip("run by the tests of the workspace lock")
	}
	f, err := os.OpenFile(path, os.O_RDWR|os.O_CREATE, 0o666)
	if err != nil {
		t.Fatal(err)
	}
	defer f.Close()
	if err := syscall.FcntlFlock(f.Fd(), syscall.F_SETLK, &syscall.Flock_t{Type: syscall.F_WRLCK}); err != nil {
		fmt.Println("busy")
		return
	}
	fmt.Println("held")
	_, _ = io.Copy(io.Discard, os.Stdin)
}

type lockHolder struct {
	cmd   *exec.Cmd
	stdin io.Closer
	once  sync.Once
}

func (h *lockHolder) release() {
	h.once.Do(func() {
		h.stdin.Close()
		_ = h.cmd.Wait()
	})
}

func (h *lockHolder) kill() {
	_ = h.cmd.Process.Kill()
	h.release()
}

// startLockHolder starts the other process and returns whether it holds the lock.
func (w *concWorkspace) startLockHolder(t *testing.T) (*lockHolder, bool) {
	t.Helper()
	if err := os.MkdirAll(filepath.Join(w.root, ".lip"), 0o777); err != nil {
		t.Fatal(err)
	}
	cmd := exec.Command(os.Args[0], "-test.run=^TestLockHolderProcess$")
	cmd.Env = append(os.Environ(), lockHolderEnv+"="+filepath.Join(w.root, ".lip", "lock"))
	cmd.Stderr = os.Stderr
	stdin, err := cmd.StdinPipe()
	if err != nil {
		t.Fatal(err)
	}
	stdout, err := cmd.StdoutPipe()
	if err != nil {
		t.Fatal(err)
	}
	if err := cmd.Start(); err != nil {
		t.Fatal(err)
	}
	h := &lockHolder{cmd: cmd, stdin: stdin}
	t.Cleanup(h.release)
	line, err := bufio.NewReader(stdout).ReadString('\n')
	if err != nil {
		t.Fatal(err)
	}
	return h, strings.TrimSpace(line) == "held"
}

func (w *concWorkspace) mustStartLockHolder(t *testing.T) *lockHolder {
	t.Helper()
	h, held := w.startLockHolder(t)
	if !held {
		t.Fatal("the other process could not take the lock")
	}
	return h
}

// REQ-WKS-007, INV-WKS-003: a call fails at once while a process that uses the
// SDK for Java holds the lock.
func TestLockOfJavaProcess_FailsAtOnce(t *testing.T) {
	w := newConcWorkspace(t)
	w.ch.serve(concPackage{Name: "a", Version: "1.0.0"})
	h := w.mustStartLockHolder(t)
	for _, op := range []string{"install", "uninstall", "setup", "adopt", "releaseLocalOwner", "recover"} {
		if op == "recover" {
			w.leaveJournal(t)
		}
		if got := concOutcome(concRun(t.Context(), w.open(t, false), concCall{Op: op, Requests: []string{"a"}})); got != lip.CodeWorkspaceLocked {
			t.Errorf("%s = %s", op, got)
		}
	}
	h.release()
	if err := concRun(t.Context(), w.open(t, false), concCall{Op: "install", Requests: []string{"a"}}); err != nil {
		t.Fatal(err)
	}
}

// REQ-WKS-007, INV-WKS-003: a concurrent call waits for it to release the lock or
// to end.
func TestLockOfJavaProcess_IsWaitedFor(t *testing.T) {
	for name, end := range map[string]func(*lockHolder){"released": (*lockHolder).release, "killed": (*lockHolder).kill} {
		t.Run(name, func(t *testing.T) {
			w := newConcWorkspace(t)
			w.ch.serve(concPackage{Name: "a", Version: "1.0.0"})
			h := w.mustStartLockHolder(t)
			ch := concAsync(t.Context(), w.open(t, true), concCall{Op: "install", Requests: []string{"a"}})
			concStillWaiting(t, ch)
			end(h)
			if err := concWait(t, ch, "install"); err != nil {
				t.Fatal(err)
			}
		})
	}
}

// REQ-WKS-007: cancelling a call that waits for it fails the call and changes
// nothing.
func TestLockOfJavaProcess_CancelWhileWaiting(t *testing.T) {
	w := newConcWorkspace(t)
	w.preinstall(t, concPackage{Name: "old", Version: "1.0.0"})
	before, _ := w.read(t)
	h := w.mustStartLockHolder(t)
	ctx, cancel := context.WithCancel(t.Context())
	defer cancel()
	ch := concAsync(ctx, w.open(t, true), concCall{Op: "uninstall", Requests: []string{"old"}})
	concStillWaiting(t, ch)
	cancel()
	if got := concOutcome(concWait(t, ch, "uninstall")); got != lip.CodeTaskCancelled {
		t.Errorf("outcome = %s", got)
	}
	if after, _ := w.read(t); !bytes.Equal(before, after) {
		t.Error("state changed")
	}
	h.release()
	if err := concRun(t.Context(), w.open(t, true), concCall{Op: "uninstall", Requests: []string{"old"}}); err != nil {
		t.Fatal(err)
	}
}

// REQ-WKS-007, INV-WKS-003: such a process cannot take the lock while an operation
// holds it, also after another call of this process was refused.
func TestLockOfOperation_ExcludesJavaProcess(t *testing.T) {
	for _, concurrent := range []bool{false, true} {
		t.Run(fmt.Sprintf("concurrent=%v", concurrent), func(t *testing.T) {
			w := newConcWorkspace(t)
			w.ch.serve(concPackage{Name: "holder", Version: "1.0.0", Hook: "hold"}, concPackage{Name: "a", Version: "1.0.0"})
			entered, free := make(chan struct{}), make(chan struct{})
			w.ch.onHook = func(string) {
				close(entered)
				<-free
			}
			ch := concAsync(t.Context(), w.open(t, concurrent), concCall{Op: "install", Requests: []string{"holder"}})
			release := sync.OnceFunc(func() { close(free) })
			defer release()
			concWait(t, entered, "holder")
			if got := concOutcome(concRun(t.Context(), w.open(t, false), concCall{Op: "install", Requests: []string{"a"}})); got != lip.CodeWorkspaceLocked {
				t.Errorf("second call = %s", got)
			}
			if _, held := w.startLockHolder(t); held {
				t.Error("the other process took the lock of a running operation")
			}
			release()
			if err := concWait(t, ch, "install"); err != nil {
				t.Fatal(err)
			}
			w.mustStartLockHolder(t)
		})
	}
}
