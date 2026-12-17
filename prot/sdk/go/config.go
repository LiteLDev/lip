// The public API of the Go SDK of lip: this file is normative. It declares
// every exported identifier of this package that the SDK promises, with its
// exact signature; an identifier of the package that is not declared here is
// not part of the API. What the declarations do is defined by the other pages
// of prot/, which the doc comments name.
//
// This is an interface stub, not code: every function and method body is
// { panic("stub") }, struct types list only their exported fields, and this
// file is not part of any Go build (prot/ has no go.mod).

// Package config reads and writes the configuration of lip
// (prot/config.toml.5.scd): the user configuration, config.toml in the
// config directory (github_proxy, language, run_hooks), and the workspace
// configuration, .lip/config.toml in a workspace (restart). It also decides
// the GitHub proxy that the requests use: the configured one, or the
// automatic proxy when the user is in mainland China (prot/config.toml.5.scd,
// "Region"), and holds the GitHub proxy input rule of the launchers.
package config // import "github.com/LiteLDev/lip/sdk/go/config"

import (
	"context"
	"errors"
	"net/http"
	"time"
)

// AutomaticGithubProxy is the automatic proxy (prot/config.toml.5.scd,
// "User configuration"): the proxy of the GitHub requests when github_proxy
// is not configured and the user is in mainland China.
const AutomaticGithubProxy = "https://gh-proxy.org/https://github.com"

// DefaultGithubProxy is AutomaticGithubProxy, under the name LeviLauncher
// gives it: the proxy its settings show and restore when none was saved.
const DefaultGithubProxy = AutomaticGithubProxy

// GithubProxyKey is the user key github_proxy: a URI, or "" to reach
// GitHub directly; without a default.
const GithubProxyKey = "github_proxy"

// ErrInvalidGithubProxy is the error of NormalizeGithubProxy for a value that
// is not an http or https URL with a host. Its text is the stable error code
// ERR_PKG_INVALID_GITHUB_PROXY.
var ErrInvalidGithubProxy = errors.New("ERR_PKG_INVALID_GITHUB_PROXY")

// EffectiveGithubProxy is the proxy that the GitHub requests go through
// (prot/config.toml.5.scd, "User configuration"): when github_proxy is
// configured, its value, where "" sends them directly; when it is not, the
// automatic proxy when the user is in mainland China, and "" (directly)
// otherwise. inMainlandChina is called only when github_proxy is not
// configured; nil is InMainlandChina.
//
// The result is what engine.Options.GithubProxy and the other GithubProxy
// options of the SDK take.
func EffectiveGithubProxy(value string, configured bool, inMainlandChina func() bool) string {
	panic("stub")
}

// NormalizeGithubProxy validates and normalises a GitHub proxy that a user
// typed into a settings page, as LeviLauncher does: white space around it is
// trimmed; an empty value selects DefaultGithubProxy (the settings' "restore
// the default"); otherwise it must be an absolute http or https URL with a
// host, and its path loses its trailing '/'s. Anything else is
// ErrInvalidGithubProxy.
//
// It is a launcher's input rule, stricter than github_proxy: it accepts no
// empty value, which in config.toml sends the GitHub requests directly
// (prot/config.toml.5.scd, "User configuration"). An application that
// writes config.toml validates with IsValidGithubProxy instead.
func NormalizeGithubProxy(raw string) (string, error) { panic("stub") }

// IsValidGithubProxy reports whether a string is a valid value of
// github_proxy (config.schema.toml): empty, or a URI. A Windows or Unix path
// is not one.
func IsValidGithubProxy(value string) bool { panic("stub") }

// DescribeGithubProxy describes a github_proxy value for a log: only its
// scheme and host, since its user info, path or query may carry a token.
// configured false is a github_proxy that is not configured.
func DescribeGithubProxy(value string, configured bool) string { panic("stub") }

// IsMainlandChina is the rule of prot/config.toml.5.scd, "Region": the user
// is in mainland China when the time zone is one of mainland China
// (IsMainlandChinaTimeZone), or when one of the locales says so
// (LocaleSaysMainlandChina). Either is enough. lip, LeviLauncher and
// LeviLauncher for Android decide the same way. It is pure.
//
// The arguments are compared as they are: a host that reads them from a
// file or from the settings of the system trims them first.
func IsMainlandChina(timeZone string, locales []string) bool { panic("stub") }

// InMainlandChina reports whether the user of this process is in mainland
// China: IsMainlandChina of the time zone and the locales of the Environment
// of the host (host.Env()). The SDK reads no time zone or locale of the
// system itself.
func InMainlandChina() bool { panic("stub") }

// LocalesFromEnv returns the locales of prot/config.toml.5.scd, "Region",
// for systems other than Windows: each value of LC_ALL, LC_MESSAGES and LANG
// that is not empty, in that order, read with getenv (the Getenv of
// host.Env() when nil). A host uses it in its Environment.Locales.
func LocalesFromEnv(getenv func(string) string) []string { panic("stub") }

// FileName is the name of the configuration file of each scope.
const FileName = "config.toml"

// Dir is the config directory (prot/lip-userspace.7.scd, "Directories"): the
// config directory of the Environment of the host (host.Env().ConfigDir()),
// trimmed; "" when the host gives none. The SDK computes no directory of the
// system itself.
func Dir() string { panic("stub") }

