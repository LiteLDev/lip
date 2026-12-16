package httpclient

import (
	"net/http"
	"net/url"
	"testing"

	"github.com/LiteLDev/lip/sdk/go/host"
	"github.com/LiteLDev/lip/sdk/go/internal/hosttest"
)

func envOf(vars map[string]string) func(string) (string, bool) {
	return func(k string) (string, bool) {
		v, ok := vars[k]
		return v, ok
	}
}

func TestEnvProxy(t *testing.T) {
	const system = "http://system.example:1"
	cases := []struct {
		name string
		env  map[string]string
		dest string
		want string // "" is direct
	}{
		{"no variables: the system proxy", nil, "https://a.example/", system},
		{"http_proxy for http", map[string]string{"http_proxy": "p:8080"}, "http://a.example/", "http://p:8080"},
		{"http_proxy not for https", map[string]string{"http_proxy": "p:8080"}, "https://a.example/", ""},
		{"HTTP_PROXY when http_proxy is unset", map[string]string{"HTTP_PROXY": "http://up:1"}, "http://a/", "http://up:1"},
		{"HTTP_PROXY when http_proxy is empty", map[string]string{"http_proxy": "", "HTTP_PROXY": "http://up:1"}, "http://a/", "http://up:1"},
		{"lowercase http_proxy wins", map[string]string{"http_proxy": "http://low:1", "HTTP_PROXY": "http://up:1"}, "http://a/", "http://low:1"},
		{"HTTP_PROXY ignored under CGI", map[string]string{"HTTP_PROXY": "http://up:1", "GATEWAY_INTERFACE": "CGI/1.1"}, "http://a/", system},
		{"HTTP_PROXY ignored under CGI, even empty", map[string]string{"HTTP_PROXY": "http://up:1", "GATEWAY_INTERFACE": ""}, "http://a/", system},
		{"http_proxy used under CGI", map[string]string{"http_proxy": "http://low:1", "GATEWAY_INTERFACE": "CGI/1.1"}, "http://a/", "http://low:1"},
		{"REQUEST_METHOD not consulted", map[string]string{"HTTP_PROXY": "http://up:1", "REQUEST_METHOD": "GET"}, "http://a/", "http://up:1"},
		{"https_proxy for https", map[string]string{"https_proxy": "https://s:443"}, "https://a/", "https://s:443"},
		{"HTTPS_PROXY", map[string]string{"HTTPS_PROXY": "http://s:1"}, "https://a/", "http://s:1"},
		{"https_proxy over HTTPS_PROXY", map[string]string{"https_proxy": "http://low:1", "HTTPS_PROXY": "http://up:1"}, "https://a/", "http://low:1"},
		{"empty https_proxy falls to HTTPS_PROXY", map[string]string{"https_proxy": "", "HTTPS_PROXY": "http://up:1"}, "https://a/", "http://up:1"},
		{"blank https_proxy is not HTTPS_PROXY", map[string]string{"https_proxy": " ", "HTTPS_PROXY": "http://up:1"}, "https://a/", system},
		{"all_proxy for https", map[string]string{"all_proxy": "socks5://s:1080"}, "https://a/", "socks5://s:1080"},
		{"ALL_PROXY for http", map[string]string{"ALL_PROXY": "socks5h://s:1080"}, "http://a/", "socks5h://s:1080"},
		{"https_proxy before all_proxy", map[string]string{"https_proxy": "http://s:1", "all_proxy": "http://all:1"}, "https://a/", "http://s:1"},
		{"http_proxy before all_proxy", map[string]string{"http_proxy": "http://h:1", "all_proxy": "http://all:1"}, "http://a/", "http://h:1"},
		{"all_proxy when only http_proxy for https", map[string]string{"http_proxy": "http://h:1", "all_proxy": "http://all:1"}, "https://a/", "http://all:1"},
		{"unsupported scheme ignored", map[string]string{"https_proxy": "ftp://f:21"}, "https://a/", system},
		{"unsupported scheme, another valid", map[string]string{"https_proxy": "ftp://f:21", "http_proxy": "h:1"}, "https://a/", ""},
		{"socks4 accepted", map[string]string{"all_proxy": "socks4://s:1080"}, "https://a/", "socks4://s:1080"},
		{"invalid URL ignored", map[string]string{"https_proxy": "http://"}, "https://a/", system},
		{"credentials kept", map[string]string{"https_proxy": "http://u:p%40ss@s:1"}, "https://a/", "http://u:p%40ss@s:1"},
		{"no_proxy *", map[string]string{"https_proxy": "http://s:1", "no_proxy": "*"}, "https://a.example/", ""},
		{"no_proxy domain matches host", map[string]string{"https_proxy": "http://s:1", "no_proxy": "example.com"}, "https://example.com/", ""},
		{"no_proxy domain matches subdomain", map[string]string{"https_proxy": "http://s:1", "no_proxy": "example.com"}, "https://a.example.com/", ""},
		{"no_proxy domain not a suffix of a label", map[string]string{"https_proxy": "http://s:1", "no_proxy": "example.com"}, "https://badexample.com/", "http://s:1"},
		{"no_proxy .domain matches subdomain", map[string]string{"https_proxy": "http://s:1", "no_proxy": ".example.com"}, "https://a.example.com/", ""},
		{"no_proxy .domain matches the domain", map[string]string{"https_proxy": "http://s:1", "no_proxy": ".example.com"}, "https://example.com/", ""},
		{"no_proxy *.domain", map[string]string{"https_proxy": "http://s:1", "no_proxy": "*.example.com"}, "https://example.com/", ""},
		{"no_proxy list trimmed, case-insensitive", map[string]string{"https_proxy": "http://s:1", "no_proxy": " other.org , ,EXAMPLE.com "}, "https://Example.COM/", ""},
		{"NO_PROXY", map[string]string{"https_proxy": "http://s:1", "NO_PROXY": "example.com"}, "https://example.com/", ""},
		{"no_proxy over NO_PROXY", map[string]string{"https_proxy": "http://s:1", "no_proxy": "other.org", "NO_PROXY": "example.com"}, "https://example.com/", "http://s:1"},
		{"no_proxy ignores the port", map[string]string{"https_proxy": "http://s:1", "no_proxy": "example.com"}, "https://example.com:8443/", ""},
		{"no_proxy IDN host in punycode", map[string]string{"https_proxy": "http://s:1", "no_proxy": "xn--bcher-kva.example"}, "https://bücher.example/", ""},
		{"no_proxy IPv6 with brackets", map[string]string{"http_proxy": "http://s:1", "no_proxy": "[::1]"}, "http://[::1]:80/", ""},
		{"no_proxy IPv6 without brackets does not match", map[string]string{"http_proxy": "http://s:1", "no_proxy": "::1"}, "http://[::1]:80/", "http://s:1"},
		{"no_proxy alone is not a proxy", map[string]string{"no_proxy": "*"}, "https://a/", system},
		{"localhost is not bypassed implicitly", map[string]string{"http_proxy": "http://s:1"}, "http://localhost/", "http://s:1"},
	}
	sys := func(*url.URL) (*url.URL, error) { return url.Parse(system) }
	for _, c := range cases {
		t.Run(c.name, func(t *testing.T) {
			dest, err := url.Parse(c.dest)
			if err != nil {
				t.Fatal(err)
			}
			got, err := EnvProxy(envOf(c.env), sys)(dest)
			if err != nil {
				t.Fatal(err)
			}
			gotS := ""
			if got != nil {
				gotS = got.String()
			}
			if gotS != c.want {
				t.Fatalf("proxy of %s = %q, want %q", c.dest, gotS, c.want)
			}
		})
	}
}

