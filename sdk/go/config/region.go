package config

import (
	"os"
	"strings"
)

// AutomaticGithubProxy is the automatic proxy (protocol/config.toml.md,
// "User configuration"): the proxy of the GitHub requests when github_proxy
// is not configured and the user is in mainland China.
const AutomaticGithubProxy = "https://gh-proxy.org/https://github.com"

// DefaultGithubProxy is AutomaticGithubProxy, under the name LeviLauncher
// gives it: the proxy its settings show and restore when none was saved.
const DefaultGithubProxy = AutomaticGithubProxy

// mainlandChinaTimeZones are the time zones of mainland China: the IANA ids
// and the Windows id "China Standard Time" (protocol/config.toml.md,
// "Region").
var mainlandChinaTimeZones = []string{
	"Asia/Shanghai", "Asia/Chongqing", "Asia/Chungking", "Asia/Harbin", "Asia/Urumqi", "PRC",
	"China Standard Time",
}

// IsMainlandChina is the rule of protocol/config.toml.md, "Region": the user
// is in mainland China when the time zone is one of mainland China
// (IsMainlandChinaTimeZone), or when one of the locales says so
// (LocaleSaysMainlandChina). Either is enough. lip, LeviLauncher and
// LeviLauncher for Android decide the same way.
//
// The arguments are compared as they are: a caller that reads them from a
// file or the registry trims them first (SystemTimeZone and SystemLocales
// do).
func IsMainlandChina(timeZone string, locales []string) bool {
	if IsMainlandChinaTimeZone(timeZone) {
		return true
	}
	for _, l := range locales {
		if LocaleSaysMainlandChina(l) {
			return true
		}
	}
	return false
}

// IsMainlandChinaTimeZone reports whether a time zone, by its IANA or
// Windows id, is one of mainland China: Asia/Shanghai, Asia/Chongqing,
// Asia/Chungking, Asia/Harbin, Asia/Urumqi, PRC or China Standard Time,
// compared ASCII case-insensitively.
func IsMainlandChinaTimeZone(timeZone string) bool {
	for _, z := range mainlandChinaTimeZones {
		if asciiEqualFold(timeZone, z) {
			return true
		}
	}
	return false
}

// LocaleSaysMainlandChina reports whether a locale says that the user is in
// mainland China (protocol/config.toml.md, "Region"): without what follows
// its first '.' or '@', one of its subtags (its parts between '-' and '_')
// after the first is CN, or it is the single subtag zh; compared ASCII
// case-insensitively. So "zh_CN.UTF-8", "en_CN", "zh-Hans-CN" and "zh" say
// so, and "zh-Hans", "zh_TW" and "en_US" do not.
func LocaleSaysMainlandChina(locale string) bool {
	subtags := subtagsOf(locale)
	if len(subtags) == 1 && asciiEqualFold(subtags[0], "zh") {
		return true
	}
	return hasRegionCN(subtags)
}

// IsMainlandChinaLocale reports whether a POSIX, BCP 47 or AppleLocale tag
// has the region CN: one of its subtags after the first is CN, compared
// ASCII case-insensitively, e.g. "zh_CN", "zh_CN.UTF-8", "en_CN",
// "zh-Hans-CN" or "zh_CN@calendar=chinese". Unlike LocaleSaysMainlandChina,
// the bare language "zh" does not have it.
func IsMainlandChinaLocale(locale string) bool {
	return hasRegionCN(subtagsOf(locale))
}

// subtagsOf splits a locale, without what follows its first '.' or '@', into
// its parts between '-' and '_', empty parts included.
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

// asciiEqualFold reports whether a and b are equal after A-Z is replaced by
// a-z in both.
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

// InMainlandChina reports whether the user of this process is in mainland
// China: IsMainlandChina of SystemTimeZone and SystemLocales.
func InMainlandChina() bool {
	return IsMainlandChina(SystemTimeZone(), SystemLocales())
}

// LocalesFromEnv returns the locales of protocol/config.toml.md, "Region",
// for systems other than Windows: each value of LC_ALL, LC_MESSAGES and LANG
// that is not empty, in that order, read with getenv (os.Getenv when nil).
// A daemon passes the environment of its client.
func LocalesFromEnv(getenv func(string) string) []string {
	if getenv == nil {
		getenv = os.Getenv
	}
	var out []string
	for _, key := range []string{"LC_ALL", "LC_MESSAGES", "LANG"} {
		if v := getenv(key); v != "" {
			out = append(out, v)
		}
	}
	return out
}

// zoneFromPath returns the IANA id of a zoneinfo path such as
// /var/db/timezone/zoneinfo/Asia/Shanghai, or the text itself.
func zoneFromPath(p string) string {
	p = strings.TrimSpace(p)
	if _, after, ok := strings.Cut(p, "zoneinfo/"); ok {
		return after
	}
	return p
}
