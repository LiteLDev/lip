package catalog

import (
	"context"
	"encoding/json"
	"errors"
	"fmt"
	"io"
	"math"
	"net/http"
	"os"
	"path/filepath"
	"runtime"
	"strings"
	"sync"
	"time"

	"github.com/LiteLDev/lip/sdk/go/httpclient"
)

// Catalogue errors. Their text starts with a stable error code (ERR_*), which
// applications match on.
var (
	// ErrIndexTimeout: the whole catalogue did not load within the timeout.
	ErrIndexTimeout = errors.New("ERR_PKG_INDEX_TIMEOUT: the mod catalogue did not respond in time")
	// ErrIndexUnavailable: the catalogue could not be fetched.
	ErrIndexUnavailable = errors.New("ERR_PKG_INDEX_UNAVAILABLE")
	// ErrPackageNotFound: the catalogue has no such package.
	ErrPackageNotFound = errors.New("ERR_PKG_NOT_FOUND")
)

// DefaultBaseURL is the JSON of the catalogue of LeviLamina mods, version 5
// of the API of levimc.org (prot/lip-catalog.7.scd, "Files"): index.json
// and <id>/index.json below it. The SDK reads no other version.
const DefaultBaseURL = "https://levimc.org/api/v5/mods/"

// DefaultMCBaseURL is the directory of levimc.org's lists of versions of
// Minecraft: <kind>/versions/index.json below it, for the kinds "bds", "gdk"
// and "android" (prot/lip-catalog.7.scd, "Versions of the client").
const DefaultMCBaseURL = "https://levimc.org/api/v5/mc/"

const (
	defaultWorkers = 8
	// DefaultTimeout bounds fetching the whole catalogue.
	DefaultTimeout = 30 * time.Second
	// RequestTimeout bounds a single HTTP request to the catalogue.
	RequestTimeout = 20 * time.Second
	requestTimeout = RequestTimeout
)

// DefaultUserAgent is sent on requests when the caller does not supply a
// custom UserAgent or an HTTP client whose transport sets User-Agent.
const DefaultUserAgent = "lip-sdk-go (" + runtime.GOOS + "; " + runtime.GOARCH + ")"

// Client fetches the catalogue.
type Client struct {
	BaseURL   string
	HTTP      *http.Client
	UserAgent string
	Workers   int
	Timeout   time.Duration
	// Side is the side of the workspaces the application installs into
	// (SideClient or SideServer); "" means DefaultSide. Only packages with an
	// entry for it are fetched and offered.
	Side string
	// Platform is the platform it installs for, a .NET RID such as "win-x64";
	// "" means DefaultPlatform, that of this process. Only packages
	// with an entry for it are fetched and offered.
	Platform string
	// MCBaseURL is where the lists of versions of Minecraft are
	// (FetchGDKVersions, FetchAndroidVersions); "" means DefaultMCBaseURL.
	MCBaseURL string
}

// Target is the side and the platform the client installs for: Side and
// Platform, or their defaults.
func (c *Client) Target() (side, platform string) {
	side, platform = strings.TrimSpace(c.Side), strings.TrimSpace(c.Platform)
	if side == "" {
		side = DefaultSide
	}
	if platform == "" {
		platform = DefaultPlatform()
	}
	return side, platform
}

// ParsePackage is ParsePackageFor for the side and the platform of the client
// (Target).
func (c *Client) ParsePackage(d *Detail) (*Package, bool) {
	side, platform := c.Target()
	return ParsePackageFor(d, side, platform)
}

// Build is BuildFor for the side and the platform of the client (Target).
func (c *Client) Build(details []*Detail) *Index {
	side, platform := c.Target()
	return BuildFor(details, side, platform)
}

// NewClient returns a client for the public catalogue with a stdlib HTTP
// client (httpclient.Transport, whose proxy is httpclient.Proxy;
// RequestTimeout) and DefaultUserAgent.
func NewClient() *Client {
	return &Client{
		BaseURL:   DefaultBaseURL,
		HTTP:      &http.Client{Transport: httpclient.Transport, Timeout: RequestTimeout},
		UserAgent: DefaultUserAgent,
		Workers:   defaultWorkers,
		Timeout:   DefaultTimeout,
	}
}

