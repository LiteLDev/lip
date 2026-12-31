package txn

import (
	"errors"
	"syscall"
	"testing"
)

func withRecordLock(t *testing.T, errs ...error) {
	real := fcntlFlock
	t.Cleanup(func() { fcntlFlock = real })
	fcntlFlock = func(uintptr, int, *syscall.Flock_t) error {
		err := errs[0]
		if len(errs) > 1 {
			errs = errs[1:]
		}
		return err
	}
}

// A file system without record locks keeps working, with the flock alone.
func TestLock_WithoutRecordLocks_HoldsTheFlock(t *testing.T) {
	for _, errno := range []syscall.Errno{syscall.EINVAL, syscall.ENOLCK, syscall.EOPNOTSUPP, syscall.ENOSYS, syscall.EACCES} {
		t.Run(errno.Error(), func(t *testing.T) {
			root, _ := newLockRoot(t)
			withRecordLock(t, errno)
			m, err := Lock(root)
			must(t, err)
			defer m.Close()
			var busy *BusyError
			if _, err := Lock(root); !errors.As(err, &busy) {
				t.Fatal(err)
			}
		})
	}
}

// Another holder of the record lock makes the lock busy and leaves no flock.
func TestLock_RecordLockHeld_FailsBusyAndReleasesTheFlock(t *testing.T) {
	root, _ := newLockRoot(t)
	withRecordLock(t, syscall.EINTR, syscall.EAGAIN)
	var busy *BusyError
	if _, err := Lock(root); !errors.As(err, &busy) {
		t.Fatal(err)
	}
	withRecordLock(t, nil)
	m, err := Lock(root)
	must(t, err)
	m.Close()
}
