// Package curseforge reads CurseForge (https://www.curseforge.com/minecraft-bedrock)
// with an API key that the host gives: the browsing feed of a search
// (prot/lip-tui.1.scd, "CurseForge"), the versions and the description of
// a project, and the versions and groups of the files of a project
// (prot/lip-package.7.scd, "CurseForge"). It keeps nothing on disk.
//
// A project is named by the package id curseforge.com/<id> (IsProject).
// Without an API key (a nil Reader) nothing is read: Client.Available is
// false and every read fails with catalog.ErrIndexUnavailable.
package curseforge

import (
	"context"
	"encoding/json"
	"errors"
	"fmt"
	"html"
	"io"
	"math"
	"net/http"
	"net/url"
	"regexp"
	"slices"
	"strconv"
	"strings"
	"sync"
	"time"

	"github.com/LiteLDev/lip/sdk/go/catalog"
	"github.com/LiteLDev/lip/sdk/go/engine"
	"github.com/LiteLDev/lip/sdk/go/httpclient"
	"github.com/LiteLDev/lip/sdk/go/semver"
)

const (
	// APIURL is where the CurseForge API is.
	APIURL = engine.CurseForgeAPI
	// Host is the host of the package ids of CurseForge projects.
	Host = "curseforge.com"
	// BedrockGameID is the game id of Minecraft Bedrock.
	BedrockGameID = 78022
	// PageSize is how many projects a page of the search API has at most.
	PageSize = 50
	// Limit is how many projects the search API gives at most, from the
	// first.
	Limit = 10000
	// MaxAge is how long a feed, the classes and the details of projects
	// are kept (catalog.DefaultMaxAge).
	MaxAge = catalog.DefaultMaxAge
	// RequestTimeout bounds each request to the API.
	RequestTimeout = catalog.RequestTimeout
)

// ClassSlugs are the slugs of the classes of Minecraft Bedrock whose
// content a feed lists.
var ClassSlugs = []string{"addons", "maps", "worlds", "texture-packs", "scripts"}

// installableTypes are the extensions of the files a listed project has
// among its latest files.
var installableTypes = []string{".mcaddon", ".mcpack", ".mcworld"}

// Reader reads a URL of the CurseForge API with the API key of the host
// (the header x-api-key), following redirects, and returns the body of a
// 2xx response.
type Reader = engine.CurseForgeReader

// HTTPReader is a Reader that sends HTTPS GET requests with hc (an HTTP
// client of httpclient.Transport and RequestTimeout when nil) and the
// header x-api-key; nil when apiKey is "", which reads nothing.
func HTTPReader(hc *http.Client, apiKey string) Reader {
	if apiKey == "" {
		return nil
	}
	if hc == nil {
		hc = &http.Client{Transport: httpclient.Transport, Timeout: RequestTimeout}
	}
	return func(ctx context.Context, u string) ([]byte, error) {
		req, err := http.NewRequestWithContext(ctx, http.MethodGet, u, nil)
		if err != nil {
			return nil, err
		}
		req.Header.Set("x-api-key", apiKey)
		req.Header.Set("Accept", "application/json")
		resp, err := hc.Do(req)
		if err != nil {
			return nil, err
		}
		defer resp.Body.Close()
		if resp.StatusCode < 200 || resp.StatusCode > 299 {
			_, _ = io.Copy(io.Discard, resp.Body)
			return nil, fmt.Errorf("GET %s: status %d", u, resp.StatusCode)
		}
		return io.ReadAll(resp.Body)
	}
}

var projectID = regexp.MustCompile(`(?i)^curseforge\.com/([1-9][0-9]*)$`)

// IsProject reports whether a package id (or identity, with "#<variant>")
// names a project of CurseForge: curseforge.com/<id>, compared ASCII
// case-insensitively, <id> a decimal number without leading zeros.
func IsProject(id string) bool { return ProjectID(id) != "" }

// ProjectID is the id of the project that a package id names, "" when it
// names none (IsProject).
func ProjectID(id string) string {
	id, _, _ = strings.Cut(strings.TrimSpace(id), "#")
	if m := projectID.FindStringSubmatch(id); m != nil {
		return m[1]
	}
	return ""
}

// FileInfo is what FileGroups reads of a file of a project.
type FileInfo = engine.CurseForgeFileInfo

