// Package httpclient holds the HTTP client defaults shared across the SDK.
package httpclient

import (
	"errors"
	"net/http"

	"github.com/LiteLDev/lip/sdk/go/host"
	"github.com/LiteLDev/lip/sdk/go/internal/hostenv"
)

const maxRedirects = 10

// CheckRedirect is Flurl 4's default redirect policy
// (Redirects.AllowSecureToInsecure = false): an https request is never
// redirected to plain http. The 3xx response is returned instead, so the
// caller's status check fails.
func CheckRedirect(req *http.Request, via []*http.Request) error {
	if len(via) >= maxRedirects {
		return errors.New("stopped after 10 redirects")
	}
	if len(via) > 0 && via[len(via)-1].URL.Scheme == "https" && req.URL.Scheme != "https" {
		return http.ErrUseLastResponse
	}
	return nil
}

// Transport sends HTTP requests with default transport and User-Agent when no
// explicit host.Environment is supplied.
var Transport http.RoundTripper = hostenv.RoundTripper(nil)

// Default is used when a caller does not supply a client: Transport with
// CheckRedirect.
var Default = &http.Client{Transport: Transport, CheckRedirect: CheckRedirect}

// ForEnv returns an *http.Client using env's Transport, ProxyFor/GetEnv and UserAgent.
func ForEnv(env host.Environment) *http.Client {
	if env == nil {
		return Default
	}
	return hostenv.HTTPClient(env)
}

// WithRedirects returns c, or a copy of it using CheckRedirect when c has
// no redirect policy of its own and Transport when it has no transport of
// its own. A nil c yields Default.
func WithRedirects(c *http.Client) *http.Client {
	if c == nil {
		return Default
	}
	if c.CheckRedirect != nil && c.Transport != nil {
		return c
	}
	cp := *c
	if cp.CheckRedirect == nil {
		cp.CheckRedirect = CheckRedirect
	}
	if cp.Transport == nil {
		cp.Transport = Transport
	}
	return &cp
}
