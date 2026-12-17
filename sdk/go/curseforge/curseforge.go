// Package curseforge provides the CurseForge API client, file version
// formatting and file grouping (prot/lip-sdk.3.scd, "curseforge";
// prot/lip-package.7.scd, "CurseForge").
package curseforge

import (
	"context"
	"encoding/json"
	"fmt"
	"io"
	"math"
	"net/http"
	"net/url"
	"path"
	"regexp"
	"slices"
	"strconv"
	"strings"
	"sync"
	"time"

	lip "github.com/LiteLDev/lip/sdk/go"
	"github.com/LiteLDev/lip/sdk/go/host"
	"github.com/LiteLDev/lip/sdk/go/internal/httpclient"
	"github.com/LiteLDev/lip/sdk/go/internal/semver"
)

const (
	apiURL         = "https://api.curseforge.com/v1"
	cfHost         = "curseforge.com"
	bedrockGameID  = 78022
	javaGameID     = 432
	shadersClass   = 6552
	pageSize       = 50
	browseLimit    = 10000
	requestTimeout = 20 * time.Second
	cacheMaxAge    = 10 * time.Minute
	releaseWindow  = 30 * time.Minute
)

var (
	classSlugs       = []string{"addons", "maps", "worlds", "texture-packs", "scripts"}
	installableTypes = []string{".mcaddon", ".mcpack", ".mcworld"}
	gameVersionRe    = regexp.MustCompile(`^([0-9]+)\.([0-9]+)(?:\.([0-9]+))?$`)
	cfWordRe         = regexp.MustCompile(`[a-z0-9]+`)
	cfVersionWordRe  = regexp.MustCompile(`^v?[0-9]+$`)
)

type cfSide int

const (
	cfNoSide cfSide = iota
	cfBehavior
	cfResource
)

var cfSideWords = map[string]cfSide{
	"b": cfBehavior, "bp": cfBehavior, "beh": cfBehavior,
	"behavior": cfBehavior, "behaviour": cfBehavior,
	"behaviors": cfBehavior, "behaviours": cfBehavior,
	"r": cfResource, "rp": cfResource, "res": cfResource,
	"resource": cfResource, "resources": cfResource,
}

// CurseForgeClient reads the CurseForge API using the host's API key and HTTP
// transport.
type CurseForgeClient struct {
	APIKey string `json:"apiKey"`

	host    host.Host
	mu      sync.Mutex
	classes map[int64]bool
	classAt time.Time
}

// Open opens a CurseForgeClient with apiKey and host.
func Open(apiKey string, h host.Host) *CurseForgeClient {
	return &CurseForgeClient{
		APIKey: apiKey,
		host:   h,
	}
}

// CurseForgeFile holds metadata of one file of a CurseForge project for
// FileGroups.
type CurseForgeFile struct {
	ID           int64     `json:"id"`
	FileName     string    `json:"fileName"`
	ReleaseType  int       `json:"releaseType"`
	GameVersions []string  `json:"gameVersions"`
	FileDate     time.Time `json:"fileDate"`
}

// CurseForgeFeed is one page of CurseForge browsing results.
type CurseForgeFeed struct {
	Items []CurseForgeProject `json:"items"`
	Total int64               `json:"total"`
}

// CurseForgeProject is a CurseForge project in a browsing feed.
type CurseForgeProject struct {
	ID           string   `json:"id"`
	Name         string   `json:"name"`
	Summary      string   `json:"summary"`
	Owner        string   `json:"owner"`
	Tags         []string `json:"tags"`
	GameVersions []string `json:"gameVersions"`
	Downloads    *int64   `json:"downloads,omitempty"`
	Updated      string   `json:"updated"`
	Created      string   `json:"created"`
	URL          string   `json:"url"`
}

