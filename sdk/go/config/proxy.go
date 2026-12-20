package config

import (
	"net/url"
	"regexp"
	"strings"

	lip "github.com/LiteLDev/lip/sdk/go"
	"github.com/LiteLDev/lip/sdk/go/host"
	"github.com/LiteLDev/lip/sdk/go/internal/envproxy"
	"github.com/LiteLDev/lip/sdk/go/internal/githubproxy"
)

// NormalizeGithubProxy validates and normalizes a github_proxy value; fails
// with ERR_PKG_INVALID_GITHUB_PROXY when invalid.
func NormalizeGithubProxy(value string) (string, error) {
	trimmed := strings.TrimSpace(value)
	if trimmed == "" {
		return automaticProxy, nil
	}
	parsed, err := url.Parse(trimmed)
	if err != nil || !parsed.IsAbs() || parsed.Host == "" {
		return "", &lip.Error{
			Code:    lip.CodeInvalidGithubProxy,
			Message: "github_proxy must be an absolute http or https URL with a host",
		}
	}
	if !strings.EqualFold(parsed.Scheme, "http") && !strings.EqualFold(parsed.Scheme, "https") {
		return "", &lip.Error{
			Code:    lip.CodeInvalidGithubProxy,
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

// DescribeGithubProxy formats a github_proxy value for logs (scheme and host
// only).
func DescribeGithubProxy(value *string, configured bool) string {
	if !configured || value == nil {
		return "(not configured)"
	}
	if *value == "" {
		return "(empty: GitHub is reached directly)"
	}
	if u, err := url.Parse(*value); err == nil && u.IsAbs() && u.Host != "" {
		return u.Scheme + "://" + u.Host + "/..."
	}
	return "(a value that is not an absolute URL)"
}

// EffectiveGithubProxy returns the effective GitHub proxy URI, or "" for
// direct access.
func EffectiveGithubProxy(value *string, configured, inMainlandChina bool) string {
	if configured {
		if value == nil {
			return ""
		}
		return *value
	}
	if inMainlandChina {
		return automaticProxy
	}
	return ""
}

// Rewrite rewrites a GitHub request URL through proxy, or returns nil when no
// proxy applies.
func Rewrite(proxy string, u *url.URL) *url.URL {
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

// ProxyFromEnvironment resolves the HTTP proxy for u from environment
// variables via getEnv.GetEnv (protocol/lip.1.scd, ENVIRONMENT); nil when none
// applies.
func ProxyFromEnvironment(u *url.URL, getEnv host.Environment) *url.URL {
	if u == nil || getEnv == nil {
		return nil
	}
	p, err := envproxy.For(u, getEnv.GetEnv, nil)
	if err != nil {
		return nil
	}
	return p
}
