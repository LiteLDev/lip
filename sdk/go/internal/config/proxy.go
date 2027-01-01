package config

import (
	"net/url"
	"regexp"
	"strconv"
	"strings"

	"github.com/LiteLDev/lip/sdk/go/internal/githubproxy"
	"github.com/LiteLDev/lip/sdk/go/internal/liperr"
)

// automaticProxy is the automatic proxy (protocol/config.toml.5.scd,
// github_proxy).
const automaticProxy = "https://gh-proxy.org/https://github.com"

// NormalizeGithubProxy validates and normalizes a github_proxy value; fails
// with ERR_PKG_INVALID_GITHUB_PROXY when invalid.
func NormalizeGithubProxy(value string) (string, error) {
	trimmed := strings.TrimSpace(value)
	if trimmed == "" {
		return automaticProxy, nil
	}
	parsed, err := url.Parse(trimmed)
	if err != nil || !IsValidGithubProxy(trimmed) {
		return "", &liperr.Error{
			Code:    liperr.CodeInvalidGithubProxy,
			Message: "github_proxy must be an http or https URL with a host",
		}
	}
	parsed.Path = strings.TrimRight(parsed.Path, "/")
	parsed.RawPath = ""
	return parsed.String(), nil
}

var (
	// The characters that a URI (RFC 3986) may hold.
	uriText = regexp.MustCompile(`^[A-Za-z0-9\-._~:/?#\[\]@!$&'()*+,;=%]*$`)
	// An http or https URL with a host, as config.schema.toml says it.
	httpURL = regexp.MustCompile(`^[Hh][Tt][Tt][Pp][Ss]?://([^/?#@]*@)?(\[[0-9A-Fa-f:.]+\]|[^/?#@:\[\]]+)(:[0-9]*)?([/?#]|$)`)
)

// IsValidGithubProxy reports whether value is a valid github_proxy value: empty,
// or an http or https URL with a host.
func IsValidGithubProxy(value string) bool {
	if value == "" {
		return true
	}
	if !uriText.MatchString(value) || !httpURL.MatchString(value) {
		return false
	}
	u, err := url.Parse(value)
	if err != nil {
		return false
	}
	if u.Port() == "" {
		return true
	}
	_, err = strconv.ParseUint(u.Port(), 10, 16)
	return err == nil
}

// RewriteGithubURL rewrites a GitHub request URL through proxy, or returns nil when no
// proxy applies.
func RewriteGithubURL(proxy string, u *url.URL) *url.URL {
	if u == nil {
		return nil
	}
	rewritten, ok := githubproxy.Rewrite(proxy, u.String())
	if !ok {
		return nil
	}
	parsed, err := url.Parse(rewritten)
	if err != nil {
		return nil
	}
	return parsed
}