// FileVersion returns the package version string for fileID and releaseType.
func FileVersion(fileID int64, releaseType int) string {
	v := strconv.FormatInt(fileID, 10) + ".0.0"
	switch releaseType {
	case 1:
	case 2:
		v += "-beta"
	default:
		v += "-alpha"
	}
	return v
}

func releaseKey(fileName string) (string, cfSide) {
	name := strings.ToLower(path.Base(strings.ReplaceAll(fileName, "\\", "/")))
	if !strings.HasSuffix(name, ".mcpack") {
		return "", cfNoSide
	}
	name = strings.TrimSuffix(name, ".mcpack")
	var words []string
	side := cfNoSide
	for _, w := range cfWordRe.FindAllString(name, -1) {
		if s, ok := cfSideWords[w]; ok {
			if side != cfNoSide && side != s {
				return "", cfNoSide
			}
			side = s
			continue
		}
		if w == "pack" || cfVersionWordRe.MatchString(w) {
			continue
		}
		words = append(words, w)
	}
	if side == cfNoSide || len(words) == 0 {
		return "", cfNoSide
	}
	return strings.Join(words, " "), side
}

// FileGroups groups files released together as one add-on, mapping each file
// id to the ids in its group.
func FileGroups(files []CurseForgeFile) map[int64][]int64 {
	type keyed struct {
		file CurseForgeFile
		side cfSide
	}
	byKey := map[string][]keyed{}
	var keys []string
	for _, f := range files {
		key, side := releaseKey(f.FileName)
		if key == "" || f.FileDate.IsZero() {
			continue
		}
		vs := slices.Clone(f.GameVersions)
		slices.Sort(vs)
		vs = slices.Compact(vs)
		full := key + "\x00" + strings.Join(vs, ",") + "\x00" + strconv.Itoa(f.ReleaseType)
		if _, ok := byKey[full]; !ok {
			keys = append(keys, full)
		}
		byKey[full] = append(byKey[full], keyed{f, side})
	}
	groups := map[int64][]int64{}
	for _, key := range keys {
		candidates := byKey[key]
		slices.SortFunc(candidates, func(a, b keyed) int { return a.file.FileDate.Compare(b.file.FileDate) })
		for i := 0; i+1 < len(candidates); i++ {
			a, b := candidates[i], candidates[i+1]
			if a.side == b.side || b.file.FileDate.Sub(a.file.FileDate) > releaseWindow {
				continue
			}
			if i > 0 && candidates[i-1].file.FileDate.Sub(a.file.FileDate) > -releaseWindow {
				continue
			}
			if i+2 < len(candidates) && candidates[i+2].file.FileDate.Sub(b.file.FileDate) < releaseWindow {
				continue
			}
			pair := []int64{min(a.file.ID, b.file.ID), max(a.file.ID, b.file.ID)}
			groups[a.file.ID], groups[b.file.ID] = pair, pair
			i++
		}
	}
	return groups
}

