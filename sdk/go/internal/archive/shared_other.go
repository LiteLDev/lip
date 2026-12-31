//go:build !windows

package archive

import "os"

func openShared(path string) (*os.File, error) { return os.Open(path) }
