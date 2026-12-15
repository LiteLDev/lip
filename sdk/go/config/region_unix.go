//go:build !windows

package config

import (
	"os"
	"strings"
)

// The sources of SystemTimeZone; replaced in tests.
var (
	readUnixTimezoneFile = func() (string, error) {
		b, err := os.ReadFile("/etc/timezone")
		return string(b), err
	}
	readUnixLocaltimeLink = func() (string, error) {
		return os.Readlink("/etc/localtime")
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

// SystemLocales are the locales of the user (prot/config.toml.5.scd,
// "Region"): on systems other than Windows, LocalesFromEnv of this process.
func SystemLocales() []string {
	return LocalesFromEnv(os.Getenv)
}
