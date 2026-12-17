package gitproto

import (
	"fmt"
	"os"
	"testing"
)

// testPackDir is the RemoteClient.TempDir of the tests that have no
// testing.T at hand.
var testPackDir string

func TestMain(m *testing.M) {
	dir, err := os.MkdirTemp("", "gitproto-test-")
	if err != nil {
		fmt.Fprintln(os.Stderr, err)
		os.Exit(1)
	}
	testPackDir = dir
	code := m.Run()
	os.RemoveAll(dir)
	os.Exit(code)
}
