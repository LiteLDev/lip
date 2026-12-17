package catalog

import (
	"bytes"
	"context"
	"encoding/json"
	"errors"
	"fmt"
	"io"
	"math"
	"net/http"
	"net/url"
	"os"
	"path/filepath"
	"sort"
	"strings"
	"sync"
	"time"
	"unicode"

	lip "github.com/LiteLDev/lip/sdk/go"
	"github.com/LiteLDev/lip/sdk/go/host"
	"github.com/LiteLDev/lip/sdk/go/internal/depkind"
	"github.com/LiteLDev/lip/sdk/go/internal/fetch"
	"github.com/LiteLDev/lip/sdk/go/internal/fsutil"
	"github.com/LiteLDev/lip/sdk/go/internal/hostenv"
	"github.com/LiteLDev/lip/sdk/go/internal/httpclient"
	"github.com/LiteLDev/lip/sdk/go/versions"
)

const (
	defaultBaseURLStr   = "https://levimc.org/api/v5/mods/"
	defaultMCBaseURLStr = "https://levimc.org/api/v5/mc/"
	leviLaminaID        = "github.com/LiteLDev/LeviLamina"
	defaultMaxAgeSec    = 600
	defaultWorkers      = 8
	loadTimeout         = 30 * time.Second
	requestTimeout      = 20 * time.Second
)

// Open creates a CatalogClient for options using host.
func Open(options CatalogOptions, h host.Host) *CatalogClient {
	base := options.BaseURL
	if base == nil {
		u, _ := url.Parse(defaultBaseURLStr)
		base = u
	} else {
		cp := *base
		if !strings.HasSuffix(cp.Path, "/") {
			cp.Path += "/"
		}
		base = &cp
	}
	side := strings.TrimSpace(options.Side)
	if side == "" {
		side = "client"
	}
	platform := strings.TrimSpace(options.Platform)
	if platform == "" {
		platform = hostenv.Platform(h.Environment)
	}
	maxAge := options.MaxAge
	if maxAge <= 0 {
		maxAge = defaultMaxAgeSec
	}
	return &CatalogClient{
		BaseURL:  base,
		Side:     side,
		Platform: platform,
		MaxAge:   maxAge,
		host:     h,
		mem:      map[string]memEntry{},
	}
}

func (c *CatalogClient) now() time.Time {
	if c.nowFn != nil {
		return c.nowFn()
	}
	return time.Now()
}

func (c *CatalogClient) baseStr() string {
	if c.BaseURL == nil {
		return defaultBaseURLStr
	}
	return strings.TrimRight(c.BaseURL.String(), "/") + "/"
}

func (c *CatalogClient) mcBaseStr() string {
	if c.BaseURL != nil {
		s := strings.TrimRight(c.BaseURL.String(), "/")
		if strings.HasSuffix(s, "/mods") {
			return strings.TrimSuffix(s, "/mods") + "/mc/"
		}
	}
	return defaultMCBaseURLStr
}

func (c *CatalogClient) maxAgeDur() time.Duration {
	if c.MaxAge <= 0 {
		return time.Duration(defaultMaxAgeSec) * time.Second
	}
	return time.Duration(c.MaxAge) * time.Second
}

type httpMeta struct {
	Fetched      time.Time `json:"fetched"`
	ETag         string    `json:"etag,omitempty"`
	LastModified string    `json:"last_modified,omitempty"`
}

func (c *CatalogClient) readCache(rawURL string) (body []byte, meta httpMeta, ok bool) {
	c.mu.Lock()
	if e, exists := c.mem[rawURL]; exists {
		c.mu.Unlock()
		return e.body, httpMeta{Fetched: e.fetched, ETag: e.etag, LastModified: e.lastModified}, true
	}
	c.mu.Unlock()

	cacheDir := hostenv.CacheDir(c.host.Environment)
	if cacheDir == "" {
		return nil, httpMeta{}, false
	}
	key := fetch.HTTPKey(rawURL)
	body, err := os.ReadFile(filepath.Join(cacheDir, key))
	if err != nil {
		return nil, httpMeta{}, false
	}
	if mb, err := os.ReadFile(filepath.Join(cacheDir, key+".meta")); err == nil {
		_ = json.Unmarshal(mb, &meta)
	}
	return body, meta, true
}

func (c *CatalogClient) writeCache(rawURL string, body []byte, meta httpMeta) {
	c.mu.Lock()
	if c.mem == nil {
		c.mem = map[string]memEntry{}
	}
	c.mem[rawURL] = memEntry{body: body, fetched: meta.Fetched, etag: meta.ETag, lastModified: meta.LastModified}
	c.mu.Unlock()

	cacheDir := hostenv.CacheDir(c.host.Environment)
	if cacheDir == "" {
		return
	}
	key := fetch.HTTPKey(rawURL)
	_ = fsutil.WriteFileAtomic(filepath.Join(cacheDir, key), body, 0o644)
	if mb, err := json.Marshal(meta); err == nil {
		_ = fsutil.WriteFileAtomic(filepath.Join(cacheDir, key+".meta"), mb, 0o644)
	}
}

