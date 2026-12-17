package config

import (
	"testing"

	lip "github.com/LiteLDev/lip/sdk/go"
)

func TestEffectiveGithubProxy(t *testing.T) {
	for _, tc := range []struct {
		name       string
		value      string
		configured bool
		china      bool
		want       string
	}{
		{"configured wins outside China", "https://proxy.example", true, false, "https://proxy.example"},
		{"configured wins in China", "https://proxy.example", true, true, "https://proxy.example"},
		{"configured empty is direct, even in China", "", true, true, ""},
		{"not configured in China is the automatic proxy", "", false, true, automaticProxy},
		{"not configured outside China is direct", "", false, false, ""},
	} {
		v := tc.value
		if got := EffectiveGithubProxy(&v, tc.configured, tc.china); got != tc.want {
			t.Errorf("%s: got %q, want %q", tc.name, got, tc.want)
		}
	}
}

func TestNormalizeGithubProxy(t *testing.T) {
	tests := []struct {
		name    string
		input   string
		want    string
		wantErr bool
	}{
		{name: "empty restores default", input: "  ", want: automaticProxy},
		{name: "https url", input: "https://github.bibk.top", want: "https://github.bibk.top"},
		{name: "trailing slashes trimmed", input: "https://example.com/proxy///", want: "https://example.com/proxy"},
		{name: "http url allowed", input: "http://127.0.0.1:8080", want: "http://127.0.0.1:8080"},
		{name: "missing scheme", input: "github.bibk.top", wantErr: true},
		{name: "unsupported scheme", input: "ftp://example.com", wantErr: true},
		{name: "missing host", input: "https://", wantErr: true},
		{name: "bare proxy kept", input: "https://gh-proxy.org", want: "https://gh-proxy.org"},
		{name: "trailing slash dropped", input: "https://v4.gh-proxy.org/", want: "https://v4.gh-proxy.org"},
		{name: "complete gh-proxy kept", input: "https://hk.gh-proxy.org/https://github.com/", want: "https://hk.gh-proxy.org/https://github.com"},
	}
	for _, tt := range tests {
		t.Run(tt.name, func(t *testing.T) {
			got, err := NormalizeGithubProxy(tt.input)
			if tt.wantErr {
				if err == nil || lip.CodeOf(err) != lip.CodeInvalidGithubProxy {
					t.Fatalf("NormalizeGithubProxy(%q) = %q, %v; want ERR_PKG_INVALID_GITHUB_PROXY", tt.input, got, err)
				}
				return
			}
			if err != nil || got != tt.want {
				t.Fatalf("NormalizeGithubProxy(%q) = %q, %v; want %q", tt.input, got, err, tt.want)
			}
		})
	}
}

func TestIsValidGithubProxy(t *testing.T) {
	for value, want := range map[string]bool{
		"":                     true,
		"https://example.com/": true,
		"https://gh-proxy.org/https://github.com": true,
		"socks5://127.0.0.1:1080":                 true,
		"example.com":                             false,
		"/home/user/proxy":                        false,
		`C:\proxy`:                                false,
		"https://exa mple.com":                    false,
		" https://example.com":                    false,
	} {
		if got := IsValidGithubProxy(value); got != want {
			t.Errorf("IsValidGithubProxy(%q) = %v, want %v", value, got, want)
		}
	}
}

func TestDescribeGithubProxy(t *testing.T) {
	for _, tc := range []struct {
		value      string
		configured bool
		want       string
	}{
		{"", false, "(not configured)"},
		{"", true, "(empty: GitHub is reached directly)"},
		{"https://user:token@proxy.example/secret?k=v", true, "https://proxy.example/..."},
		{"not a url", true, "(a value that is not an absolute URL)"},
	} {
		v := tc.value
		if got := DescribeGithubProxy(&v, tc.configured); got != tc.want {
			t.Errorf("DescribeGithubProxy(%q, %v) = %q, want %q", tc.value, tc.configured, got, tc.want)
		}
	}
}
