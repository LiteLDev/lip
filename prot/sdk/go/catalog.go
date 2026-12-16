// The public API of the Go SDK of lip: this file is normative. It declares
// every exported identifier of this package that the SDK promises, with its
// exact signature; an identifier of the package that is not declared here is
// not part of the API. What the declarations do is defined by the other pages
// of prot/, which the doc comments name.
//
// This is an interface stub, not code: every function and method body is
// { panic("stub") }, struct types list only their exported fields, and this
// file is not part of any Go build (prot/ has no go.mod).

// Package catalog is the client of the levimc.org mod catalogue
// (prot/lip-catalog.7.scd) and the decisions a launcher makes with it:
// version and LeviLamina range matching, catalogue search, mapping installed
// mods to catalogue packages and planning an install.
package catalog // import "github.com/LiteLDev/lip/sdk/go/catalog"

import (
	"context"
	"errors"
	"net/http"
	"runtime"
	"time"
)

// Sort keys of a catalogue search: the site's.
const (
	// SortRelevance is the search score with a search, else the index's order.
	SortRelevance = "relevance"

	// SortPopularity orders the most popular first (Package.Percentile,
	// lowest first), then the last updated.
	SortPopularity = "popularity"

	// SortStars is an old name of SortPopularity, kept for scripts.
	SortStars = "stars"

	// SortUpdated orders the last updated first, then the most popular.
	SortUpdated = "updated"

	// SortNewest orders by the index's created date (the first release),
	// newest first, then the most popular.
	SortNewest = "newest"
)

// RequestTimeout bounds a single HTTP request to the catalogue.
const RequestTimeout = 20 * time.Second

// DefaultUserAgent is sent on requests when the caller does not supply a
// custom UserAgent or an HTTP client whose transport sets User-Agent.
const DefaultUserAgent = "lip-sdk-go (" + runtime.GOOS + "; " + runtime.GOARCH + ")"

// DefaultMaxAge is how long a fetched catalogue is used without asking the
// server again; after it, Source revalidates the copy (ETag/Last-Modified).
const DefaultMaxAge = 10 * time.Minute

// LeviLaminaID is the catalogue identifier of LeviLamina.
const LeviLaminaID = "github.com/LiteLDev/LeviLamina"

// SideServer and SideClient are the sides of a workspace.
const (
	SideServer = "server"
	SideClient = "client"
)

// DefaultSide is the side a Client installs for when its Side is "": the
// client.
const DefaultSide = SideClient

const MappingNone = "none"

// Reasons a plan cannot run.
const (
	// BlockLoaderDBUnavailable: the loader list (LeviLamina's file of the
	// catalogue) cannot be read. The code keeps its historical name.
	BlockLoaderDBUnavailable  = "ERR_FETCH_LL_DB"
	BlockGameUnsupported      = "ERR_PKG_GAME_VERSION_UNSUPPORTED"
	BlockLoaderCheckFailed    = "ERR_PKG_QUERY_FAILED"
	BlockNoCompatibleLoader   = "ERR_LL_NO_COMPATIBLE_VERSION"
	BlockLoaderVersionInvalid = "ERR_LL_VERSION_UNSUPPORTED"
	BlockVersionNotFound      = "ERR_PKG_VERSION_NOT_FOUND"
)

// Sorts lists the sort keys the site offers.
var Sorts = []string{SortRelevance, SortPopularity, SortUpdated, SortNewest}

// Catalogue errors. Their text starts with a stable error code (ERR_*), which
// applications match on.
var (
	// ErrIndexTimeout: the whole catalogue did not load within the timeout.
	ErrIndexTimeout = errors.New("ERR_PKG_INDEX_TIMEOUT: the mod catalogue did not respond in time")

	// ErrIndexUnavailable: the catalogue could not be fetched.
	ErrIndexUnavailable = errors.New("ERR_PKG_INDEX_UNAVAILABLE")

	// ErrPackageNotFound: the catalogue has no such package.
	ErrPackageNotFound = errors.New("ERR_PKG_NOT_FOUND")

	// ErrVersionNotFound (BlockVersionNotFound): a package has no such
	// version, or no versions.
	ErrVersionNotFound = errors.New("ERR_PKG_VERSION_NOT_FOUND")
)

// CategoriesOf are a package's categories (Package.Kinds, the catalogue's
// kinds); a Package built in code without them is a modpack or a mod by
// Package.Modpack.
func CategoriesOf(p *Package) []string { panic("stub") }

// CategoryOf is a package's first category (CategoriesOf).
func CategoryOf(p *Package) string { panic("stub") }

// CategoryValues reads category filter values as the site's category=
// does: known ones in any case, each once, in Categories' order. Values
// that are neither come back as unknown.
func CategoryValues(values []string) (known, unknown []string) { panic("stub") }

// CatalogGameVersion is a game version as the catalogue spells it: the
// first three numbers ("1.21.50.07" -> "1.21.50").
func CatalogGameVersion(v string) string { panic("stub") }

// Visible is pkgs without the hidden ones (see Hidden).
func Visible(pkgs []*Package) []*Package { panic("stub") }

// Search filters and sorts packages. Hidden packages are dropped.
func Search(pkgs []*Package, q Query) []*Package { panic("stub") }

// LicenseValues reads license filter values as the site's license=
// does: a family in any case becomes its id, an SPDX id takes the spelling
// some package of o has, and duplicates (any case) go. Values that are
// neither come back as unknown (the site drops them).
func LicenseValues(values []string, o FacetOptions) (known, unknown []string) { panic("stub") }

// ResolveGameVersion matches a game version against the catalogue's game
// versions (newest first): "latest" is the newest, an exact version itself,
// else a dotted prefix on segment boundaries ("1.21" -> the newest 1.21.x)
// or a longer version ("1.21.50.07" -> "1.21.50").
func ResolveGameVersion(options []string, want string) (string, bool) { panic("stub") }

// FeaturedTagsOf are the featured tags of a mod, in the table's order.
func FeaturedTagsOf(tags []string) []FeaturedTagOf { panic("stub") }

// PlainTagsOf are a mod's visible tags in no featured group, in the
// manifest's order.
func PlainTagsOf(tags []string) []string { panic("stub") }