func (c *CatalogClient) fetchURL(ctx context.Context, rawURL string, refresh bool) (body []byte, fetched time.Time, stale bool, err error) {
	if ctx != nil && ctx.Err() != nil {
		return nil, time.Time{}, false, &lip.Error{Code: lip.CodeTaskCancelled, Message: ctx.Err().Error(), Err: ctx.Err()}
	}
	cachedBody, cachedMeta, hasCache := c.readCache(rawURL)
	now := c.now()
	if hasCache && !refresh && !cachedMeta.Fetched.IsZero() && now.Sub(cachedMeta.Fetched) < c.maxAgeDur() &&
		cachedMeta.Fetched.Before(now.Add(time.Minute)) {
		return cachedBody, cachedMeta.Fetched, false, nil
	}

	if ctx == nil {
		ctx = context.Background()
	}
	reqCtx, cancel := context.WithTimeout(ctx, requestTimeout)
	defer cancel()
	req, err := http.NewRequestWithContext(reqCtx, http.MethodGet, rawURL, nil)
	if err != nil {
		if hasCache {
			return cachedBody, cachedMeta.Fetched, true, nil
		}
		return nil, time.Time{}, false, &lip.Error{Code: lip.CodeIndexUnavailable, Message: err.Error(), Err: err}
	}
	req.Header.Set("Cache-Control", "no-cache")
	if hasCache {
		if cachedMeta.ETag != "" {
			req.Header.Set("If-None-Match", cachedMeta.ETag)
		}
		if cachedMeta.LastModified != "" {
			req.Header.Set("If-Modified-Since", cachedMeta.LastModified)
		}
	}

	resp, err := httpclient.ForEnv(c.host.Environment).Do(req)
	if err != nil {
		if ctx.Err() != nil {
			return nil, time.Time{}, false, &lip.Error{Code: lip.CodeTaskCancelled, Message: ctx.Err().Error(), Err: ctx.Err()}
		}
		if hasCache {
			return cachedBody, cachedMeta.Fetched, true, nil
		}
		if errors.Is(reqCtx.Err(), context.DeadlineExceeded) {
			return nil, time.Time{}, false, &lip.Error{Code: lip.CodeIndexTimeout, Message: "the mod catalogue did not respond in time", Err: err}
		}
		return nil, time.Time{}, false, &lip.Error{Code: lip.CodeIndexUnavailable, Message: err.Error(), Err: err}
	}
	defer resp.Body.Close()

	etag := resp.Header.Get("ETag")
	lastMod := resp.Header.Get("Last-Modified")
	switch {
	case resp.StatusCode == http.StatusNotModified && hasCache:
		_, _ = io.Copy(io.Discard, resp.Body)
		if etag == "" {
			etag = cachedMeta.ETag
		}
		if lastMod == "" {
			lastMod = cachedMeta.LastModified
		}
		t := c.now()
		c.writeCache(rawURL, cachedBody, httpMeta{Fetched: t, ETag: etag, LastModified: lastMod})
		return cachedBody, t, false, nil
	case resp.StatusCode == http.StatusNotFound:
		_, _ = io.Copy(io.Discard, resp.Body)
		return nil, time.Time{}, false, &lip.Error{Code: lip.CodeNotFound, Message: fmt.Sprintf("catalogue has no file at %s", rawURL)}
	case resp.StatusCode >= 200 && resp.StatusCode < 300:
		data, rerr := io.ReadAll(resp.Body)
		if rerr != nil {
			if ctx.Err() != nil {
				return nil, time.Time{}, false, &lip.Error{Code: lip.CodeTaskCancelled, Message: ctx.Err().Error(), Err: ctx.Err()}
			}
			if hasCache {
				return cachedBody, cachedMeta.Fetched, true, nil
			}
			return nil, time.Time{}, false, &lip.Error{Code: lip.CodeIndexUnavailable, Message: rerr.Error(), Err: rerr}
		}
		t := c.now()
		c.writeCache(rawURL, data, httpMeta{Fetched: t, ETag: etag, LastModified: lastMod})
		return data, t, false, nil
	default:
		_, _ = io.Copy(io.Discard, resp.Body)
		if hasCache {
			return cachedBody, cachedMeta.Fetched, true, nil
		}
		return nil, time.Time{}, false, &lip.Error{Code: lip.CodeIndexUnavailable, Message: fmt.Sprintf("fetch %s: status %d", rawURL, resp.StatusCode)}
	}
}

func detailURL(base, id string) string {
	path := strings.SplitN(strings.TrimSpace(id), "#", 2)[0]
	path = strings.TrimPrefix(path, "https://")
	path = strings.TrimPrefix(path, "http://")
	path = strings.Trim(path, "/")
	if path == "" {
		return ""
	}
	segs := strings.Split(path, "/")
	for i, s := range segs {
		segs[i] = url.PathEscape(s)
	}
	return strings.TrimRight(base, "/") + "/" + strings.Join(segs, "/") + "/index.json"
}

type rawIndexMod struct {
	ID          string
	Name        string
	Description string
	Owner       string
	URL         string
	License     *string
	Tags        []string
	Side        []string
	Platform    []string
	Stars       int64
	Downloads   *int64
	Updated     string
	Created     string
	RequiredBy  int64
	Kinds       []string
	Games       *Games
}

func parseIndexMods(data []byte) ([]rawIndexMod, error) {
	var root map[string]json.RawMessage
	if err := json.Unmarshal(data, &root); err != nil {
		return nil, err
	}
	var rawMods []json.RawMessage
	if json.Unmarshal(root["mods"], &rawMods) != nil {
		return []rawIndexMod{}, nil
	}
	seen := map[string]bool{}
	out := make([]rawIndexMod, 0, len(rawMods))
	for _, rm := range rawMods {
		var m map[string]json.RawMessage
		if json.Unmarshal(rm, &m) != nil || m == nil {
			continue
		}
		var id string
		_ = json.Unmarshal(m["id"], &id)
		key := asciiLower(id)
		if id == "" || seen[key] {
			continue
		}
		seen[key] = true
		mod := rawIndexMod{ID: id}
		_ = json.Unmarshal(m["name"], &mod.Name)
		_ = json.Unmarshal(m["description"], &mod.Description)
		_ = json.Unmarshal(m["owner"], &mod.Owner)
		_ = json.Unmarshal(m["url"], &mod.URL)
		var lic string
		if json.Unmarshal(m["license"], &lic) == nil && lic != "" {
			mod.License = &lic
		}
		mod.Tags = stringsMember(m["tags"])
		mod.Side = stringsMember(m["side"])
		mod.Platform = stringsMember(m["platform"])
		if stars, ok := countMember(m["stars"]); ok {
			mod.Stars = int64(stars)
		}
		if dl, ok := countMember(m["downloads"]); ok {
			v := int64(dl)
			mod.Downloads = &v
		}
		_ = json.Unmarshal(m["updated"], &mod.Updated)
		_ = json.Unmarshal(m["created"], &mod.Created)
		var reqBy float64
		if json.Unmarshal(m["requiredBy"], &reqBy) == nil && !math.IsNaN(reqBy) && !math.IsInf(reqBy, 0) {
			mod.RequiredBy = int64(reqBy)
		}
		mod.Kinds = stringsMember(m["kinds"])
		mod.Games = parseGames(m["games"])
		out = append(out, mod)
	}
	return out, nil
}

