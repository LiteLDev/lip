// The declarations of the lip SDK for Go. What they do is defined by
// protocol/lip-sdk.3.scd.

// Package sources provides directory archives, ZIP archives and Git protocol
// version 2 HTTPS remotes.
package sources // import "github.com/LiteLDev/lip/sdk/go/sources"

import (
	"context"
	"net/url"

	"github.com/LiteLDev/lip/sdk/go/host"
)

// ArchiveSource is a directory archive or ZIP archive, extending
// host.ArchiveReader.
type ArchiveSource interface {
	host.ArchiveReader
}

// Directory opens a directory archive at path.
func Directory(path string) (ArchiveSource, error) { panic("stub") }

// Zip opens a ZIP archive at path.
func Zip(path string) (ArchiveSource, error) { panic("stub") }

// ObjectCache keeps git objects fetched by GitRemote in memory for the lifetime
// of the cache; it writes no file.
type ObjectCache struct {
	// contains filtered or unexported fields
}

// NewObjectCache creates an empty in-memory ObjectCache.
func NewObjectCache() *ObjectCache { panic("stub") }

// GitRemote reads a git repository over HTTPS using Git protocol version 2 with
// User-Agent "git/2.0 (<appName>)".
type GitRemote struct {
	URL         *url.URL     `json:"url"`
	Host        host.Host    `json:"-"`
	GithubProxy *string      `json:"githubProxy,omitempty"`
	Cache       *ObjectCache `json:"-"`
}

// NewGitRemote creates a GitRemote for u using h, optional githubProxy and
// optional in-memory cache.
func NewGitRemote(u *url.URL, h host.Host, githubProxy *string, cache *ObjectCache) *GitRemote {
	panic("stub")
}

// ListRefs queries refs matching any prefix via ls-refs.
func (g *GitRemote) ListRefs(ctx context.Context, prefixes []string) (map[string]string, error) {
	panic("stub")
}

// ListTree lists the file paths of the tree of commit.
func (g *GitRemote) ListTree(ctx context.Context, commit string) ([]string, error) { panic("stub") }

// FetchBlobs fetches the contents of paths from commit.
func (g *GitRemote) FetchBlobs(ctx context.Context, commit string, paths []string) (map[string][]byte, error) {
	panic("stub")
}
