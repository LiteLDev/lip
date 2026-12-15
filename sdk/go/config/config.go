// Package config reads and writes the configuration of lip
// (protocol/config.toml.md): the user configuration, config.toml in the
// config directory (github_proxy, language, run_hooks), and the workspace
// configuration, .lip/config.toml in a workspace (restart). It also decides
// the GitHub proxy that the requests use: the configured one, or the
// automatic proxy when the user is in mainland China (protocol/config.toml.md,
// "Region"), and holds the GitHub proxy input rule of the launchers.
package config

import (
	"os"
	"path/filepath"
	"runtime"
)

// FileName is the name of the configuration file of each scope.
const FileName = "config.toml"

// Dir is the config directory (protocol/lip-userspace.md, "Directories"):
// %APPDATA%\lip on Windows, $XDG_CONFIG_HOME/lip elsewhere, where an
// XDG_CONFIG_HOME that is unset, empty or not an absolute path is
// $HOME/.config. It is "" when neither the variable nor the home directory
// is known.
func Dir() string {
	if runtime.GOOS == "windows" {
		if appData := os.Getenv("APPDATA"); appData != "" {
			return filepath.Join(appData, "lip")
		}
		if d, err := os.UserConfigDir(); err == nil && d != "" {
			return filepath.Join(d, "lip")
		}
		return ""
	}
	if xdg := os.Getenv("XDG_CONFIG_HOME"); xdg != "" && filepath.IsAbs(xdg) {
		return filepath.Join(xdg, "lip")
	}
	home, err := os.UserHomeDir()
	if err != nil || home == "" {
		return ""
	}
	return filepath.Join(home, ".config", "lip")
}
