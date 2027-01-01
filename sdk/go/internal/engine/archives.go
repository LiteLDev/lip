package engine

import (
	"bytes"
	"context"
	"errors"
	"fmt"
	"io"
	"net/http"
	"os"
	"path/filepath"
	"slices"
	"strings"
	"sync"
	"sync/atomic"

	"github.com/LiteLDev/lip/sdk/go/internal/archive"
	"github.com/LiteLDev/lip/sdk/go/internal/compat"
	"github.com/LiteLDev/lip/sdk/go/internal/dirs"
	"github.com/LiteLDev/lip/sdk/go/internal/fetch"
	"github.com/LiteLDev/lip/sdk/go/internal/gitproto"
	"github.com/LiteLDev/lip/sdk/go/internal/host"
	"github.com/LiteLDev/lip/sdk/go/internal/hoststream"
	"github.com/LiteLDev/lip/sdk/go/internal/pkgmodel"
	"github.com/LiteLDev/lip/sdk/go/internal/ref"
	"github.com/LiteLDev/lip/sdk/go/internal/report"
	"github.com/LiteLDev/lip/sdk/go/internal/semver"
	"github.com/LiteLDev/lip/sdk/go/internal/versions"
)

const headsRefPrefix = "refs/heads/"

// archiveHandle is an opened archive: a key naming it in messages and
// caches, its file tree, and, for a git archive, the commit (lowercase hex)
// it is the tree of. PackageFile names the local package file
// (protocol/lip-package.7.scd, "Local paths") the archive is made of, whose
// package cannot have a "self" asset.
type archiveHandle struct {
	Key         string
	Source      archive.Source
	Commit      string
	PackageFile string
	// localStore is set when a host SourceProvider.ReadLocal returned a
	// ProvidedPackage with LocalStore == true; execute stores its archive at
	// <workspace>/.lip/local/<sha256> before mutating the workspace.
	localStore       bool
	providedManifest []byte
	providedArchive  host.ArchiveReader
}

// selfErr is why the archive cannot be the asset of type "self" of its
// package, or nil: a package read from a local package file alone has no
// files of its own (protocol/lip-workspace.7.scd, "Installing and uninstalling").
func (a *archiveHandle) selfErr() error {
	if a.PackageFile == "" {
		return nil
	}
	return &archive.UnavailableError{Message: "The package is read from the package file " + a.PackageFile +
		" alone, so it has no files of its own for a \"self\" asset. Install it from a ZIP file or a" +
		" folder that holds its files and its lip.toml instead."}
}

// specVersion is SpecVersion: a version of a remote repository, its version
// tag "v" + version (or version string for a SourceProvider).
type specVersion struct {
	Version semver.Version
	Tag     string
}

// archiveProvider obtains archives of sources and assets
// (protocol/lip-package.7.scd, "Sources" and "Resolution" step 1).
type archiveProvider interface {
	// IsProvided reports whether spec is handled by a host SourceProvider
	// instead of a git remote.
	IsProvided(spec string) bool
	// Open opens the archive of a URL or a local path.
	Open(ctx context.Context, target ref.Ref) (*archiveHandle, error)
	// ListVersions lists the versions of a remote location, highest
	// precedence first, at equal precedence the ordinally greater tag first.
	ListVersions(ctx context.Context, spec, variant string) ([]specVersion, error)
	// VersionCommit is the commit the tag of one version points to, as
	// ListVersions read it; "" when the provider cannot tell it without
	// opening the archive (or for a SourceProvider).
	VersionCommit(ctx context.Context, spec string, version specVersion) (string, error)
	// OpenVersion opens the archive of one version; its key is "spec@version".
	OpenVersion(ctx context.Context, spec, variant string, version specVersion) (*archiveHandle, error)
	// ResolveGitRef resolves a ref of a remote repository to a commit id.
	ResolveGitRef(ctx context.Context, spec string, gitRef ref.GitRef) (string, error)
	// OpenCommit opens the git archive of a commit; its key is "spec@rev:commit".
	OpenCommit(ctx context.Context, spec, commit string) (*archiveHandle, error)
	// OpenAsset downloads the ZIP archive of an asset from the first of its
	// URLs that can be obtained.
	OpenAsset(ctx context.Context, urls []string) (archive.Source, error)
	// Forget forgets the cached download of the archive of a URL.
	Forget(url string) error
}