func computeStats(mods []rawIndexMod) map[string]Stats {
	n := len(mods)
	out := make(map[string]Stats, n)
	if n == 0 {
		return out
	}
	stars := make([]float64, n)
	downloads := make([]float64, n)
	for i, m := range mods {
		stars[i] = float64(m.Stars)
		if m.Downloads != nil {
			downloads[i] = float64(*m.Downloads)
		}
	}
	s := append([]float64(nil), stars...)
	d := append([]float64(nil), downloads...)
	sort.Sort(sort.Reverse(sort.Float64Slice(s)))
	sort.Sort(sort.Reverse(sort.Float64Slice(d)))
	above := func(desc []float64, v float64) int {
		return sort.Search(len(desc), func(i int) bool { return desc[i] <= v })
	}
	for i, m := range mods {
		k := max(above(s, stars[i]), above(d, downloads[i]))
		out[m.ID] = Stats{
			Stars:      m.Stars,
			Downloads:  m.Downloads,
			Percentile: float64(k) / float64(n),
			Heat:       int64(math.Round(math.Sqrt((s[k]+1)*(d[k]+1)))) - 1,
		}
	}
	return out
}

func countMember(raw json.RawMessage) (float64, bool) {
	var v *float64
	if raw == nil || json.Unmarshal(raw, &v) != nil || v == nil {
		return 0, false
	}
	if *v < 0 || *v != math.Trunc(*v) || math.IsInf(*v, 0) || math.IsNaN(*v) {
		return 0, false
	}
	return *v, true
}

func stringsMember(raw json.RawMessage) []string {
	var list []string
	if raw == nil || json.Unmarshal(raw, &list) != nil {
		return nil
	}
	return list
}

func parseGames(raw json.RawMessage) *Games {
	if len(raw) == 0 || string(bytes.TrimSpace(raw)) == "null" {
		return nil
	}
	var m map[string]json.RawMessage
	if json.Unmarshal(raw, &m) != nil || m == nil {
		return nil
	}
	g := &Games{}
	hasAny := false
	if s := stringsMember(m["server"]); s != nil {
		g.Server = s
		hasAny = true
	}
	if c := stringsMember(m["client"]); c != nil {
		g.Client = c
		hasAny = true
	}
	if !hasAny {
		return nil
	}
	return g
}

type parsedDetail struct {
	detail        Detail
	variantOrders [][]string
	catalogDeps   map[string]string
}

