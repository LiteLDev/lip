package config

import (
	"strings"

	"golang.org/x/sys/windows"
	winreg "golang.org/x/sys/windows/registry"
)

// SystemTimeZone is the Windows id of the time zone of the system, such as
// "China Standard Time"; "" when it cannot be read.
func SystemTimeZone() string {
	k, err := winreg.OpenKey(winreg.LOCAL_MACHINE, `SYSTEM\CurrentControlSet\Control\TimeZoneInformation`, winreg.QUERY_VALUE)
	if err != nil {
		return ""
	}
	defer k.Close()
	for _, field := range []string{"TimeZoneKeyName", "StandardName"} {
		if val, _, err := k.GetStringValue(field); err == nil && strings.TrimSpace(val) != "" {
			return strings.TrimSpace(val)
		}
	}
	return ""
}

// SystemLocales are the locales of the user (protocol/config.toml.md,
// "Region"): on Windows, the name of the display language (the first
// preferred UI language) and that of the format locale (Control
// Panel\International LocaleName), each when it can be read.
func SystemLocales() []string {
	var out []string
	if langs, err := windows.GetUserPreferredUILanguages(windows.MUI_LANGUAGE_NAME); err == nil && len(langs) > 0 {
		if l := strings.TrimSpace(langs[0]); l != "" {
			out = append(out, l)
		}
	}
	if k, err := winreg.OpenKey(winreg.CURRENT_USER, `Control Panel\International`, winreg.QUERY_VALUE); err == nil {
		if val, _, err := k.GetStringValue("LocaleName"); err == nil && strings.TrimSpace(val) != "" {
			out = append(out, strings.TrimSpace(val))
		}
		k.Close()
	}
	return out
}

// AppleLocale is "" on Windows.
func AppleLocale() string { return "" }
