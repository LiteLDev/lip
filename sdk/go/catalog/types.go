// Package catalog provides the levimc.org mod catalogue client, search,
// compatibility checks, install planning and setup target selection
// (prot/lip-sdk.3.scd, "catalog"; prot/lip-catalog.7.scd).
package catalog

import (
	"net/url"
	"sync"
	"time"

	"github.com/LiteLDev/lip/sdk/go/host"
	"github.com/LiteLDev/lip/sdk/go/versions"
)

// Sorts lists the search sort orders: "relevance", "popularity", "updated",
// "newest".
var Sorts = []string{"relevance", "popularity", "updated", "newest"}

// FeaturedTags lists the featured tags of the catalogue with their aliases and
// localized labels.
var FeaturedTags = []FeaturedTag{
	{ID: "adventure", Aliases: []string{}, Labels: map[string]string{"en": "Adventure", "zh-Hans": "冒险", "zh-Hant": "冒險"}},
	{ID: "cursed", Aliases: []string{}, Labels: map[string]string{"en": "Cursed", "zh-Hans": "奇奇怪怪", "zh-Hant": "奇奇怪怪"}},
	{ID: "decoration", Aliases: []string{}, Labels: map[string]string{"en": "Decoration", "zh-Hans": "装饰", "zh-Hant": "裝飾"}},
	{ID: "economy", Aliases: []string{"money"}, Labels: map[string]string{"en": "Economy", "zh-Hans": "经济", "zh-Hant": "經濟"}},
	{ID: "equipment", Aliases: []string{}, Labels: map[string]string{"en": "Equipment", "zh-Hans": "装备", "zh-Hant": "裝備"}},
	{ID: "food", Aliases: []string{}, Labels: map[string]string{"en": "Food", "zh-Hans": "食物", "zh-Hant": "食物"}},
	{ID: "game-mechanics", Aliases: []string{"gameplay", "vanilla-plus", "achievement"}, Labels: map[string]string{"en": "Game mechanics", "zh-Hans": "游戏机制", "zh-Hant": "遊戲機制"}},
	{ID: "library", Aliases: []string{"api", "modapi", "nativeapi", "event", "export", "form", "pland:library"}, Labels: map[string]string{"en": "Library", "zh-Hans": "前置库", "zh-Hant": "前置庫"}},
	{ID: "magic", Aliases: []string{}, Labels: map[string]string{"en": "Magic", "zh-Hans": "魔法", "zh-Hant": "魔法"}},
	{ID: "management", Aliases: []string{"backup", "ban", "whitelist", "login", "command", "land", "checkbag", "anticheat", "antixray"}, Labels: map[string]string{"en": "Management", "zh-Hans": "管理", "zh-Hant": "管理"}},
	{ID: "minigame", Aliases: []string{}, Labels: map[string]string{"en": "Minigame", "zh-Hans": "小游戏", "zh-Hant": "小遊戲"}},
	{ID: "mobs", Aliases: []string{}, Labels: map[string]string{"en": "Mobs", "zh-Hans": "生物", "zh-Hant": "生物"}},
	{ID: "optimization", Aliases: []string{"performance", "cleaner"}, Labels: map[string]string{"en": "Optimization", "zh-Hans": "优化", "zh-Hant": "優化"}},
	{ID: "social", Aliases: []string{"chat"}, Labels: map[string]string{"en": "Social", "zh-Hans": "社交", "zh-Hant": "社交"}},
	{ID: "storage", Aliases: []string{}, Labels: map[string]string{"en": "Storage", "zh-Hans": "存储", "zh-Hant": "儲存"}},
	{ID: "technology", Aliases: []string{"redstone", "piston", "automation"}, Labels: map[string]string{"en": "Technology", "zh-Hans": "科技", "zh-Hant": "科技"}},
	{ID: "transportation", Aliases: []string{"teleport", "tp", "waystones"}, Labels: map[string]string{"en": "Transportation", "zh-Hans": "交通运输", "zh-Hant": "交通運輸"}},
	{ID: "utility", Aliases: []string{"tools", "essential", "inventory", "waila", "info-display", "tooltip", "recipe-viewer", "item-list", "visual", "hud", "sidebar", "shader", "replay", "recording", "bugfix", "fix", "protocol", "multiversion"}, Labels: map[string]string{"en": "Utility", "zh-Hans": "实用", "zh-Hant": "實用"}},
	{ID: "worldgen", Aliases: []string{"terrain", "biome"}, Labels: map[string]string{"en": "World generation", "zh-Hans": "世界生成", "zh-Hant": "世界生成"}},
}