func parseDetailBytes(data []byte, fallbackID string) (*parsedDetail, error) {
	var m map[string]json.RawMessage
	if err := json.Unmarshal(data, &m); err != nil || m == nil {
		return nil, &lip.Error{Code: lip.CodeJSONParse, Message: "mod file is not a JSON object", Err: err}
	}
	d := Detail{
		Tags:         []string{},
		Side:         []string{},
		Platform:     []string{},
		Deps:         map[string]string{},
		Kinds:        []string{},
		Dependencies: map[string]DetailDependency{},
		Versions:     []DetailVersion{},
		Readmes:      []Readme{},
	}
	_ = json.Unmarshal(m["id"], &d.ID)
	if strings.TrimSpace(d.ID) == "" {
		d.ID = fallbackID
	}
	if strings.TrimSpace(d.ID) == "" {
		return nil, &lip.Error{Code: lip.CodeNotFound, Message: "mod file has no id"}
	}
	_ = json.Unmarshal(m["name"], &d.Name)
	_ = json.Unmarshal(m["description"], &d.Description)
	_ = json.Unmarshal(m["owner"], &d.Owner)
	_ = json.Unmarshal(m["url"], &d.URL)
	_ = json.Unmarshal(m["repository"], &d.Repository)
	var lic string
	if json.Unmarshal(m["license"], &lic) == nil && lic != "" {
		d.License = &lic
	}
	if s := stringsMember(m["tags"]); s != nil {
		d.Tags = s
	}
	if s := stringsMember(m["side"]); s != nil {
		d.Side = s
	}
	if s := stringsMember(m["platform"]); s != nil {
		d.Platform = s
	}
	if s := stringsMember(m["kinds"]); s != nil {
		d.Kinds = s
	}
	if stars, ok := countMember(m["stars"]); ok {
		d.Stars = int64(stars)
	}
	if dl, ok := countMember(m["downloads"]); ok {
		v := int64(dl)
		d.Downloads = &v
	}
	_ = json.Unmarshal(m["updated"], &d.Updated)
	_ = json.Unmarshal(m["created"], &d.Created)
	var reqBy float64
	if json.Unmarshal(m["requiredBy"], &reqBy) == nil && !math.IsNaN(reqBy) && !math.IsInf(reqBy, 0) {
		d.RequiredBy = int64(reqBy)
	}
	d.Games = parseGames(m["games"])
	if len(m["latest"]) > 0 && string(bytes.TrimSpace(m["latest"])) != "null" {
		var latest DetailLatest
		if json.Unmarshal(m["latest"], &latest) == nil {
			d.Latest = &latest
		}
	}
	if len(m["dependencies"]) > 0 {
		var deps map[string]DetailDependency
		if json.Unmarshal(m["dependencies"], &deps) == nil && deps != nil {
			d.Dependencies = deps
		}
	}
	if len(m["readmes"]) > 0 {
		var readmes []Readme
		if json.Unmarshal(m["readmes"], &readmes) == nil {
			for _, r := range readmes {
				if r.Text != "" {
					d.Readmes = append(d.Readmes, r)
				}
			}
		}
	}
	if len(m["deps"]) > 0 {
		var deps map[string]string
		if json.Unmarshal(m["deps"], &deps) == nil && deps != nil {
			d.Deps = deps
		}
	}

	var variantOrders [][]string
	var rawVersions []json.RawMessage
	if json.Unmarshal(m["versions"], &rawVersions) == nil {
		for _, rv := range rawVersions {
			var vm map[string]json.RawMessage
			if json.Unmarshal(rv, &vm) != nil || vm == nil {
				continue
			}
			var verStr string
			_ = json.Unmarshal(vm["version"], &verStr)
			if verStr == "" {
				continue
			}
			dv := DetailVersion{
				Version:      verStr,
				Games:        parseGames(vm["games"]),
				ClientBuilds: []string{},
			}
			var fmtNum float64
			if json.Unmarshal(vm["format"], &fmtNum) == nil && fmtNum == math.Trunc(fmtNum) {
				f := int(fmtNum)
				dv.Format = &f
			}
			_ = json.Unmarshal(vm["released"], &dv.Released)
			if len(vm["builds"]) > 0 {
				var builds map[string]json.RawMessage
				if json.Unmarshal(vm["builds"], &builds) == nil {
					if cb := stringsMember(builds["client"]); cb != nil {
						dv.ClientBuilds = cb
					}
				}
			}
			var order []string
			if len(vm["variants"]) > 0 && string(bytes.TrimSpace(vm["variants"])) != "null" {
				if names, vals, err := orderedObject(vm["variants"]); err == nil {
					dv.Variants = make(map[string][]Entry, len(names))
					for i, name := range names {
						if !containsStr(order, name) {
							order = append(order, name)
						}
						var entries []Entry
						if json.Unmarshal(vals[i], &entries) == nil {
							for j := range entries {
								if entries[j].Deps == nil {
									entries[j].Deps = map[string]string{}
								}
							}
							dv.Variants[name] = entries
						}
					}
				}
			}
			d.Versions = append(d.Versions, dv)
			variantOrders = append(variantOrders, order)
		}
	}

	pd := &parsedDetail{detail: d, variantOrders: variantOrders}
	if len(d.Deps) == 0 && len(d.Versions) > 0 {
		idx := latestVersionIdx(&d)
		if idx >= 0 {
			var pairs []depPair
			v := d.Versions[idx]
			var order []string
			if idx < len(variantOrders) {
				order = variantOrders[idx]
			}
			for _, name := range variantOrderFor(v, order) {
				for _, e := range v.Variants[name] {
					keys := make([]string, 0, len(e.Deps))
					for k := range e.Deps {
						keys = append(keys, k)
					}
					sort.Strings(keys)
					for _, k := range keys {
						if depkind.IsFake(k) {
							continue
						}
						pairs = append(pairs, depPair{key: k, rng: e.Deps[k]})
					}
				}
			}
			pd.catalogDeps = computeCatalogDeps(&d, pairs)
			pd.detail.Deps = pd.catalogDeps
		}
	} else {
		pd.catalogDeps = d.Deps
	}
	return pd, nil
}

type depPair struct{ key, rng string }

func orderedObject(raw json.RawMessage) ([]string, []json.RawMessage, error) {
	trimmed := bytes.TrimSpace(raw)
	if len(trimmed) == 0 || string(trimmed) == "null" {
		return nil, nil, nil
	}
	dec := json.NewDecoder(bytes.NewReader(trimmed))
	tok, err := dec.Token()
	if err != nil {
		return nil, nil, err
	}
	if delim, ok := tok.(json.Delim); !ok || delim != '{' {
		return nil, nil, errors.New("not a JSON object")
	}
	var keys []string
	var values []json.RawMessage
	for dec.More() {
		tok, err := dec.Token()
		if err != nil {
			return nil, nil, err
		}
		key, ok := tok.(string)
		if !ok {
			return nil, nil, errors.New("bad JSON object key")
		}
		var v json.RawMessage
		if err := dec.Decode(&v); err != nil {
			return nil, nil, err
		}
		keys = append(keys, key)
		values = append(values, v)
	}
	return keys, values, nil
}

func latestVersionIdx(d *Detail) int {
	want := ""
	if d.Latest != nil {
		want = strings.TrimSpace(d.Latest.Version)
	}
	first := -1
	for i, v := range d.Versions {
		s := strings.TrimSpace(v.Version)
		if s == "" {
			continue
		}
		if first < 0 {
			first = i
		}
		if want != "" && s == want {
			return i
		}
	}
	return first
}

func computeCatalogDeps(d *Detail, pairs []depPair) map[string]string {
	canonical := map[string]string{}
	for key, ref := range d.Dependencies {
		if id := strings.TrimSpace(ref.ID); id != "" && strings.TrimSpace(ref.URL) != "" {
			canonical[strings.ToLower(strings.TrimSpace(key))] = id
		}
	}
	self := strings.TrimSpace(d.ID)
	ranges := map[string][]string{}
	for _, p := range pairs {
		bare := strings.SplitN(p.key, "#", 2)[0]
		if strings.TrimSpace(bare) == "" {
			continue
		}
		target := bare
		if id, ok := canonical[strings.ToLower(strings.TrimSpace(bare))]; ok {
			target = id
		}
		if strings.EqualFold(target, self) {
			continue
		}
		if !containsStr(ranges[target], p.rng) {
			ranges[target] = append(ranges[target], p.rng)
		}
	}
	out := make(map[string]string, len(ranges))
	for target, list := range ranges {
		out[target] = strings.Join(list, " || ")
	}
	return out
}