// NewClientWithHTTP returns a client for the public catalogue backed by hc
// (defaulting to the client of NewClient when nil).
func NewClientWithHTTP(hc *http.Client) *Client {
	if hc == nil {
		return NewClient()
	}
	return &Client{
		BaseURL: DefaultBaseURL,
		HTTP:    hc,
		Workers: defaultWorkers,
		Timeout: DefaultTimeout,
	}
}

func (c *Client) base() string {
	if strings.TrimSpace(c.BaseURL) == "" {
		return DefaultBaseURL
	}
	return c.BaseURL
}

func (c *Client) mcBase() string {
	if strings.TrimSpace(c.MCBaseURL) == "" {
		return DefaultMCBaseURL
	}
	return c.MCBaseURL
}

// mcURL is the URL of the list of versions of kind ("gdk", "android").
func (c *Client) mcURL(kind string) string {
	return strings.TrimRight(c.mcBase(), "/") + "/" + kind + "/versions/index.json"
}

func (c *Client) getJSON(ctx context.Context, url string, out any) error {
	_, _, err := c.getJSONIfChanged(ctx, url, Validator{}, out)
	return err
}

// Validator is what a response said to revalidate it with: its ETag and
// Last-Modified headers.
type Validator struct {
	ETag         string `json:"etag,omitempty"`
	LastModified string `json:"lastModified,omitempty"`
}

func (v Validator) empty() bool { return v.ETag == "" && v.LastModified == "" }

// Validators are the validators of the catalogue's documents, by URL.
type Validators map[string]Validator

// getJSONIfChanged fetches url into out, conditionally when prev is not
// empty (If-None-Match, If-Modified-Since): notModified reports a 304, when
// out is left as it is. It returns the validator of the response (prev
// again after a 304 that sends none).
func (c *Client) getJSONIfChanged(ctx context.Context, url string, prev Validator, out any) (notModified bool, v Validator, err error) {
	req, err := http.NewRequestWithContext(ctx, http.MethodGet, url, nil)
	if err != nil {
		return false, Validator{}, err
	}
	if ua := strings.TrimSpace(c.UserAgent); ua != "" {
		req.Header.Set("User-Agent", ua)
	} else if c.HTTP == nil {
		req.Header.Set("User-Agent", DefaultUserAgent)
	}
	req.Header.Set("Cache-Control", "no-cache")
	if prev.ETag != "" {
		req.Header.Set("If-None-Match", prev.ETag)
	}
	if prev.LastModified != "" {
		req.Header.Set("If-Modified-Since", prev.LastModified)
	}
	hc := c.HTTP
	if hc == nil {
		hc = &http.Client{Transport: httpclient.Transport, Timeout: RequestTimeout}
	}
	resp, err := hc.Do(req)
	if err != nil {
		return false, Validator{}, err
	}
	defer resp.Body.Close()
	v = Validator{ETag: resp.Header.Get("ETag"), LastModified: resp.Header.Get("Last-Modified")}
	switch {
	case resp.StatusCode == http.StatusNotModified && !prev.empty():
		_, _ = io.Copy(io.Discard, resp.Body)
		if v.empty() {
			v = prev
		}
		return true, v, nil
	case resp.StatusCode == http.StatusNotFound:
		_, _ = io.Copy(io.Discard, resp.Body)
		return false, Validator{}, fmt.Errorf("%w: %s", ErrPackageNotFound, url)
	case resp.StatusCode != http.StatusOK:
		_, _ = io.Copy(io.Discard, resp.Body)
		return false, Validator{}, fmt.Errorf("fetch %s: status %d", url, resp.StatusCode)
	}
	return false, v, json.NewDecoder(resp.Body).Decode(out)
}

type indexDoc struct {
	Mods []indexMod `json:"mods"`
}

