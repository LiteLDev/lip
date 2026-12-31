// The public API of the Go SDK of lip: this file is normative. It declares
// every exported identifier of this package that the SDK promises, with its
// exact signature; an identifier of the package that is not declared here is
// not part of the API (protocol/lip-protocol.7.scd). What the declarations do is
// defined by protocol/lip-sdk.3.scd and the other pages of protocol/.
//
// This is an interface stub, not code: every function and method body is
// { panic("stub") }, struct types list only their exported fields, and this
// file is not part of any Go build (protocol/ has no go.mod).

// Package config reads and changes the user and workspace configuration that the
// host stores, evaluates GitHub proxy settings and checks mainland China region rules
// (protocol/lip-sdk.3.scd, "config"; protocol/config.toml.5.scd).
package config // import "github.com/LiteLDev/lip/sdk/go/config"

import (
	"context"
	"net/url"

	"github.com/LiteLDev/lip/sdk/go/host"
)

// Configuration keys (protocol/config.toml.5.scd).
const (
	Language    = "language"
	RunHooks    = "run_hooks"
	Restart     = "restart"
	GithubProxy = "github_proxy"
)

// Scope selects user or workspace configuration (protocol/config.toml.5.scd).
type Scope string

const (
	ScopeUser      Scope = "user"
	ScopeWorkspace Scope = "workspace"
)

// Setting is a configuration key and its effective value (nil when unset
// without a default).
type Setting struct {
	Key   string  `json:"key"`
	Value *string `json:"value,omitempty"`
}

// ConfigStore reads and changes the configuration of the two scopes, which the
// host stores (protocol/lip-config.1.scd; protocol/config.toml.5.scd;
// protocol/lip-sdk.3.scd, "Host interfaces", ConfigProvider).
type ConfigStore struct {
	// contains filtered or unexported fields
}

// Open opens the configuration that h.ConfigProvider stores, with an optional
// workspace path (nil when workspace scope is not used).
func Open(h host.Host, workspace *string) *ConfigStore { panic("stub") }

// Get returns the value of key in scope, or nil when unset without a default.
func (s *ConfigStore) Get(ctx context.Context, scope Scope, key string) (*string, error) {
	panic("stub")
}

// List returns all keys and values of scope.
func (s *ConfigStore) List(ctx context.Context, scope Scope) ([]Setting, error) { panic("stub") }

// Set gives key a value in scope.
func (s *ConfigStore) Set(ctx context.Context, scope Scope, key, value string) error { panic("stub") }

// Delete removes key from scope.
func (s *ConfigStore) Delete(ctx context.Context, scope Scope, key string) error { panic("stub") }

// NormalizeGithubProxy validates and normalizes a github_proxy value; fails
// with ERR_PKG_INVALID_GITHUB_PROXY when invalid.
func NormalizeGithubProxy(value string) (string, error) { panic("stub") }

// IsValidGithubProxy reports whether value is a valid github_proxy value.
func IsValidGithubProxy(value string) bool { panic("stub") }

// DescribeGithubProxy formats a github_proxy value for logs (scheme and host
// only).
func DescribeGithubProxy(value *string, configured bool) string { panic("stub") }

// EffectiveGithubProxy returns the effective GitHub proxy URI, or "" for
// direct access.
func EffectiveGithubProxy(value *string, configured, inMainlandChina bool) string { panic("stub") }

// Rewrite rewrites a GitHub request URL through proxy, or returns nil when no
// proxy applies.
func Rewrite(proxy string, u *url.URL) *url.URL { panic("stub") }

// Probe checks GitHub reachability through proxy using host's HTTP transport
// (protocol/lip-tui.1.scd, "GitHub reachability").
func Probe(ctx context.Context, proxy string, h host.Host) (bool, error) { panic("stub") }

// IsMainlandChina reports whether timeZone and locales indicate mainland China
// (protocol/config.toml.5.scd, "Region").
func IsMainlandChina(timeZone string, locales []string) bool { panic("stub") }

// ProxyFromEnvironment resolves the HTTP proxy for u from environment
// variables via getEnv.GetEnv (protocol/lip.1.scd, ENVIRONMENT); nil when none
// applies.
func ProxyFromEnvironment(u *url.URL, getEnv host.Environment) *url.URL { panic("stub") }