// Load reads index.json and the files of its mods.
func (c *CatalogClient) Load(ctx context.Context, refresh bool) (*CatalogIndex, error) {
	if ctx == nil {
		ctx = context.Background()
	}
	loadCtx, cancel := context.WithTimeout(ctx, loadTimeout)
	defer cancel()

	indexURL := c.baseStr() + "index.json"
	indexBytes, fetched, stale, err := c.fetchURL(loadCtx, indexURL, refresh)
	if err != nil {
		return nil, err
	}
	mods, err := parseIndexMods(indexBytes)
	if err != nil {
		return nil, &lip.Error{Code: lip.CodeIndexUnavailable, Message: err.Error(), Err: err}
	}
	stats := computeStats(mods)

	var wanted []rawIndexMod
	for _, m := range mods {
		hasSide, hasPlat := false, false
		for _, s := range m.Side {
			if strings.EqualFold(strings.TrimSpace(s), c.Side) {
				hasSide = true
				break
			}
		}
		for _, p := range m.Platform {
			if strings.EqualFold(strings.TrimSpace(p), c.Platform) {
				hasPlat = true
				break
			}
		}
		if hasSide && hasPlat {
			wanted = append(wanted, m)
		}
	}

	details := make([]*parsedDetail, len(wanted))
	var (
		mu         sync.Mutex
		next       int
		anyStale   = stale
		fetchedCnt int
		wg         sync.WaitGroup
	)
	workers := min(defaultWorkers, len(wanted))
	for w := 0; w < workers; w++ {
		wg.Add(1)
		go func() {
			defer wg.Done()
			for {
				mu.Lock()
				if next >= len(wanted) || loadCtx.Err() != nil {
					mu.Unlock()
					return
				}
				i := next
				mod := wanted[i]
				next++
				mu.Unlock()

				u := detailURL(c.baseStr(), mod.ID)
				if u == "" {
					continue
				}
				b, _, st, derr := c.fetchURL(loadCtx, u, refresh)
				if derr != nil {
					continue
				}
				pd, perr := parseDetailBytes(b, mod.ID)
				if perr != nil {
					continue
				}
				mu.Lock()
				details[i] = pd
				if st {
					anyStale = true
				}
				fetchedCnt++
				mu.Unlock()
			}
		}()
	}
	wg.Wait()
	if ctx.Err() != nil {
		return nil, &lip.Error{Code: lip.CodeTaskCancelled, Message: ctx.Err().Error(), Err: ctx.Err()}
	}
	if errors.Is(loadCtx.Err(), context.DeadlineExceeded) {
		return nil, &lip.Error{Code: lip.CodeIndexTimeout, Message: "the mod catalogue did not respond in time"}
	}
	if len(wanted) > 0 && fetchedCnt == 0 {
		return nil, &lip.Error{Code: lip.CodeIndexUnavailable, Message: "failed to fetch the package details"}
	}

	pkgs := make([]Package, 0, fetchedCnt)
	for i, pd := range details {
		if pd == nil {
			continue
		}
		mod := wanted[i]
		st := stats[mod.ID]
		if pkg, ok := buildPackage(pd, mod, st, c.Side, c.Platform); ok {
			pkgs = append(pkgs, pkg)
		}
	}
	inheritPackageRanges(pkgs)
	return &CatalogIndex{
		Packages: pkgs,
		Fetched:  fetched,
		Stale:    anyStale,
	}, nil
}

// Detail reads the file of the mod id (ERR_PKG_NOT_FOUND when missing).
func (c *CatalogClient) Detail(ctx context.Context, id string) (*Detail, error) {
	u := detailURL(c.baseStr(), id)
	if u == "" {
		return nil, &lip.Error{Code: lip.CodeNotFound, Message: fmt.Sprintf("invalid mod id %q", id)}
	}
	body, _, _, err := c.fetchURL(ctx, u, false)
	if err != nil {
		return nil, err
	}
	pd, err := parseDetailBytes(body, "")
	if err != nil {
		return nil, err
	}
	res := pd.detail
	return &res, nil
}

// Stats reads popularity statistics for all mods in index.json
// (prot/lip-catalog.7.scd, "Popularity").
func (c *CatalogClient) Stats(ctx context.Context) (map[string]Stats, error) {
	body, _, _, err := c.fetchURL(ctx, c.baseStr()+"index.json", false)
	if err != nil {
		return nil, err
	}
	mods, err := parseIndexMods(body)
	if err != nil {
		return nil, &lip.Error{Code: lip.CodeIndexUnavailable, Message: err.Error(), Err: err}
	}
	return computeStats(mods), nil
}

// VersionList lists the versions in the catalogue file of id for a user
// interface (prot/lip-sdk.3.scd, "Version lists").
func (c *CatalogClient) VersionList(ctx context.Context, id string) ([]string, error) {
	id = strings.TrimSpace(id)
	if i := strings.IndexAny(id, "#@"); i >= 0 {
		id = id[:i]
	}
	id = depkind.ExpandShort(id)
	u := detailURL(c.baseStr(), id)
	if u == "" {
		return nil, &lip.Error{Code: lip.CodeNotFound, Message: fmt.Sprintf("%q is not a package id", id)}
	}
	body, _, _, err := c.fetchURL(ctx, u, false)
	if err != nil {
		return nil, err
	}
	return parseVersionList(body), nil
}

