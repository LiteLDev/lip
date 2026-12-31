package gitproto

import (
	"fmt"
	"os"
	"testing"
	"time"

	"github.com/LiteLDev/lip/sdk/go/internal/httpclient"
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
	httpclient.RetryBackoff = time.Millisecond
	code := m.Run()
	os.RemoveAll(dir)
	os.Exit(code)
}
