package httpclient

import (
	"net/http"
	"net/url"
	"testing"
)

func envOf(vars map[string]string) func(string) (string, bool) {
	return func(k string) (string, bool) {
		v, ok := vars[k]
		return v, ok
	}
}

func TestProxyFunc(t *testing.T) {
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
			got, err := proxyFor(dest, envOf(c.env), sys)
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

func TestProxyFuncInjectedEnv(t *testing.T) {
	f := ProxyFunc(envOf(map[string]string{"https_proxy": "http://s:1"}))
	req, _ := http.NewRequest(http.MethodGet, "https://a.example/", nil)
	got, err := f(req)
	if err != nil || got == nil || got.String() != "http://s:1" {
		t.Fatalf("ProxyFunc = %v, %v", got, err)
	}
}

func TestTransportUsesProxy(t *testing.T) {
	if tr, ok := Transport.(*http.Transport); !ok || tr.Proxy == nil {
		t.Fatal("Transport has no proxy function")
	}
	if Default.Transport != Transport {
		t.Fatal("Default does not use Transport")
	}
}

func TestParseWinINet(t *testing.T) {
	https, _ := url.Parse("https://a.example/")
	http_, _ := url.Parse("http://a.example/")
	local, _ := url.Parse("http://intranet/")
	corp, _ := url.Parse("https://x.corp.example/")
	cases := []struct {
		name             string
		enable           uint32
		server, override string
		dest             *url.URL
		want             string
	}{
		{"disabled", 0, "p:8080", "", https, ""},
		{"one for all", 1, "p:8080", "", https, "http://p:8080"},
		{"one for all, http", 1, "p:8080", "", http_, "http://p:8080"},
		{"per protocol https", 1, "http=h:1;https=s:2", "", https, "http://s:2"},
		{"per protocol http", 1, "http=h:1;https=s:2", "", http_, "http://h:1"},
		{"socks ignored", 1, "socks=k:1080", "", https, ""},
		{"<local>", 1, "p:8080", "<local>", local, ""},
		{"override pattern", 1, "p:8080", "*.corp.example;<local>", corp, ""},
		{"override other host", 1, "p:8080", "*.corp.example", https, "http://p:8080"},
	}
	for _, c := range cases {
		t.Run(c.name, func(t *testing.T) {
			got := parseWinINet(c.enable, c.server, c.override).proxy(c.dest)
			gotS := ""
			if got != nil {
				gotS = got.String()
			}
			if gotS != c.want {
				t.Fatalf("got %q, want %q", gotS, c.want)
			}
		})
	}
}

func TestParseScutil(t *testing.T) {
	const out = `<dictionary> {
  ExceptionsList : <array> {
    0 : *.local
    1 : 169.254/16
  }
  ExcludeSimpleHostnames : 1
  FTPPassive : 1
  HTTPEnable : 1
  HTTPPort : 8080
  HTTPProxy : 127.0.0.1
  HTTPSEnable : 0
  HTTPSPort : 8443
  HTTPSProxy : 127.0.0.2
  SOCKSEnable : 1
  SOCKSPort : 1080
  SOCKSProxy : 127.0.0.3
}
`
	s := parseScutil(out)
	cases := []struct{ dest, want string }{
		{"http://a.example/", "http://127.0.0.1:8080"},
		{"https://a.example/", "socks5://127.0.0.3:1080"},
		{"https://printer.local/", ""},
		{"http://169.254.1.2/", ""},
		{"http://intranet/", ""},
	}
	for _, c := range cases {
		dest, _ := url.Parse(c.dest)
		got := s.proxy(dest)
		gotS := ""
		if got != nil {
			gotS = got.String()
		}
		if gotS != c.want {
			t.Errorf("proxy of %s = %q, want %q", c.dest, gotS, c.want)
		}
	}
	if parseScutil("<dictionary> {\n  HTTPEnable : 0\n}\n") != nil {
		t.Error("no enabled proxy should be no settings")
	}
}
