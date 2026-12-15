package config

import (
	"errors"
	"net/url"
	"regexp"
	"strings"
)

// ErrInvalidGithubProxy is the error of NormalizeGithubProxy for a value that
// is not an http or https URL with a host. Its text is the stable error code
// ERR_PKG_INVALID_GITHUB_PROXY.
var ErrInvalidGithubProxy = errors.New("ERR_PKG_INVALID_GITHUB_PROXY")

// EffectiveGithubProxy is the proxy that the GitHub requests go through
// (protocol/config.toml.md, "User configuration"): when github_proxy is
// configured, its value, where "" sends them directly; when it is not, the
// automatic proxy when the user is in mainland China, and "" (directly)
// otherwise. inMainlandChina is called only when github_proxy is not
// configured; nil is InMainlandChina.
//
// The result is what engine.Options.GithubProxy and the other GithubProxy
// options of the SDK take.
func EffectiveGithubProxy(value string, configured bool, inMainlandChina func() bool) string {
	if configured {
		return value
	}
	if inMainlandChina == nil {
		inMainlandChina = InMainlandChina
	}
	if inMainlandChina() {
		return AutomaticGithubProxy
	}
	return ""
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
// (protocol/config.toml.md, "User configuration"). An application that
// writes config.toml validates with IsValidGithubProxy instead.
func NormalizeGithubProxy(raw string) (string, error) {
	trimmed := strings.TrimSpace(raw)
	if trimmed == "" {
		return DefaultGithubProxy, nil
	}
	parsed, err := url.Parse(trimmed)
	if err != nil || !parsed.IsAbs() || parsed.Host == "" {
		return "", ErrInvalidGithubProxy
	}
	if !strings.EqualFold(parsed.Scheme, "http") && !strings.EqualFold(parsed.Scheme, "https") {
		return "", ErrInvalidGithubProxy
	}
	parsed.Path = strings.TrimRight(parsed.Path, "/")
	parsed.RawPath = ""
	return parsed.String(), nil
}

// uriRegex is the syntax of a URI (RFC 3986) as config.schema.toml's format
// "uri" checks it: a scheme, then ':' and the rest, of the characters that a
// URI may hold.
var uriRegex = regexp.MustCompile(`^[A-Za-z][A-Za-z0-9+.-]*:[A-Za-z0-9\-._~:/?#\[\]@!$&'()*+,;=%]*$`)

// IsValidGithubProxy reports whether a string is a valid value of
// github_proxy (config.schema.toml): empty, or a URI. A Windows or Unix path
// is not one.
func IsValidGithubProxy(value string) bool {
	return value == "" || IsURI(value)
}

// IsURI reports whether a string is an absolute URI (RFC 3986), as the
// format "uri" of the schemas requires.
func IsURI(value string) bool {
	if !uriRegex.MatchString(value) {
		return false
	}
	u, err := url.Parse(value)
	return err == nil && u.IsAbs()
}

// DescribeGithubProxy describes a github_proxy value for a log: only its
// scheme and host, since its user info, path or query may carry a token.
// configured false is a github_proxy that is not configured.
func DescribeGithubProxy(value string, configured bool) string {
	switch {
	case !configured:
		return "(not configured)"
	case value == "":
		return "(empty: GitHub is reached directly)"
	}
	if u, err := url.Parse(value); err == nil && u.IsAbs() && u.Host != "" {
		return u.Scheme + "://" + u.Host + "/..."
	}
	return "(a value that is not an absolute URL)"
}