func parseVersionList(data []byte) []string {
	var m map[string]json.RawMessage
	if json.Unmarshal(data, &m) != nil || m == nil {
		return []string{}
	}
	var list []json.RawMessage
	if json.Unmarshal(m["versions"], &list) != nil {
		return []string{}
	}
	out := []string{}
	for _, raw := range list {
		var vm map[string]json.RawMessage
		if json.Unmarshal(raw, &vm) != nil || vm == nil {
			continue
		}
		var v *string
		if json.Unmarshal(vm["version"], &v) == nil && v != nil && *v != "" {
			out = append(out, *v)
		}
	}
	return out
}

// GameVersions lists the builds of the game for side and platform
// (prot/lip-sdk.3.scd, "Game versions").
func (c *CatalogClient) GameVersions(ctx context.Context, side, platform string) ([]versions.GameVersion, error) {
	kind, member, hint := gameVersionFile(side, platform)
	if kind == "" {
		return []versions.GameVersion{}, nil
	}
	u := c.mcBaseStr() + kind + "/versions/index.json"
	body, _, _, err := c.fetchURL(ctx, u, false)
	if err != nil {
		return nil, err
	}
	return parseGameVersionsDoc(kind, member, hint, body), nil
}

func gameVersionFile(side, platform string) (kind, member, hint string) {
	p := asciiLower(platform)
	switch asciiLower(side) {
	case "server":
		switch p {
		case "win-x64":
			return "bds", "server/win-x64", "windows"
		case "linux-x64":
			return "bds", "server/linux-x64", "linux"
		}
	case "client":
		switch p {
		case "win-x64":
			return "gdk", "", ""
		case "android-arm64":
			return "android", "arm64-v8a", ""
		case "android-arm":
			return "android", "armeabi-v7a", ""
		case "android-x64":
			return "android", "x86_64", ""
		case "android-x86":
			return "android", "x86", ""
		}
	}
	return "", "", ""
}

func parseGameVersionsDoc(kind, member, hint string, doc []byte) []versions.GameVersion {
	out := []versions.GameVersion{}
	appendIfValid := func(build string, preview bool) {
		g, ok := versions.ParseGame(build)
		if !ok {
			return
		}
		for _, prev := range out {
			if versions.GamesEqual(prev.Build, g.Build) {
				return
			}
		}
		g.BuildHint = hint
		g.Preview = preview
		out = append(out, g)
	}
	var m map[string]json.RawMessage
	if json.Unmarshal(doc, &m) != nil || m == nil {
		return out
	}
	switch kind {
	case "bds":
		var list []json.RawMessage
		if json.Unmarshal(m[member], &list) == nil {
			for _, raw := range list {
				var s *string
				if json.Unmarshal(raw, &s) == nil && s != nil {
					appendIfValid(*s, false)
				}
			}
		}
	case "gdk":
		readArr := func(raw json.RawMessage, preview bool) {
			var list []json.RawMessage
			if json.Unmarshal(raw, &list) != nil {
				return
			}
			for _, e := range list {
				var em map[string]json.RawMessage
				var v *string
				if json.Unmarshal(e, &em) == nil && em != nil && json.Unmarshal(em["version"], &v) == nil && v != nil {
					appendIfValid(*v, preview)
				}
			}
		}
		readArr(m["release"], false)
		readArr(m["preview"], true)
	case "android":
		var list []json.RawMessage
		if json.Unmarshal(m[member], &list) == nil {
			for _, e := range list {
				var em map[string]json.RawMessage
				var v *string
				if json.Unmarshal(e, &em) == nil && em != nil && json.Unmarshal(em["version"], &v) == nil && v != nil {
					var beta bool
					_ = json.Unmarshal(em["beta"], &beta)
					appendIfValid(*v, beta)
				}
			}
		}
	}
	return out
}

// LoaderList reads the client loader list from the file of LeviLamina
// (prot/lip-catalog.7.scd, "Compatibility of the client").
func (c *CatalogClient) LoaderList(ctx context.Context) (*LoaderList, error) {
	d, err := c.Detail(ctx, leviLaminaID)
	if err != nil {
		return nil, &lip.Error{Code: lip.CodeFetchLLDB, Message: err.Error(), Err: err}
	}
	return loaderListFromDetail(d), nil
}

func loaderListFromDetail(d *Detail) *LoaderList {
	byGame := map[string][]string{}
	if d != nil {
		for _, v := range d.Versions {
			ver := strings.TrimSpace(v.Version)
			if ver == "" {
				continue
			}
			for _, b := range v.ClientBuilds {
				if _, ok := versions.ParseGame(b); ok && !containsStr(byGame[b], ver) {
					byGame[b] = append(byGame[b], ver)
				}
			}
		}
	}
	return &LoaderList{byGame: byGame}
}

func buildPackage(pd *parsedDetail, idxMod rawIndexMod, st Stats, side, platform string) (Package, bool) {
	d := &pd.detail
	id := strings.TrimSpace(d.ID)
	if id == "" {
		return Package{}, false
	}
	variants := buildVariants(pd, id, side, platform)
	if len(variants) == 0 {
		return Package{}, false
	}
	preferred := variants[0]
	if key, ok := chooseVariant(pd, "", side, platform); ok {
		for _, v := range variants {
			if v.Key == key {
				preferred = v
				break
			}
		}
	}
	name := strings.TrimSpace(d.Name)
	if name == "" {
		name = id
	}
	owner := strings.TrimSpace(d.Owner)
	if owner == "" {
		owner = inferOwner(id)
	}
	rawLic := ""
	if d.License != nil {
		rawLic = strings.TrimSpace(*d.License)
	}
	lic := licenseOf(id, rawLic)
	var licPtr *string
	if lic != "" {
		licPtr = &lic
	}
	desc := strings.TrimSpace(idxMod.Description)
	if desc == "" {
		desc = truncateDescription(d.Description)
	}
	pkgURL := strings.TrimSpace(d.URL)
	if pkgURL == "" {
		pkgURL = strings.TrimSpace(d.Repository)
	}
	if pkgURL == "" {
		pkgURL = inferProjectURL(id)
	}
	kinds := computeKinds(d)
	vers := make([]string, 0, len(preferred.Versions))
	for _, vv := range preferred.Versions {
		vers = append(vers, vv.Version)
	}
	deps := map[string]string{}
	for k, v := range d.Deps {
		deps[k] = v
	}
	return Package{
		Identifier:       id,
		Name:             name,
		Description:      desc,
		Owner:            owner,
		URL:              pkgURL,
		License:          licPtr,
		LicenseFamily:    LicenseFamily(lic),
		Tags:             nonNilSlice(d.Tags),
		Side:             nonNilSlice(d.Side),
		Platform:         nonNilSlice(d.Platform),
		Deps:             deps,
		Stars:            d.Stars,
		Downloads:        st.Downloads,
		Percentile:       st.Percentile,
		Heat:             st.Heat,
		Updated:          strings.TrimSpace(d.Updated),
		Created:          strings.TrimSpace(d.Created),
		RequiredBy:       d.RequiredBy,
		Kinds:            kinds,
		Modpack:          containsStr(kinds, "modpack"),
		Games:            d.Games,
		Versions:         vers,
		Variants:         variants,
		PreferredVariant: preferred.Key,
		Readmes:          d.Readmes,
	}, true
}

