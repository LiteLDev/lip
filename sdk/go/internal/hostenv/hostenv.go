// Package hostenv provides internal helpers that read values from an
// explicit host.Environment without any process-global mutable state.
package hostenv

import (
	"errors"
	"net/http"
	"net/url"
	"strings"

	"github.com/LiteLDev/lip/sdk/go/host"
	"github.com/LiteLDev/lip/sdk/go/internal/envproxy"
)

const (
	DefaultAppName   = "lip"
	DefaultUserAgent = "lip"
	DefaultPlatform  = "win-x64"
)

func AppName(e host.Environment) string {
	if e != nil {
		if s := strings.TrimSpace(e.AppName()); s != "" {
			return s
		}
	}
	return DefaultAppName
}

func UserAgent(e host.Environment) string {
	if e != nil {
		if s := strings.TrimSpace(e.UserAgent()); s != "" {
			return s
		}
	}
	return DefaultUserAgent
}

func Platform(e host.Environment) string {
	if e != nil {
		if s := strings.TrimSpace(e.Platform()); s != "" {
			return s
		}
	}
	return DefaultPlatform
}

func ConfigDir(e host.Environment) string {
	if e == nil {
		return ""
	}
	return strings.TrimSpace(e.ConfigDir())
}

func CacheDir(e host.Environment) string {
	if e == nil {
		return ""
	}
	return strings.TrimSpace(e.CacheDir())
}

func DataDir(e host.Environment) string {
	if e == nil {
		return ""
	}
	return strings.TrimSpace(e.DataDir())
}

func StateDir(e host.Environment) string {
	if e == nil {
		return ""
	}
	return strings.TrimSpace(e.StateDir())
}

// ProxyFor resolves the HTTP proxy for u according to protocol/lip-sdk.3.scd:
// proxy variables from e.GetEnv first, then e.ProxyFor.
func ProxyFor(e host.Environment, u *url.URL) (*url.URL, error) {
	if e == nil || u == nil {
		return nil, nil
	}
	return envproxy.For(u, e.GetEnv, e.ProxyFor)
}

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

// RoundTripper returns an http.RoundTripper backed by e.Transport() (or a
// default transport using ProxyFor(e)) that sets User-Agent when absent.
func RoundTripper(e host.Environment) http.RoundTripper {
	var base http.RoundTripper
	if e != nil {
		base = e.Transport()
	}
	if base == nil {
		t := http.DefaultTransport.(*http.Transport).Clone()
		t.MaxIdleConnsPerHost = 16
		t.Proxy = func(req *http.Request) (*url.URL, error) {
			return ProxyFor(e, req.URL)
		}
		base = t
	}
	return &envTransport{env: e, base: base}
}

type envTransport struct {
	env  host.Environment
	base http.RoundTripper
}

func (t *envTransport) RoundTrip(req *http.Request) (*http.Response, error) {
	if req.Header.Get("User-Agent") == "" {
		req = req.Clone(req.Context())
		req.Header.Set("User-Agent", UserAgent(t.env))
	}
	return t.base.RoundTrip(req)
}

// HTTPClient returns an *http.Client using RoundTripper(e) and CheckRedirect.
func HTTPClient(e host.Environment) *http.Client {
	return &http.Client{
		Transport:     RoundTripper(e),
		CheckRedirect: CheckRedirect,
	}
}
