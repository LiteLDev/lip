//go:build !windows

package config

import (
	"os"
	"os/exec"
	"runtime"
	"strings"
)

// The sources of SystemTimeZone and AppleLocale; replaced in tests.
var (
	readUnixTimezoneFile = func() (string, error) {
		b, err := os.ReadFile("/etc/timezone")
		return string(b), err
	}
	readUnixLocaltimeLink = func() (string, error) {
		return os.Readlink("/etc/localtime")
	}
	readDarwinAppleLocale = func() string {
		if runtime.GOOS != "darwin" {
			return ""
		}
		out, err := exec.Command("/usr/bin/defaults", "read", "-g", "AppleLocale").Output()
		if err != nil {
			return ""
		}
		return strings.TrimSpace(string(out))
	}
)

// SystemTimeZone is the IANA id of the time zone of the system: $TZ, else
// /etc/timezone, else the target of /etc/localtime; "" when none says.
func SystemTimeZone() string {
	if tz := strings.TrimPrefix(strings.TrimSpace(os.Getenv("TZ")), ":"); tz != "" {
		return zoneFromPath(tz)
	}
	if s, err := readUnixTimezoneFile(); err == nil && strings.TrimSpace(s) != "" {
		return strings.TrimSpace(s)
	}
	if p, err := readUnixLocaltimeLink(); err == nil {
		return zoneFromPath(p)
	}
	return ""
}

// SystemLocales are the locales of the user (protocol/config.toml.md,
// "Region"): on systems other than Windows, LocalesFromEnv of this process.
func SystemLocales() []string {
	return LocalesFromEnv(os.Getenv)
}

// AppleLocale is the AppleLocale of the user on macOS (such as "zh_CN"), ""
// elsewhere or when it cannot be read. protocol/config.toml.md, "Region"
// does not read it; an application started from the Finder, which has no
// LANG, may add it to SystemLocales, as LeviLauncher does.
func AppleLocale() string {
	return readDarwinAppleLocale()
}