func buildVariants(pd *parsedDetail, id, side, platform string) []Variant {
	d := &pd.detail
	names := []string{}
	for i, ver := range d.Versions {
		var order []string
		if i < len(pd.variantOrders) {
			order = pd.variantOrders[i]
		}
		for _, n := range offeredVariantsOrdered(ver, order, side, platform) {
			if !containsStr(names, n) {
				names = append(names, n)
			}
		}
	}
	sort.Slice(names, func(i, j int) bool { return compareVariantNames(names[i], names[j]) < 0 })
	out := make([]Variant, 0, len(names))
	for _, key := range names {
		pkgArg := id
		if key != "" {
			pkgArg = id + "#" + key
		}
		v := Variant{Key: key, PackageArgument: pkgArg, Versions: []VariantVersion{}}
		seenVer := map[string]bool{}
		for _, ver := range d.Versions {
			verStr := strings.TrimSpace(ver.Version)
			if verStr == "" || seenVer[verStr] {
				continue
			}
			if side == "server" && readsForClientOnly(ver, key) {
				continue
			}
			vv := VariantVersion{
				Version:      verStr,
				Prerelease:   !isCatalogStable(verStr),
				Deps:         map[string]string{},
				LoaderRanges: []string{},
				GameRanges:   []string{},
			}
			if side == "client" && ver.Games != nil && len(ver.Games.Client) > 0 {
				vv.Games = append([]string(nil), ver.Games.Client...)
			} else if side == "server" && ver.Games != nil && len(ver.Games.Server) > 0 {
				vv.Games = append([]string(nil), ver.Games.Server...)
			}
			matched := false
			for _, e := range ver.Variants[key] {
				if e.Side != side || (platform != "" && !strings.EqualFold(e.Platform, platform)) {
					continue
				}
				matched = true
				depKeys := make([]string, 0, len(e.Deps))
				for k := range e.Deps {
					depKeys = append(depKeys, k)
				}
				sort.Strings(depKeys)
				for _, k := range depKeys {
					rng := strings.TrimSpace(e.Deps[k])
					if rng == "" {
						continue
					}
					ck := depkind.ClassifyDependency(k)
					switch ck.Kind {
					case depkind.KindFake:
						if k == depkind.ModpackKey {
							vv.Modpack = true
						}
					case depkind.KindIgnored:
					case depkind.KindVirtual:
						if !containsStr(vv.GameRanges, rng) {
							vv.GameRanges = append(vv.GameRanges, rng)
						}
					default:
						exp := ck.Expanded
						vv.Deps[exp] = rng
						if isLeviLamina(exp) && !containsStr(vv.LoaderRanges, rng) {
							vv.LoaderRanges = append(vv.LoaderRanges, rng)
						}
					}
				}
			}
			if !matched {
				continue
			}
			seenVer[verStr] = true
			v.Versions = append(v.Versions, vv)
		}
		if len(v.Versions) == 0 {
			continue
		}
		sort.SliceStable(v.Versions, func(i, j int) bool {
			return compareSemverLike(v.Versions[i].Version, v.Versions[j].Version) > 0
		})
		out = append(out, v)
	}
	return out
}

func chooseVariant(pd *parsedDetail, version, side, platform string) (string, bool) {
	d := &pd.detail
	first := func(names []string) (string, bool) {
		if len(names) == 0 {
			return "", false
		}
		return names[0], true
	}
	if want := normalizeSemver(version); want != "" {
		for i, v := range d.Versions {
			if strings.EqualFold(normalizeSemver(v.Version), want) {
				var order []string
				if i < len(pd.variantOrders) {
					order = pd.variantOrders[i]
				}
				return first(offeredVariantsOrdered(v, order, side, platform))
			}
		}
	}
	if side == "server" {
		i := latestStableIdx(d)
		if i < 0 {
			return "", false
		}
		var order []string
		if i < len(pd.variantOrders) {
			order = pd.variantOrders[i]
		}
		offered := offeredVariantsOrdered(d.Versions[i], order, side, platform)
		if d.Latest != nil && containsStr(offered, d.Latest.Variant) {
			return d.Latest.Variant, true
		}
		return first(offered)
	}
	for i, v := range d.Versions {
		var order []string
		if i < len(pd.variantOrders) {
			order = pd.variantOrders[i]
		}
		if name, ok := first(offeredVariantsOrdered(v, order, side, platform)); ok {
			return name, true
		}
	}
	return "", false
}