func (c *CurseForgeClient) getJSON(ctx context.Context, rawURL string) (map[string]json.RawMessage, error) {
	if ctx != nil {
		if err := ctx.Err(); err != nil {
			return nil, &lip.Error{Code: lip.CodeTaskCancelled, Message: err.Error(), Err: err}
		}
	}
	if c == nil || strings.TrimSpace(c.APIKey) == "" {
		return nil, &lip.Error{
			Code:    lip.CodeIndexUnavailable,
			Message: "there is no CurseForge API key, so CurseForge cannot be read",
		}
	}
	if ctx == nil {
		ctx = context.Background()
	}
	reqCtx, cancel := context.WithTimeout(ctx, requestTimeout)
	defer cancel()
	req, err := http.NewRequestWithContext(reqCtx, http.MethodGet, rawURL, nil)
	if err != nil {
		return nil, &lip.Error{Code: lip.CodeIndexUnavailable, Message: err.Error(), Err: err}
	}
	req.Header.Set("x-api-key", c.APIKey)
	req.Header.Set("Accept", "application/json")
	resp, err := httpclient.ForEnv(c.host.Environment).Do(req)
	if err != nil {
		if ctx.Err() != nil {
			return nil, &lip.Error{Code: lip.CodeTaskCancelled, Message: ctx.Err().Error(), Err: ctx.Err()}
		}
		return nil, &lip.Error{Code: lip.CodeIndexUnavailable, Message: fmt.Sprintf("could not read %s of CurseForge: %v", rawURL, err), Err: err}
	}
	defer resp.Body.Close()
	if resp.StatusCode == http.StatusNotFound {
		_, _ = io.Copy(io.Discard, resp.Body)
		return nil, &lip.Error{Code: lip.CodeNotFound, Message: fmt.Sprintf("CurseForge returned 404 for %s", rawURL)}
	}
	if resp.StatusCode < 200 || resp.StatusCode > 299 {
		_, _ = io.Copy(io.Discard, resp.Body)
		return nil, &lip.Error{Code: lip.CodeIndexUnavailable, Message: fmt.Sprintf("GET %s: status %d", rawURL, resp.StatusCode)}
	}
	body, err := io.ReadAll(resp.Body)
	if err != nil {
		if ctx.Err() != nil {
			return nil, &lip.Error{Code: lip.CodeTaskCancelled, Message: ctx.Err().Error(), Err: ctx.Err()}
		}
		return nil, &lip.Error{Code: lip.CodeIndexUnavailable, Message: err.Error(), Err: err}
	}
	var doc map[string]json.RawMessage
	if err := json.Unmarshal(body, &doc); err != nil || doc == nil {
		return nil, &lip.Error{Code: lip.CodeIndexUnavailable, Message: fmt.Sprintf("CurseForge answered %s in a form that is not read", rawURL), Err: err}
	}
	return doc, nil
}

func (c *CurseForgeClient) getClasses(ctx context.Context) (map[int64]bool, error) {
	c.mu.Lock()
	if c.classes != nil && time.Since(c.classAt) <= cacheMaxAge {
		res := c.classes
		c.mu.Unlock()
		return res, nil
	}
	c.mu.Unlock()

	doc, err := c.getJSON(ctx, fmt.Sprintf("%s/categories?gameId=%d&classesOnly=true", apiURL, bedrockGameID))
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
		if id, err := d.ID.Int64(); err == nil && slices.ContainsFunc(classSlugs, func(s string) bool {
			return strings.EqualFold(s, *d.Slug)
		}) {
			classes[id] = true
		}
	}
	c.mu.Lock()
	c.classes = classes
	c.classAt = time.Now()
	c.mu.Unlock()
	return classes, nil
}

