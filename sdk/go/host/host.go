// Package host holds what the application that embeds the SDK says about
// itself. Its name appears in the user-facing messages of the other packages
// ("This is a bug in lip.", "Wait for the other lip command to finish").
package host

import (
	"strings"
	"sync"
)

// DefaultAppName is the application name of the messages when SetAppName was
// not called.
const DefaultAppName = "lip"

var (
	mu      sync.RWMutex
	appName string
)

// SetAppName sets the application name the messages of the SDK use, e.g.
// "LeviLauncher"; "" restores DefaultAppName. Call it once at start-up,
// before the SDK reports anything.
func SetAppName(name string) {
	mu.Lock()
	appName = strings.TrimSpace(name)
	mu.Unlock()
}

// AppName is the application name the messages of the SDK use.
func AppName() string {
	mu.RLock()
	name := appName
	mu.RUnlock()
	if name == "" {
		return DefaultAppName
	}
	return name
}