func latestStableIdx(d *Detail) int {
	first := -1
	for i, v := range d.Versions {
		s := strings.TrimSpace(v.Version)
		if s == "" {
			continue
		}
		if first < 0 {
			first = i
		}
		if isCatalogStable(s) {
			return i
		}
	}
	return first
}

func computeKinds(d *Detail) []string {
	allCats := []string{"mod", "modpack", "addon", "world", "library"}
	kinds := []string{}
	for _, c := range allCats {
		if containsStr(d.Kinds, c) {
			kinds = append(kinds, c)
		}
	}
	if containsStr(kinds, "modpack") {
		return []string{"modpack"}
	}
	isLib := depkind.HasImplicitLibrary(d.ID)
	if !isLib {
		if idx := latestVersionIdx(d); idx >= 0 {
			for _, entries := range d.Versions[idx].Variants {
				for _, e := range entries {
					if _, ok := e.Deps[depkind.LibraryKey]; ok {
						isLib = true
						break
					}
				}
			}
		}
	}
	if isLib && !containsStr(kinds, "library") {
		kinds = append(kinds, "library")
	}
	if len(kinds) == 1 && kinds[0] == "library" {
		kinds = []string{"mod", "library"}
	}
	if len(kinds) == 0 {
		return []string{"mod"}
	}
	return kinds
}

const maxInheritDepth = 8

func inheritPackageRanges(pkgs []Package) {
	byID := make(map[string]*Package, len(pkgs))
	for i := range pkgs {
		byID[strings.ToLower(pkgs[i].Identifier)] = &pkgs[i]
	}
	find := func(depKey string) *Package {
		base := strings.ToLower(strings.SplitN(strings.TrimSpace(depKey), "#", 2)[0])
		if p, ok := byID[base]; ok {
			return p
		}
		return nil
	}
	for i := range pkgs {
		p := &pkgs[i]
		for vi := range p.Variants {
			v := &p.Variants[vi]
			for fi := range v.Versions {
				f := &v.Versions[fi]
				if len(f.Games) > 0 || len(f.LoaderRanges) > 0 || len(f.GameRanges) > 0 || len(f.Deps) == 0 {
					continue
				}
				ll, game := walkDependencyRanges(p.Identifier, f.Deps, find)
				if len(ll) > 0 {
					f.LoaderRanges = ll
				}
				if len(game) > 0 {
					f.GameRanges = game
				}
			}
		}
	}
}

func walkDependencyRanges(self string, deps map[string]string, find func(string) *Package) (ll, game []string) {
	type node struct {
		id, rng string
		depth   int
	}
	seen := map[string]bool{strings.ToLower(self): true}
	var queue []node
	push := func(d map[string]string, depth int) {
		keys := make([]string, 0, len(d))
		for k := range d {
			keys = append(keys, k)
		}
		sort.Strings(keys)
		for _, k := range keys {
			if !seen[strings.ToLower(k)] {
				seen[strings.ToLower(k)] = true
				queue = append(queue, node{k, d[k], depth})
			}
		}
	}
	push(deps, 1)
	for len(queue) > 0 {
		n := queue[0]
		queue = queue[1:]
		dep := find(n.id)
		if dep == nil {
			continue
		}
		var pv *Variant
		for vi := range dep.Variants {
			if dep.Variants[vi].Key == dep.PreferredVariant {
				pv = &dep.Variants[vi]
				break
			}
		}
		if pv == nil && len(dep.Variants) > 0 {
			pv = &dep.Variants[0]
		}
		if pv == nil {
			continue
		}
		var match *VariantVersion
		for fi := range pv.Versions {
			if inRange(pv.Versions[fi].Version, n.rng) {
				match = &pv.Versions[fi]
				break
			}
		}
		if match == nil {
			continue
		}
		if len(match.LoaderRanges) > 0 || len(match.GameRanges) > 0 {
			for _, r := range match.LoaderRanges {
				if !containsStr(ll, r) {
					ll = append(ll, r)
				}
			}
			for _, r := range match.GameRanges {
				if !containsStr(game, r) {
					game = append(game, r)
				}
			}
			continue
		}
		if n.depth < maxInheritDepth {
			push(match.Deps, n.depth+1)
		}
	}
	return ll, game
}

func inferOwner(id string) string {
	parts := splitNonEmpty(id, "/")
	if len(parts) >= 3 && strings.Contains(parts[0], ".") {
		return parts[1]
	}
	if len(parts) >= 2 {
		return parts[len(parts)-2]
	}
	return ""
}

func inferProjectURL(id string) string {
	n := strings.Trim(strings.TrimSpace(id), "/")
	if n == "" || !strings.Contains(n, "/") {
		return ""
	}
	parts := splitNonEmpty(n, "/")
	if len(parts) == 2 && !strings.Contains(parts[0], ".") && !strings.Contains(parts[0], ":") {
		return "https://github.com/" + parts[0] + "/" + parts[1]
	}
	return "https://" + n
}

func isJSSpace(r rune) bool { return unicode.IsSpace(r) || r == '\uFEFF' }

func truncateDescription(text string) string {
	chars := []rune(strings.TrimFunc(text, isJSSpace))
	if len(chars) <= 200 {
		return string(chars)
	}
	return strings.TrimRightFunc(string(chars[:199]), isJSSpace) + "…"
}

func nonNilSlice(s []string) []string {
	if s == nil {
		return []string{}
	}
	return append([]string(nil), s...)
}

func asciiLower(s string) string {
	b := []byte(s)
	for i, c := range b {
		if 'A' <= c && c <= 'Z' {
			b[i] = c + 'a' - 'A'
		}
	}
	return string(b)
}

func containsStr(list []string, s string) bool {
	for _, x := range list {
		if x == s {
			return true
		}
	}
	return false
}

func splitNonEmpty(s, sep string) []string {
	out := []string{}
	for _, p := range strings.Split(s, sep) {
		if p != "" {
			out = append(out, p)
		}
	}
	return out
}
