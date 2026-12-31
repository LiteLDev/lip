// Package config reads and changes the user and workspace configuration that the
// host stores, evaluates GitHub proxy settings and checks mainland China region rules
// (protocol/lip-sdk.3.scd, "config"; protocol/config.toml.5.scd).
package config

// Configuration keys (protocol/config.toml.5.scd).
const (
	Language    = "language"
	RunHooks    = "run_hooks"
	Restart     = "restart"
	GithubProxy = "github_proxy"
)

const (
	restartNever   = "never"
	restartOnFail  = "on-failure"
	automaticProxy = "https://gh-proxy.org/https://github.com"
)
