package modconfig

import (
	"errors"
	"io/fs"
	"os"
	"path/filepath"
	"sort"
	"strings"
)

const (
	formatJSON = "json"
	formatTOML = "toml"
)

var errOutside = errors.New("modconfig: path is not a file of the mod")

func formatOf(name string) string {
	switch {
	case strings.HasSuffix(name, ".json"):
		return formatJSON
	case strings.HasSuffix(name, ".toml"):
		return formatTOML
	}
	return ""
}

// Files lists the configuration files of modDirectory as '/'-separated
// relative paths.
func Files(modDirectory string) []string {
	files := []string{}
	root := filepath.Join(modDirectory, "config")
	_ = filepath.WalkDir(root, func(path string, d fs.DirEntry, err error) error {
		if err != nil {
			if path == root {
				return filepath.SkipDir
			}
			return nil
		}
		if d.Type()&fs.ModeSymlink != 0 {
			if d.IsDir() {
				return filepath.SkipDir
			}
			return nil
		}
		if d.Type().IsRegular() && formatOf(d.Name()) != "" {
			if rel, err := filepath.Rel(modDirectory, path); err == nil {
				files = append(files, filepath.ToSlash(rel))
			}
		}
		return nil
	})
	for _, name := range []string{"config.json", "config.toml"} {
		if info, err := os.Lstat(filepath.Join(modDirectory, name)); err == nil && info.Mode().IsRegular() {
			files = append(files, name)
		}
	}
	sort.Strings(files)
	return files
}

func isConfigFile(rel string) bool {
	if rel == "config.json" || rel == "config.toml" {
		return true
	}
	return strings.HasPrefix(rel, "config/") && formatOf(rel) != ""
}

func resolveFile(modDir, rel string) (string, error) {
	if !isConfigFile(rel) || strings.ContainsAny(rel, `\:`) {
		return "", errOutside
	}
	for _, part := range strings.Split(rel, "/") {
		if part == "" || part == "." || part == ".." {
			return "", errOutside
		}
	}
	path := filepath.Join(modDir, filepath.FromSlash(rel))
	real, err := filepath.EvalSymlinks(path)
	if err != nil {
		return "", err
	}
	base, err := filepath.EvalSymlinks(modDir)
	if err != nil {
		return "", err
	}
	if !within(base, real) {
		return "", errOutside
	}
	if filepath.Clean(real) != filepath.Join(base, filepath.FromSlash(rel)) {
		return "", errOutside
	}
	info, err := os.Lstat(real)
	if err != nil {
		return "", err
	}
	if !info.Mode().IsRegular() {
		return "", errOutside
	}
	return real, nil
}

func within(dir, path string) bool {
	rel, err := filepath.Rel(dir, path)
	if err != nil {
		return false
	}
	return rel != "." && rel != ".." && !strings.HasPrefix(rel, ".."+string(filepath.Separator)) &&
		!filepath.IsAbs(rel)
}