// CatalogOptions configures CatalogClient opened by Open (prot/lip-sdk.3.scd,
// "catalog"). BaseURL defaults to https://levimc.org/api/v5/mods/; MaxAge is
// in seconds (600 by default).
type CatalogOptions struct {
	BaseURL  *url.URL `json:"baseUrl,omitempty"`
	Side     string   `json:"side"`
	Platform string   `json:"platform"`
	MaxAge   int      `json:"maxAge"`
}

// CatalogClient reads the levimc.org catalogue and caches files in the cache
// of its host (prot/lip-catalog.7.scd, "Files").
type CatalogClient struct {
	BaseURL  *url.URL `json:"baseUrl"`
	Side     string   `json:"side"`
	Platform string   `json:"platform"`
	MaxAge   int      `json:"maxAge"`

	host  host.Host
	mu    sync.Mutex
	mem   map[string]memEntry
	nowFn func() time.Time
}

type memEntry struct {
	body         []byte
	fetched      time.Time
	etag         string
	lastModified string
}

// CatalogIndex is a loaded catalogue index (prot/lip-sdk.3.scd, "catalog").
type CatalogIndex struct {
	Packages []Package `json:"packages"`
	Fetched  time.Time `json:"fetched"`
	Stale    bool      `json:"stale"`
}

// Stats holds popularity statistics of a mod (prot/lip-catalog.7.scd,
// "Popularity").
type Stats struct {
	Stars      int64   `json:"stars"`
	Downloads  *int64  `json:"downloads,omitempty"`
	Percentile float64 `json:"percentile"`
	Heat       int64   `json:"heat"`
}

// LoaderList maps client game builds to LeviLamina versions
// (prot/lip-catalog.7.scd, "Compatibility of the client").
type LoaderList struct {
	byGame map[string][]string
}

// Package is a mod as a client of the catalogue reads it
// (prot/lip-catalog.7.scd, "Members").
type Package struct {
	Identifier       string            `json:"identifier"`
	Name             string            `json:"name"`
	Description      string            `json:"description"`
	Owner            string            `json:"owner"`
	URL              string            `json:"url"`
	License          *string           `json:"license,omitempty"`
	LicenseFamily    string            `json:"licenseFamily"`
	Tags             []string          `json:"tags"`
	Side             []string          `json:"side"`
	Platform         []string          `json:"platform"`
	Deps             map[string]string `json:"deps"`
	Stars            int64             `json:"stars"`
	Downloads        *int64            `json:"downloads,omitempty"`
	Percentile       float64           `json:"percentile"`
	Heat             int64             `json:"heat"`
	Updated          string            `json:"updated"`
	Created          string            `json:"created"`
	RequiredBy       int64             `json:"requiredBy"`
	Kinds            []string          `json:"kinds"`
	Modpack          bool              `json:"modpack"`
	Games            *Games            `json:"games,omitempty"`
	Versions         []string          `json:"versions"`
	Variants         []Variant         `json:"variants"`
	PreferredVariant string            `json:"preferredVariant"`
	Readmes          []Readme          `json:"readmes"`
}

// Detail is the file of a mod (prot/lip-catalog.7.scd, "Members").
type Detail struct {
	ID           string                      `json:"id"`
	Name         string                      `json:"name"`
	Description  string                      `json:"description"`
	Owner        string                      `json:"owner"`
	URL          string                      `json:"url"`
	Repository   string                      `json:"repository"`
	License      *string                     `json:"license,omitempty"`
	Tags         []string                    `json:"tags"`
	Side         []string                    `json:"side"`
	Platform     []string                    `json:"platform"`
	Deps         map[string]string           `json:"deps"`
	Stars        int64                       `json:"stars"`
	Downloads    *int64                      `json:"downloads,omitempty"`
	Updated      string                      `json:"updated"`
	Created      string                      `json:"created"`
	RequiredBy   int64                       `json:"requiredBy"`
	Kinds        []string                    `json:"kinds"`
	Games        *Games                      `json:"games,omitempty"`
	Latest       *DetailLatest               `json:"latest,omitempty"`
	Dependencies map[string]DetailDependency `json:"dependencies"`
	Versions     []DetailVersion             `json:"versions"`
	Readmes      []Readme                    `json:"readmes"`
}

// DetailLatest is the latest version and variant offered by a mod file.
type DetailLatest struct {
	Version string `json:"version"`
	Variant string `json:"variant"`
}

// DetailDependency is one entry of a mod file's dependencies map.
type DetailDependency struct {
	ID    string `json:"id"`
	Name  string `json:"name"`
	Owner string `json:"owner"`
	URL   string `json:"url"`
}

