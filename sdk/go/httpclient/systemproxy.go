package httpclient

import (
	"net"
	"net/netip"
	"net/url"
	"strconv"
	"strings"
	"sync"
)

// systemSettings is the manual proxy configuration of the system.
type systemSettings struct {
	http, https, socks *url.URL
	// bypass are host patterns ("*" any characters, compared ASCII
	// case-insensitively) and, on macOS, address prefixes such as
	// "169.254/16".
	bypass []string
	// simple bypasses the hosts without a dot (Windows "<local>", macOS
	// ExcludeSimpleHostnames).
	simple bool
}

func (s *systemSettings) proxy(dest *url.URL) *url.URL {
	if s == nil {
		return nil
	}
	host := idnHost(dest)
	if s.simple && !strings.Contains(host, ".") && !strings.Contains(host, ":") {
		return nil
	}
	for _, p := range s.bypass {
		if systemBypassMatch(p, host) {
			return nil
		}
	}
	p := s.http
	if dest.Scheme == "https" {
		p = s.https
	}
	if p == nil {
		p = s.socks
	}
	return p
}

// cachedSystemProxy returns a system proxy function that reads the settings
// with read once, at its first use.
func cachedSystemProxy(read func() *systemSettings) func(*url.URL) (*url.URL, error) {
	settings := sync.OnceValue(read)
	return func(dest *url.URL) (*url.URL, error) {
		return settings().proxy(dest), nil
	}
}

func systemBypassMatch(pattern, host string) bool {
	pattern = strings.TrimSpace(pattern)
	if pattern == "" {
		return false
	}
	if prefix, ok := parseAddressPrefix(pattern); ok {
		addr, err := netip.ParseAddr(strings.Trim(host, "[]"))
		return err == nil && prefix.Contains(addr.Unmap())
	}
	return globFold(strings.ToLower(pattern), strings.ToLower(host))
}

// parseAddressPrefix reads "a.b/n" (missing octets are 0) or "addr/n".
func parseAddressPrefix(s string) (netip.Prefix, bool) {
	addr, bits, ok := strings.Cut(s, "/")
	if !ok {
		return netip.Prefix{}, false
	}
	n, err := strconv.Atoi(bits)
	if err != nil {
		return netip.Prefix{}, false
	}
	if !strings.Contains(addr, ":") {
		parts := strings.Split(addr, ".")
		for len(parts) < 4 {
			parts = append(parts, "0")
		}
		addr = strings.Join(parts, ".")
	}
	a, err := netip.ParseAddr(addr)
	if err != nil {
		return netip.Prefix{}, false
	}
	p, err := a.Prefix(n)
	return p, err == nil
}

// globFold matches s against pattern, where "*" is any characters.
func globFold(pattern, s string) bool {
	star, next := -1, 0
	i, j := 0, 0
	for j < len(s) {
		switch {
		case i < len(pattern) && pattern[i] == '*':
			star, next = i, j
			i++
		case i < len(pattern) && pattern[i] == s[j]:
			i++
			j++
		case star >= 0:
			i = star + 1
			next++
			j = next
		default:
			return false
		}
	}
	for i < len(pattern) && pattern[i] == '*' {
		i++
	}
	return i == len(pattern)
}

// systemProxyURL is a proxy URL of the system settings: host[:port], or a
// URL; scheme is used when it has none.
func systemProxyURL(scheme, value string) *url.URL {
	value = strings.TrimSpace(value)
	if value == "" {
		return nil
	}
	if !strings.Contains(value, "://") {
		value = scheme + "://" + value
	}
	u, err := url.Parse(value)
	if err != nil || u.Host == "" {
		return nil
	}
	return u
}

// parseWinINet is the manual proxy of the Internet settings of a Windows
// user: ProxyEnable, ProxyServer ("host:port" for every protocol, or
// "http=host:port;https=host:port;socks=host:port") and ProxyOverride
// (patterns separated by ";", "<local>" for the hosts without a dot).
// SOCKS proxies of Windows are SOCKS4, which net/http does not support, so
// they are ignored.
func parseWinINet(enable uint32, server, override string) *systemSettings {
	if enable == 0 || strings.TrimSpace(server) == "" {
		return nil
	}
	s := &systemSettings{}
	if !strings.Contains(server, "=") {
		s.http = systemProxyURL("http", server)
		s.https = s.http
	} else {
		for _, e := range strings.FieldsFunc(server, func(r rune) bool { return r == ';' || r == ' ' }) {
			k, v, _ := strings.Cut(e, "=")
			switch strings.ToLower(strings.TrimSpace(k)) {
			case "http":
				s.http = systemProxyURL("http", v)
			case "https":
				s.https = systemProxyURL("http", v)
			}
		}
	}
	for _, p := range strings.Split(override, ";") {
		switch p = strings.TrimSpace(p); {
		case p == "":
		case strings.EqualFold(p, "<local>"):
			s.simple = true
		default:
			s.bypass = append(s.bypass, p)
		}
	}
	if s.http == nil && s.https == nil {
		return nil
	}
	return s
}

// parseScutil is the proxy configuration that "scutil --proxy" prints on
// macOS: HTTPEnable/HTTPProxy/HTTPPort, HTTPSEnable/HTTPSProxy/HTTPSPort,
// SOCKSEnable/SOCKSProxy/SOCKSPort, ExceptionsList and
// ExcludeSimpleHostnames.
func parseScutil(out string) *systemSettings {
	values := map[string]string{}
	var exceptions []string
	inExceptions := false
	for _, line := range strings.Split(out, "\n") {
		line = strings.TrimSpace(line)
		if inExceptions {
			if line == "}" {
				inExceptions = false
				continue
			}
			if _, v, ok := strings.Cut(line, " : "); ok {
				exceptions = append(exceptions, strings.TrimSpace(v))
			}
			continue
		}
		k, v, ok := strings.Cut(line, " : ")
		if !ok {
			continue
		}
		k, v = strings.TrimSpace(k), strings.TrimSpace(v)
		if k == "ExceptionsList" && strings.HasSuffix(v, "{") {
			inExceptions = true
			continue
		}
		values[k] = v
	}
	proxy := func(kind, scheme string) *url.URL {
		if values[kind+"Enable"] != "1" || values[kind+"Proxy"] == "" {
			return nil
		}
		hostPort := values[kind+"Proxy"]
		if port := values[kind+"Port"]; port != "" {
			hostPort = net.JoinHostPort(hostPort, port)
		}
		return systemProxyURL(scheme, hostPort)
	}
	s := &systemSettings{
		http:   proxy("HTTP", "http"),
		https:  proxy("HTTPS", "http"),
		socks:  proxy("SOCKS", "socks5"),
		bypass: exceptions,
		simple: values["ExcludeSimpleHostnames"] == "1",
	}
	if s.http == nil && s.https == nil && s.socks == nil {
		return nil
	}
	return s
}