// gitRemote is what ArchiveProvider needs of IGitRemoteClient.
type gitRemote interface {
	ListRefs(ctx context.Context, repoURL string, prefixes []string) ([]gitproto.RemoteRef, error)
	OpenTree(ctx context.Context, repoURL, commit, key string) (archive.Source, error)
}

// repoURL is the git repository URL of a remote repository, without any GitHub proxy applied.
func repoURL(spec string) string { return "https://" + spec + ".git" }

// taggedVersion is a version tag and the commit it points to.
type taggedVersion struct {
	Version specVersion
	Commit  string
}

// provider is the default archiveProvider.
type provider struct {
	git    gitRemote
	cache  *fetch.HTTPCache
	proxy  string
	client *http.Client

	tags memo[[]taggedVersion]

	sourceProvider host.SourceProvider
	side           string
	platform       string
	gameVersion    *versions.GameVersion
	// session is that of the call, or nil.
	session *session
	// parallelHost: the SourceProvider may be called concurrently.
	parallelHost bool
}

func (p *provider) storage() *archive.Storage {
	if p.session == nil {
		return nil
	}
	return p.session.storage
}

func (p *provider) providedMemo() *providedMemo {
	if p.session == nil {
		return nil
	}
	return p.session.provided
}

// queryKey names a query of the SourceProvider.
func (p *provider) queryKey(spec, variant string) string {
	return spec + "#" + variant + " " + p.side + " " + p.platform + " " + gameString(p.gameVersion)
}

func newProvider(git gitRemote, cache *fetch.HTTPCache, proxy string, client *http.Client) *provider {
	return &provider{git: git, cache: cache, proxy: proxy, client: client}
}

func (p *provider) IsProvided(spec string) bool {
	return p.sourceProvider != nil && p.sourceProvider.HandlesLocation(spec)
}

func (p *provider) sourceQuery(spec, variant string) host.SourceQuery {
	var gv *versions.GameVersion
	if p.gameVersion != nil {
		cp := *p.gameVersion
		gv = &cp
	}
	return host.SourceQuery{
		Location:    spec,
		Variant:     variant,
		Side:        p.side,
		Platform:    p.platform,
		GameVersion: gv,
	}
}

// providedArchiveSource exposes a host.ProvidedPackage (Manifest bytes as
// "lip.toml" plus optional host.ArchiveReader files) as an archive.Source.
type providedArchiveSource struct {
	manifest []byte
	inner    host.ArchiveReader
	ctx      context.Context
}

func (s *providedArchiveSource) Keys() []string {
	var keys []string
	hasManifest := len(s.manifest) > 0
	if hasManifest {
		keys = append(keys, pkgmodel.PackageFileName)
	}
	if s.inner != nil {
		for _, k := range s.inner.Files() {
			if hasManifest && k == pkgmodel.PackageFileName {
				continue
			}
			keys = append(keys, k)
		}
	}
	return keys
}

func (s *providedArchiveSource) Open(key string) (io.ReadCloser, error) {
	if len(s.manifest) > 0 && key == pkgmodel.PackageFileName {
		return io.NopCloser(bytes.NewReader(s.manifest)), nil
	}
	if s.inner == nil {
		return nil, archive.ErrNoFile
	}
	ctx := s.ctx
	if ctx == nil {
		ctx = context.Background()
	}
	return hoststream.Open(ctx, s.inner, key)
}

// callContext is the context of the whole call, for reads that outlive ctx.
func (p *provider) callContext(ctx context.Context) context.Context {
	if p.session != nil {
		return p.session.ctx
	}
	return context.Background()
}

func (s *providedArchiveSource) Size(key string) (int64, bool) {
	if len(s.manifest) > 0 && key == pkgmodel.PackageFileName {
		return int64(len(s.manifest)), true
	}
	return 0, false
}

