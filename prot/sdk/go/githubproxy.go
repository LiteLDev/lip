// The public API of the Go SDK of lip: this file is normative. It declares
// every exported identifier of this package that the SDK promises, with its
// exact signature; an identifier of the package that is not declared here is
// not part of the API. What the declarations do is defined by the other pages
// of prot/, which the doc comments name.
//
// This is an interface stub, not code: every function and method body is
// { panic("stub") }, struct types list only their exported fields, and this
// file is not part of any Go build (prot/ has no go.mod).

// Package githubproxy is the github_proxy setting: a URI that a GitHub
// request is sent through, as the URI followed by the whole URL of the
// request (e.g. "https://gh-proxy.org/https://github.com/owner/repo.git").
// An empty value is no proxy.
package githubproxy // import "github.com/LiteLDev/lip/sdk/go/githubproxy"

// Rewrite is the URL of a GitHub request sent through the proxy; false when
// no proxy applies: proxy is empty, the request is not a GitHub request, or
// the result is the request's own URL.
func Rewrite(proxy, rawURL string) (string, bool) { panic("stub") }