// UnmarshalJSON reads index.json as prot/lip-catalog.7.scd, "Members",
// reads it: a "mods" that is not an array is missing.
func (doc *indexDoc) UnmarshalJSON(b []byte) error {
	var members map[string]json.RawMessage
	if err := json.Unmarshal(b, &members); err != nil {
		return err
	}
	*doc = indexDoc{}
	var mods []json.RawMessage
	if json.Unmarshal(members["mods"], &mods) != nil {
		return nil
	}
	doc.Mods = make([]indexMod, len(mods))
	for i, m := range mods {
		if err := json.Unmarshal(m, &doc.Mods[i]); err != nil {
			return err
		}
	}
	return nil
}

// IndexStats is what the catalogue index says of a mod's popularity: its
// download count (0 when the index gives none) and its Rank among all the
// mods of the index.
type IndexStats struct {
	Downloads float64 `json:"downloads"`
	Rank
}

// indexStats maps the ids of the index to their IndexStats.
type indexStats map[string]IndexStats

// of is the IndexStats of id, or nil when the index does not have it.
func (m indexStats) of(id string) *IndexStats {
	if s, ok := m[id]; ok {
		return &s
	}
	return nil
}

// indexMod is a mod of index.json.
type indexMod struct {
	ID          string   `json:"id"`
	Description string   `json:"description"`
	Side        []string `json:"side"`
	Platform    []string `json:"platform"`
	Stars       float64  `json:"stars"`
	Downloads   *float64 `json:"downloads"`
}

// UnmarshalJSON reads a mod as prot/lip-catalog.7.scd, "Members", reads
// it: a member that is missing or not of its type is read as missing (an
// id as "", which leaves the mod out; stars as 0), and a mod that is not an
// object has no members. Ids are kept as given, not trimmed. Stars and
// downloads are non-negative integers, by their value (3.0 and 1e2 are 3
// and 100): one that is negative, has a fraction or is not a number is read
// as missing, stars as 0 and downloads as no download count (nil).
func (m *indexMod) UnmarshalJSON(b []byte) error {
	*m = indexMod{}
	var members map[string]json.RawMessage
	if json.Unmarshal(b, &members) != nil {
		return nil
	}
	_ = json.Unmarshal(members["id"], &m.ID)
	_ = json.Unmarshal(members["description"], &m.Description)
	m.Side = stringsMember(members["side"])
	m.Platform = stringsMember(members["platform"])
	if stars, ok := countMember(members["stars"]); ok {
		m.Stars = stars
	}
	if downloads, ok := countMember(members["downloads"]); ok {
		m.Downloads = &downloads
	}
	return nil
}

// countMember reads a stars or downloads member (prot/lip-catalog.7.scd,
// "Members"), and reports whether it is a count: a number whose value is a
// non-negative integer. A member that is missing, null, negative, has a
// fraction or is not a number is none.
func countMember(raw json.RawMessage) (float64, bool) {
	var v *float64
	if raw == nil || json.Unmarshal(raw, &v) != nil || v == nil || !isCount(*v) {
		return 0, false
	}
	return *v, true
}

// isCount reports whether v is a non-negative integer, as the stars and
// downloads of a mod must be.
func isCount(v float64) bool {
	return v >= 0 && v == math.Trunc(v) && !math.IsInf(v, 0)
}

// stringsMember is a member that is an array of strings, nil when it is
// missing or of another type.
func stringsMember(raw json.RawMessage) []string {
	var list []string
	if raw == nil || json.Unmarshal(raw, &list) != nil {
		return nil
	}
	return list
}

// mods is the mods of the index that a client of the catalogue reads, in
// their order: a mod whose id is empty, or equal, ASCII case-insensitively,
// to the id of a mod before it, is left out (prot/lip-catalog.7.scd,
// "Members").
func (doc *indexDoc) mods() []indexMod {
	out := make([]indexMod, 0, len(doc.Mods))
	seen := map[string]bool{}
	for _, m := range doc.Mods {
		key := asciiLower(m.ID)
		if m.ID == "" || seen[key] {
			continue
		}
		seen[key] = true
		out = append(out, m)
	}
	return out
}