// Packages lists the package versions of curseforge.com/<project>
// (prot/lip-package.7.scd, "CurseForge").
func (c *CurseForgeClient) Packages(ctx context.Context, project int64) ([]string, error) {
	if project <= 0 {
		return nil, &lip.Error{Code: lip.CodeInvalidArgument, Message: fmt.Sprintf("invalid CurseForge project id %d", project)}
	}
	projStr := strconv.FormatInt(project, 10)
	id := cfHost + "/" + projStr
	doc, err := c.getJSON(ctx, apiURL+"/mods/"+projStr)
	if err != nil {
		return nil, err
	}
	var info struct {
		GameID  *json.Number `json:"gameId"`
		ClassID *json.Number `json:"classId"`
	}
	if json.Unmarshal(doc["data"], &info) != nil || info.GameID == nil {
		return nil, &lip.Error{Code: lip.CodeIndexUnavailable, Message: fmt.Sprintf("CurseForge describes the project %s in a form that is not read", id)}
	}
	game, _ := strconv.ParseInt(info.GameID.String(), 10, 64)
	class := int64(0)
	if info.ClassID != nil {
		class, _ = strconv.ParseInt(info.ClassID.String(), 10, 64)
	}
	shaders := game == javaGameID && class == shadersClass
	if game != bedrockGameID && !shaders {
		return nil, &lip.Error{Code: lip.CodeNotFound, Message: fmt.Sprintf("the project %s of CurseForge is not one of Minecraft Bedrock", id)}
	}
	var vs []semver.Version
	for index := 0; ; index += pageSize {
		doc, err := c.getJSON(ctx, fmt.Sprintf("%s/mods/%s/files?index=%d&pageSize=%d", apiURL, projStr, index, pageSize))
		if err != nil {
			return nil, err
		}
		var raw []json.RawMessage
		if json.Unmarshal(doc["data"], &raw) != nil {
			return nil, &lip.Error{Code: lip.CodeIndexUnavailable, Message: fmt.Sprintf("CurseForge lists the files of %s in a form that is not read", id)}
		}
		var files []struct {
			ID          *json.Number `json:"id"`
			IsAvailable *bool        `json:"isAvailable"`
			DownloadURL *string      `json:"downloadUrl"`
			FileName    *string      `json:"fileName"`
			ReleaseType *json.Number `json:"releaseType"`
		}
		_ = json.Unmarshal(doc["data"], &files)
		for _, f := range files {
			if f.ID == nil || f.IsAvailable == nil || !*f.IsAvailable || f.DownloadURL == nil ||
				!strings.HasPrefix(*f.DownloadURL, "https://") || f.FileName == nil || !isInstallable(*f.FileName, shaders) {
				continue
			}
			fileID, err := strconv.ParseInt(f.ID.String(), 10, 64)
			if err != nil || fileID < 0 {
				continue
			}
			relType := 0
			if f.ReleaseType != nil {
				if rt, err := strconv.Atoi(f.ReleaseType.String()); err == nil {
					relType = rt
				}
			}
			if v, err := semver.ParseStrict(FileVersion(fileID, relType)); err == nil && !slices.ContainsFunc(vs, v.Equal) {
				vs = append(vs, v)
			}
		}
		if len(raw) < pageSize || index+2*pageSize > browseLimit {
			break
		}
	}
	slices.SortStableFunc(vs, func(a, b semver.Version) int { return semver.ComparePrecedence(b, a) })
	out := make([]string, len(vs))
	for i, v := range vs {
		out[i] = v.String()
	}
	return out, nil
}

// Browse lists a page of up to 50 CurseForge projects (at most 10000 total;
// prot/lip-tui.1.scd, "CurseForge").
func (c *CurseForgeClient) Browse(ctx context.Context, search *string, sort, index int) (*CurseForgeFeed, error) {
	if index < 0 {
		index = 0
	}
	if index >= browseLimit {
		return &CurseForgeFeed{Items: []CurseForgeProject{}, Total: browseLimit}, nil
	}
	classes, err := c.getClasses(ctx)
	if err != nil {
		return nil, err
	}
	sortField := sort
	if sortField <= 0 {
		sortField = 2 // popularity
	}
	u := fmt.Sprintf("%s/mods/search?gameId=%d&sortField=%d&sortOrder=desc&index=%d&pageSize=%d",
		apiURL, bedrockGameID, sortField, index, pageSize)
	if search != nil {
		if q := strings.TrimSpace(*search); q != "" {
			u += "&searchFilter=" + strings.ReplaceAll(url.QueryEscape(q), "+", "%20")
		}
	}
	doc, err := c.getJSON(ctx, u)
	if err != nil {
		return nil, err
	}
	var data []json.RawMessage
	if json.Unmarshal(doc["data"], &data) != nil || data == nil {
		return nil, &lip.Error{Code: lip.CodeIndexUnavailable, Message: "CurseForge answered a search in a form that is not read"}
	}
	total := int64(index + len(data))
	var pagination struct {
		TotalCount *json.Number `json:"totalCount"`
	}
	if json.Unmarshal(doc["pagination"], &pagination) == nil && pagination.TotalCount != nil {
		if n, err := pagination.TotalCount.Int64(); err == nil && n >= 0 {
			total = n
		}
	}
	if len(data) < pageSize {
		total = int64(index + len(data))
	}
	if total > browseLimit {
		total = browseLimit
	}
	items := []CurseForgeProject{}
	for _, raw := range data {
		if p, ok := parseProject(raw, classes); ok {
			items = append(items, p)
		}
	}
	return &CurseForgeFeed{Items: items, Total: total}, nil
}

