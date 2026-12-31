package txn

import (
	"errors"
	"os"
	"syscall"
)

// ofdSetLk is F_OFD_SETLK, which package syscall lacks.
const ofdSetLk = 37

var fcntlFlock = syscall.FcntlFlock

// lockRecords takes a record lock on all of f beside the flock on it. Linux
// ignores a flock where a record lock is asked for and the other way round, and
// Java can only take record locks. It is a lock of the open file, not of the
// process, which would lose it when it closes the file anywhere else.
//
// Only another holder is an error: where the file system or the kernel has no
// such lock, the flock alone holds.
func lockRecords(f *os.File) error {
	for {
		err := fcntlFlock(f.Fd(), ofdSetLk, &syscall.Flock_t{Type: syscall.F_WRLCK})
		switch {
		case errors.Is(err, syscall.EINTR):
		case errors.Is(err, syscall.EAGAIN):
			return err
		default:
			return nil
		}
	}
}
