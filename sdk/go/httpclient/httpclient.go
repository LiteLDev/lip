// Package httpclient holds the HTTP client defaults shared across the SDK.
package httpclient

import (
	"errors"
	"net/http"
)

// maxRedirects is Flurl's default Redirects.MaxAutoRedirects.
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

// Transport is Go's default transport with Proxy as its proxy.
var Transport http.RoundTripper = newTransport()

func newTransport() *http.Transport {
	t := http.DefaultTransport.(*http.Transport).Clone()
	t.Proxy = Proxy
	return t
}

// Default is used when a caller does not supply a client: Transport (the
// proxy of Proxy) with CheckRedirect.
var Default = &http.Client{Transport: Transport, CheckRedirect: CheckRedirect}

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
