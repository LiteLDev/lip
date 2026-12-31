//go:build darwin || freebsd || netbsd || openbsd || dragonfly

package txn

import "os"

// lockRecords does nothing: these systems check a flock against the record locks
// of other processes, and it may itself be in the way of a record lock.
func lockRecords(*os.File) error { return nil }