// DefaultPlatform is the platform a Client installs for when its Platform is
// "", and the one ParsePackage and Build use: the .NET RID of this process
// (engine.CurrentPlatform: "win-x64" on Windows x64), worked out at each
// call. Nothing in this package keeps a mutable platform of its own.
func DefaultPlatform() string { panic("stub") }

// PickTargetVersion returns the first version without "-" in a newest-first
// list, else the first one.
func PickTargetVersion(versions []string) string { panic("stub") }

// IsLeviLamina reports whether an identifier names LeviLamina, with any
// variant or prefix ("github.com/LiteLDev/LeviLamina#client").
func IsLeviLamina(v string) bool { panic("stub") }

// OfferedVariants are the offered variants of a version for side
// (prot/lip-catalog.7.scd, "Offered variants"), with an entry for platform
// too when it is not "":
//
//   - for SideServer, as lip offers them: the variants with a server entry,
//     but a legacy client variant of a version not of format 4: "", then the
//     others in the document's order (VariantOrder). A version without
//     variants offers "" alone.
//   - for any other side, as a launcher offers them (QualifyingVariants):
//     "client", then "", then the others by name.
func OfferedVariants(v DetailVersion, side, platform string) []string { panic("stub") }

// ChooseVariant is the variant to install from a detail for side and
// platform. For a version named (when the detail has it), the first variant
// it offers (OfferedVariants). Otherwise, for SideServer, the variant lip
// offers first: that of "latest" when the latest version offers it, else
// the first the latest version offers (none when it offers none); for any
// other side, the first variant the newest version that offers any offers.
func ChooseVariant(d *Detail, version, side, platform string) (string, bool) { panic("stub") }

// OwnerURL is the GitHub page of an owner: the author's link.
func OwnerURL(owner string) string { panic("stub") }

// LookupKey is the key packages are compared by: lowercase, no scheme,
// "@version" or "#variant", and "owner/repo" as "github.com/owner/repo"
// (normalizeIdentifierLookupKey).
func LookupKey(v string) string { panic("stub") }

// LegacyClientBase is the variant a legacy client variant stands for
// ("client" -> "", "client_<y>" -> "<y>", <y> one or more characters,
// prot/lip-catalog.7.scd, "Legacy client variants"); ok is false for any
// other name.
func LegacyClientBase(name string) (base string, ok bool) { panic("stub") }

// FoldVariantName is the variant a name is shown as: a legacy client
// variant's base, else the name.
func FoldVariantName(name string) string { panic("stub") }

// SameVariant reports whether two variant names are the same variant once
// legacy client variants are folded ("client" is "", "client_lua" is "lua").
func SameVariant(a, b string) bool { panic("stub") }

// DisplayIdentity is an identity ("<id>[#<variant>]") as the launcher shows
// it: without the domain levimc.internal (pkgmodel.DisplayID),
// "<id>#client" as "<id>", "<id>#client_<y>" as "<id>#<y>". The identity
// itself (what the workspace records) is never rewritten, and the result is
// never a key to look a package up by.
func DisplayIdentity(identity string) string { panic("stub") }

// InstallVariant is the variant to ask the package engine for, for a
// variant of the catalogue at version: the legacy client variant that holds
// the client build when the version was read from a tooth.json, else the
// variant. fallback is set when the release may not have that label (the
// engine then installs variant itself). A version the detail does not have
// (or no detail) is asked for as named, and so is a legacy client variant
// named as such.
func InstallVariant(d *Detail, version, variant string) (request string, fallback bool) {
	panic("stub")
}

// LicenseOf is a mod's license as the listing shows it: the override for
// its repository, else the SPDX id GitHub reports ("" for none).
func LicenseOf(id, license string) string { panic("stub") }

// SetupGames are the versions of the game a launcher can set up for an
// instance (prot/lip-catalog.7.scd, "Setting up an instance"): the
// versions of the client of its platform that are not previews, in their
// order. They are the games of GameSetupTarget.
func SetupGames(versions []ClientVersion) []string { panic("stub") }

// CanSetUp is the available of SetupTarget for the versions of the client of
// an instance's platform: a game of the loader list can be set up when it
// is equal to one of them that is not a preview (SetupGames).
func CanSetUp(versions []ClientVersion) func(game string) bool { panic("stub") }

// IsLeviLaminaMod reports whether a mod is LeviLamina itself.
func IsLeviLaminaMod(m ModInfo) bool { panic("stub") }

// ModFolder is a mod's folder, falling back to its name.
func ModFolder(m ModInfo) string { panic("stub") }

// Candidates lists the packages that uniquely mapped mods belong to, once
// each, sorted by identifier (collectCandidatePackageIdentifiers).
func Candidates(states map[string]ModState) []string { panic("stub") }

// UpdateTarget is the version an update of pkg installs on an instance of
// the game version game: the version Decide picks for the default variant
// (the newest stable version the game supports), or "" when no version runs
// on the game. Without the game version or the loader list it is
// the catalogue's latest version (PickTargetVersion).
func UpdateTarget(pkg *Package, game string, db LoaderDB) string { panic("stub") }

// SortedFiles returns a variant's files newest first by SemVer precedence
// (prot/lip-catalog.7.scd, "Installing from the catalogue"), a version that
// is not a SemVer version after every one that is (CompareSemverLike).
func SortedFiles(v Variant) []File { panic("stub") }

// SetupTarget is the game version and the LeviLamina version of a new
// instance on which a package version with the LeviLamina ranges ranges and
// the ranges gameRanges of dependencies on the client game (none: any game)
// runs, as the package manager sets up the game and the loader of a pack
// (lip-install(1), "Setting up"; prot/lip-catalog.7.scd, "Setting up an
// instance"): the first pair (loader, game) found by searching the
// LeviLamina versions of db that satisfy ranges, stable ones first and then
// newest first, and taking for each the newest game version db lists it for
// that satisfies every one of gameRanges and that available accepts (nil
// accepts every one). ok is false when there is none. A version that
// depends on the client game alone is set up by GameSetupTarget.
func SetupTarget(ranges, gameRanges []string, db LoaderDB, available func(game string) bool) (game, loader string, ok bool) {
	panic("stub")
}