func (p *provider) Open(ctx context.Context, target ref.Ref) (*archiveHandle, error) {
	switch target.Kind {
	case ref.KindURL:
		return p.openURL(ctx, target.Target)
	case ref.KindFile:
		path, err := target.LocalPath()
		if err != nil {
			return nil, err
		}
		info, statErr := os.Stat(path)
		if statErr == nil && info.IsDir() {
			if dirHasPackageFile(path) || p.sourceProvider == nil {
				return openDirectory(target.Target, path)
			}
			return p.openLocalProvidedOrFallback(ctx, target.Target, path, func() (*archiveHandle, error) {
				return openDirectory(target.Target, path)
			})
		}
		if statErr == nil && !info.IsDir() {
			if isPackageFile(path) {
				return openPackageFile(target.Target, path)
			}
			if isModpackFile(path) {
				return p.openFile(target.Target, path)
			}
			if h, err := p.openFile(target.Target, path); err == nil {
				if sourceHasPackageFile(h.Source) || p.sourceProvider == nil {
					return h, nil
				}
				return p.openLocalProvidedOrFallback(ctx, target.Target, path, func() (*archiveHandle, error) {
					return h, nil
				})
			} else if p.sourceProvider != nil {
				return p.openLocalProvidedOrFallback(ctx, target.Target, path, func() (*archiveHandle, error) {
					return nil, err
				})
			} else {
				return nil, err
			}
		}
		if isPackageFile(path) {
			return openPackageFile(target.Target, path)
		}
		return p.openFile(target.Target, path)
	default:
		return nil, fmt.Errorf("Internal error: %s is a remote repository, which the package manager opens by version or"+
			" commit, not as a URL or local path.", target)
	}
}

func (p *provider) openLocalProvidedOrFallback(ctx context.Context, key, path string,
	fallback func() (*archiveHandle, error)) (*archiveHandle, error) {
	read := func() (*archiveHandle, error) { return p.readLocalProvided(ctx, key, path) }
	var h *archiveHandle
	var err error
	if m := p.providedMemo(); m != nil {
		h, err = m.packages.doCtx(ctx, "local "+p.queryKey(key, ""), read)
	} else {
		h, err = read()
	}
	if err != nil {
		return nil, err
	}
	if h == nil {
		return fallback()
	}
	return h, nil
}

func (p *provider) readLocalProvided(ctx context.Context, key, path string) (*archiveHandle, error) {
	provided, err := p.sourceProvider.ReadLocal(ctx, path, p.side, p.platform)
	if err != nil {
		if ctx != nil && ctx.Err() != nil {
			return nil, ctx.Err()
		}
		return nil, &hostErr{err: err}
	}
	if provided == nil {
		return nil, nil
	}
	src := &providedArchiveSource{manifest: bytes.Clone(provided.Manifest), inner: provided.Archive, ctx: p.callContext(ctx)}
	return &archiveHandle{
		Key:              key,
		Source:           src,
		localStore:       provided.LocalStore,
		providedManifest: bytes.Clone(provided.Manifest),
		providedArchive:  provided.Archive,
	}, nil
}

func dirHasPackageFile(dir string) bool {
	for _, name := range []string{pkgmodel.PackageFileName, compat.ToothFileName} {
		if info, err := os.Stat(filepath.Join(dir, name)); err == nil && info.Mode().IsRegular() {
			return true
		}
	}
	return false
}

func sourceHasPackageFile(src archive.Source) bool {
	for _, k := range src.Keys() {
		if k == pkgmodel.PackageFileName || k == compat.ToothFileName {
			return true
		}
	}
	return false
}