// asciiLower maps the ASCII uppercase letters of s to lowercase, and
// nothing else.
func asciiLower(s string) string {
	b := []byte(s)
	for i, c := range b {
		if 'A' <= c && c <= 'Z' {
			b[i] = c + 'a' - 'A'
		}
	}
	return string(b)
}

// stats maps each id of the index to its IndexStats, ranked among every
// mod of the index (Ranks, prot/lip-catalog.7.scd, "Popularity"). Stars
// and downloads that are not non-negative integers are missing
// (UnmarshalJSON reads them so; stats checks again for mods made another
// way): missing stars are 0, and a mod without a download count has 0.
func (doc *indexDoc) stats() indexStats {
	mods := doc.mods()
	stars := make([]float64, len(mods))
	downloads := make([]float64, len(mods))
	for i, m := range mods {
		if isCount(m.Stars) {
			stars[i] = m.Stars
		}
		if m.Downloads != nil && isCount(*m.Downloads) {
			downloads[i] = *m.Downloads
		}
	}
	ranks := Ranks(stars, downloads)
	out := indexStats{}
	for i, m := range mods {
		out[m.ID] = IndexStats{Downloads: downloads[i], Rank: ranks[i]}
	}
	return out
}

// descriptions maps each id of the index to the description it lists
// (cut to 200 characters: what the site searches).
func (doc *indexDoc) descriptions() map[string]string {
	out := map[string]string{}
	for _, m := range doc.mods() {
		out[m.ID] = m.Description
	}
	return out
}

// installableIdentifiers lists, in the index's order, the catalogue entries
// whose latest version has an entry for side and platform (the launcher
// installs for the client on its own platform only).
func installableIdentifiers(doc *indexDoc, side, platform string) []string {
	out := []string{}
	for _, m := range doc.mods() {
		hasSide, hasPlatform := false, false
		for _, s := range m.Side {
			hasSide = hasSide || strings.EqualFold(strings.TrimSpace(s), side)
		}
		for _, p := range m.Platform {
			hasPlatform = hasPlatform || strings.EqualFold(strings.TrimSpace(p), platform)
		}
		if hasSide && hasPlatform {
			out = append(out, m.ID)
		}
	}
	return out
}

// FetchDetails fetches the catalogue: its index, then the detail of every
// package the client can install (an entry for its side and platform, Target,
// in its latest version) with a pool of workers. Each detail
// gets the index's description (CatalogDescription). The details
// come in the index's order. Details that fail are skipped (reused from
// previous when given); the fetch fails only when every detail failed. It
// times out with ErrIndexTimeout.
func (c *Client) FetchDetails(ctx context.Context, previous map[string]*Detail) ([]*Detail, error) {
	r, err := c.Revalidate(ctx, Snapshot{Details: previous})
	if err != nil {
		return nil, err
	}
	return r.List, nil
}

// Snapshot is a catalogue fetched before: its details by id, the index
// document and the validators of its documents, for Revalidate.
type Snapshot struct {
	Details    map[string]*Detail
	Index      *indexDoc
	Validators Validators
}

// Revalidated is the catalogue Revalidate fetched: the details in the
// index's order, and the snapshot to revalidate it with next time.
type Revalidated struct {
	List []*Detail
	Snapshot
}