// FileVersion is the version of the package of the file fileID of a
// project, whose release type (1 release, 2 beta, 3 alpha) is releaseType:
// <fileID>.0.0, -beta or -alpha.
func FileVersion(fileID, releaseType int64) string {
	return engine.CurseForgeFileVersion(fileID, releaseType)
}

// FileGroups are the files released together as the behavior pack and the
// resource pack of one add-on, which are one package: it maps the id of
// each file of such a pair to the ids of both, in ascending order
// (prot/lip-package.7.scd, "CurseForge").
func FileGroups(files []FileInfo) map[int64][]int64 { return engine.CurseForgeFileGroups(files) }

// Client reads CurseForge. Its zero value reads nothing.
type Client struct {
	// Read reads the API with the host's API key; nil reads nothing
	// (Available).
	Read Reader
	// Side and Platform are what the packages of the feed are listed for
	// (catalog.Package.Side and Platform); "" means catalog.DefaultSide and
	// catalog.DefaultPlatform.
	Side     string
	Platform string
	// Now tells the time; nil is time.Now.
	Now func() time.Time

	mu      sync.Mutex
	feeds   map[feedKey]*Feed
	classes *kept[map[int64]bool]
	details map[string]**kept[*Detail]
}

// NewClient is a client that reads with read.
func NewClient(read Reader) *Client { return &Client{Read: read} }

type feedKey struct{ search, sort string }

type kept[T any] struct {
	at   time.Time
	done chan struct{}
	val  T
	err  error
}

// Available reports whether CurseForge can be read: not without an API key.
func (c *Client) Available() bool { return c != nil && c.Read != nil }

func (c *Client) now() time.Time {
	if c.Now != nil {
		return c.Now()
	}
	return time.Now()
}

func (c *Client) fresh(at time.Time) bool { return c.now().Sub(at) <= MaxAge }

// errUnavailable is a failure to read CurseForge.
func errUnavailable(format string, args ...any) error {
	return fmt.Errorf("%w: "+format, append([]any{catalog.ErrIndexUnavailable}, args...)...)
}

// read reads a URL of the API as a JSON document.
func (c *Client) read(ctx context.Context, u string) (map[string]json.RawMessage, error) {
	if !c.Available() {
		return nil, errUnavailable("there is no CurseForge API key, so CurseForge cannot be read")
	}
	rctx, cancel := context.WithTimeout(ctx, RequestTimeout)
	defer cancel()
	body, err := c.Read(rctx, u)
	if err != nil {
		if ctx.Err() != nil {
			return nil, ctx.Err()
		}
		return nil, errUnavailable("could not read %s of CurseForge: %v", u, err)
	}
	var doc map[string]json.RawMessage
	if json.Unmarshal(body, &doc) != nil || doc == nil {
		return nil, errUnavailable("CurseForge answered %s in a form that is not read", u)
	}
	return doc, nil
}

// once runs load for a cached value in slot (which it reads and writes
// with c.mu held), sharing one load between callers and keeping its result
// for MaxAge; a failed load is not kept.
func once[T any](c *Client, ctx context.Context, slot func() **kept[T], load func(context.Context) (T, error)) (T, error) {
	c.mu.Lock()
	p := slot()
	k := *p
	if k != nil {
		select {
		case <-k.done:
			if k.err != nil || !c.fresh(k.at) {
				k = nil
			}
		default:
		}
	}
	if k == nil {
		k = &kept[T]{at: c.now(), done: make(chan struct{})}
		*p = k
		go func() {
			// The load outlives the caller that started it: another caller
			// may wait for it.
			k.val, k.err = load(context.WithoutCancel(ctx))
			close(k.done)
		}()
	}
	c.mu.Unlock()
	select {
	case <-k.done:
		return k.val, k.err
	case <-ctx.Done():
		var zero T
		return zero, ctx.Err()
	}
}

// Classes are the ids of the classes of Minecraft Bedrock whose slug is one
// of ClassSlugs.
func (c *Client) Classes(ctx context.Context) (map[int64]bool, error) {
	return once(c, ctx, func() **kept[map[int64]bool] { return &c.classes }, func(ctx context.Context) (map[int64]bool, error) {
		doc, err := c.read(ctx, fmt.Sprintf("%s/categories?gameId=%d&classesOnly=true", APIURL, BedrockGameID))
		if err != nil {
			return nil, err
		}
		var data []struct {
			ID   *json.Number `json:"id"`
			Slug *string      `json:"slug"`
		}
		_ = json.Unmarshal(doc["data"], &data)
		classes := map[int64]bool{}
		for _, d := range data {
			if d.ID == nil || d.Slug == nil {
				continue
			}
			if id, err := d.ID.Int64(); err == nil && slices.ContainsFunc(ClassSlugs, func(s string) bool {
				return strings.EqualFold(s, *d.Slug)
			}) {
				classes[id] = true
			}
		}
		return classes, nil
	})
}

