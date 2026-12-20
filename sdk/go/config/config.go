// Package config reads and writes user and workspace configuration files,
// evaluates GitHub proxy settings and checks mainland China region rules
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
	fileName       = "config.toml"
	liprcFileName  = "liprc.json"
	configFormat   = 4
	formatKey      = "format"
	restartNever   = "never"
	restartOnFail  = "on-failure"
	automaticProxy = "https://gh-proxy.org/https://github.com"
)