// GameSetupTarget is the game version of a new instance on which a package
// version that depends on the client game with the ranges gameRanges, and on
// no LeviLamina, runs: the newest of games (the release game versions the
// launcher can set up) that satisfies every one of them. LeviLamina is not
// set up for it.
// ok is false when there are no ranges or no such game.
func GameSetupTarget(gameRanges, games []string) (game string, ok bool) { panic("stub") }

// NormalizeSemverInput trims s and drops a leading "v" or "V".
func NormalizeSemverInput(s string) string { panic("stub") }

// CompareSemverLike orders package versions: valid semantic versions above
// anything else, others by text.
func CompareSemverLike(a, b string) int { panic("stub") }

// CompareVersions is a dotted numeric compare: missing parts count as 0,
// numeric parts compare as numbers, others as text.
func CompareVersions(a, b string) int { panic("stub") }

// SupportedGameVersions lists the game versions of db (its keys), newest
// first, that have a LeviLamina version (LoaderDB.Versions) satisfying
// ranges.
func SupportedGameVersions(ranges []string, db LoaderDB) []string { panic("stub") }

// GamesEqual reports whether two games of an instance are equal
// (prot/lip-catalog.7.scd, "Compatibility of the client"): as many numbers,
// each equal as a number, a leading "v" or "V" left out. "1.21.132.1" equals
// "1.21.132.01" and not "1.21.132". A string that is not a game equals
// nothing.
func GamesEqual(a, b string) bool { panic("stub") }

// VersionEqual reports whether two dotted versions are the same build
// number, segment by segment, so "1.21.50.7" equals "1.21.50.07".
func VersionEqual(a, b string) bool { panic("stub") }

// HasVersionPrefix reports whether prefix names version on dotted segment
// boundaries: "1.21.50" matches "1.21.50.07", "1.21.5" does not, and a
// version is a prefix of itself.
func HasVersionPrefix(version, prefix string) bool { panic("stub") }

// IsPrerelease reports whether a LeviLamina version is a pre-release
// ("1.8.0-rc.1"): a semver pre-release part, or "rc" anywhere, as a
// release-candidate warning checks.
func IsPrerelease(v string) bool { panic("stub") }

// IsStable reports whether a package version is a release (no "-").
func IsStable(v string) bool { panic("stub") }

// IsReleaseCandidate reports whether a LeviLamina version is an rc ("rc"
// anywhere, in any case).
func IsReleaseCandidate(v string) bool { panic("stub") }

// Facet is the values a filter includes, and the values it excludes.
type Facet struct {
	Inc []string
	Exc []string
}

// TagFacet reads tag filter values as the site does: "-tag" excludes; a tag
// both included and excluded is excluded; hidden tags are dropped and
// aliases become their featured tag.
func TagFacet(values []string) Facet { panic("stub") }

// Query is a catalogue search.
type Query struct {
	// Text is the search (SearchCatalog): every word must match.
	Text string
	// Category keeps packages of any of these categories (Categories);
	// none keeps every package.
	Category []string
	// GameVersions keep packages that run on any of them (Package.GameVersions,
	// the catalogue's games of the side, such as "1.21.50").
	GameVersions []string
	// Tags keep packages with every included tag key and none of the
	// excluded ones (see TagFacet).
	Tags Facet
	// License keeps packages under any of these families or SPDX ids.
	License []string
	// Deps keeps packages whose latest version depends on every one of
	// these bare ids (any case).
	Deps []string
	// Authors keeps packages of any of these owners (any case).
	Authors []string
	// LoaderVersion keeps packages whose preferred variant accepts this
	// LeviLamina version ("" = any); it needs DB.
	LoaderVersion string
	// DB is the loader list (LoaderDBFromDetail); without it the LeviLamina
	// filter is off.
	DB LoaderDB
	// Sort is one of Sorts ("" = SortRelevance).
	Sort string
}

// FacetOptions are the values every filter offers, from the whole catalogue.
type FacetOptions struct {
	// Category: always every one of Categories, in that order.
	Category []string
	// GameVersions, newest first.
	GameVersions []string
	// Tags: the featured tags some package has, in their table's order,
	// then every other by how many packages carry it.
	Tags []string
	// License: the families some package is under, in their order, each
	// with its SPDX ids by how many packages have them.
	License []LicenseOption
	// Deps: bare ids as the catalogue spells them, by how many packages
	// depend on them.
	Deps []string
	// Authors: owners, by how many packages they have.
	Authors []string
}

// Options lists the values every filter offers for pkgs.
func Options(pkgs []*Package) FacetOptions { panic("stub") }

// LicenseOption is a license family and the SPDX ids under it.
type LicenseOption struct {
	Family string
	IDs    []string
}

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

// NewClient returns a client for the public catalogue with a stdlib HTTP
// client (httpclient.Transport, whose proxy is httpclient.Proxy;
// RequestTimeout) and DefaultUserAgent.
func NewClient() *Client { panic("stub") }

// NewClientWithHTTP returns a client for the public catalogue backed by hc
// (defaulting to the client of NewClient when nil).
func NewClientWithHTTP(hc *http.Client) *Client { panic("stub") }

// FetchDetails fetches the catalogue: its index, then the detail of every
// package the client can install (an entry for its side and platform, Target,
// in its latest version) with a pool of workers. Each detail
// gets the index's description (CatalogDescription). The details
// come in the index's order. Details that fail are skipped (reused from
// previous when given); the fetch fails only when every detail failed. It
// times out with ErrIndexTimeout.
func (c *Client) FetchDetails(ctx context.Context, previous map[string]*Detail) ([]*Detail, error) {
	panic("stub")
}

// FetchDetail fetches one package's detail directly. A missing package is
// ErrPackageNotFound; other failures are ErrIndexUnavailable.
func (c *Client) FetchDetail(ctx context.Context, identifier string) (*Detail, error) { panic("stub") }

// FetchIndexStats fetches the catalogue index and gives each mod's
// downloads and rank among all its mods (IndexStats), by id.
func (c *Client) FetchIndexStats(ctx context.Context) (map[string]IndexStats, error) { panic("stub") }

// FetchLoaderDB reads the loader list (prot/lip-catalog.7.scd,
// "Compatibility of the client"): LeviLamina's file of the catalogue
// (LeviLaminaID, which index.json does not list) through
// LoaderDBFromDetail. It fails as FetchDetail does; a launcher reports that
// the loader list cannot be read (BlockLoaderDBUnavailable, a nil
// PlanInput.DB) then.
func (c *Client) FetchLoaderDB(ctx context.Context) (LoaderDB, error) { panic("stub") }

