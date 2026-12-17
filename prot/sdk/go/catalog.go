// The public API of the Go SDK of lip: this file is normative. It declares
// every exported identifier of this package that the SDK promises, with its
// exact signature; an identifier of the package that is not declared here is
// not part of the API (prot/lip-protocol.7.scd). What the declarations do is
// defined by prot/lip-sdk.3.scd and the other pages of prot/.
//
// This is an interface stub, not code: every function and method body is
// { panic("stub") }, struct types list only their exported fields, and this
// file is not part of any Go build (prot/ has no go.mod).

// Package catalog provides the levimc.org mod catalogue client, search,
// compatibility checks, install planning and setup target selection
// (prot/lip-sdk.3.scd, "catalog"; prot/lip-catalog.7.scd).
package catalog // import "github.com/LiteLDev/lip/sdk/go/catalog"

import (
	"context"
	"net/url"
	"time"

	"github.com/LiteLDev/lip/sdk/go/host"
	"github.com/LiteLDev/lip/sdk/go/versions"
)

// Sorts lists the search sort orders: "relevance", "popularity", "updated",
// "newest".
var Sorts = []string{"relevance", "popularity", "updated", "newest"}

// FeaturedTags lists the featured tags of the catalogue with their aliases and
// localized labels.
var FeaturedTags []FeaturedTag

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
	// contains filtered or unexported fields
}

// Open creates a CatalogClient for options using host.
func Open(options CatalogOptions, h host.Host) *CatalogClient { panic("stub") }

// Load reads index.json and the files of its mods.
func (c *CatalogClient) Load(ctx context.Context, refresh bool) (*CatalogIndex, error) { panic("stub") }

// Detail reads the file of the mod id (ERR_PKG_NOT_FOUND when missing).
func (c *CatalogClient) Detail(ctx context.Context, id string) (*Detail, error) { panic("stub") }

// Stats reads popularity statistics for all mods in index.json
// (prot/lip-catalog.7.scd, "Popularity").
func (c *CatalogClient) Stats(ctx context.Context) (map[string]Stats, error) { panic("stub") }

// VersionList lists the versions in the catalogue file of id for a user
// interface (prot/lip-sdk.3.scd, "Version lists").
func (c *CatalogClient) VersionList(ctx context.Context, id string) ([]string, error) { panic("stub") }

// GameVersions lists the builds of the game for side and platform
// (prot/lip-sdk.3.scd, "Game versions").
func (c *CatalogClient) GameVersions(ctx context.Context, side, platform string) ([]versions.GameVersion, error) {
	panic("stub")
}

// LoaderList reads the client loader list from the file of LeviLamina
// (prot/lip-catalog.7.scd, "Compatibility of the client").
func (c *CatalogClient) LoaderList(ctx context.Context) (*LoaderList, error) { panic("stub") }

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
	// contains filtered or unexported fields
}

// Versions returns the LeviLamina versions listed for game, in file order.
func (l *LoaderList) Versions(game string) []string { panic("stub") }

// Games returns the game builds in the loader list.
func (l *LoaderList) Games() []string { panic("stub") }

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

// Search filters and sorts packages as levimc.org does.
func Search(packages []Package, query Query) []Package { panic("stub") }

// CollectFacets computes the filter facet values offered by packages
// (spelled catalog.facets in prot/lip-sdk.3.scd; named CollectFacets in Go so
// Facets is the struct).
func CollectFacets(packages []Package) Facets { panic("stub") }

// Categories returns the categories of pkg ("mod", "modpack", "addon",
// "world", "library").
func Categories(pkg Package) []string { panic("stub") }

// LicenseFamily returns the license family of an SPDX license string.
func LicenseFamily(license string) string { panic("stub") }

// OfferedVariants returns the offered variants of version for side and
// platform (prot/lip-catalog.7.scd, "Offered variants").
func OfferedVariants(version DetailVersion, side, platform string) []string { panic("stub") }

// InstallVariant returns the variant to request from the engine when
// installing variant of version of detail (prot/lip-catalog.7.scd, "Legacy
// client variants").
func InstallVariant(detail Detail, version, variant string) string { panic("stub") }

// LegacyClientBase returns the base variant of a legacy client variant
// (prot/lip-catalog.7.scd, "Legacy client variants").
func LegacyClientBase(variant string) (string, bool) { panic("stub") }

// Fits reports whether variant of version fits a server workspace with game
// and loader (prot/lip-catalog.7.scd, "Compatibility of the server").
func Fits(version DetailVersion, variant string, game *versions.GameVersion, loader *string) bool {
	panic("stub")
}

// RunsOn reports whether variant of version runs on client game with loaders
// (prot/lip-catalog.7.scd, "Compatibility of the client").
func RunsOn(version DetailVersion, variant string, game versions.GameVersion, loaders *LoaderList) bool {
	panic("stub")
}

// Decide decides what installing a variant from the catalogue does
// (prot/lip-catalog.7.scd, "Installing from the catalogue").
func Decide(input PlanInput) InstallPlan { panic("stub") }

// FindSetupTarget picks the game and optional loader for setting up an
// instance or server (spelled catalog.setupTarget in prot/lip-sdk.3.scd; named
// FindSetupTarget in Go so SetupTarget is the struct).
func FindSetupTarget(loaderRanges, gameRanges []string, loaders *LoaderList, games []versions.GameVersion) (SetupTarget, bool) {
	panic("stub")
}
