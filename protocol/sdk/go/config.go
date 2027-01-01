// The declarations of the lip SDK for Go. What they do is defined by
// protocol/lip-sdk.3.scd.

// Package config evaluates GitHub proxy settings and checks mainland China region
// rules.
package config // import "github.com/LiteLDev/lip/sdk/go/config"

import "net/url"

// NormalizeGithubProxy validates and normalizes a github_proxy value; fails
// with ERR_PKG_INVALID_GITHUB_PROXY when invalid.
func NormalizeGithubProxy(value string) (string, error) { panic("stub") }

// IsValidGithubProxy reports whether value is a valid github_proxy value.
func IsValidGithubProxy(value string) bool { panic("stub") }

// Rewrite rewrites a GitHub request URL through proxy, or returns nil when no
// proxy applies.
func Rewrite(proxy string, u *url.URL) *url.URL { panic("stub") }

// IsMainlandChina reports whether timeZone and locales indicate mainland China.
func IsMainlandChina(timeZone string, locales []string) bool { panic("stub") }