// FetchGDKVersions fetches the list of versions of the client for Windows
// (DefaultMCBaseURL + "gdk/versions/index.json"). A failure is
// ErrIndexUnavailable, or the context's error.
func (c *Client) FetchGDKVersions(ctx context.Context) (*GDKVersions, error) { panic("stub") }

// FetchAndroidVersions fetches the list of versions of the client for
// Android (DefaultMCBaseURL + "android/versions/index.json"). A failure is
// ErrIndexUnavailable, or the context's error.
func (c *Client) FetchAndroidVersions(ctx context.Context) (AndroidVersions, error) { panic("stub") }

// FetchClientVersions fetches the versions of the client of platform
// (ParseClientVersions). A platform without versions of the client has
// none, and nothing is fetched. A failure means the file cannot be read:
// the platform has no versions then.
func (c *Client) FetchClientVersions(ctx context.Context, platform string) ([]ClientVersion, error) {
	panic("stub")
}

// GameVersions fetches the versions of the game of side and platform
// (ParseGameVersions): for the server, the builds list
// (DefaultMCBaseURL + "bds/versions/index.json", prot/lip-package.7.scd,
// "The server"); for the client, the list of versions of the client of the
// platform (FetchClientVersions). They are the versions of the virtual
// dependency on the game (ids.MinecraftID); no repository is read. A side
// or platform without them has none, and nothing is fetched. A failure is
// ErrIndexUnavailable, or the context's error.
func (c *Client) GameVersions(ctx context.Context, side, platform string) ([]GameBuild, error) {
	panic("stub")
}

// PackageVersions is the versions of a package as its file of the catalogue
// lists them (ParsePackageVersions of
// https://levimc.org/api/v5/mods/<id>/index.json), for an interface to show.
// It is a read of the catalogue, never a rule of resolution: the versions
// that the engine resolves come from the git version tags of the source
// of the package, for the packages of github.com/LiteLDev too
// (ids.VersionSourceOf). A variant after "#" and a ref after "@" are
// ignored, and a short id is expanded (ids.ExpandShort). An id that the
// catalogue has no file for is ErrPackageNotFound; any other failure is
// ErrIndexUnavailable, or the context's error.
func (c *Client) PackageVersions(ctx context.Context, id string) ([]string, error) { panic("stub") }

// ParsePackageVersions is the version list of a file of the catalogue
// (mods/<id>/index.json): the member "version" of each object of its array
// "versions" that is a non-empty string, in the order of the file,
// prereleases and versions read from a tooth.json included. A document that
// is not a JSON object has none.
func ParsePackageVersions(doc []byte) []string { panic("stub") }

// GameBuild is a version of the package of the game and the build it is of.
type GameBuild struct {
	// Version is the version: a release a.b.c or a patch a.b.c-patch.d
	// (versions.ParseGame).
	Version string `json:"version"`
	// Build is the build of it that the list names first (for the client
	// of Windows, "release" is read before "preview").
	Build string `json:"build"`
	// Preview is whether every build of it is a preview (a build of the
	// client in "preview", or for Android a "beta"); always false for the
	// server.
	Preview bool `json:"preview,omitempty"`
}

// ParseGameVersions is the versions of the game of side and platform read
// from doc, the file that GameVersionsURL names: each build of the list
// that is a build (versions.ParseGame) is a build of its release and of its
// patch; anything else is left out. Each version is listed once, with the
// first build of it, from the highest version to the lowest (SemVer
// precedence). The server of "win-x64" and "linux-x64" reads the members
// "server/win-x64" and "server/linux-x64" of the builds list; the client
// reads the versions of the client of its platform (ParseClientVersions),
// previews included. Sides and platforms are compared ASCII
// case-insensitively; any other side or platform has none.
func ParseGameVersions(side, platform string, doc []byte) []GameBuild { panic("stub") }

// GameVersionsURL is the URL of the file the versions of the game of side
// and platform are read from (DefaultMCBaseURL), "" when there is none.
func GameVersionsURL(side, platform string) string { panic("stub") }

