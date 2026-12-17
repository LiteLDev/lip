package config

import (
	"reflect"
	"testing"

	"github.com/LiteLDev/lip/sdk/go/internal/hosttest"
)

func TestIsMainlandChina(t *testing.T) {
	for _, tc := range []struct {
		name    string
		tz      string
		locales []string
		want    bool
	}{
		{"Shanghai, English", "Asia/Shanghai", []string{"en_US.UTF-8"}, true},
		{"Urumqi", "Asia/Urumqi", nil, true},
		{"Chungking", "asia/chungking", nil, true},
		{"Harbin", "Asia/Harbin", nil, true},
		{"Chongqing", "Asia/Chongqing", nil, true},
		{"PRC", "PRC", nil, true},
		{"Windows id, any case", "china standard time", nil, true},
		// Windows: the time zone alone is enough (OR, not AND).
		{"Windows China time, English UI", "China Standard Time", []string{"en-US", "en-US"}, true},
		{"Windows US time, zh-CN format", "Pacific Standard Time", []string{"en-US", "zh-CN"}, true},
		{"Windows US time, zh-CN UI", "Pacific Standard Time", []string{"zh-CN"}, true},
		{"region CN, any language", "America/New_York", []string{"en_CN"}, true},
		{"script and region", "", []string{"zh-Hans-CN"}, true},
		{"bare zh", "Europe/Berlin", []string{"zh"}, true},
		{"bare zh with encoding", "", []string{"zh.UTF-8"}, true},
		{"bare zh with modifier", "", []string{"ZH@euro"}, true},
		{"modifier before the encoding", "", []string{"zh@a.b"}, true},
		{"Taiwan", "Asia/Taipei", []string{"zh_TW.UTF-8", "zh-Hant-TW"}, false},
		{"Hong Kong", "Asia/Hong_Kong", []string{"zh_HK"}, false},
		{"zh-Hans without region", "Asia/Singapore", []string{"zh-Hans"}, false},
		{"Singapore Chinese", "Asia/Singapore", []string{"zh_SG"}, false},
		{"Taipei Standard Time", "Taipei Standard Time", []string{"zh-TW"}, false},
		{"nothing", "", nil, false},
		{"zone substring is not a zone", "Asia/Shanghai2", nil, false},
		// The comparison is ASCII case-insensitive only: U+212A KELVIN SIGN
		// folds to 'k' under Unicode rules, which the protocol does not use.
		{"not ASCII", "", []string{"zh_C\u212a"}, false},
		{"CN as the first subtag is a language", "", []string{"CN"}, false},
		{"empty first subtag", "", []string{"_CN"}, true},
		{"zh with an empty subtag", "", []string{"zh_"}, false},
		// Values are compared as given; the system readers trim them.
		{"white space is not trimmed", " Asia/Shanghai", []string{"zh "}, false},
	} {
		if got := IsMainlandChina(tc.tz, tc.locales); got != tc.want {
			t.Errorf("%s: IsMainlandChina(%q, %q) = %v, want %v", tc.name, tc.tz, tc.locales, got, tc.want)
		}
	}
}

func TestIsMainlandChinaLocale(t *testing.T) {
	cases := map[string]bool{
		"zh_CN":                  true,
		"zh_CN.UTF-8":            true,
		"en_CN":                  true,
		"zh-Hans-CN":             true,
		"zh_CN@calendar=chinese": true,
		"zh-cn":                  true,
		"":                       false,
		"zh":                     false,
		"zh_HK":                  false,
		"zh-Hant-TW":             false,
		"zh_US":                  false,
		"en_US":                  false,
		"en_US.UTF-8":            false,
	}
	for locale, want := range cases {
		if got := IsMainlandChinaLocale(locale); got != want {
			t.Errorf("IsMainlandChinaLocale(%q) = %v, want %v", locale, got, want)
		}
		// LocaleSaysMainlandChina adds the bare language zh.
		if got := LocaleSaysMainlandChina(locale); got != (want || locale == "zh") {
			t.Errorf("LocaleSaysMainlandChina(%q) = %v", locale, got)
		}
	}
}

func TestLocalesFromEnv(t *testing.T) {
	env := map[string]string{"LC_ALL": "", "LC_MESSAGES": "zh_CN.UTF-8", "LANG": "en_US.UTF-8", "LANGUAGE": "zh"}
	got := LocalesFromEnv(func(k string) string { return env[k] })
	if want := []string{"zh_CN.UTF-8", "en_US.UTF-8"}; !reflect.DeepEqual(got, want) {
		t.Fatalf("LocalesFromEnv = %q, want %q", got, want)
	}
}

func TestInMainlandChinaIsTheHosts(t *testing.T) {
	if InMainlandChina() {
		t.Fatal("InMainlandChina without a host")
	}
	hosttest.Set(t, &hosttest.Env{Zone: "Asia/Shanghai"})
	if !InMainlandChina() {
		t.Fatal("InMainlandChina ignores the time zone of the host")
	}
	hosttest.Set(t, &hosttest.Env{Zone: "Europe/Berlin", LocaleList: []string{"en_US", "zh_CN.UTF-8"}})
	if !InMainlandChina() {
		t.Fatal("InMainlandChina ignores the locales of the host")
	}
	hosttest.Set(t, &hosttest.Env{Vars: map[string]string{"LANG": "zh_CN"}})
	if got := LocalesFromEnv(nil); !reflect.DeepEqual(got, []string{"zh_CN"}) {
		t.Fatalf("LocalesFromEnv(nil) = %q", got)
	}
}