func (p *provider) ResolveGitRef(ctx context.Context, spec string, gitRef ref.GitRef) (string, error) {
	if p.IsProvided(spec) {
		return "", unavailablef(nil, "The package manager installs '%s' by version only, not by branch, tag or commit.", spec)
	}
	if gitRef.Kind == ref.GitRefRev {
		return gitRef.Name, nil
	}
	repo := repoURL(spec)
	var refName, what string
	switch gitRef.Kind {
	case ref.GitRefVersion:
		refName = semver.VersionTagRefPrefix + gitRef.Name
		what = fmt.Sprintf("version %s (tag v%s)", gitRef.Name, gitRef.Name)
	case ref.GitRefBranch:
		refName = headsRefPrefix + gitRef.Name
		what = fmt.Sprintf("branch '%s'", gitRef.Name)
	default:
		refName = semver.TagsRefPrefix + gitRef.Name
		what = fmt.Sprintf("tag '%s'", gitRef.Name)
	}
	refs, err := p.git.ListRefs(ctx, repo, []string{refName})
	if err != nil {
		if !isUnavailableCause(err) {
			return "", err
		}
		return "", unavailablef(err, "Could not look up the %s of %s (%s).", what, spec, repo)
	}
	// ref-prefix also matches longer names (e.g. "main" matches "main-old").
	for _, r := range refs {
		if r.Name == refName {
			if r.Peeled != "" {
				return r.Peeled, nil
			}
			return r.ObjectID, nil
		}
	}
	return "", unavailablef(nil, "%s has no %s. Check the spelling, and that it exists in the repository %s.",
		spec, what, repo)
}

func (p *provider) OpenCommit(ctx context.Context, spec, commit string) (*archiveHandle, error) {
	g, err := ref.RevGitRef(commit)
	if err != nil {
		return nil, err
	}
	return p.openGit(ctx, spec+"@rev:"+g.Name, spec, g.Name)
}

func (p *provider) ListVersions(ctx context.Context, spec, variant string) ([]specVersion, error) {
	if p.IsProvided(spec) {
		if m := p.providedMemo(); m != nil {
			return m.versions.doCtx(ctx, p.queryKey(spec, variant), func() ([]specVersion, error) {
				return p.listProvided(ctx, spec, variant)
			})
		}
		return p.listProvided(ctx, spec, variant)
	}
	tagged, err := p.taggedVersions(ctx, spec)
	if err != nil {
		return nil, err
	}
	out := make([]specVersion, len(tagged))
	for i, t := range tagged {
		out[i] = t.Version
	}
	return out, nil
}

func (p *provider) listProvided(ctx context.Context, spec, variant string) ([]specVersion, error) {
	pvs, err := p.sourceProvider.ListVersions(ctx, p.sourceQuery(spec, variant))
	if err != nil {
		if ctx != nil && ctx.Err() != nil {
			return nil, ctx.Err()
		}
		return nil, &hostErr{err: err}
	}
	var out []specVersion
	for _, pv := range pvs {
		v, err := semver.ParseStrict(strings.TrimPrefix(strings.TrimSpace(pv.Version), "v"))
		if err != nil {
			continue
		}
		out = append(out, specVersion{Version: v, Tag: pv.Version})
	}
	slices.SortStableFunc(out, func(a, b specVersion) int {
		return semver.CompareTagVersions(
			semver.TagVersion{Version: a.Version, Tag: a.Tag},
			semver.TagVersion{Version: b.Version, Tag: b.Tag})
	})
	return out, nil
}

func (p *provider) OpenVersion(ctx context.Context, spec, variant string, version specVersion) (*archiveHandle, error) {
	if p.IsProvided(spec) {
		if m := p.providedMemo(); m != nil {
			return m.packages.doCtx(ctx, p.queryKey(spec, variant)+"@"+version.Tag, func() (*archiveHandle, error) {
				return p.readProvided(ctx, spec, variant, version)
			})
		}
		return p.readProvided(ctx, spec, variant, version)
	}
	tagged, err := p.taggedVersions(ctx, spec)
	if err != nil {
		return nil, err
	}
	for _, t := range tagged {
		if t.Version.Tag == version.Tag {
			return p.openGit(ctx, spec+"@"+version.Version.String(), spec, strings.ToLower(t.Commit))
		}
	}
	return nil, unavailablef(nil, "%s has no version tag %s (any more). Check the version.", spec, version.Tag)
}