// IndexStats is what the catalogue index says of a mod's popularity: its
// download count (0 when the index gives none) and its Rank among all the
// mods of the index.
type IndexStats struct {
	Downloads float64 `json:"downloads"`
	Rank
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

// Load returns the catalogue. With refresh, or when the cache is older
// than MaxAge, it is revalidated; when that fails and a cached copy exists,
// the cached copy is returned with stale set.
func (s *Source) Load(ctx context.Context, refresh bool) (idx *Index, fetchedAt time.Time, stale bool, err error) {
	panic("stub")
}

// LoaderDB is the loader list (Client.FetchLoaderDB), LeviLamina's file
// read as Load reads the catalogue: from the cache while fresh, else asked
// for again; with stale set (and the error) when only the cached copy could
// be read. An error without a list means the loader list cannot be read.
func (s *Source) LoaderDB(ctx context.Context, refresh bool) (db LoaderDB, stale bool, err error) {
	panic("stub")
}

// ClientVersions is FetchClientVersions read as Load reads the catalogue:
// from the cache while fresh, else asked for again; with stale set (and the
// error) when only the cached copy could be read.
func (s *Source) ClientVersions(ctx context.Context, platform string, refresh bool) (versions []ClientVersion, stale bool, err error) {
	panic("stub")
}

// GDKVersions is FetchGDKVersions read as Load reads the catalogue.
func (s *Source) GDKVersions(ctx context.Context, refresh bool) (versions *GDKVersions, stale bool, err error) {
	panic("stub")
}

// AndroidVersions is FetchAndroidVersions read as Load reads the catalogue.
func (s *Source) AndroidVersions(ctx context.Context, refresh bool) (versions AndroidVersions, stale bool, err error) {
	panic("stub")
}

// GameVersions is Client.GameVersions read as Load reads the catalogue:
// from the cache while fresh, else asked for again; with stale set (and the
// error) when only the cached copy could be read.
func (s *Source) GameVersions(ctx context.Context, side, platform string, refresh bool) (builds []GameBuild, stale bool, err error) {
	panic("stub")
}

// DependencyRef is a value of a detail's "dependencies" (keyed by the
// lower-case bare id): a dependency as the catalogue names it. URL is set
// when it has a page; ID is then the id of that page (the current name of a
// renamed repository, the registry's spelling).
type DependencyRef struct {
	ID    string `json:"id"`
	Name  string `json:"name,omitempty"`
	Owner string `json:"owner,omitempty"`
	URL   string `json:"url,omitempty"`
}

// DetailLatest is a detail's "latest": the version (and the variant, for
// the server) the catalogue offers.
type DetailLatest struct {
	Variant string `json:"variant"`
	Version string `json:"version"`
}

// FeaturedTag is a tag the catalogue lists first, with the other tags that
// count as it.
type FeaturedTag struct {
	// ID is the tag itself and the filter value that selects the group.
	ID string
	// Aliases are other (normalised) tags that count as this one.
	Aliases []string
	// Labels are its names in the site's languages (en, zh-Hans, zh-Hant);
	// the search finds the tag by any of them.
	Labels [3]string
}

// FeaturedTagOf is a featured tag of a mod with the raw tags that put it
// there (shown in grey beside its name: "Teleport tp").
type FeaturedTagOf struct {
	Tag *FeaturedTag
	Raw []string
}

// Package is a catalogue package as an application sees it: only packages with
// a variant that has an entry for the side and the platform it installs for
// (Client.Side, Client.Platform) are kept. Versions, Files and LLRanges
// describe the preferred variant (rule A2 of the catalogue contract: "client",
// then "", then the others by name). The JSON names are a contract of `--json`
// output: keep them.
type Package struct {
	// Identifier is the catalogue id ("github.com/owner/repo").
	Identifier string `json:"identifier"`
	Name       string `json:"name"`
	// Description is the catalogue index's: cut to 200 characters as the
	// site lists and searches it.
	Description string `json:"description"`
	// FullDescription is the detail's whole description.
	FullDescription string `json:"-"`
	// Author is the repository owner, the same as Owner (kept for scripts).
	Author string `json:"author"`
	// Owner is the repository owner: the author, at https://github.com/<owner>.
	Owner      string   `json:"owner"`
	Tags       []string `json:"tags"`
	AvatarURL  string   `json:"avatarUrl"`
	ProjectURL string   `json:"projectUrl"`
	// License is the SPDX id, after the catalogue's overrides (LicenseOf).
	License       string `json:"license,omitempty"`
	LicenseFamily string `json:"licenseFamily"`
	// Stars is the GitHub star count.
	Stars float64 `json:"stars"`
	// Downloads is the catalogue index's download count (0 when it gives
	// none).
	Downloads float64 `json:"downloads"`
	// Percentile and Heat rank the mod among all the mods of the catalogue
	// index (Ranks): the popularity sort is Percentile, lowest first.
	Percentile float64 `json:"percentile"`
	Heat       int64   `json:"heat"`
	Updated    string  `json:"updated"`
	Created    string  `json:"created,omitempty"`
	// Side and Platform are what entries of the latest version run on.
	Side     []string `json:"side"`
	Platform []string `json:"platform"`
	// GameVersions are the game versions (a.b.c, newest first) the latest
	// version runs on, on the side the package is for: the member of the
	// catalogue's "games" of that side (prot/lip-catalog.7.scd, "Members").
	GameVersions []string `json:"gameVersions"`
	// Deps is what the latest version depends on: bare id (as the
	// catalogue names it) -> range (several ranges joined by " || "), the
	// package itself left out, as the catalogue index's deps.
	Deps map[string]string `json:"deps"`
	// Versions are the preferred variant's versions, newest first.
	Versions []string `json:"versions"`
	// LLRanges are the LeviLamina ranges any version of the preferred
	// variant depends on.
	LLRanges         []string  `json:"llRanges"`
	PreferredVariant string    `json:"preferredVariant"`
	Variants         []Variant `json:"variants"`
	// Files are the preferred variant's versions with their dependencies.
	Files []File `json:"-"`
	// Order is the package's position in the catalogue's index (its default
	// order, "relevance" without a search).
	Order int `json:"-"`
	// Modpack is whether the latest version is a modpack: its Kinds are
	// ["modpack"] (prot/lip-catalog.7.scd, "Members").
	Modpack bool `json:"modpack,omitempty"`
	// Kinds are its categories (CategoriesOf): what the latest version
	// installs, as the catalogue's "kinds" say, and "library" when an entry
	// of the latest version has the fake dependency "@library", as written
	// or as ids.ImplicitLibraries reads it; "mod" too when "library" is the
	// only one.
	Kinds []string `json:"kinds"`
}

// DefaultVariant is the variant installed when none is chosen: the
// preferred variant (rule A2).
func (p *Package) DefaultVariant() (Variant, bool) { panic("stub") }

// FindVariant returns the variant named key (case-insensitive; "" is the
// default variant).
func (p *Package) FindVariant(key string) (Variant, bool) { panic("stub") }

// LatestVersion is the version the catalogue offers as an update: the
// first stable version, else the newest (pickTargetVersion).
func (p *Package) LatestVersion() string { panic("stub") }

// ParsePackage converts a detail into a Package for DefaultSide and
// DefaultPlatform; ok is false when no variant of it has an entry for them
// (it cannot be installed there). Client.ParsePackage uses the client's side
// and platform instead, and ParsePackageFor the ones given.
func ParsePackage(d *Detail) (*Package, bool) { panic("stub") }

// ParsePackageFor converts a detail into a Package for side and platform.
func ParsePackageFor(d *Detail, side, platform string) (*Package, bool) { panic("stub") }

// SetStats sets the package's downloads and rank from the catalogue index;
// without them (nil) it has none and ranks last.
func (p *Package) SetStats(s *IndexStats) { panic("stub") }

// Variant is a variant of a package that has an entry for the side and the
// platform of its Package.
type Variant struct {
	// Key is the variant name; "" is the default variant.
	Key string `json:"key"`
	// Label is the variant name too (kept for scripts).
	Label string `json:"label"`
	// PackageIdentifier is the package argument that installs this
	// variant: "<id>#<key>", or the bare "<id>" for the default variant
	// ("<id>#" is not a package argument, lip(1), "Package arguments").
	PackageIdentifier string   `json:"packageIdentifier"`
	Versions          []string `json:"versions"`
	LLRanges          []string `json:"llRanges"`
	Files             []File   `json:"files"`
}

// File is one version of a variant: the dependencies of its entries for the
// side and the platform of its Package.
type File struct {
	Version           string            `json:"version"`
	Prerelease        bool              `json:"prerelease,omitempty"`
	Dependencies      map[string]string `json:"dependencies"`
	LLRanges          []string          `json:"llRanges"`
	OtherDependencies map[string]string `json:"otherDependencies"`
	// GameRanges are the ranges of its dependencies on the client game
	// (ids.MinecraftID), a virtual package the game of the instance
	// satisfies (lip-package(7), "The client game"). They are neither in
	// LLRanges nor in OtherDependencies.
	GameRanges []string `json:"gameRanges"`
	// Games are the client game versions (a.b.c) the catalogue says the
	// version runs on (DetailVersion.Games); when present they decide the
	// game's compatibility instead of GameRanges, with the loader list
	// (LoaderDB) checked against LLRanges. Nil when the catalogue gives none.
	Games []string `json:"games,omitempty"`
	// Inherited is true when LLRanges and GameRanges come from the
	// dependencies of the version (inheritRanges), which itself declares
	// neither.
	Inherited bool `json:"inherited,omitempty"`
	// Modpack is whether an entry of the version has the virtual dependency
	// "@modpack": the version is a modpack (lip.toml(5), "Keys").
	Modpack bool `json:"modpack,omitempty"`
}

// SelfVariantRelation lists the "#alias" variants a package's own entries
// depend on (LegacyScriptEngine#client_lua...). Installed mods whose
// folder or name is such an alias belong to the package.
type SelfVariantRelation struct {
	Identifier  string   `json:"identifier"`
	PackageName string   `json:"packageName"`
	Aliases     []string `json:"aliases"`
}

// Detail is a levimc.org/api/v5/mods/<id>/index.json document, reduced to the
// fields the launcher uses. Its variants are as the catalogue gives them, the
// legacy client variants of a tooth.json version folded (see legacy.go).
type Detail struct {
	ID          string          `json:"id"`
	Name        string          `json:"name,omitempty"`
	Description string          `json:"description,omitempty"`
	Owner       string          `json:"owner,omitempty"`
	Logo        string          `json:"logo,omitempty"`
	Repository  string          `json:"repository,omitempty"`
	Stars       float64         `json:"stars,omitempty"`
	Updated     string          `json:"updated,omitempty"`
	Created     string          `json:"created,omitempty"`
	License     string          `json:"license,omitempty"`
	Side        []string        `json:"side,omitempty"`
	Platform    []string        `json:"platform,omitempty"`
	Tags        []string        `json:"tags,omitempty"`
	Versions    []DetailVersion `json:"versions"`
	// Kinds are what the latest version installs (the catalogue's
	// "kinds"): ["modpack"] alone, else any of mod, addon, world and
	// library. A
	// document without them has none (Package.Kinds is then ["mod"]).
	Kinds []string `json:"kinds,omitempty"`
	// Latest names the version the catalogue offers (its deps describe it).
	Latest *DetailLatest `json:"latest,omitempty"`
	// Dependencies names every dependency as the catalogue does, by
	// lower-case bare id.
	Dependencies map[string]DependencyRef `json:"dependencies,omitempty"`
	// Readmes are not cached; only a direct fetch has them.
	Readmes []Readme `json:"readmes,omitempty"`
	// CatalogDescription is not in the document: it is the description the
	// catalogue index lists (mods[].description, cut to 200 characters),
	// which FetchDetails sets and the Cache keeps. The search reads it.
	CatalogDescription string `json:"catalogDescription,omitempty"`
	// CatalogStats is not in the document either: the mod's downloads and
	// rank among the mods of the catalogue index (IndexStats); nil when the
	// index was not read with the detail (FetchDetail).
	CatalogStats *IndexStats `json:"catalogStats,omitempty"`
	// Games are the game versions (a.b.c, newest first) the mod runs on, per
	// side, as the catalogue works them out along dependencies; nil when the
	// catalogue gives none.
	Games *SideGames `json:"games,omitempty"`
	// CatalogDeps is not in the document either: the catalogue's deps as
	// UnmarshalJSON works them out from the document's order (see
	// catalogDeps), kept by the Cache.
	CatalogDeps map[string]string `json:"catalogDeps,omitempty"`
}

// DetailVersion is one version of a Detail, newest first.
type DetailVersion struct {
	Version    string `json:"version"`
	Prerelease bool   `json:"prerelease,omitempty"`
	// Format is 4 for a version read from a lip.toml, 0 for one read from
	// a tooth.json (format 3 and older).
	Format int `json:"format,omitempty"`
	// Variants maps a variant name ("" is the default) to its entries.
	Variants map[string][]Entry `json:"variants"`
	// Games are the game versions (a.b.c) the version runs on, per side, as
	// the catalogue works them out from its dependencies on the game, on
	// LeviLamina and on other mods; nil when the catalogue gives none.
	Games *SideGames `json:"games,omitempty"`
	// Builds are the exact builds of the game (a.b.c.d, as Mojang writes
	// them) the version runs on, per side, as the catalogue works them out;
	// nil when it gives none. Only the client builds of LeviLamina's file are
	// read (LoaderDBFromDetail); they are not a complete list for other mods.
	Builds *SideGames `json:"builds,omitempty"`
	// VariantOrder is not a member of the document: the names of Variants
	// in the order the document gives them (the order lip offers the
	// variants of a server in, OfferedVariants). UnmarshalJSON sets it, and
	// the Cache keeps it; nil for a version built in code.
	VariantOrder []string `json:"variantOrder,omitempty"`
}

// SideGames are the catalogue's "games": game versions (major.minor.patch)
// per side, newest first; a side the catalogue does not know is absent.
type SideGames struct {
	Server []string `json:"server,omitempty"`
	Client []string `json:"client,omitempty"`
}

// Entry is an entry of a variant: where it runs and what it depends on.
type Entry struct {
	Side     string `json:"side"`
	Platform string `json:"platform"`
	// Deps maps a dependency key ("<id>[#<variant>]", a short key written
	// in full, ids.ExpandShort) to a version range, without the fake and the
	// virtual dependencies, which name no package (ids.ClassifyDependency).
	Deps map[string]string `json:"deps"`
	// Modpack is whether "deps" has the fake dependency "@modpack".
	Modpack bool `json:"modpack,omitempty"`
	// Library is whether "deps" has the fake dependency "@library", which
	// marks a prerequisite library (ids.LibraryKey); for a package of
	// ids.ImplicitLibraries, always. Any other fake key is ignored.
	Library bool `json:"library,omitempty"`
	// Game is the range of the virtual dependency on the game
	// (ids.MinecraftID, or its legacy alias ids.BDSID with any build hint),
	// which is not in Deps: it names the game of the workspace, no package.
	Game string `json:"game,omitempty"`
}

// Readme is a README the catalogue extracted from the repository.
type Readme struct {
	File string `json:"file"`
	Lang string `json:"lang"`
	Text string `json:"text"`
}

// Readme is the README of the mod to show in an interface whose language is
// language ("en", "zh-Hans" or "zh-Hant"), as levimc.org picks it: the one
// in that language (tags compared ASCII case-insensitively); for Chinese,
// else the one in the other script, else any other Chinese one ("zh",
// "zh-*", "zh_*"); else the first. Readmes without text are left out. ""
// when there is none.
func (d *Detail) Readme(language string) string { panic("stub") }

// Index is the parsed catalogue.
type Index struct {
	// Packages are the packages that can be installed for the side and the
	// platform the index was built for, in the order of the details given to
	// Build (the catalogue index's order).
	Packages     []*Package
	SelfVariants []SelfVariantRelation
	// contains filtered or unexported fields
}

// Build is BuildFor for DefaultSide and DefaultPlatform. Client.Build uses
// the client's side and platform instead.
func Build(details []*Detail) *Index { panic("stub") }

// BuildFor parses details into an Index of the packages that can be installed
// for side and platform (parsePackageIndexResult). Packages keep the order of
// details, which is the catalogue index's order when they come from
// FetchDetails or the Cache: "relevance" without a search.
func BuildFor(details []*Detail, side, platform string) *Index { panic("stub") }

// Find looks a package up by identifier (exact, then without "#variant",
// then ignoring case), and also by lookup key so "owner/repo"
// finds "github.com/owner/repo".
func (idx *Index) Find(identifier string) (*Package, bool) { panic("stub") }

// Reference is a package reference typed by a user:
// "owner/repo", "github.com/owner/repo" or a URL, optionally followed by
// "#variant" and "@version".
type Reference struct {
	// ID is the catalogue identifier: "github.com/owner/repo".
	ID      string
	Variant string
	// HasVariant is set when the reference names a variant, "" (a "#"
	// with nothing after it) included.
	HasVariant bool
	Version    string
}

// ParseReference parses a package reference. ok is false when s is not
// shaped like a package (it needs an owner and a repository).
func ParseReference(s string) (Reference, bool) { panic("stub") }

// GDKVersion is an entry of the list of versions of the client for Windows:
// a version of the game (four numbers, the fourth written with two digits,
// such as "1.26.70.03") and what a launcher installs it from. Members other
// than version are not defined by the protocol; they are read as given,
// their zero value when missing or not of their type.
type GDKVersion struct {
	Version string `json:"version"`
	// URLs are the addresses of the package (.msixvc) of the version.
	URLs []string `json:"urls,omitempty"`
	// Timestamp is when levimc.org first listed it, in Unix seconds.
	Timestamp int64 `json:"timestamp,omitempty"`
	// MD5 is the MD5 of the package, in lower-case hexadecimal.
	MD5 string `json:"md5,omitempty"`
}

// GDKVersions is https://levimc.org/api/v5/mc/gdk/versions/index.json: the
// versions of the game for Windows, release and preview, each newest first.
type GDKVersions struct {
	Release []GDKVersion `json:"release"`
	Preview []GDKVersion `json:"preview"`
}

// AndroidVersion is an entry of the list of versions of the client for
// Android: a version of the game (three or four numbers, the fourth
// without leading zeros, such as "1.26.70.3"), its version code, and
// whether it is a beta (exactly true).
type AndroidVersion struct {
	Code    int64  `json:"code"`
	Version string `json:"version"`
	Beta    bool   `json:"beta"`
}

// AndroidVersions is https://levimc.org/api/v5/mc/android/versions/index.json:
// the versions of the game for Android by ABI ("arm64-v8a"), each newest
// first.
type AndroidVersions map[string][]AndroidVersion

// ClientVersion is a version of the client of a platform: the version of the
// game as its file writes it, and whether it is a preview.
type ClientVersion struct {
	Version string `json:"version"`
	Preview bool   `json:"preview"`
}

// ModState maps one installed mod to the catalogue (ModPackageState).
type ModState struct {
	Source        string `json:"source"`
	Identifier    string `json:"identifier"`
	IdentifierKey string `json:"identifierKey"`
	// TargetVersion is the version an update installs.
	TargetVersion string `json:"targetVersion"`
	CanUpdate     bool   `json:"canUpdate"`
	PackageName   string `json:"packageName"`
	Mapping       string `json:"mapping"`
	MatchedAlias  string `json:"matchedAlias"`
}

// ModInfo is an installed mod as the mapping to the catalogue reads it: the
// name and version of its manifest, and the directory below mods/ that holds
// it.
type ModInfo struct {
	Name    string `json:"name"`
	Version string `json:"version"`
	Folder  string `json:"folder"`
}

// Mapper maps installed mods to catalogue packages.
type Mapper struct {
	// contains filtered or unexported fields
}

// ForGame makes update targets the newest versions that run on the game
// version game (see UpdateTarget). Without game or db they stay the
// catalogue's latest versions.
func (m *Mapper) ForGame(game string, db LoaderDB) *Mapper { panic("stub") }

// NewMapper prepares the lookups of the catalogue (all packages, hidden or
// not).
func NewMapper(idx *Index) *Mapper { panic("stub") }

// Map maps each mod (by folder) to the catalogue
// (buildModPackageStateByFolder). A nil mapper (catalogue not loaded) maps
// everything but LeviLamina to SourceNone.
func (m *Mapper) Map(mods []ModInfo) map[string]ModState { panic("stub") }

// Group is the mods that came from one catalogue package (CatalogGroupItem).
type Group struct {
	Identifier       string
	PackageName      string
	InstalledVersion string
	Explicit         bool
	Folders          []string
	Mods             []ModInfo
	ChildLabels      []string
	AllEnabled       bool
	AnyEnabled       bool
	TargetVersion    string
	CanUpdate        bool
	SelfVariant      bool
}

// Item is a mod that is not part of a group.
type Item struct {
	Folder string
	Mod    ModInfo
	State  ModState
}

// Listing splits mods into package groups and plain mods.
type Listing struct {
	Groups []Group
	Items  []Item
}

// BuildListing groups uniquely mapped mods by package (buildListItems). A
// group counts only when the workspace reports its package installed, or
// when it was matched by a self-variant alias and the state query failed.
// states is keyed by LookupKey. Both lists are sorted by name.
func BuildListing(mods []ModInfo, mapped map[string]ModState, states map[string]InstallState, enabled map[string]bool) Listing {
	panic("stub")
}

// InstallState is a package's state in an instance's workspace.
type InstallState struct {
	Installed        bool
	Explicit         bool
	InstalledVersion string
	Error            string
}

// PlanInput is what deciding an install needs.
type PlanInput struct {
	Variant Variant
	// Version is the requested version; "" picks the newest version the
	// instance's game supports, else the newest.
	Version string
	// GameVersion is the instance's game version ("1.21.50.07").
	GameVersion string
	// DB is the loader list (Client.FetchLoaderDB); nil when it could not
	// be read (BlockLoaderDBUnavailable).
	DB LoaderDB
	// Loader and Pkg are the workspace states of LeviLamina and the package.
	Loader InstallState
	Pkg    InstallState
	// LoaderVersion is the requested LeviLamina version ("" = default).
	LoaderVersion string
}

// Plan is the decision for one install.
type Plan struct {
	Version string
	File    File
	// RequiresLoader: the version depends on LeviLamina.
	RequiresLoader bool
	// GameCompatible: the instance's game satisfies the version's
	// dependencies on the client game (File.GameRanges), and has a
	// LeviLamina version the package accepts (or it needs none).
	GameCompatible bool
	// SupportedGames are the game versions the chosen version supports,
	// for a version that depends on LeviLamina: those of the loader list
	// that satisfy its dependencies on the client game too.
	SupportedGames []string
	// LoaderCompatible: the installed LeviLamina satisfies the version.
	LoaderCompatible bool
	// NeedsLoader: LeviLamina must be installed or changed first, to
	// LoaderVersion; ReplacesLoader when one is installed already.
	NeedsLoader      bool
	ReplacesLoader   bool
	LoaderDowngrade  bool
	LoaderOptions    []string
	LoaderVersion    string
	InstalledLoader  string
	Action           string
	InstalledVersion string
	// Blocker is set when the install cannot run (a Block* code).
	Blocker string
}

// Decide works out what installing a package version means for an
// instance.
func Decide(in PlanInput) Plan { panic("stub") }

// Rank is how popular a mod is among the mods of the catalogue index, as
// every client of the catalogue (levimc.org/mods, lip, the launchers)
// works it out from the index's stars and downloads.
type Rank struct {
	// Percentile is k / N, where k is how many mods have more stars or
	// more downloads than this one (the larger of the two counts) and N
	// is the number of mods: 0 is the most popular. Lower sorts first.
	Percentile float64 `json:"percentile"`
	// Heat is the displayed popularity: the geometric mean of the stars
	// and the downloads found at the mod's rank k, round(sqrt((S[k]+1) *
	// (D[k]+1))) - 1 with S and D sorted most first. It grows as the rank
	// improves and is never above the mod's own geometric mean.
	Heat int64 `json:"heat"`
}

// Semver is a parsed MAJOR.MINOR.PATCH[-PRE] version.
type Semver struct {
	Major, Minor, Patch uint64
	Pre                 []string
}

// ParseSemver parses a strict semantic version ("v" prefix allowed).
func ParseSemver(s string) (Semver, bool) { panic("stub") }

// Compare orders two versions: a release is above its pre-releases, and
// pre-release identifiers compare numerically when both are numbers.
func (a Semver) Compare(b Semver) int { panic("stub") }

// LoaderDB is the loader list (prot/lip-catalog.7.scd, "Compatibility of
// the client"): it maps a game of an instance ("1.21.50.07") to the
// LeviLamina versions for it. LoaderDBFromDetail reads it from LeviLamina's
// file of the catalogue (Client.FetchLoaderDB, Source.LoaderDB).
type LoaderDB map[string][]string

// LoaderDBFromDetail is the loader list of LeviLamina's file of the
// catalogue (LeviLaminaID): for each version V, in the file's order, each
// client build of V (DetailVersion.Builds) that is a game of an instance
// (versions.ParseGame) is a key, as the file writes it, that has
// the version of V, each version once. Builds that are not games are left
// out. Two spellings of one game ("1.21.132.1" and "1.21.132.01") are two
// keys; Versions joins them. A nil detail, or one without client builds,
// gives an empty list.
func LoaderDBFromDetail(d *Detail) LoaderDB { panic("stub") }

// Versions returns the LeviLamina versions the loader list has for a game
// of an instance (prot/lip-catalog.7.scd, "Compatibility of the client"):
// those of the games equal to it (GamesEqual), each once, in the list's
// order; nil when there are none or gameVersion is not a game (white space
// included: " 1.21.50.07" is not a game).
func (db LoaderDB) Versions(gameVersion string) []string { panic("stub") }

// Supports reports whether LeviLamina supports a game version.
func (db LoaderDB) Supports(gameVersion string) bool { panic("stub") }

// GameVersions lists the supported game versions, newest first.
func (db LoaderDB) GameVersions() []string { panic("stub") }

// ResolveGame finds the game version key matching spec: "latest" (the
// newest), an exact version (also "1.21.50.7" for "1.21.50.07"), else the
// newest key with spec as a dotted prefix on segment boundaries. ok is
// false when none matches.
func (db LoaderDB) ResolveGame(spec string) (string, bool) { panic("stub") }