// Feed is the feed of a search in an order (a sort of package catalog:
// catalog.SortRelevance and catalog.SortPopularity read the same feed,
// ordered by popularity; catalog.SortUpdated; catalog.SortNewest), kept for
// MaxAge. The search is trimmed of white space.
func (c *Client) Feed(search, sort string) *Feed {
	search = strings.TrimSpace(search)
	if sort != catalog.SortUpdated && sort != catalog.SortNewest {
		sort = catalog.SortPopularity
	}
	key := feedKey{search, sort}
	c.mu.Lock()
	defer c.mu.Unlock()
	if f := c.feeds[key]; f != nil && c.fresh(f.at) {
		return f
	}
	for k, f := range c.feeds {
		if !c.fresh(f.at) {
			delete(c.feeds, k)
		}
	}
	if c.feeds == nil {
		c.feeds = map[feedKey]*Feed{}
	}
	f := &Feed{client: c, search: search, sort: sort, at: c.now(), total: -1}
	c.feeds[key] = f
	return f
}

// Listing is what a feed read: the packages of the projects it lists, in
// the order of CurseForge, and whether every project of the order was read.
type Listing struct {
	Packages  []*catalog.Package
	Exhausted bool
}

// Feed is the projects of CurseForge that one search lists, in one order,
// read a page of the search API (PageSize projects) at a time, up to Limit.
// A project is listed when it is of one of the Classes and one of its
// latest files is a .mcaddon, .mcpack or .mcworld (compared ASCII
// case-insensitively). Its methods are safe for concurrent use.
type Feed struct {
	client *Client
	search string
	sort   string
	at     time.Time

	mu       sync.Mutex
	reading  *pageRead
	packages []*catalog.Package
	read     int
	total    int
}

// pageRead is the reading of one page: done is closed once err is set.
type pageRead struct {
	done chan struct{}
	err  error
}

// Listing is what was read.
func (f *Feed) Listing() Listing {
	f.mu.Lock()
	defer f.mu.Unlock()
	return Listing{Packages: slices.Clone(f.packages), Exhausted: f.exhausted()}
}

func (f *Feed) exhausted() bool { return f.total >= 0 && f.read >= min(f.total, Limit) }

// Reading reports whether a page is being read.
func (f *Feed) Reading() bool {
	f.mu.Lock()
	defer f.mu.Unlock()
	return f.reading != nil
}

// ReadNext reads the next page, unless every one was read; a call while a
// page is read waits for that one and returns its error. A page that cannot
// be read is catalog.ErrIndexUnavailable, and is read again on the next
// call.
func (f *Feed) ReadNext(ctx context.Context) error {
	f.mu.Lock()
	read := f.reading
	if read == nil {
		if f.exhausted() {
			f.mu.Unlock()
			return nil
		}
		read = &pageRead{done: make(chan struct{})}
		f.reading = read
		index := f.read
		go func() {
			read.err = f.readPage(context.WithoutCancel(ctx), index)
			f.mu.Lock()
			f.reading = nil
			f.mu.Unlock()
			close(read.done)
		}()
	}
	f.mu.Unlock()
	select {
	case <-read.done:
		return read.err
	case <-ctx.Done():
		return ctx.Err()
	}
}

// pageURL is the URL of the page of the search that starts at index.
func (f *Feed) pageURL(index int) string {
	field := 2
	switch f.sort {
	case catalog.SortUpdated:
		field = 3
	case catalog.SortNewest:
		field = 11
	}
	u := fmt.Sprintf("%s/mods/search?gameId=%d&sortField=%d&sortOrder=desc&index=%d&pageSize=%d",
		APIURL, BedrockGameID, field, index, PageSize)
	if f.search != "" {
		u += "&searchFilter=" + strings.ReplaceAll(url.QueryEscape(f.search), "+", "%20")
	}
	return u
}

