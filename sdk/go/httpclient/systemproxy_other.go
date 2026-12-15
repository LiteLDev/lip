//go:build !windows && !darwin

package httpclient

import "net/url"

// systemProxy: elsewhere than on Windows and macOS, the system has no proxy
// of its own beyond the environment.
var systemProxy func(*url.URL) (*url.URL, error)