type rawProject struct {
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

func parseProject(raw json.RawMessage, classes map[int64]bool) (CurseForgeProject, bool) {
	var p rawProject
	if json.Unmarshal(raw, &p) != nil || p.ID == nil || p.ClassID == nil {
		return CurseForgeProject{}, false
	}
	id, err := strconv.ParseInt(p.ID.String(), 10, 64)
	class, err2 := strconv.ParseInt(p.ClassID.String(), 10, 64)
	if err != nil || err2 != nil || id <= 0 || !classes[class] {
		return CurseForgeProject{}, false
	}
	games := []string{}
	installable := false
	for _, f := range p.LatestFilesIndexes {
		if f.Filename == nil || !isInstallable(*f.Filename, false) {
			continue
		}
		installable = true
		if f.GameVersion != nil {
			if g := parseGameVersion(*f.GameVersion); g != "" && !slices.Contains(games, g) {
				games = append(games, g)
			}
		}
	}
	if !installable {
		return CurseForgeProject{}, false
	}
	slices.SortStableFunc(games, func(a, b string) int { return compareDotted(b, a) })
	tags := []string{}
	for _, c := range p.Categories {
		if c.Slug != nil && *c.Slug != "" && !slices.Contains(tags, *c.Slug) {
			tags = append(tags, *c.Slug)
		}
	}
	identifier := cfHost + "/" + strconv.FormatInt(id, 10)
	proj := CurseForgeProject{
		ID:           identifier,
		Name:         identifier,
		Tags:         tags,
		GameVersions: games,
	}
	if p.Name != nil && *p.Name != "" {
		proj.Name = *p.Name
	}
	if p.Summary != nil {
		proj.Summary = *p.Summary
	}
	if len(p.Authors) > 0 && p.Authors[0].Name != nil {
		proj.Owner = *p.Authors[0].Name
	}
	if p.Links != nil && p.Links.WebsiteURL != nil && strings.HasPrefix(*p.Links.WebsiteURL, "https://") {
		proj.URL = *p.Links.WebsiteURL
	}
	if p.DownloadCount != nil {
		if n, err := p.DownloadCount.Float64(); err == nil && n >= 0 && !math.IsInf(n, 0) {
			d := int64(math.Floor(n))
			proj.Downloads = &d
		}
	}
	if p.DateModified != nil {
		proj.Updated = *p.DateModified
	}
	if p.DateCreated != nil {
		proj.Created = *p.DateCreated
	}
	return proj, true
}

func isInstallable(name string, shaders bool) bool {
	types := installableTypes
	if shaders {
		types = []string{".zip"}
	}
	return slices.ContainsFunc(types, func(t string) bool {
		return len(name) > len(t) && strings.EqualFold(name[len(name)-len(t):], t)
	})
}

func parseGameVersion(v string) string {
	m := gameVersionRe.FindStringSubmatch(v)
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

func compareDotted(a, b string) int {
	as, bs := strings.Split(a, "."), strings.Split(b, ".")
	n := max(len(as), len(bs))
	for i := 0; i < n; i++ {
		ai, bi := 0, 0
		if i < len(as) {
			ai, _ = strconv.Atoi(as[i])
		}
		if i < len(bs) {
			bi, _ = strconv.Atoi(bs[i])
		}
		if ai != bi {
			if ai < bi {
				return -1
			}
			return 1
		}
	}
	return 0
}