func (f *Feed) readPage(ctx context.Context, index int) error {
	classes, err := f.client.Classes(ctx)
	if err != nil {
		return err
	}
	doc, err := f.client.read(ctx, f.pageURL(index))
	if err != nil {
		return err
	}
	var data []json.RawMessage
	if json.Unmarshal(doc["data"], &data) != nil || data == nil {
		return errUnavailable("CurseForge answered a search in a form that is not read")
	}
	count := len(data)
	total := index + count
	var pagination struct {
		TotalCount *json.Number `json:"totalCount"`
	}
	if json.Unmarshal(doc["pagination"], &pagination) == nil && pagination.TotalCount != nil {
		if n, err := pagination.TotalCount.Int64(); err == nil && n >= 0 && n <= math.MaxInt32 {
			total = int(n)
		}
	}
	// A short page is the last one, whatever the total says.
	if count < PageSize {
		total = index + count
	}
	side, platform := f.client.Side, f.client.Platform
	if side == "" {
		side = catalog.DefaultSide
	}
	if platform == "" {
		platform = catalog.DefaultPlatform()
	}
	var pkgs []*catalog.Package
	for _, raw := range data {
		if p := ProjectPackage(raw, classes, side, platform); p != nil {
			pkgs = append(pkgs, p)
		}
	}
	f.mu.Lock()
	f.packages = append(f.packages, pkgs...)
	f.read, f.total = index+count, total
	f.mu.Unlock()
	return nil
}

// project is the members of a project of the search API that are read.
type project struct {
	ID            *json.Number `json:"id"`
	ClassID       *json.Number `json:"classId"`
	Name          *string      `json:"name"`
	Summary       *string      `json:"summary"`
	DownloadCount *json.Number `json:"downloadCount"`
	DateModified  *string      `json:"dateModified"`
	DateCreated   *string      `json:"dateCreated"`
	Links         *struct {
		WebsiteURL *string `json:"websiteUrl"`
	} `json:"links"`
	Logo *struct {
		ThumbnailURL *string `json:"thumbnailUrl"`
	} `json:"logo"`
	Authors []struct {
		Name *string `json:"name"`
	} `json:"authors"`
	Categories []struct {
		Slug *string `json:"slug"`
	} `json:"categories"`
	LatestFilesIndexes []struct {
		Filename    *string `json:"filename"`
		GameVersion *string `json:"gameVersion"`
	} `json:"latestFilesIndexes"`
}

// ProjectPackage is a project of a page of the search API as a package of
// the catalogue for side and platform, or nil when a feed does not list it
// (Feed). Its Identifier is curseforge.com/<id>; its GameVersions the games
// of its installable latest files (GameVersion), newest first; its Tags the
// slugs of its categories; its Owner and Author the first author; its
// Downloads the downloadCount rounded down; its ProjectURL the websiteUrl
// when it is https. It has no versions: Client.Detail reads them.
func ProjectPackage(raw json.RawMessage, classes map[int64]bool, side, platform string) *catalog.Package {
	var p project
	if json.Unmarshal(raw, &p) != nil || p.ID == nil || p.ClassID == nil {
		return nil
	}
	id, err := strconv.ParseInt(p.ID.String(), 10, 64)
	class, err2 := strconv.ParseInt(p.ClassID.String(), 10, 64)
	if err != nil || err2 != nil || id <= 0 || !classes[class] {
		return nil
	}
	var games []string
	installable := false
	for _, f := range p.LatestFilesIndexes {
		if f.Filename == nil || !slices.ContainsFunc(installableTypes, func(t string) bool {
			return len(*f.Filename) >= len(t) && strings.EqualFold((*f.Filename)[len(*f.Filename)-len(t):], t)
		}) {
			continue
		}
		installable = true
		if f.GameVersion != nil {
			if g := GameVersion(*f.GameVersion); g != "" && !slices.Contains(games, g) {
				games = append(games, g)
			}
		}
	}
	if !installable {
		return nil
	}
	slices.SortStableFunc(games, func(a, b string) int { return catalog.CompareVersions(b, a) })
	tags := []string{}
	for _, c := range p.Categories {
		if c.Slug != nil && *c.Slug != "" && !slices.Contains(tags, *c.Slug) {
			tags = append(tags, *c.Slug)
		}
	}
	identifier := Host + "/" + strconv.FormatInt(id, 10)
	pkg := &catalog.Package{
		Identifier:   identifier,
		Name:         identifier,
		Tags:         tags,
		Side:         []string{side},
		Platform:     []string{platform},
		GameVersions: games,
		Deps:         map[string]string{},
		Versions:     []string{},
		LLRanges:     []string{},
		Variants:     []catalog.Variant{},
		Kinds:        []string{},
	}
	if p.Name != nil && *p.Name != "" {
		pkg.Name = *p.Name
	}
	if p.Summary != nil {
		pkg.Description, pkg.FullDescription = *p.Summary, *p.Summary
	}
	if len(p.Authors) > 0 && p.Authors[0].Name != nil {
		pkg.Owner, pkg.Author = *p.Authors[0].Name, *p.Authors[0].Name
	}
	if p.Links != nil && p.Links.WebsiteURL != nil && strings.HasPrefix(*p.Links.WebsiteURL, "https://") {
		pkg.ProjectURL = *p.Links.WebsiteURL
	}
	if p.Logo != nil && p.Logo.ThumbnailURL != nil && strings.HasPrefix(*p.Logo.ThumbnailURL, "https://") {
		pkg.AvatarURL = *p.Logo.ThumbnailURL
	}
	if p.DownloadCount != nil {
		if n, err := p.DownloadCount.Float64(); err == nil && n > 0 && !math.IsInf(n, 0) {
			pkg.Downloads = math.Floor(n)
		}
	}
	if p.DateModified != nil {
		pkg.Updated = *p.DateModified
	}
	if p.DateCreated != nil {
		pkg.Created = *p.DateCreated
	}
	return pkg
}

