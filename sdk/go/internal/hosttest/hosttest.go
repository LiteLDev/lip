// Package hosttest is a host.Environment of fixed values, for the tests of
// the SDK.
package hosttest

import (
	"net/http"
	"net/url"
	"testing"

	"github.com/LiteLDev/lip/sdk/go/host"
)

// Env is a host.Environment of fixed values; its zero value knows nothing.
type Env struct {
	Name, Agent, RID                 string
	Config, Cache, Data, State, Zone string
	LocaleList                       []string
	Vars                             map[string]string
	Proxy                            func(*url.URL) (*url.URL, error)
	RoundTripper                     http.RoundTripper
}

func (e *Env) AppName() string   { return e.Name }
func (e *Env) UserAgent() string { return e.Agent }
func (e *Env) Platform() string  { return e.RID }
func (e *Env) ConfigDir() string { return e.Config }
func (e *Env) CacheDir() string  { return e.Cache }
func (e *Env) DataDir() string   { return e.Data }
func (e *Env) StateDir() string  { return e.State }
func (e *Env) TimeZone() string  { return e.Zone }
func (e *Env) Locales() []string { return e.LocaleList }

func (e *Env) ProxyFor(u *url.URL) (*url.URL, error) {
	if e.Proxy == nil {
		return nil, nil
	}
	return e.Proxy(u)
}

func (e *Env) Getenv(name string) (string, bool) {
	v, ok := e.Vars[name]
	return v, ok
}

func (e *Env) Transport() http.RoundTripper { return e.RoundTripper }

// Set makes e the Environment of the SDK until the end of the test.
func Set(t testing.TB, e *Env) {
	t.Helper()
	host.SetEnvironment(e)
	t.Cleanup(func() { host.SetEnvironment(nil) })
}
