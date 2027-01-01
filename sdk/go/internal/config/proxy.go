package config

import (
	"net/url"
	"regexp"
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
	if err != nil || !parsed.IsAbs() || parsed.Host == "" {
		return "", &liperr.Error{
			Code:    liperr.CodeInvalidGithubProxy,
			Message: "github_proxy must be an absolute http or https URL with a host",
		}
	}
	if !strings.EqualFold(parsed.Scheme, "http") && !strings.EqualFold(parsed.Scheme, "https") {
		return "", &liperr.Error{
			Code:    liperr.CodeInvalidGithubProxy,
			Message: "github_proxy scheme must be http or https",
		}
	}
	parsed.Path = strings.TrimRight(parsed.Path, "/")
	parsed.RawPath = ""
	return parsed.String(), nil
}

var uriRegex = regexp.MustCompile(`^[A-Za-z][A-Za-z0-9+.-]*:[A-Za-z0-9\-._~:/?#\[\]@!$&'()*+,;=%]*$`)

// IsValidGithubProxy reports whether value is a valid github_proxy value.
func IsValidGithubProxy(value string) bool {
	if value == "" {
		return true
	}
	if !uriRegex.MatchString(value) {
		return false
	}
	u, err := url.Parse(value)
	return err == nil && u.IsAbs()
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