var gameVersion = regexp.MustCompile(`^([0-9]+)\.([0-9]+)(?:\.([0-9]+))?$`)

// GameVersion is a game version of CurseForge as the catalogue names it:
// 1.B.C for 1.B.C, 1.B.0 for 1.B, and 1.A.B for A.B and A.B.C when A is not
// 1 (CurseForge names the game 1.26.60 as 26.60), leading zeros dropped; ""
// for what is not one (prot/lip-package.7.scd, "CurseForge").
func GameVersion(v string) string {
	m := gameVersion.FindStringSubmatch(v)
	if m == nil {
		return ""
	}
	trim := func(s string) string {
		s = strings.TrimLeft(s, "0")
		if s == "" {
			return "0"
		}
		return s
	}
	first, second, third := trim(m[1]), trim(m[2]), "0"
	if m[3] != "" {
		third = trim(m[3])
	}
	if first == "1" {
		return "1." + second + "." + third
	}
	return "1." + first + "." + second
}

// Detail is a project as a package: its versions, the packages of its
// installable files, and its description as its README.
type Detail struct {
	// ID is curseforge.com/<id>.
	ID string `json:"id"`
	// Versions are the versions of its packages (FileVersion of each
	// installable file), from the highest to the lowest.
	Versions []string `json:"versions"`
	// Readme is its description as plain text (PlainText); "" when it has
	// none or it cannot be read.
	Readme string `json:"readme,omitempty"`
}

// LatestVersion is the highest version that is not a prerelease, else the
// highest; "" for none.
func (d *Detail) LatestVersion() string { return catalog.PickTargetVersion(d.Versions) }

// Detail reads a project: its installable files (an available .mcaddon,
// .mcpack or .mcworld with an https:// download URL, or for a project of
// the class "Shaders" of Minecraft (Java Edition) a .zip) as versions, read
// a page of 50 at a time, and its description. It is kept for MaxAge. A
// project of another game is catalog.ErrPackageNotFound; a failure to read
// it is catalog.ErrIndexUnavailable, or the context's error.
func (c *Client) Detail(ctx context.Context, id string) (*Detail, error) {
	project := ProjectID(id)
	if project == "" {
		return nil, fmt.Errorf("%w: %s is no project of CurseForge", catalog.ErrPackageNotFound, id)
	}
	slot := func() **kept[*Detail] {
		if c.details == nil {
			c.details = map[string]**kept[*Detail]{}
		}
		if c.details[project] == nil {
			c.details[project] = new(*kept[*Detail])
		}
		return c.details[project]
	}
	return once(c, ctx, slot, func(ctx context.Context) (*Detail, error) { return c.readDetail(ctx, project) })
}

const (
	javaGameID   = 432
	shadersClass = 6552
	filesPage    = 50
)

