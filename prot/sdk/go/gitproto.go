// The public API of the Go SDK of lip: this file is normative. It declares
// every exported identifier of this package that the SDK promises, with its
// exact signature; an identifier of the package that is not declared here is
// not part of the API. What the declarations do is defined by the other pages
// of prot/, which the doc comments name.
//
// This is an interface stub, not code: every function and method body is
// { panic("stub") }, struct types list only their exported fields, and this
// file is not part of any Go build (prot/ has no go.mod).

// Package gitproto is a minimal git smart-HTTP protocol v2 client
// (RemoteClient) with a source over the tree of a remote commit
// (TreeSource).
//
// Packfile decoding lives in package gitpack.
package gitproto // import "github.com/LiteLDev/lip/sdk/go/gitproto"

import (
	"errors"
	"net/http"
)

// DefaultUserAgent is the User-Agent of the requests when neither
// SetUserAgent nor RemoteClient.UserAgent gives another.
const DefaultUserAgent = "git/2.0 (lip)"

// ErrNoTempDir is the failure of fetching a pack with a RemoteClient whose
// TempDir is "".
var ErrNoTempDir = errors.New("gitproto: RemoteClient.TempDir is not set: no directory for fetched packs")

// SetUserAgent sets the User-Agent of the requests of every RemoteClient
// whose UserAgent is "", e.g. "git/2.0 (LeviLauncher)"; "" restores
// DefaultUserAgent. Call it once at start-up.
func SetUserAgent(ua string) { panic("stub") }

// ObjectCache keeps what a git remote client read of immutable objects: the
// file lists of commits and the contents of blobs, by repository and object
// id. An object id names its content, which the client checks as it reads a
// pack, so what is kept is what the remote would send again. It is bounded
// by an estimate of the memory it takes; the entries used least recently are
// dropped first. The tags and branches of a repository are not objects and
// are not kept: each operation reads them again.
//
// An ObjectCache is safe for concurrent use; the zero value is not usable.
type ObjectCache struct {
	// contains filtered or unexported fields
}

// RemoteClient is a client for the git smart-HTTP protocol version 2
// (read-only, upload-pack).
//
// The first request to a repository is sent straight to its
// git-upload-pack endpoint, assuming a protocol version 2 server with
// shallow and partial fetches (as GitHub is), which saves the round trip of
// the capability advertisement. When that request fails, the client reads
// the advertisement (GET info/refs) as it would otherwise have done first,
// and repeats the request with what the server really offers; a server that
// does not answer as assumed is never assumed again by this client.
//
// ListTree uses a shallow partial fetch (deepen 1, filter blob:none) so only
// commits and trees are transferred; FetchBlobs then fetches individual
// blobs by object id. A remote that does not support both is not used, so a
// repository is never cloned in full.
//
// Every call tries the GitHub proxy (when GithubProxy is set and the
// repository is on github.com) and then the original URL; nothing is
// retried otherwise, and a failed proxy is tried again by the next call.
// Every failure names what the client was trying to do and with which
// server; the technical detail is kept as the wrapped error.
//
// Measured progress of every pack received is reported to the function set
// with WithPackProgress on the call's context.
//
// File lists of commits and blobs are kept in Objects (a cache of the
// client's own when nil) and read from it instead of the remote.
//
// The zero value is usable; a RemoteClient is safe for concurrent use and
// must not be copied after first use.
type RemoteClient struct {
	// HTTP is the client to use; nil means defaultHTTPClient.
	HTTP *http.Client
	// GithubProxy is the github_proxy setting (prot/config.toml.5.scd),
	// e.g. "https://gh-proxy.org/https://github.com"; "" means none.
	GithubProxy string
	// TempDir is where fetched packs are written while they are read, as
	// <guid>.tmp files deleted on close (the package engine passes its cache
	// directory). It must be set: with "", fetching a pack fails with
	// ErrNoTempDir (the system temporary directory is never used,
	// prot/lip-userspace.7.scd).
	TempDir string
	// Objects keeps the immutable objects read; nil means a cache of the
	// client's own.
	Objects *ObjectCache
	// UserAgent is the User-Agent of its requests; "" means UserAgent().
	UserAgent string
	// contains filtered or unexported fields
}
