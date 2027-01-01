package config

import "testing"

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
		{"not ASCII", "", []string{"zh_C\u212a"}, false},
		{"CN as the first subtag is a language", "", []string{"CN"}, false},
		{"empty first subtag", "", []string{"_CN"}, true},
		{"zh with an empty subtag", "", []string{"zh_"}, false},
		{"white space is not trimmed", " Asia/Shanghai", []string{"zh "}, false},
	} {
		if got := IsMainlandChina(tc.tz, tc.locales); got != tc.want {
			t.Errorf("%s: IsMainlandChina(%q, %q) = %v, want %v", tc.name, tc.tz, tc.locales, got, tc.want)
		}
	}
}