// Revalidate is FetchDetails asking again only for what changed: each
// document of prev that has a validator is fetched conditionally, and one
// the server says is not modified (304) is taken from prev.
func (c *Client) Revalidate(ctx context.Context, prev Snapshot) (Revalidated, error) {
	previous := prev.Details
	validators := Validators{}
	var vmu sync.Mutex
	setValidator := func(url string, v Validator) {
		if v.empty() {
			return
		}
		vmu.Lock()
		validators[url] = v
		vmu.Unlock()
	}
	timeout := c.Timeout
	if timeout <= 0 {
		timeout = DefaultTimeout
	}
	ctx2, cancel := context.WithTimeout(ctx, timeout)
	defer cancel()
	wrap := func(err error) error {
		if ctx.Err() != nil {
			return ctx.Err()
		}
		if errors.Is(ctx2.Err(), context.DeadlineExceeded) {
			return ErrIndexTimeout
		}
		return fmt.Errorf("%w: %v", ErrIndexUnavailable, err)
	}
	var doc indexDoc
	indexURL := strings.TrimRight(c.base(), "/") + "/index.json"
	indexPrev := Validator{}
	if prev.Index != nil {
		indexPrev = prev.Validators[indexURL]
	}
	notModified, v, err := c.getJSONIfChanged(ctx2, indexURL, indexPrev, &doc)
	if err != nil {
		return Revalidated{}, wrap(err)
	}
	if notModified {
		doc = *prev.Index
	}
	setValidator(indexURL, v)
	side, platform := c.Target()
	ids := installableIdentifiers(&doc, side, platform)
	descriptions := doc.descriptions()
	stats := doc.stats()
	workers := c.Workers
	if workers <= 0 {
		workers = defaultWorkers
	}
	workers = min(workers, len(ids))
	var (
		mu      sync.Mutex
		next    int
		slots   = make([]*Detail, len(ids))
		fetched int
		wg      sync.WaitGroup
	)
	for w := 0; w < workers; w++ {
		wg.Add(1)
		go func() {
			defer wg.Done()
			for {
				mu.Lock()
				if next >= len(ids) || ctx2.Err() != nil {
					mu.Unlock()
					return
				}
				i, id := next, ids[next]
				next++
				mu.Unlock()
				var detailPrev Validator
				if previous[id] != nil {
					detailPrev = prev.Validators[DetailURL(c.base(), id)]
				}
				d, notModified, v, err := c.fetchDetailIfChanged(ctx2, id, detailPrev)
				if err == nil && notModified {
					cp := *previous[id]
					d = &cp
				}
				if err == nil {
					setValidator(DetailURL(c.base(), id), v)
				}
				mu.Lock()
				switch {
				case err == nil:
					d.CatalogDescription = descriptions[id]
					d.CatalogStats = stats.of(id)
					slots[i] = d
					fetched++
				case previous[id] != nil:
					cp := *previous[id]
					cp.CatalogDescription = descriptions[id]
					cp.CatalogStats = stats.of(id)
					slots[i] = &cp
				}
				mu.Unlock()
			}
		}()
	}
	wg.Wait()
	if ctx2.Err() != nil {
		return Revalidated{}, wrap(ctx2.Err())
	}
	if len(ids) > 0 && fetched == 0 {
		return Revalidated{}, wrap(errors.New("failed to fetch the package details"))
	}
	out := make([]*Detail, 0, len(slots))
	byID := make(map[string]*Detail, len(slots))
	for _, d := range slots {
		if d != nil {
			out = append(out, d)
			byID[d.ID] = d
		}
	}
	return Revalidated{List: out, Snapshot: Snapshot{Details: byID, Index: &doc, Validators: validators}}, nil
}

func (c *Client) fetchDetail(ctx context.Context, identifier string) (*Detail, error) {
	d, _, _, err := c.fetchDetailIfChanged(ctx, identifier, Validator{})
	return d, err
}

// fetchDetailIfChanged fetches a detail, conditionally with prev: a 304
// returns notModified and no detail.
func (c *Client) fetchDetailIfChanged(ctx context.Context, identifier string, prev Validator) (*Detail, bool, Validator, error) {
	u := DetailURL(c.base(), identifier)
	if u == "" {
		return nil, false, Validator{}, ErrPackageNotFound
	}
	var d Detail
	notModified, v, err := c.getJSONIfChanged(ctx, u, prev, &d)
	if err != nil {
		return nil, false, Validator{}, err
	}
	if notModified {
		return nil, true, v, nil
	}
	// A document without "id" is not a detail.
	if strings.TrimSpace(d.ID) == "" {
		return nil, false, Validator{}, fmt.Errorf("%w: %s has no package id", ErrPackageNotFound, u)
	}
	return &d, false, v, nil
}

