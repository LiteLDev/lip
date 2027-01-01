package config

import "strings"

var mainlandChinaTimeZones = []string{
	"Asia/Shanghai", "Asia/Chongqing", "Asia/Chungking", "Asia/Harbin", "Asia/Urumqi", "PRC",
	"China Standard Time",
}

// IsMainlandChina reports whether timeZone and locales indicate mainland China
// (protocol/config.toml.5.scd, "Region").
func IsMainlandChina(timeZone string, locales []string) bool {
	if isMainlandChinaTimeZone(timeZone) {
		return true
	}
	for _, l := range locales {
		if localeSaysMainlandChina(l) {
			return true
		}
	}
	return false
}

func isMainlandChinaTimeZone(timeZone string) bool {
	for _, z := range mainlandChinaTimeZones {
		if asciiEqualFold(timeZone, z) {
			return true
		}
	}
	return false
}

func localeSaysMainlandChina(locale string) bool {
	subtags := subtagsOf(locale)
	if len(subtags) == 1 && asciiEqualFold(subtags[0], "zh") {
		return true
	}
	return hasRegionCN(subtags)
}

func subtagsOf(locale string) []string {
	if i := strings.IndexAny(locale, ".@"); i >= 0 {
		locale = locale[:i]
	}
	return strings.Split(strings.ReplaceAll(locale, "_", "-"), "-")
}

func hasRegionCN(subtags []string) bool {
	for _, s := range subtags[min(1, len(subtags)):] {
		if asciiEqualFold(s, "CN") {
			return true
		}
	}
	return false
}

func asciiEqualFold(a, b string) bool {
	if len(a) != len(b) {
		return false
	}
	for i := 0; i < len(a); i++ {
		if lowerASCII(a[i]) != lowerASCII(b[i]) {
			return false
		}
	}
	return true
}

func lowerASCII(c byte) byte {
	if 'A' <= c && c <= 'Z' {
		return c + ('a' - 'A')
	}
	return c
}
