//go:build !windows

package config

import (
	"errors"
	"testing"
)

func TestInMainlandChinaUnix(t *testing.T) {
	prevTzFile := readUnixTimezoneFile
	prevLocaltime := readUnixLocaltimeLink
	t.Cleanup(func() {
		readUnixTimezoneFile = prevTzFile
		readUnixLocaltimeLink = prevLocaltime
	})

	clearEnv := func(t *testing.T) {
		t.Helper()
		for _, k := range []string{"LC_ALL", "LC_MESSAGES", "LANG", "LANGUAGE", "TZ"} {
			t.Setenv(k, "")
		}
	}

	t.Run("no locale variables and a time zone elsewhere", func(t *testing.T) {
		clearEnv(t)
		readUnixTimezoneFile = func() (string, error) { return "", errors.New("missing") }
		readUnixLocaltimeLink = func() (string, error) { return "/var/db/timezone/zoneinfo/America/Los_Angeles", nil }
		// prot/config.toml.5.scd, "Region": only LC_ALL, LC_MESSAGES and LANG
		// are locales elsewhere than on Windows.
		if InMainlandChina() {
			t.Fatal("expected InMainlandChina() == false")
		}
	})

	t.Run("Asia/Shanghai time zone with English locale", func(t *testing.T) {
		clearEnv(t)
		t.Setenv("LANG", "en_US.UTF-8")
		readUnixTimezoneFile = func() (string, error) { return "", errors.New("missing") }
		readUnixLocaltimeLink = func() (string, error) { return "/var/db/timezone/zoneinfo/Asia/Shanghai", nil }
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
		if InMainlandChina() {
			t.Fatal("expected false for Taiwan")
		}
	})
}