func TestEnvProxyWithoutFallbackIsDirect(t *testing.T) {
	dest, _ := url.Parse("https://a.example/")
	got, err := EnvProxy(envOf(nil), nil)(dest)
	if err != nil || got != nil {
		t.Fatalf("EnvProxy = %v, %v; want direct", got, err)
	}
}

func TestEnvProxyReadsHostEnvironment(t *testing.T) {
	hosttest.Set(t, &hosttest.Env{Vars: map[string]string{"https_proxy": "http://s:1"}})
	dest, _ := url.Parse("https://a.example/")
	got, err := EnvProxy(nil, nil)(dest)
	if err != nil || got == nil || got.String() != "http://s:1" {
		t.Fatalf("EnvProxy = %v, %v", got, err)
	}
}

func TestProxyIsTheEnvironments(t *testing.T) {
	for _, v := range []string{"http_proxy", "HTTP_PROXY", "https_proxy", "HTTPS_PROXY", "all_proxy", "ALL_PROXY"} {
		t.Setenv(v, "")
	}
	req, _ := http.NewRequest(http.MethodGet, "https://a.example/", nil)
	if got, err := Proxy(req); err != nil || got != nil {
		t.Fatalf("Proxy without an Environment nor variables = %v, %v; want direct", got, err)
	}
	// The default Environment follows the variables of the process.
	t.Setenv("HTTPS_PROXY", "http://env:1")
	if got, err := Proxy(req); err != nil || got == nil || got.String() != "http://env:1" {
		t.Fatalf("Proxy with HTTPS_PROXY = %v, %v", got, err)
	}
	hosttest.Set(t, &hosttest.Env{Proxy: func(*url.URL) (*url.URL, error) { return url.Parse("http://p:1") }})
	if got, err := Proxy(req); err != nil || got == nil || got.String() != "http://p:1" {
		t.Fatalf("Proxy = %v, %v", got, err)
	}
}

type recordingTransport struct{ ua string }

func (r *recordingTransport) RoundTrip(req *http.Request) (*http.Response, error) {
	r.ua = req.Header.Get("User-Agent")
	return &http.Response{StatusCode: 204, Body: http.NoBody, Request: req}, nil
}

func TestTransportIsTheEnvironments(t *testing.T) {
	rt := &recordingTransport{}
	hosttest.Set(t, &hosttest.Env{RoundTripper: rt, Agent: "LeviLauncher/1"})
	req, _ := http.NewRequest(http.MethodGet, "https://a.example/", nil)
	resp, err := Default.Do(req)
	if err != nil {
		t.Fatal(err)
	}
	resp.Body.Close()
	if resp.StatusCode != 204 || rt.ua != "LeviLauncher/1" {
		t.Fatalf("status %d, User-Agent %q", resp.StatusCode, rt.ua)
	}
	hosttest.Set(t, &hosttest.Env{RoundTripper: rt})
	if resp, err = Default.Do(req); err != nil {
		t.Fatal(err)
	}
	resp.Body.Close()
	if rt.ua != host.DefaultUserAgent {
		t.Fatalf("User-Agent without one of the Environment %q", rt.ua)
	}
}