func (p *provider) readProvided(ctx context.Context, spec, variant string, version specVersion) (*archiveHandle, error) {
	pkg, err := p.sourceProvider.ReadPackage(ctx, p.sourceQuery(spec, variant), version.Tag)
	if err != nil {
		if ctx != nil && ctx.Err() != nil {
			return nil, ctx.Err()
		}
		return nil, &hostErr{err: err}
	}
	if pkg == nil {
		return nil, unavailablef(nil, "%s has no version %s.", spec, version.Version)
	}
	src := &providedArchiveSource{manifest: bytes.Clone(pkg.Manifest), inner: pkg.Archive, ctx: p.callContext(ctx)}
	return &archiveHandle{
		Key:    spec + "@" + version.Version.String(),
		Source: src,
		Commit: "", // packages from SourceProvider have no commit in state.json
	}, nil
}

// Forget forgets the cached download of url, once per call.
func (p *provider) Forget(url string) error {
	if s := p.session; s != nil {
		s.mu.Lock()
		done := s.forgotten[url]
		s.mu.Unlock()
		if done {
			return nil
		}
		if err := p.cache.Forget(url); err != nil {
			return err
		}
		s.mu.Lock()
		if s.forgotten == nil {
			s.forgotten = map[string]bool{}
		}
		s.forgotten[url] = true
		s.mu.Unlock()
		return nil
	}
	return p.cache.Forget(url)
}

func (p *provider) OpenAsset(ctx context.Context, urls []string) (archive.Source, error) {
	open := func() (archive.Source, error) {
		var opened string
		v := &validatedZip{storage: p.storage()}
		path, err := p.cache.DownloadZipNamed(ctx, urls, p.proxy, p.client, v.validate)
		if err != nil {
			return nil, archiveError(err)
		}
		for _, u := range urls {
			if base, _, _ := strings.Cut(u, "#"); p.cache.Path(fetch.HTTPKey(base)) == path {
				opened = u
				break
			}
		}
		src, err := v.zip.Source(path, fmt.Sprintf("the download of %s (%s)", opened, path))
		if err != nil {
			return nil, err
		}
		return src, nil
	}
	if p.session == nil {
		return open()
	}
	return p.session.zips.doCtx(ctx, strings.Join(urls, "\n"), open)
}

func (p *provider) openURL(ctx context.Context, url string) (*archiveHandle, error) {
	open := func() (archive.Source, error) {
		v := &validatedZip{storage: p.storage()}
		path, err := p.cache.DownloadZipURLNamed(ctx, url, p.proxy, p.client, v.validate)
		if err != nil {
			return nil, archiveError(err)
		}
		src, err := v.zip.Source(path, fmt.Sprintf("the download of %s (%s)", url, path))
		if err != nil {
			return nil, err
		}
		return src, nil
	}
	var src archive.Source
	var err error
	if p.session == nil {
		src, err = open()
	} else {
		src, err = p.session.zips.doCtx(ctx, "url "+url, open)
	}
	if err != nil {
		return nil, err
	}
	return &archiveHandle{Key: url, Source: src}, nil
}

// validatedZip keeps the download that passed validation.
type validatedZip struct {
	storage *archive.Storage
	zip     *archive.CachedZip
}

func (v *validatedZip) validate(path, subject string) error {
	// A download just made is moved into the cache after validation.
	z, err := v.storage.ReadCachedZip(path, subject, !strings.HasSuffix(path, ".tmp"))
	if err != nil {
		return err
	}
	v.zip = z
	return nil
}

func openDirectory(key, path string) (*archiveHandle, error) {
	full, err := filepath.Abs(path)
	if err != nil {
		return nil, err
	}
	src, err := archive.NewDirectorySource(full)
	if err != nil {
		return nil, err
	}
	return &archiveHandle{Key: key, Source: src}, nil
}

func isPackageFile(path string) bool {
	return len(path) >= 5 && strings.EqualFold(path[len(path)-5:], ".toml")
}

func isModpackFile(path string) bool {
	return len(path) >= 10 && strings.EqualFold(path[len(path)-10:], ".mcmodpack")
}

func openPackageFile(key, path string) (*archiveHandle, error) {
	src, err := archive.OpenLocalPackageFile(path)
	if err != nil {
		return nil, err
	}
	return &archiveHandle{Key: key, Source: src, PackageFile: path}, nil
}

