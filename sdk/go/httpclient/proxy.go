package httpclient

import (
	"net/http"
	"net/url"

	"github.com/LiteLDev/lip/sdk/go/host"
	"github.com/LiteLDev/lip/sdk/go/internal/envproxy"
)

// Proxy is the proxy of an HTTP(S) request, for http.Transport.Proxy: the
// one that the Environment of the host gives (host.Env().ProxyFor). nil means
// direct.
func Proxy(req *http.Request) (*url.URL, error) {
	return host.Env().ProxyFor(req.URL)
}

// EnvProxy returns the proxy rule of the environment variables (lip(1),
// ENVIRONMENT) for the variables that lookupEnv reads (the Getenv of
// host.Env() when nil), such as those of a daemon's client; a host uses it in
// its Environment.ProxyFor. The variables are read at every request:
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
// proxies is valid; otherwise fallback is (the host's proxy of the system),
// and without fallback the request is direct. A request to an https URL
// then goes through the https proxy, else the all proxy; any other request
// through the http proxy, else the all proxy; none of them, or a destination
// that no_proxy names, means direct.
//
// no_proxy is a list separated by ",", whose entries are trimmed and empty
// ones dropped. "*" names every host. Otherwise leading "*"s are removed;
// an entry starting with "." names the hosts that end with it and the host
// equal to it without the dot; another entry names the host equal to it and
// the hosts ending with "." and it. Hosts are compared ASCII
// case-insensitively in their IDNA (punycode) form; an IPv6 host has its
// brackets.
func EnvProxy(lookupEnv func(string) (string, bool),
	fallback func(*url.URL) (*url.URL, error)) func(*url.URL) (*url.URL, error) {
	return func(dest *url.URL) (*url.URL, error) {
		look := lookupEnv
		if look == nil {
			look = host.Env().Getenv
		}
		return envproxy.For(dest, look, fallback)
	}
}