// FetchDetail fetches one package's detail directly. A missing package is
// ErrPackageNotFound; other failures are ErrIndexUnavailable.
func (c *Client) FetchDetail(ctx context.Context, identifier string) (*Detail, error) {
	ctx2, cancel := context.WithTimeout(ctx, requestTimeout)
	defer cancel()
	d, err := c.fetchDetail(ctx2, identifier)
	switch {
	case err == nil:
		return d, nil
	case errors.Is(err, ErrPackageNotFound):
		return nil, err
	case ctx.Err() != nil:
		return nil, ctx.Err()
	}
	return nil, fmt.Errorf("%w: %v", ErrIndexUnavailable, err)
}

// FetchIndexStats fetches the catalogue index and gives each mod's
// downloads and rank among all its mods (IndexStats), by id.
func (c *Client) FetchIndexStats(ctx context.Context) (map[string]IndexStats, error) {
	ctx2, cancel := context.WithTimeout(ctx, requestTimeout)
	defer cancel()
	var doc indexDoc
	if err := c.getJSON(ctx2, strings.TrimRight(c.base(), "/")+"/index.json", &doc); err != nil {
		if ctx.Err() != nil {
			return nil, ctx.Err()
		}
		return nil, fmt.Errorf("%w: %v", ErrIndexUnavailable, err)
	}
	return doc.stats(), nil
}

// Cache keeps the fetched catalogue on disk so that commands do not fetch
// every package each time (a full fetch takes many seconds). The details
// keep the index's order. The single files a Source reads besides
// (LeviLamina's file, the lists of versions of the client) are kept in it
// too. A cache that another version of the SDK wrote, without the API
// version it is of (cacheAPI), is not read.
type Cache struct {
	Path string
}

// cacheAPI is the version of the API of levimc.org that a cache holds the
// documents of: a cache without it (or with another) is discarded.
const cacheAPI = 5

// errCacheAPI: the cache holds documents of another version of the API.
var errCacheAPI = errors.New("catalog: the cache is of another version of the catalogue")

type cacheDoc struct {
	// API is cacheAPI.
	API       int       `json:"api"`
	FetchedAt time.Time `json:"fetchedAt"`
	Details   []*Detail `json:"details"`
	// Index and Validators let Source revalidate the copy (Revalidate);
	// absent in a cache written before they were kept.
	Index      *indexDoc  `json:"index,omitempty"`
	Validators Validators `json:"validators,omitempty"`
	// Documents are the other files Source read, by URL.
	Documents map[string]*cachedDocument `json:"documents,omitempty"`
}

// cachedDocument is a file of levimc.org as Source last read it.
type cachedDocument struct {
	FetchedAt time.Time       `json:"fetchedAt"`
	Validator Validator       `json:"validator"`
	Body      json.RawMessage `json:"body"`
}

// Load returns the cached details and when they were fetched.
func (c Cache) Load() ([]*Detail, time.Time, error) {
	doc, err := c.load()
	if err != nil {
		return nil, time.Time{}, err
	}
	return doc.Details, doc.FetchedAt, nil
}

func (c Cache) load() (*cacheDoc, error) {
	b, err := os.ReadFile(c.Path)
	if err != nil {
		return nil, err
	}
	var doc cacheDoc
	if err := json.Unmarshal(b, &doc); err != nil {
		return nil, err
	}
	if doc.API != cacheAPI {
		return nil, errCacheAPI
	}
	return &doc, nil
}

// Save writes details (without READMEs) to the cache, keeping the other
// files it has.
func (c Cache) Save(details []*Detail, at time.Time) error {
	return c.save(details, at, nil, nil)
}

func (c Cache) save(details []*Detail, at time.Time, index *indexDoc, validators Validators) error {
	slim := make([]*Detail, 0, len(details))
	for _, d := range details {
		if d == nil {
			continue
		}
		cp := *d
		cp.Readmes = nil
		slim = append(slim, &cp)
	}
	doc := &cacheDoc{API: cacheAPI, FetchedAt: at, Details: slim, Index: index, Validators: validators}
	if old, err := c.load(); err == nil {
		doc.Documents = old.Documents
	}
	return c.write(doc)
}

