// Package sources provides directory archives, ZIP archives and Git protocol
// version 2 HTTPS remotes (protocol/lip-sdk.3.scd, "sources";
// protocol/lip-package.7.scd, "Terms", "Remote repositories").
package sources

import (
	"context"
	"errors"
	"fmt"
	"io"
	"io/fs"
	"net/url"
	"strings"

	lip "github.com/LiteLDev/lip/sdk/go"
	"github.com/LiteLDev/lip/sdk/go/host"
	"github.com/LiteLDev/lip/sdk/go/internal/archive"
	"github.com/LiteLDev/lip/sdk/go/internal/gitproto"
	"github.com/LiteLDev/lip/sdk/go/internal/hostenv"
	"github.com/LiteLDev/lip/sdk/go/internal/hoststream"
	"github.com/LiteLDev/lip/sdk/go/internal/httpclient"
)

// ArchiveSource is a directory archive or ZIP archive (protocol/lip-sdk.3.scd,
// "sources"), extending host.ArchiveReader.
type ArchiveSource interface {
	host.ArchiveReader
}

type archiveAdapter struct {
	src archive.Source
}

func (a *archiveAdapter) Files() []string {
	keys := a.src.Keys()
	out := make([]string, len(keys))
	copy(out, keys)
	return out
}

func (a *archiveAdapter) Open(ctx context.Context, file string) ([]byte, error) {
	if ctx != nil {
		if err := ctx.Err(); err != nil {
			return nil, &lip.Error{Code: lip.CodeTaskCancelled, Message: err.Error(), Err: err}
		}
	}
	rc, err := a.src.Open(file)
	if err != nil {
		return nil, wrapArchiveError(err)
	}
	defer rc.Close()
	data, err := io.ReadAll(rc)
	if err != nil {
		if ctx != nil && ctx.Err() != nil {
			return nil, &lip.Error{Code: lip.CodeTaskCancelled, Message: ctx.Err().Error(), Err: ctx.Err()}
		}
		return nil, wrapArchiveError(err)
	}
	return data, nil
}

// OpenStream implements host.StreamArchiveReader.
func (a *archiveAdapter) OpenStream(ctx context.Context, file string) (io.ReadCloser, error) {
	if ctx != nil {
		if err := ctx.Err(); err != nil {
			return nil, &lip.Error{Code: lip.CodeTaskCancelled, Message: err.Error(), Err: err}
		}
	}
	rc, err := a.src.Open(file)
	if err != nil {
		return nil, wrapArchiveError(err)
	}
	return hoststream.Stream(ctx, rc, wrapArchiveError), nil
}

var _ host.StreamArchiveReader = (*archiveAdapter)(nil)

func (a *archiveAdapter) Close() error { return nil }

func wrapArchiveError(err error) error {
	if err == nil {
		return nil
	}
	if errors.Is(err, context.Canceled) || errors.Is(err, context.DeadlineExceeded) {
		return &lip.Error{Code: lip.CodeTaskCancelled, Message: err.Error(), Err: err}
	}
	if errors.Is(err, fs.ErrNotExist) {
		return &lip.Error{Code: lip.CodeLocalNotFound, Message: err.Error(), Err: err}
	}
	var damaged *archive.DamagedError
	var notPkg *archive.NotPackageError
	if errors.As(err, &damaged) || errors.As(err, &notPkg) {
		return &lip.Error{Code: lip.CodeInvalidPackage, Message: err.Error(), Err: err}
	}
	if errors.Is(err, archive.ErrNoFile) {
		return &lip.Error{Code: lip.CodeNotFound, Message: err.Error(), Err: err}
	}
	return &lip.Error{Code: lip.CodeOperationFailed, Message: err.Error(), Err: err}
}

// Directory opens a directory archive at path.
func Directory(path string) (ArchiveSource, error) {
	src, err := archive.NewDirectorySource(path)
	if err != nil {
		return nil, wrapArchiveError(err)
	}
	return &archiveAdapter{src: src}, nil
}

// Zip opens a ZIP archive at path.
func Zip(path string) (ArchiveSource, error) {
	src, err := archive.NewZipFileSource(path, path)
	if err != nil {
		return nil, wrapArchiveError(err)
	}
	return &archiveAdapter{src: src}, nil
}

// ObjectCache keeps git objects fetched by GitRemote in memory for the
// lifetime of the cache; it writes no file (protocol/lip-sdk.3.scd, "sources").
type ObjectCache struct {
	inner *gitproto.ObjectCache
}

// NewObjectCache creates an empty in-memory ObjectCache.
func NewObjectCache() *ObjectCache {
	return &ObjectCache{inner: gitproto.NewObjectCache(gitproto.DefaultObjectCacheBytes)}
}

// GitRemote reads a git repository over HTTPS using Git protocol version 2
// with User-Agent "git/2.0 (<appName>)" (protocol/lip-sdk.3.scd, "sources").
type GitRemote struct {
	URL         *url.URL     `json:"url"`
	Host        host.Host    `json:"-"`
	GithubProxy *string      `json:"githubProxy,omitempty"`
	Cache       *ObjectCache `json:"-"`
}

