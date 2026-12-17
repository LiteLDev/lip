// Package modpack plans and exports modpack archives (prot/lip-sdk.3.scd,
// "modpack"; prot/lip-pkg.1.scd, "lip pkg export").
package modpack

import (
	"io/fs"
	"os"
	"path/filepath"
	"sort"
	"strings"
)

var configExtensions = []string{".json", ".toml"}

func modConfigFiles(modDir string) []string {
	var files []string
	configDir := filepath.Join(modDir, "config")
	_ = filepath.WalkDir(configDir, func(p string, d fs.DirEntry, err error) error {
		if err != nil {
			if p == configDir {
				return filepath.SkipDir
			}
			return nil
		}
		if d.Type().IsRegular() && isConfigName(d.Name()) {
			if rel, err := filepath.Rel(modDir, p); err == nil {
				files = append(files, filepath.ToSlash(rel))
			}
		}
		return nil
	})
	sort.Strings(files)
	for _, name := range []string{"config.json", "config.toml"} {
		if info, err := os.Stat(filepath.Join(modDir, name)); err == nil && info.Mode().IsRegular() {
			files = append(files, name)
		}
	}
	return files
}

func isConfigPath(rel string) bool {
	segments := strings.Split(rel, "/")
	if len(segments) < 3 || !strings.EqualFold(segments[0], "mods") {
		return false
	}
	switch {
	case len(segments) == 3:
		return strings.EqualFold(segments[2], "config.json") || strings.EqualFold(segments[2], "config.toml")
	default:
		return strings.EqualFold(segments[2], "config") && isConfigName(segments[len(segments)-1])
	}
}

func isConfigName(name string) bool {
	ext := strings.ToLower(filepath.Ext(name))
	for _, e := range configExtensions {
		if ext == e {
			return true
		}
	}
	return false
}
