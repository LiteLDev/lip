//go:build !windows

package config

import (
	"errors"
	"testing"
)

func TestInMainlandChinaUnix(t *testing.T) {
	prevTzFile := readUnixTimezoneFile
	prevLocaltime := readUnixLocaltimeLink
	prevAppleLocale := readDarwinAppleLocale
	t.Cleanup(func() {
		readUnixTimezoneFile = prevTzFile
		readUnixLocaltimeLink = prevLocaltime
		readDarwinAppleLocale = prevAppleLocale
	})

	clearEnv := func(t *testing.T) {
		t.Helper()
		for _, k := range []string{"LC_ALL", "LC_MESSAGES", "LANG", "LANGUAGE", "TZ"} {
			t.Setenv(k, "")
		}
	}

	t.Run("AppleLocale CN without LANG (Finder launch)", func(t *testing.T) {
		clearEnv(t)
		readUnixTimezoneFile = func() (string, error) { return "", errors.New("missing") }
		readUnixLocaltimeLink = func() (string, error) { return "/var/db/timezone/zoneinfo/America/Los_Angeles", nil }
		readDarwinAppleLocale = func() string { return "zh_CN" }
		// The protocol reads no AppleLocale ...
		if InMainlandChina() {
			t.Fatal("InMainlandChina() read the AppleLocale")
		}
		// ... an application may add it.
		if !IsMainlandChina(SystemTimeZone(), append(SystemLocales(), AppleLocale())) {
			t.Fatal("expected true with AppleLocale=zh_CN")
		}
	})

	t.Run("Asia/Shanghai time zone with English locale", func(t *testing.T) {
		clearEnv(t)
		t.Setenv("LANG", "en_US.UTF-8")
		readUnixTimezoneFile = func() (string, error) { return "", errors.New("missing") }
		readUnixLocaltimeLink = func() (string, error) { return "/var/db/timezone/zoneinfo/Asia/Shanghai", nil }
		readDarwinAppleLocale = func() string { return "en_US" }
		if !InMainlandChina() {
			t.Fatal("expected InMainlandChina() == true for Asia/Shanghai")
		}
	})

	t.Run("TZ wins, /etc/timezone is trimmed", func(t *testing.T) {
		clearEnv(t)
		readUnixTimezoneFile = func() (string, error) { return "Asia/Shanghai\n", nil }
		readUnixLocaltimeLink = func() (string, error) { return "", errors.New("missing") }
		if got := SystemTimeZone(); got != "Asia/Shanghai" {
			t.Fatalf("SystemTimeZone() = %q", got)
		}
		t.Setenv("TZ", ":/usr/share/zoneinfo/Europe/Berlin")
		if got := SystemTimeZone(); got != "Europe/Berlin" {
			t.Fatalf("SystemTimeZone() = %q", got)
		}
	})

	t.Run("Taiwan time zone and zh_TW locale", func(t *testing.T) {
		clearEnv(t)
		t.Setenv("LANG", "zh_TW.UTF-8")
		readUnixTimezoneFile = func() (string, error) { return "", errors.New("missing") }
		readUnixLocaltimeLink = func() (string, error) { return "/var/db/timezone/zoneinfo/Asia/Taipei", nil }
		readDarwinAppleLocale = func() string { return "zh_TW" }
		if InMainlandChina() || IsMainlandChina(SystemTimeZone(), append(SystemLocales(), AppleLocale())) {
			t.Fatal("expected false for Taiwan")
		}
	})
}