// DetailVersion is one version in a mod file (prot/lip-catalog.7.scd,
// "Members").
type DetailVersion struct {
	Version      string             `json:"version"`
	Format       *int               `json:"format,omitempty"`
	Released     string             `json:"released"`
	Variants     map[string][]Entry `json:"variants"`
	Games        *Games             `json:"games,omitempty"`
	ClientBuilds []string           `json:"clientBuilds"`
}

// Entry is one entry of a variant in a mod file.
type Entry struct {
	Side     string            `json:"side"`
	Platform string            `json:"platform"`
	Deps     map[string]string `json:"deps"`
}

// Games holds derived compatible game versions per side
// (prot/lip-catalog.7.scd, "Games").
type Games struct {
	Server []string `json:"server,omitempty"`
	Client []string `json:"client,omitempty"`
}

// Readme is a localized README of a mod.
type Readme struct {
	Lang string `json:"lang"`
	Text string `json:"text"`
}

// Variant is an offered variant of a package with its versions.
type Variant struct {
	Key             string           `json:"key"`
	PackageArgument string           `json:"packageArgument"`
	Versions        []VariantVersion `json:"versions"`
}

// VariantVersion is one version of an offered variant with its dependency
// ranges.
type VariantVersion struct {
	Version      string            `json:"version"`
	Prerelease   bool              `json:"prerelease"`
	Deps         map[string]string `json:"deps"`
	LoaderRanges []string          `json:"loaderRanges"`
	GameRanges   []string          `json:"gameRanges"`
	Games        []string          `json:"games,omitempty"`
	Modpack      bool              `json:"modpack"`
}

// Facet holds included and excluded filter values.
type Facet struct {
	Include []string `json:"include"`
	Exclude []string `json:"exclude"`
}

// Query specifies search, filter and sort criteria for Search.
type Query struct {
	Text          string      `json:"text"`
	Category      []string    `json:"category"`
	GameVersions  []string    `json:"gameVersions"`
	Tags          Facet       `json:"tags"`
	License       []string    `json:"license"`
	Deps          []string    `json:"deps"`
	Authors       []string    `json:"authors"`
	LoaderVersion *string     `json:"loaderVersion,omitempty"`
	Loaders       *LoaderList `json:"-"`
	Sort          string      `json:"sort"`
}

// Facets holds available filter values across a list of packages.
type Facets struct {
	Category     []string       `json:"category"`
	GameVersions []string       `json:"gameVersions"`
	Tags         []string       `json:"tags"`
	License      []LicenseFacet `json:"license"`
	Deps         []string       `json:"deps"`
	Authors      []string       `json:"authors"`
}

// LicenseFacet is a license family and its SPDX identifiers.
type LicenseFacet struct {
	Family string   `json:"family"`
	IDs    []string `json:"ids"`
}

// FeaturedTag is a featured tag with aliases and localized labels ("en",
// "zh-Hans", "zh-Hant").
type FeaturedTag struct {
	ID      string            `json:"id"`
	Aliases []string          `json:"aliases"`
	Labels  map[string]string `json:"labels"`
}

// PlanInput is the input to Decide (prot/lip-catalog.7.scd, "Installing from
// the catalogue").
type PlanInput struct {
	Variant       Variant               `json:"variant"`
	Version       *string               `json:"version,omitempty"`
	Game          *versions.GameVersion `json:"game,omitempty"`
	Loaders       *LoaderList           `json:"-"`
	Loader        InstallState          `json:"loader"`
	Package       InstallState          `json:"package"`
	LoaderVersion *string               `json:"loaderVersion,omitempty"`
}

// InstallState describes whether a package or loader is installed in a
// workspace.
type InstallState struct {
	Installed bool    `json:"installed"`
	Explicit  bool    `json:"explicit"`
	Version   *string `json:"version,omitempty"`
	Error     *string `json:"error,omitempty"`
}

// InstallPlan is the install decision returned by Decide: Action is "install",
// "upgrade", "downgrade", "mark" or "reinstall", and Blocker is a lip.Code*
// constant or nil.
type InstallPlan struct {
	Version         *string  `json:"version,omitempty"`
	NeedsLoader     bool     `json:"needsLoader"`
	LoaderChoices   []string `json:"loaderChoices"`
	LoaderVersion   *string  `json:"loaderVersion,omitempty"`
	LoaderDowngrade bool     `json:"loaderDowngrade"`
	Action          string   `json:"action"`
	Blocker         *string  `json:"blocker,omitempty"`
}

// SetupTarget is the game and optional loader version chosen by
// FindSetupTarget.
type SetupTarget struct {
	Game   versions.GameVersion `json:"game"`
	Loader *string              `json:"loader,omitempty"`
}