func (c Cache) write(doc *cacheDoc) error {
	doc.API = cacheAPI
	b, err := json.Marshal(doc)
	if err != nil {
		return err
	}
	return writeFileAtomic(c.Path, b, 0o644)
}

// saveDocument keeps a file of levimc.org in the cache, beside what it
// holds.
func (c Cache) saveDocument(url string, d *cachedDocument) error {
	doc, err := c.load()
	if err != nil {
		doc = &cacheDoc{}
	}
	if doc.Documents == nil {
		doc.Documents = map[string]*cachedDocument{}
	}
	doc.Documents[url] = d
	return c.write(doc)
}

func writeFileAtomic(path string, data []byte, perm os.FileMode) error {
	dir := filepath.Dir(path)
	if err := os.MkdirAll(dir, 0o755); err != nil {
		return err
	}
	f, err := os.CreateTemp(dir, filepath.Base(path)+".*.tmp")
	if err != nil {
		return err
	}
	tmp := f.Name()
	_, werr := f.Write(data)
	if werr == nil {
		werr = f.Sync()
	}
	if cerr := f.Close(); werr == nil {
		werr = cerr
	}
	if werr == nil {
		werr = os.Chmod(tmp, perm)
	}
	if werr == nil {
		werr = os.Rename(tmp, path)
	}
	if werr != nil {
		_ = os.Remove(tmp)
		return werr
	}
	return nil
}

// DefaultMaxAge is how long a fetched catalogue is used without asking the
// server again; after it, Source revalidates the copy (ETag/Last-Modified).
const DefaultMaxAge = 10 * time.Minute

// Source loads the catalogue from the cache while it is fresh (MaxAge),
// otherwise revalidates it with the network, refreshing the cache: only the
// documents the server says changed are downloaded again. When the network
// fails, the cached copy is used, however old.
type Source struct {
	Client *Client
	Cache  *Cache
	// MaxAge is how long the cached copy is fresh; 0 is DefaultMaxAge, a
	// negative value never fresh.
	MaxAge time.Duration
	Now    func() time.Time
}

func (s *Source) now() time.Time {
	if s.Now != nil {
		return s.Now()
	}
	return time.Now()
}

func (s *Source) maxAge() time.Duration {
	if s.MaxAge == 0 {
		return DefaultMaxAge
	}
	return s.MaxAge
}

// Load returns the catalogue. With refresh, or when the cache is older
// than MaxAge, it is revalidated; when that fails and a cached copy exists,
// the cached copy is returned with stale set.
func (s *Source) Load(ctx context.Context, refresh bool) (idx *Index, fetchedAt time.Time, stale bool, err error) {
	client := s.Client
	if client == nil {
		client = NewClient()
	}
	var cached *cacheDoc
	if s.Cache != nil {
		if doc, e := s.Cache.load(); e == nil {
			cached, fetchedAt = doc, doc.FetchedAt
			at, maxAge := doc.FetchedAt, s.maxAge()
			if !refresh && maxAge > 0 && s.now().Sub(at) < maxAge && at.Before(s.now().Add(time.Minute)) {
				return client.Build(doc.Details), at, false, nil
			}
		}
	}
	prev := Snapshot{Details: map[string]*Detail{}}
	if cached != nil {
		for _, d := range cached.Details {
			if d != nil {
				prev.Details[d.ID] = d
			}
		}
		prev.Index, prev.Validators = cached.Index, cached.Validators
	}
	r, ferr := client.Revalidate(ctx, prev)
	if ferr != nil {
		if ctx.Err() == nil && cached != nil && len(cached.Details) > 0 {
			return client.Build(cached.Details), fetchedAt, true, ferr
		}
		return nil, time.Time{}, false, ferr
	}
	at := s.now()
	if s.Cache != nil {
		_ = s.Cache.save(r.List, at, r.Index, r.Validators)
	}
	return client.Build(r.List), at, false, nil
}