// GithubProbeURL is the URL of the request of the reachability check of
// GitHub (prot/lip-tui.1.scd, "GitHub reachability").
const GithubProbeURL = "https://github.com/LiteLDev/lip.git/info/refs?service=git-upload-pack"

// GithubProbeTimeout is how long the reachability check waits for the
// headers of the response (prot/lip-tui.1.scd, "GitHub reachability").
const GithubProbeTimeout = 10 * time.Second

// RewriteGithubURL is the URL of a GitHub request sent through the GitHub
// proxy proxy (prot/config.toml.5.scd, "github_proxy"); false when no proxy
// applies: proxy is empty, the request is not a GitHub request, or the
// result is the request's own URL.
func RewriteGithubURL(proxy, rawURL string) (string, bool) { panic("stub") }

// ProbeGithub is the reachability check of GitHub (prot/lip-tui.1.scd,
// "GitHub reachability"): an HTTPS GET of GithubProbeURL, following
// redirects, directly when proxy is "", otherwise through the GitHub proxy
// proxy, a URI as github_proxy is. It returns "" when the headers of a
// response of status 2xx arrive within GithubProbeTimeout, and otherwise why
// GitHub is not reached, in English; the error is that of ctx when it is
// done first. client sends the request; nil is the default client of the
// SDK (httpclient.Default). Nothing of the response is read but its status.
func ProbeGithub(ctx context.Context, client *http.Client, proxy string) (string, error) {
	panic("stub")
}

// Scope is the scope of a configuration key.
type Scope int

const (
	// ScopeUser is the user configuration, config.toml in the config
	// directory.
	ScopeUser Scope = iota

	// ScopeWorkspace is the workspace configuration, .lip/config.toml in a
	// workspace.
	ScopeWorkspace
)

// KeyError is the error of a name that is not a configuration key of the
// scope.
type KeyError struct {
	Key   string
	Scope Scope
}

func (e *KeyError) Error() string { panic("stub") }

// ValueError is the error of a value that is not valid for its key: a file
// with it would be invalid against the schema of the scope.
type ValueError struct {
	Key   string
	Value string
	// Expected describes the valid values, e.g. "true or false".
	Expected string
}

func (e *ValueError) Error() string { panic("stub") }

// Setting is a configuration key with its value.
type Setting struct {
	Key string
	// Value is the value of the key: what the file gives it, else its
	// default. It is "" when HasValue is false.
	Value string
	// HasValue is false for a key without a default that the file gives no
	// value.
	HasValue bool
}

// Store reads and writes the configuration files (prot/config.toml.5.scd).
// The zero value reads the config directory of Dir() (the host's) and the
// workspace of the current directory.
//
// A configuration file that is missing gives no key a value, and so does one
// that is unreadable or invalid, which is also reported to OnIgnored. When
// config.toml is missing, the user configuration is read from a liprc.json
// of lip v0.x, which is then converted to config.toml
// (prot/lip-compatibility.7.scd, "liprc.json").
//
// The changes (Set, Delete) of the files by this process are made one at a
// time: each reads the file and writes it whole, atomically.
type Store struct {
	// Dir is the config directory; "" is Dir().
	Dir string
	// WorkspaceRoot is the root of the workspace of ScopeWorkspace; "" is the
	// current directory.
	WorkspaceRoot string
	// DryRun reads a liprc.json without converting it: it writes no
	// config.toml and keeps liprc.json (prot/lip.1.scd, "Dry run").
	DryRun bool
	// InMainlandChina decides whether the user is in mainland China, for
	// EffectiveGithubProxy; nil is InMainlandChina.
	InMainlandChina func() bool
	// OnIgnored, when not nil, is told about each configuration file (or
	// liprc.json) that cannot be read and is read as giving no key a value.
	// err is a *FileError.
	OnIgnored func(err error)
	// OnMigrated, when not nil, is told that liprc.json was converted to
	// config.toml.
	OnMigrated func(liprc, configToml string)
}

// Get returns the value of a key of the scope; ok is false when it has no
// value. A name that is not a key of the scope is a *KeyError.
func (s *Store) Get(scope Scope, name string) (value string, ok bool, err error) { panic("stub") }

// List returns every key of the scope with its value, in the order of Keys.
func (s *Store) List(scope Scope) ([]Setting, error) { panic("stub") }

// Set sets a key of the scope, rewriting its file atomically, with format
// and without the keys at their default. value may be empty. An invalid key
// or value is a *KeyError or *ValueError, and changes nothing.
func (s *Store) Set(scope Scope, name, value string) error { panic("stub") }

// Delete removes a key from the file of the scope, so that it takes its
// default or has no value, rewriting the file atomically.
func (s *Store) Delete(scope Scope, name string) error { panic("stub") }

// GithubProxy returns the value of github_proxy: a URI, or "" to reach
// GitHub directly; configured is false when it has no value.
func (s *Store) GithubProxy() (value string, configured bool, err error) { panic("stub") }

// EffectiveGithubProxy returns the proxy that the GitHub requests go through
// (EffectiveGithubProxy of github_proxy): "" for none.
func (s *Store) EffectiveGithubProxy() (string, error) { panic("stub") }

// RunHooks returns the value of run_hooks, true by default.
func (s *Store) RunHooks() (bool, error) { panic("stub") }
