package httpclient

import (
	"net"
	"net/http"
	"net/url"
	"os"
	"strings"

	"golang.org/x/net/idna"
)

// Proxy is the proxy of an HTTP(S) request, for http.Transport.Proxy: the
// one that the environment variables of this process name, as ProxyFunc
// reads them, and without them the proxy of the system. nil means direct.
func Proxy(req *http.Request) (*url.URL, error) {
	return proxyFor(req.URL, os.LookupEnv, systemProxy)
}

// ProxyFunc returns Proxy for the environment that lookupEnv reads
// (os.LookupEnv when nil), such as the environment of a daemon's client.
// The variables are read at every request:
//
//   - http_proxy when it is not empty; otherwise HTTP_PROXY, unless
//     GATEWAY_INTERFACE is set (to any value, even empty), as in a CGI
//     program, whose request may set HTTP_PROXY.
//   - https_proxy, all_proxy and no_proxy: the lowercase variable when it is
//     not empty, otherwise the uppercase one when it is not empty.
//
// A proxy value without "://" is an HTTP proxy ("http://" is prepended);
// one that is blank, is not an absolute URL with a host, or whose scheme is
// not http, https or socks* is ignored. Credentials are taken from the
// user information of the proxy URL.
//
// The environment is used only when at least one of the http, https and all
// proxies is valid; otherwise the proxy of the system is. A request to an
// https URL then goes through the https proxy, else the all proxy; any other
// request through the http proxy, else the all proxy; none of them, or a
// destination that no_proxy names, means direct.
//
// no_proxy is a list separated by ",", whose entries are trimmed and empty
// ones dropped. "*" names every host. Otherwise leading "*"s are removed;
// an entry starting with "." names the hosts that end with it and the host
// equal to it without the dot; another entry names the host equal to it and
// the hosts ending with "." and it. Hosts are compared ASCII
// case-insensitively in their IDNA (punycode) form; an IPv6 host has its
// brackets.
//
// The proxy of the system is, on Windows, the manual proxy of the user's
// Internet settings; on macOS, the HTTP, HTTPS and SOCKS proxies of the
// system's network settings (scutil --proxy); elsewhere, none. Automatic
// configuration (PAC, WPAD) is not used. It is read once per process.
func ProxyFunc(lookupEnv func(string) (string, bool)) func(*http.Request) (*url.URL, error) {
	if lookupEnv == nil {
		lookupEnv = os.LookupEnv
	}
	return func(req *http.Request) (*url.URL, error) {
		return proxyFor(req.URL, lookupEnv, systemProxy)
	}
}

// proxySettings are the proxies of the environment.
type proxySettings struct {
	fromEnvironment  bool
	http, https, all *url.URL
	bypass           []string
}

func proxyFor(dest *url.URL, lookupEnv func(string) (string, bool),
	system func(*url.URL) (*url.URL, error)) (*url.URL, error) {
	s := readProxySettings(lookupEnv)
	if !s.fromEnvironment {
		if system == nil {
			return nil, nil
		}
		return system(dest)
	}
	if bypassed(idnHost(dest), s.bypass) {
		return nil, nil
	}
	var p *url.URL
	if dest.Scheme == "https" {
		p = s.https
	} else {
		p = s.http
	}
	if p == nil {
		p = s.all
	}
	return p, nil
}

func readProxySettings(lookupEnv func(string) (string, bool)) proxySettings {
	get := func(name string) string {
		v, _ := lookupEnv(name)
		return v
	}
	variable := func(name string) string {
		if v := get(name); v != "" {
			return v
		}
		return get(strings.ToUpper(name))
	}
	http := get("http_proxy")
	if http == "" {
		if _, cgi := lookupEnv("GATEWAY_INTERFACE"); !cgi {
			http = get("HTTP_PROXY")
		}
	}
	s := proxySettings{
		http:  parseProxy(http),
		https: parseProxy(variable("https_proxy")),
		all:   parseProxy(variable("all_proxy")),
	}
	s.fromEnvironment = s.http != nil || s.https != nil || s.all != nil
	for _, e := range strings.Split(variable("no_proxy"), ",") {
		if e = strings.TrimSpace(e); e != "" {
			s.bypass = append(s.bypass, e)
		}
	}
	return s
}

// parseProxy is a proxy URL as an environment variable gives it, nil when it
// is not one.
func parseProxy(value string) *url.URL {
	if strings.TrimSpace(value) == "" {
		return nil
	}
	if !strings.Contains(value, "://") {
		value = "http://" + value
	}
	u, err := url.Parse(value)
	if err != nil || u.Host == "" {
		return nil
	}
	if u.Scheme != "http" && u.Scheme != "https" && !strings.HasPrefix(u.Scheme, "socks") {
		return nil
	}
	return u
}

// bypassed reports whether no_proxy entries name host.
func bypassed(host string, entries []string) bool {
	for _, entry := range entries {
		if entry == "*" {
			return true
		}
		domain := strings.TrimLeft(entry, "*")
		if strings.HasPrefix(domain, ".") {
			if hasSuffixFold(host, domain) || strings.EqualFold(host, domain[1:]) {
				return true
			}
		} else if strings.EqualFold(host, domain) || hasSuffixFold(host, "."+domain) {
			return true
		}
	}
	return false
}

func hasSuffixFold(s, suffix string) bool {
	return len(s) >= len(suffix) && strings.EqualFold(s[len(s)-len(suffix):], suffix)
}

// idnHost is the host of u in its IDNA ASCII form, an IPv6 address in
// brackets.
func idnHost(u *url.URL) string {
	h := u.Hostname()
	if ip := net.ParseIP(h); ip != nil {
		if strings.Contains(h, ":") {
			return "[" + h + "]"
		}
		return h
	}
	if a, err := idna.Lookup.ToASCII(h); err == nil {
		return a
	}
	return h
}
