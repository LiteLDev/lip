package config

import (
	"net/url"
	"testing"

	"github.com/LiteLDev/lip/sdk/go/internal/liperr"
)

func TestNormalizeGithubProxy(t *testing.T) {
	tests := []struct {
		name    string
		input   string
		want    string
		wantErr bool
	}{
		{name: "empty restores default", input: "  ", want: automaticProxy},
		{name: "https url", input: "https://github.bibk.top", want: "https://github.bibk.top"},
		{name: "white space trimmed", input: "  https://gh-proxy.org/  ", want: "https://gh-proxy.org"},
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
				if err == nil || liperr.CodeOf(err) != liperr.CodeInvalidGithubProxy {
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
		"socks5://127.0.0.1:1080":                 false,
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

func TestRewriteGithubURL(t *testing.T) {
	u, _ := url.Parse("https://github.com/a/b.git")
	if rw := RewriteGithubURL(automaticProxy, u); rw == nil || rw.String() != "https://gh-proxy.org/https://github.com/a/b.git" {
		t.Fatalf("RewriteGithubURL = %v", rw)
	}
	if rw := RewriteGithubURL("", u); rw != nil {
		t.Fatalf("RewriteGithubURL empty proxy = %v", rw)
	}
}