func (p *provider) openFile(key, path string) (*archiveHandle, error) {
	src, err := p.storage().OpenLocalZip(path)
	if err != nil {
		return nil, err
	}
	return &archiveHandle{Key: key, Source: src}, nil
}

func (p *provider) openGit(ctx context.Context, key, spec, commit string) (*archiveHandle, error) {
	repo := repoURL(spec)
	src, err := p.git.OpenTree(ctx, repo, commit, key)
	if err != nil {
		if !isUnavailableCause(err) {
			return nil, err
		}
		return nil, unavailablef(err, "Could not get the files of %s (the commit %s of %s).", key, commit, repo)
	}
	return &archiveHandle{Key: key, Source: src, Commit: commit}, nil
}

func (p *provider) VersionCommit(ctx context.Context, spec string, version specVersion) (string, error) {
	if p.IsProvided(spec) {
		return "", nil
	}
	tags, err := p.taggedVersions(ctx, spec)
	if err != nil {
		return "", err
	}
	for _, t := range tags {
		if t.Version.Tag == version.Tag {
			return strings.ToLower(t.Commit), nil
		}
	}
	return "", nil
}

func (p *provider) taggedVersions(ctx context.Context, spec string) ([]taggedVersion, error) {
	return p.tags.doCtx(ctx, spec, func() ([]taggedVersion, error) { return p.listTaggedVersions(ctx, spec) })
}

func (p *provider) listTaggedVersions(ctx context.Context, spec string) ([]taggedVersion, error) {
	repo := repoURL(spec)
	refs, err := p.git.ListRefs(ctx, repo, []string{semver.VersionTagRefPrefix})
	if err != nil {
		if !isUnavailableCause(err) {
			return nil, err
		}
		return nil, unavailablef(err, "Could not list the versions of %s (the tags of %s).", spec, repo)
	}
	var versions []taggedVersion
	for _, r := range refs {
		v, ok := semver.ParseVersionTag(r.Name)
		if !ok {
			continue
		}
		commit := r.Peeled
		if commit == "" {
			commit = r.ObjectID
		}
		versions = append(versions, taggedVersion{
			Version: specVersion{Version: v, Tag: r.Name[len(semver.TagsRefPrefix):]},
			Commit:  commit,
		})
	}
	slices.SortStableFunc(versions, func(a, b taggedVersion) int {
		return semver.CompareTagVersions(
			semver.TagVersion{Version: a.Version.Version, Tag: a.Version.Tag},
			semver.TagVersion{Version: b.Version.Version, Tag: b.Version.Tag})
	})
	return versions, nil
}

func unavailablef(cause error, format string, args ...any) error {
	return &archive.UnavailableError{Message: fmt.Sprintf(format, args...), Err: cause}
}

func archiveError(err error) error {
	if fe, ok := err.(*fetch.UnavailableError); ok {
		return &archive.UnavailableError{Message: fe.Message, Err: fe.Err}
	}
	return err
}

func isUnavailable(err error) bool {
	switch err.(type) {
	case *archive.UnavailableError, *archive.NotPackageError, *fetch.UnavailableError:
		return true
	}
	return false
}

func isUnavailableCause(err error) bool {
	return !isContextError(err) && !isUnavailable(err)
}

func contextErrorOf(err error) error {
	switch {
	case errors.Is(err, context.Canceled):
		return context.Canceled
	case errors.Is(err, context.DeadlineExceeded):
		return context.DeadlineExceeded
	}
	return nil
}

func isContextError(err error) bool {
	return errors.Is(err, context.Canceled) || errors.Is(err, context.DeadlineExceeded)
}

type memo[T any] struct {
	mu sync.Mutex
	m  map[string]*memoEntry[T]
}

type memoEntry[T any] struct {
	done chan struct{}
	val  T
	err  error
}

func (c *memo[T]) do(key string, fn func() (T, error)) (T, error) {
	return c.doCtx(nil, key, fn)
}

