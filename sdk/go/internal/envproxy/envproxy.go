// Package envproxy is the proxy rule of the environment variables (lip(1),
// ENVIRONMENT), shared by httpclient.EnvProxy and the default
// host.Environment.
package envproxy

import (
	"net"
	"net/url"
	"strings"

	"golang.org/x/net/idna"
)

// For is the proxy of a request to dest by the variables that lookupEnv
// reads; fallback (nil for direct) when they name no valid proxy.
func For(dest *url.URL, lookupEnv func(string) (string, bool),
	fallback func(*url.URL) (*url.URL, error)) (*url.URL, error) {
	return proxyFor(dest, lookupEnv, fallback)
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