func (c *Client) readDetail(ctx context.Context, project string) (*Detail, error) {
	id := Host + "/" + project
	doc, err := c.read(ctx, APIURL+"/mods/"+project)
	if err != nil {
		return nil, err
	}
	var info struct {
		GameID  *json.Number `json:"gameId"`
		ClassID *json.Number `json:"classId"`
	}
	if json.Unmarshal(doc["data"], &info) != nil || info.GameID == nil {
		return nil, errUnavailable("CurseForge describes the project %s in a form that is not read", id)
	}
	game, _ := strconv.ParseInt(info.GameID.String(), 10, 64)
	class := int64(0)
	if info.ClassID != nil {
		class, _ = strconv.ParseInt(info.ClassID.String(), 10, 64)
	}
	shaders := game == javaGameID && class == shadersClass
	if game != BedrockGameID && !shaders {
		return nil, fmt.Errorf("%w: the project %s of CurseForge is not one of Minecraft Bedrock",
			catalog.ErrPackageNotFound, id)
	}
	var vs []semver.Version
	for index := 0; ; index += filesPage {
		doc, err := c.read(ctx, fmt.Sprintf("%s/mods/%s/files?index=%d&pageSize=%d", APIURL, project, index, filesPage))
		if err != nil {
			return nil, err
		}
		var files []struct {
			ID          *json.Number `json:"id"`
			IsAvailable *bool        `json:"isAvailable"`
			DownloadURL *string      `json:"downloadUrl"`
			FileName    *string      `json:"fileName"`
			ReleaseType *json.Number `json:"releaseType"`
		}
		var raw []json.RawMessage
		if json.Unmarshal(doc["data"], &raw) != nil {
			return nil, errUnavailable("CurseForge lists the files of %s in a form that is not read", id)
		}
		_ = json.Unmarshal(doc["data"], &files)
		for _, f := range files {
			if f.ID == nil || f.IsAvailable == nil || !*f.IsAvailable || f.DownloadURL == nil ||
				!strings.HasPrefix(*f.DownloadURL, "https://") || f.FileName == nil || !installable(*f.FileName, shaders) {
				continue
			}
			fileID, err := strconv.ParseInt(f.ID.String(), 10, 64)
			if err != nil || fileID < 0 {
				continue
			}
			releaseType := int64(0)
			if f.ReleaseType != nil {
				releaseType, _ = strconv.ParseInt(f.ReleaseType.String(), 10, 64)
			}
			if v, err := semver.ParseStrict(FileVersion(fileID, releaseType)); err == nil &&
				!slices.ContainsFunc(vs, v.Equal) {
				vs = append(vs, v)
			}
		}
		// The API gives no file at or past Limit.
		if len(raw) < filesPage || index+2*filesPage > Limit {
			break
		}
	}
	slices.SortStableFunc(vs, func(a, b semver.Version) int { return semver.ComparePrecedence(b, a) })
	d := &Detail{ID: id, Versions: make([]string, len(vs))}
	for i, v := range vs {
		d.Versions[i] = v.String()
	}
	if doc, err := c.read(ctx, APIURL+"/mods/"+project+"/description"); err == nil {
		var text *string
		if json.Unmarshal(doc["data"], &text) == nil && text != nil {
			d.Readme = PlainText(*text)
		}
	} else if errors.Is(err, context.Canceled) || errors.Is(err, context.DeadlineExceeded) {
		return nil, err
	}
	return d, nil
}

// installable reports whether a file name is of an installable file: a
// .mcaddon, .mcpack or .mcworld, or a .zip for a project of shader packs.
func installable(name string, shaders bool) bool {
	types := installableTypes
	if shaders {
		types = []string{".zip"}
	}
	return slices.ContainsFunc(types, func(t string) bool {
		return len(name) > len(t) && strings.EqualFold(name[len(name)-len(t):], t)
	})
}

var (
	blockEnd    = regexp.MustCompile(`(?i)<\s*(br\s*/?|/\s*(p|div|li|h[1-6]|tr|ul|ol|table|blockquote|pre))\s*>`)
	tag         = regexp.MustCompile(`<[^>]*>`)
	blankLines  = regexp.MustCompile(`\n{3,}`)
	lineBreakCR = strings.NewReplacer("\r", "")
)

// PlainText is the text of HTML: its tags removed, a line break for each
// break and end of a block, its entities decoded, each line trimmed, and no
// more than one empty line in a row.
func PlainText(h string) string {
	text := blockEnd.ReplaceAllString(h, "\n")
	text = tag.ReplaceAllString(text, "")
	text = lineBreakCR.Replace(html.UnescapeString(text))
	lines := strings.Split(text, "\n")
	for i, l := range lines {
		lines[i] = strings.TrimSpace(l)
	}
	return strings.TrimSpace(blankLines.ReplaceAllString(strings.Join(lines, "\n"), "\n\n"))
}