// doCtx is do for a caller with ctx: when the computation it waited for
// was cancelled by another caller, it computes the value itself.
func (c *memo[T]) doCtx(ctx context.Context, key string, fn func() (T, error)) (T, error) {
	c.mu.Lock()
	if c.m == nil {
		c.m = map[string]*memoEntry[T]{}
	}
	for {
		e, ok := c.m[key]
		if !ok {
			break
		}
		c.mu.Unlock()
		if ctx == nil {
			<-e.done
			return e.val, e.err
		}
		select {
		case <-e.done:
		case <-ctx.Done():
			var zero T
			return zero, ctx.Err()
		}
		if e.err == nil || !isContextError(e.err) || ctx.Err() != nil {
			return e.val, e.err
		}
		c.mu.Lock()
	}
	e := &memoEntry[T]{done: make(chan struct{})}
	c.m[key] = e
	c.mu.Unlock()
	ok := false
	defer func() {
		if !ok || e.err != nil {
			if !ok {
				e.err = fmt.Errorf("internal error: the computation of %q did not finish", key)
			}
			c.mu.Lock()
			if c.m[key] == e {
				delete(c.m, key)
			}
			c.mu.Unlock()
		}
		close(e.done)
	}()
	e.val, e.err = fn()
	ok = true
	return e.val, e.err
}

func (c *memo[T]) put(key string, v T) {
	_, _ = c.do(key, func() (T, error) { return v, nil })
}

// snapshot is the values computed so far.
func (c *memo[T]) snapshot() map[string]T {
	c.mu.Lock()
	defer c.mu.Unlock()
	out := map[string]T{}
	for k, e := range c.m {
		if isClosed(e.done) && e.err == nil {
			out[k] = e.val
		}
	}
	return out
}

type remoteGit struct {
	client *gitproto.RemoteClient
	rep    host.Reporter
	ids    func() string
}

func (g *remoteGit) ListRefs(ctx context.Context, repoURL string, prefixes []string) ([]gitproto.RemoteRef, error) {
	return g.client.ListRefs(ctx, repoURL, prefixes)
}

func (g *remoteGit) OpenTree(ctx context.Context, repoURL, commit, key string) (archive.Source, error) {
	if g.client.TempDir == "" {
		return nil, dirs.ErrNoCacheDir
	}
	t := &treeSource{key: key, git: g}
	t.message.Store(ptr("Listing files of " + key))
	if !isQuiet(ctx) {
		ctx = gitproto.WithPackProgress(ctx, t.progress(&t.message))
	}
	src, err := g.client.CreateTreeSource(ctx, repoURL, commit)
	if err != nil {
		return nil, err
	}
	t.message.Store(ptr("Fetching files of " + key))
	t.TreeSource = src
	return t, nil
}

type treeSource struct {
	*gitproto.TreeSource
	key     string
	git     *remoteGit
	message atomic.Pointer[string]
}

func (t *treeSource) Prefetch(ctx context.Context, keys []string) error {
	var msg atomic.Pointer[string]
	msg.Store(ptr("Fetching files of " + t.key))
	if !isQuiet(ctx) {
		ctx = gitproto.WithPackProgress(ctx, t.progress(&msg))
	}
	return t.TreeSource.Prefetch(ctx, keys)
}

// remoteFiles marks a source whose files are downloaded.
func (*treeSource) remoteFiles() {}

func ptr[T any](v T) *T { return &v }

func (t *treeSource) progress(message *atomic.Pointer[string]) func(gitproto.PackProgress) {
	rep := orNop(t.git.rep)
	var mu sync.Mutex
	attempt := 0
	var id string
	return func(p gitproto.PackProgress) {
		mu.Lock()
		defer mu.Unlock()
		if p.Attempt != attempt {
			attempt, id = p.Attempt, t.git.ids()
		}
		msg := *message.Load()
		if p.Total <= 0 && p.Bytes > 0 {
			msg = fmt.Sprintf("%s (%d bytes received)", msg, p.Bytes)
		}
		rep.Progress(report.Progress{
			ID: id, Stage: report.StageGitFetch, Package: t.key, Message: msg,
			Current: p.Objects, Total: p.Total, Unit: report.UnitObjects, Item: p.URL, Done: p.Done,
		}.ToHost())
	}
}