// NewGitRemote creates a GitRemote for u using h, optional githubProxy and
// optional in-memory cache.
func NewGitRemote(u *url.URL, h host.Host, githubProxy *string, cache *ObjectCache) *GitRemote {
	return &GitRemote{
		URL:         u,
		Host:        h,
		GithubProxy: githubProxy,
		Cache:       cache,
	}
}

func (g *GitRemote) client() (*gitproto.RemoteClient, string, error) {
	if g == nil || g.URL == nil || g.URL.String() == "" {
		return nil, "", &lip.Error{Code: lip.CodeInvalidArgument, Message: "git remote URL is required"}
	}
	proxy := ""
	if g.GithubProxy != nil {
		proxy = *g.GithubProxy
	}
	appName := hostenv.AppName(g.Host.Environment)
	var objects *gitproto.ObjectCache
	if g.Cache != nil && g.Cache.inner != nil {
		objects = g.Cache.inner
	}
	rc := &gitproto.RemoteClient{
		HTTP:        httpclient.ForEnv(g.Host.Environment),
		GithubProxy: proxy,
		TempDir:     hostenv.CacheDir(g.Host.Environment),
		Objects:     objects,
		UserAgent:   "git/2.0 (" + appName + ")",
		AppName:     appName,
	}
	return rc, g.URL.String(), nil
}

func wrapGitError(ctx context.Context, err error) error {
	if err == nil {
		return nil
	}
	if ctx != nil && ctx.Err() != nil {
		return &lip.Error{Code: lip.CodeTaskCancelled, Message: ctx.Err().Error(), Err: ctx.Err()}
	}
	if errors.Is(err, context.Canceled) || errors.Is(err, context.DeadlineExceeded) {
		return &lip.Error{Code: lip.CodeTaskCancelled, Message: err.Error(), Err: err}
	}
	var argErr *gitproto.ArgumentError
	if errors.As(err, &argErr) {
		return &lip.Error{Code: lip.CodeInvalidArgument, Message: err.Error(), Err: err}
	}
	var invProxy *gitproto.InvalidProxyError
	if errors.As(err, &invProxy) {
		return &lip.Error{Code: lip.CodeInvalidGithubProxy, Message: err.Error(), Err: err}
	}
	return &lip.Error{Code: lip.CodeDownloadFailed, Message: err.Error(), Err: err}
}

// ListRefs queries refs matching any prefix via ls-refs.
func (g *GitRemote) ListRefs(ctx context.Context, prefixes []string) (map[string]string, error) {
	rc, repoURL, err := g.client()
	if err != nil {
		return nil, err
	}
	refs, err := rc.ListRefs(ctx, repoURL, prefixes)
	if err != nil {
		return nil, wrapGitError(ctx, err)
	}
	out := make(map[string]string, len(refs))
	for _, r := range refs {
		oid := r.Peeled
		if oid == "" {
			oid = r.ObjectID
		}
		out[r.Name] = oid
	}
	return out, nil
}

// ListTree lists the file paths of the tree of commit.
func (g *GitRemote) ListTree(ctx context.Context, commit string) ([]string, error) {
	rc, repoURL, err := g.client()
	if err != nil {
		return nil, err
	}
	entries, err := rc.ListTree(ctx, repoURL, commit)
	if err != nil {
		return nil, wrapGitError(ctx, err)
	}
	paths := make([]string, 0, len(entries))
	for _, e := range entries {
		paths = append(paths, e.Path)
	}
	return paths, nil
}

// FetchBlobs fetches the contents of paths from commit.
func (g *GitRemote) FetchBlobs(ctx context.Context, commit string, paths []string) (map[string][]byte, error) {
	rc, repoURL, err := g.client()
	if err != nil {
		return nil, err
	}
	entries, err := rc.ListTree(ctx, repoURL, commit)
	if err != nil {
		return nil, wrapGitError(ctx, err)
	}
	byPath := make(map[string]string, len(entries))
	for _, e := range entries {
		byPath[e.Path] = e.ObjectID
	}
	oidToPaths := map[string][]string{}
	var wanted []string
	for _, p := range paths {
		norm := strings.TrimPrefix(p, "/")
		oid, ok := byPath[norm]
		if !ok {
			return nil, &lip.Error{
				Code:    lip.CodeNotFound,
				Message: fmt.Sprintf("path %q not found in commit %s", p, commit),
			}
		}
		if _, seen := oidToPaths[oid]; !seen {
			wanted = append(wanted, oid)
		}
		oidToPaths[oid] = append(oidToPaths[oid], p)
	}
	out := make(map[string][]byte, len(paths))
	if len(wanted) == 0 {
		return out, nil
	}
	err = rc.FetchBlobs(ctx, repoURL, wanted, func(oid string, data []byte) error {
		for _, p := range oidToPaths[oid] {
			cp := make([]byte, len(data))
			copy(cp, data)
			out[p] = cp
		}
		return nil
	})
	if err != nil {
		return nil, wrapGitError(ctx, err)
	}
	return out, nil
}
