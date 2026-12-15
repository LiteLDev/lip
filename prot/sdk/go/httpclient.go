// The public API of the Go SDK of lip: this file is normative. It declares
// every exported identifier of this package that the SDK promises, with its
// exact signature; an identifier of the package that is not declared here is
// not part of the API. What the declarations do is defined by the other pages
// of prot/, which the doc comments name.
//
// This is an interface stub, not code: every function and method body is
// { panic("stub") }, struct types list only their exported fields, and this
// file is not part of any Go build (prot/ has no go.mod).

// Package httpclient holds the HTTP client defaults shared across the SDK.
package httpclient // import "github.com/LiteLDev/lip/sdk/go/httpclient"

import (
	"net/http"
	"net/url"
)

// Transport is Go's default transport with Proxy as its proxy.
var Transport http.RoundTripper

// CheckRedirect is Flurl 4's default redirect policy
// (Redirects.AllowSecureToInsecure = false): an https request is never
// redirected to plain http. The 3xx response is returned instead, so the
// caller's status check fails.
func CheckRedirect(req *http.Request, via []*http.Request) error { panic("stub") }

// Proxy is the proxy of an HTTP(S) request, for http.Transport.Proxy: the
// one that the environment variables of this process name, as ProxyFunc
// reads them, and without them the proxy of the system. nil means direct.
func Proxy(req *http.Request) (*url.URL, error) { panic("stub") }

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
	panic("stub")
}
