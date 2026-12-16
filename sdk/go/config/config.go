// Package config reads and writes the configuration of lip
// (prot/config.toml.5.scd): the user configuration, config.toml in the
// config directory (github_proxy, language, run_hooks), and the workspace
// configuration, .lip/config.toml in a workspace (restart). It also decides
// the GitHub proxy that the requests use: the configured one, or the
// automatic proxy when the user is in mainland China (prot/config.toml.5.scd,
// "Region"), and holds the GitHub proxy input rule of the launchers.
package config

import (
	"strings"

	"github.com/LiteLDev/lip/sdk/go/host"
)

// FileName is the name of the configuration file of each scope.
const FileName = "config.toml"

// Dir is the config directory (prot/lip-userspace.7.scd, "Directories"): the
// config directory of the Environment of the host (host.Env().ConfigDir()),
// trimmed; "" when the host gives none.
func Dir() string {
	return strings.TrimSpace(host.Env().ConfigDir())
}
