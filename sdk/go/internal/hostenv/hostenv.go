// Package hostenv provides internal helpers that read values from an
// explicit host.Environment without any process-global mutable state.
package hostenv

import (
	"errors"
	"net/http"
	"strings"

	"github.com/LiteLDev/lip/sdk/go/internal/host"
)

const (
	DefaultAppName   = "lip"
	DefaultUserAgent = "lip"
)

func AppName(e host.Environment) string {
	if s := strings.TrimSpace(e.AppName); s != "" {
		return s
	}
	return DefaultAppName
}

func UserAgent(e host.Environment) string {
	if s := strings.TrimSpace(e.UserAgent); s != "" {
		return s
	}
	return DefaultUserAgent
}

func CacheDir(e host.Environment) string { return strings.TrimSpace(e.CacheDir) }

const maxRedirects = 10

// CheckRedirect refuses https -> http redirects and stops after 10 hops.
func CheckRedirect(req *http.Request, via []*http.Request) error {
	if len(via) >= maxRedirects {
		return errors.New("stopped after 10 redirects")
	}
	if len(via) > 0 && via[len(via)-1].URL.Scheme == "https" && req.URL.Scheme != "https" {
		return http.ErrUseLastResponse
	}
	return nil
}

// RoundTripper returns an http.RoundTripper backed by e.Transport that sets
// User-Agent when absent.
func RoundTripper(e host.Environment) http.RoundTripper { return &envTransport{env: e} }

type envTransport struct{ env host.Environment }

func (t *envTransport) RoundTrip(req *http.Request) (*http.Response, error) {
	if req.Header.Get("User-Agent") == "" {
		req = req.Clone(req.Context())
		req.Header.Set("User-Agent", UserAgent(t.env))
	}
	return t.env.Transport.RoundTrip(req)
}

// HTTPClient returns an *http.Client using RoundTripper(e) and CheckRedirect.
func HTTPClient(e host.Environment) *http.Client {
	return &http.Client{
		Transport:     RoundTripper(e),
		CheckRedirect: CheckRedirect,
	}
}
