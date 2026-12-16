package catalog

import (
	"encoding/json"
	"net/url"
	"sort"
	"strings"

	"github.com/LiteLDev/lip/sdk/go/engine"
	"github.com/LiteLDev/lip/sdk/go/ids"
	"github.com/LiteLDev/lip/sdk/go/pkgmodel"
)

// LeviLaminaID is the catalogue identifier of LeviLamina.
const LeviLaminaID = "github.com/LiteLDev/LeviLamina"

const leviLaminaOwnerRepo = "liteldev/levilamina"

// Sides of an entry of a package file (lip.toml side).
const (
	SideServer = "server"
	SideClient = "client"
)

// DefaultSide is the side a Client installs for when its Side is "": the
// client.
const DefaultSide = SideClient

// TargetSide is DefaultSide.
//
// Deprecated: set Client.Side, or pass the side to ParsePackageFor.
const TargetSide = DefaultSide

// DefaultPlatform is the platform a Client installs for when its Platform is
// "", and the one ParsePackage and Build use: the .NET RID of this process
// (engine.CurrentPlatform: "win-x64" on Windows x64), worked out at each
// call. Nothing in this package keeps a mutable platform of its own.
func DefaultPlatform() string { return engine.CurrentPlatform() }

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
	// of the latest version has the fake dependency "@library".
	Kinds []string `json:"kinds"`
}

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

// DefaultVariant is the variant installed when none is chosen: the
// preferred variant (rule A2).
func (p *Package) DefaultVariant() (Variant, bool) {
	for _, v := range p.Variants {
		if v.Key == p.PreferredVariant {
			return v, true
		}
	}
	if len(p.Variants) > 0 {
		return p.Variants[0], true
	}
	return Variant{}, false
}

// FindVariant returns the variant named key (case-insensitive; "" is the
// default variant).
func (p *Package) FindVariant(key string) (Variant, bool) {
	for _, v := range p.Variants {
		if strings.EqualFold(v.Key, strings.TrimSpace(key)) {
			return v, true
		}
	}
	return Variant{}, false
}

// LatestVersion is the version the catalogue offers as an update: the
// first stable version, else the newest (pickTargetVersion).
func (p *Package) LatestVersion() string { return PickTargetVersion(p.Versions) }

// PickTargetVersion returns the first version without "-" in a newest-first
// list, else the first one.
func PickTargetVersion(versions []string) string {
	first := ""
	for _, v := range versions {
		v = strings.TrimSpace(v)
		if v == "" {
			continue
		}
		if first == "" {
			first = v
		}
		if IsStable(v) {
			return v
		}
	}
	return first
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

// UnmarshalJSON decodes a version and, unless the document gives it (the
// Cache), records the order of its variants (VariantOrder).
func (v *DetailVersion) UnmarshalJSON(b []byte) error {
	type plain DetailVersion
	var p plain
	if err := json.Unmarshal(b, &p); err != nil {
		return err
	}
	*v = DetailVersion(p)
	if v.VariantOrder != nil || len(v.Variants) == 0 {
		return nil
	}
	var raw struct {
		Variants json.RawMessage `json:"variants"`
	}
	if json.Unmarshal(b, &raw) != nil {
		return nil
	}
	if names, _, err := orderedObject(raw.Variants); err == nil {
		v.VariantOrder = []string{}
		for _, n := range names {
			if !contains(v.VariantOrder, n) {
				v.VariantOrder = append(v.VariantOrder, n)
			}
		}
	}
	return nil
}

// sideGames is the member of games for side: Server for SideServer, Client
// otherwise; nil when there is none.
func sideGames(g *SideGames, side string) []string {
	if g == nil {
		return nil
	}
	if side == SideServer {
		return g.Server
	}
	return g.Client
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
	// Deps maps a dependency key ("<id>[#<variant>]") to a version range,
	// without the virtual dependencies, which name no package.
	Deps map[string]string `json:"deps"`
	// Modpack is whether "deps" has the fake dependency "@modpack".
	Modpack bool `json:"modpack,omitempty"`
	// Library is whether "deps" has the fake dependency "@library", which
	// marks a prerequisite library (ids.LibraryKey); for a package of
	// ids.ImplicitLibraries, always (Detail.UnmarshalJSON).
	Library bool `json:"library,omitempty"`
	// Game is the range of the virtual dependency on the game
	// (ids.MinecraftID, or its legacy alias ids.BDSID), which
	// is not in Deps: it names the game of the instance, no package.
	Game string `json:"game,omitempty"`
}

// UnmarshalJSON decodes an entry, taking the fake and the virtual
// dependencies out of Deps (ids.ClassifyDependency): the fake dependency
// "@modpack" sets Modpack, "@library" sets Library, any other fake key is
// ignored, and the game (ids.MinecraftID, or its legacy
// alias ids.BDSID, with any build hint) sets Game: the range of a key
// without a build hint when there is one. A short key is written in full
// (ids.ExpandShort).
func (e *Entry) UnmarshalJSON(b []byte) error {
	type plain Entry
	var p plain
	if err := json.Unmarshal(b, &p); err != nil {
		return err
	}
	*e = Entry(p)
	keys := make([]string, 0, len(e.Deps))
	for k := range e.Deps {
		keys = append(keys, k)
	}
	sort.Strings(keys)
	gameFound, gameHinted := false, false
	for _, k := range keys {
		v := e.Deps[k]
		d := ids.ClassifyDependency(k)
		switch d.Kind {
		case ids.KindFake:
			// "@modpack" and "@library" are markers.
			switch k {
			case ids.ModpackKey:
				e.Modpack = true
			case ids.LibraryKey:
				e.Library = true
			}
			delete(e.Deps, k)
		case ids.KindIgnored:
			delete(e.Deps, k)
		case ids.KindVirtual:
			// A key without a build hint wins over one with a hint; among
			// keys alike, the first in byte order.
			if hinted := d.BuildHint != ""; !gameFound || (gameHinted && !hinted) {
				e.Game, gameFound, gameHinted = v, true, hinted
			}
			delete(e.Deps, k)
		default:
			if d.Expanded != k {
				delete(e.Deps, k)
				e.Deps[d.Expanded] = v
			}
		}
	}
	return nil
}

// Readme is a README the catalogue extracted from the repository.
type Readme struct {
	File string `json:"file"`
	Lang string `json:"lang"`
	Text string `json:"text"`
}

// normalizeIdentifier lowercases an identifier and strips the scheme and
// surrounding slashes (normalizePackageIdentifier).
func normalizeIdentifier(v string) string {
	s := strings.ToLower(strings.TrimSpace(v))
	s = strings.TrimPrefix(s, "https://")
	s = strings.TrimPrefix(s, "http://")
	s = strings.TrimLeft(s, "/")
	return strings.TrimRight(s, "/")
}

func ownerRepo(v string) string {
	n := normalizeIdentifier(v)
	if n == "" {
		return ""
	}
	base := strings.SplitN(n, "#", 2)[0]
	parts := splitNonEmpty(base, "/")
	if len(parts) < 2 {
		return base
	}
	return parts[len(parts)-2] + "/" + parts[len(parts)-1]
}

// IsLeviLamina reports whether an identifier names LeviLamina, with any
// variant or prefix ("github.com/LiteLDev/LeviLamina#client").
func IsLeviLamina(v string) bool {
	n := normalizeIdentifier(v)
	if n == "" {
		return false
	}
	base := strings.SplitN(n, "#", 2)[0]
	return base == leviLaminaOwnerRepo || ownerRepo(base) == leviLaminaOwnerRepo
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

// compareVariantNames orders variant names as rule A2 prefers them:
// "client", the default "", then the others by name.
func compareVariantNames(a, b string) int {
	rank := func(k string) int {
		switch k {
		case "client":
			return 0
		case "":
			return 1
		}
		return 2
	}
	if d := rank(a) - rank(b); d != 0 {
		return d
	}
	return strings.Compare(a, b)
}

// QualifyingVariants are the variant names with an entry for side (and
// platform, when not ""), in rule A2's order.
func QualifyingVariants(variants map[string][]Entry, side, platform string) []string {
	out := []string{}
	for name, entries := range variants {
		for _, e := range entries {
			if e.Side == side && (platform == "" || strings.EqualFold(e.Platform, platform)) {
				out = append(out, name)
				break
			}
		}
	}
	sort.Slice(out, func(i, j int) bool { return compareVariantNames(out[i], out[j]) < 0 })
	return out
}

// PreferredVariant is the variant to install for a side and platform (rule
// A2): among those with an entry for them, "client", then the default "",
// then the others by name; ok is false when none has one.
func PreferredVariant(variants map[string][]Entry, side, platform string) (string, bool) {
	q := QualifyingVariants(variants, side, platform)
	if len(q) == 0 {
		return "", false
	}
	return q[0], true
}

// readsForClientOnly reports whether the variant name of version v is one
// that a server is never offered (prot/lip-catalog.7.scd, "Offered
// variants"): a legacy client variant ("client", "client_<y>") of a version
// read from a tooth.json, which keeps the client build there even when it
// has a server entry.
func readsForClientOnly(v DetailVersion, name string) bool {
	if v.Format == tomlFormat {
		return false
	}
	_, legacy := LegacyClientBase(name)
	return legacy
}

// variantOrder lists the names of the variants of v in the document's order
// (VariantOrder), any name it does not give after them by name.
func variantOrder(v DetailVersion) []string {
	out := []string{}
	for _, n := range v.VariantOrder {
		if _, ok := v.Variants[n]; ok && !contains(out, n) {
			out = append(out, n)
		}
	}
	var rest []string
	for n := range v.Variants {
		if !contains(out, n) {
			rest = append(rest, n)
		}
	}
	sort.Strings(rest)
	return append(out, rest...)
}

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
func OfferedVariants(v DetailVersion, side, platform string) []string {
	if side != SideServer {
		return QualifyingVariants(v.Variants, side, platform)
	}
	if v.Variants == nil {
		return []string{""}
	}
	offers := func(name string) bool {
		if readsForClientOnly(v, name) {
			return false
		}
		for _, e := range v.Variants[name] {
			if e.Side == side && (platform == "" || strings.EqualFold(e.Platform, platform)) {
				return true
			}
		}
		return false
	}
	out := []string{}
	if offers("") {
		out = append(out, "")
	}
	for _, n := range variantOrder(v) {
		if n != "" && offers(n) {
			out = append(out, n)
		}
	}
	return out
}

// ChooseVariant is the variant to install from a detail for side and
// platform. For a version named (when the detail has it), the first variant
// it offers (OfferedVariants). Otherwise, for SideServer, the variant lip
// offers first: that of "latest" when the latest version offers it, else
// the first the latest version offers (none when it offers none); for any
// other side, the first variant the newest version that offers any offers.
func ChooseVariant(d *Detail, version, side, platform string) (string, bool) {
	if d == nil {
		return "", false
	}
	first := func(names []string) (string, bool) {
		if len(names) == 0 {
			return "", false
		}
		return names[0], true
	}
	if want := NormalizeSemverInput(version); want != "" {
		for _, v := range d.Versions {
			if strings.EqualFold(NormalizeSemverInput(v.Version), want) {
				return first(OfferedVariants(v, side, platform))
			}
		}
	}
	if side == SideServer {
		i := latestOf(d)
		if i < 0 {
			return "", false
		}
		offered := OfferedVariants(d.Versions[i], side, platform)
		if d.Latest != nil && contains(offered, d.Latest.Variant) {
			return d.Latest.Variant, true
		}
		return first(offered)
	}
	for _, v := range d.Versions {
		if name, ok := first(OfferedVariants(v, side, platform)); ok {
			return name, true
		}
	}
	return "", false
}

// latestOf is the index of the latest version of a detail
// (prot/lip-catalog.7.scd, "Versions and variants"): the first that is not
// a prerelease (no "-"), else the first; versions without a version left
// out; -1 when there is none.
func latestOf(d *Detail) int {
	first := -1
	for i, v := range d.Versions {
		s := strings.TrimSpace(v.Version)
		if s == "" {
			continue
		}
		if first < 0 {
			first = i
		}
		if IsStable(s) {
			return i
		}
	}
	return first
}

// variantPackageIdentifier is the package argument of the variant key of
// identifier: "<id>#<key>", or "<id>" for the default variant "".
func variantPackageIdentifier(identifier, key string) string {
	base := strings.TrimSpace(strings.SplitN(strings.TrimSpace(identifier), "#", 2)[0])
	if base == "" {
		return ""
	}
	if key = strings.TrimSpace(key); key == "" {
		return base
	}
	return base + "#" + key
}

// variantsOf lists the variants of a detail with an entry for side and
// platform in some version, each with the versions that have one, in rule
// A2's order.
func variantsOf(d *Detail, identifier, side, platform string) []Variant {
	names := []string{}
	for _, ver := range d.Versions {
		for _, n := range OfferedVariants(ver, side, platform) {
			if !contains(names, n) {
				names = append(names, n)
			}
		}
	}
	sort.Slice(names, func(i, j int) bool { return compareVariantNames(names[i], names[j]) < 0 })
	out := []Variant{}
	for _, key := range names {
		v := Variant{Key: key, Label: key, PackageIdentifier: variantPackageIdentifier(identifier, key),
			Versions: []string{}, LLRanges: []string{}, Files: []File{}}
		for _, ver := range d.Versions {
			version := strings.TrimSpace(ver.Version)
			if version == "" || contains(v.Versions, version) {
				continue
			}
			if side == SideServer && readsForClientOnly(ver, key) {
				continue
			}
			matched := false
			// A pre-release is a version with a "-", whatever the flag says.
			f := File{Version: version, Prerelease: !IsStable(version), Dependencies: map[string]string{}, LLRanges: []string{},
				GameRanges: []string{}, OtherDependencies: map[string]string{}}
			if side == pkgmodel.SideClient && ver.Games != nil && len(ver.Games.Client) > 0 {
				f.Games = append([]string{}, ver.Games.Client...)
			}
			for _, e := range ver.Variants[key] {
				if e.Side != side || !strings.EqualFold(e.Platform, platform) {
					continue
				}
				matched = true
				f.Modpack = f.Modpack || e.Modpack
				// The game dependency is Game, not one of Deps (UnmarshalJSON);
				// that of a client entry is the client game.
				if g := strings.TrimSpace(e.Game); side == pkgmodel.SideClient && g != "" && !contains(f.GameRanges, g) {
					f.GameRanges = append(f.GameRanges, g)
				}
				depKeys := make([]string, 0, len(e.Deps))
				for k := range e.Deps {
					depKeys = append(depKeys, k)
				}
				sort.Strings(depKeys)
				for _, k := range depKeys {
					nk, rng := strings.TrimSpace(k), strings.TrimSpace(e.Deps[k])
					if nk == "" || rng == "" {
						continue
					}
					f.Dependencies[nk] = rng
					if IsLeviLamina(nk) {
						if !contains(f.LLRanges, rng) {
							f.LLRanges = append(f.LLRanges, rng)
						}
						continue
					}
					if ids.IsGame(nk) {
						if !contains(f.GameRanges, rng) {
							f.GameRanges = append(f.GameRanges, rng)
						}
						continue
					}
					f.OtherDependencies[nk] = rng
				}
			}
			if !matched {
				continue
			}
			v.Files = append(v.Files, f)
			v.Versions = append(v.Versions, version)
		}
		if len(v.Files) == 0 {
			continue
		}
		// The catalogue lists versions newest first; keep that order however
		// a document lists them.
		sort.SliceStable(v.Files, func(i, j int) bool { return CompareSemverLike(v.Files[i].Version, v.Files[j].Version) > 0 })
		for i, f := range v.Files {
			v.Versions[i] = f.Version
			for _, r := range f.LLRanges {
				if !contains(v.LLRanges, r) {
					v.LLRanges = append(v.LLRanges, r)
				}
			}
		}
		out = append(out, v)
	}
	return out
}

func contains(list []string, s string) bool {
	for _, x := range list {
		if x == s {
			return true
		}
	}
	return false
}

func normalizeHTTPURL(raw string) string {
	raw = strings.TrimSpace(raw)
	if raw == "" {
		return ""
	}
	u, err := url.Parse(raw)
	if err != nil || (u.Scheme != "http" && u.Scheme != "https") || u.Host == "" {
		return ""
	}
	if u.Path == "" {
		u.Path = "/"
	}
	return u.String()
}

// inferAuthor is the owner segment of an identifier.
func inferAuthor(identifier string) string {
	parts := splitNonEmpty(identifier, "/")
	if len(parts) >= 3 && strings.Contains(parts[0], ".") {
		return parts[1]
	}
	if len(parts) >= 2 {
		return parts[len(parts)-2]
	}
	return ""
}

// inferProjectURL is https://github.com/owner/repo for a two-part id,
// otherwise https://<id>.
func inferProjectURL(identifier string) string {
	if direct := normalizeHTTPURL(identifier); direct != "" {
		return direct
	}
	n := strings.Trim(strings.TrimSpace(identifier), "/")
	if n == "" || !strings.Contains(n, "/") {
		return ""
	}
	parts := splitNonEmpty(n, "/")
	if len(parts) == 2 && !strings.Contains(parts[0], ".") && !strings.Contains(parts[0], ":") {
		return normalizeHTTPURL("https://github.com/" + parts[0] + "/" + parts[1])
	}
	return normalizeHTTPURL("https://" + n)
}

// OwnerURL is the GitHub page of an owner: the author's link.
func OwnerURL(owner string) string {
	if strings.TrimSpace(owner) == "" {
		return ""
	}
	return "https://github.com/" + url.PathEscape(strings.TrimSpace(owner))
}

// ParsePackage converts a detail into a Package for DefaultSide and
// DefaultPlatform; ok is false when no variant of it has an entry for them
// (it cannot be installed there). Client.ParsePackage uses the client's side
// and platform instead, and ParsePackageFor the ones given.
func ParsePackage(d *Detail) (*Package, bool) {
	return ParsePackageFor(d, DefaultSide, DefaultPlatform())
}

// ParsePackageFor converts a detail into a Package for side and platform.
func ParsePackageFor(d *Detail, side, platform string) (*Package, bool) {
	if d == nil {
		return nil, false
	}
	id := strings.TrimSpace(d.ID)
	if id == "" {
		return nil, false
	}
	variants := variantsOf(d, id, side, platform)
	if len(variants) == 0 {
		return nil, false
	}
	preferred := variants[0]
	if key, ok := ChooseVariant(d, "", side, platform); ok {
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
		owner = inferAuthor(id)
	}
	license := LicenseOf(id, strings.TrimSpace(d.License))
	project := normalizeHTTPURL(d.Repository)
	if project == "" {
		project = inferProjectURL(id)
	}
	nonNil := func(s []string) []string {
		if s == nil {
			return []string{}
		}
		return s
	}
	p := &Package{
		Identifier:       id,
		Name:             name,
		Description:      catalogDescription(d),
		FullDescription:  strings.TrimSpace(d.Description),
		Author:           owner,
		Owner:            owner,
		Tags:             nonNil(d.Tags),
		AvatarURL:        normalizeHTTPURL(d.Logo),
		ProjectURL:       project,
		License:          license,
		LicenseFamily:    LicenseFamily(license),
		Stars:            d.Stars,
		Updated:          strings.TrimSpace(d.Updated),
		Created:          strings.TrimSpace(d.Created),
		Side:             nonNil(d.Side),
		Platform:         nonNil(d.Platform),
		GameVersions:     nonNil(sideGames(d.Games, side)),
		Deps:             latestDeps(d),
		Versions:         preferred.Versions,
		LLRanges:         preferred.LLRanges,
		PreferredVariant: preferred.Key,
		Variants:         variants,
		Files:            preferred.Files,
		Kinds:            latestKinds(d),
	}
	p.Modpack = contains(p.Kinds, CategoryModpack)
	p.SetStats(d.CatalogStats)
	return p, true
}

// SetStats sets the package's downloads and rank from the catalogue index;
// without them (nil) it has none and ranks last.
func (p *Package) SetStats(s *IndexStats) {
	if s == nil {
		p.Downloads, p.Percentile, p.Heat = 0, 1, 0
		return
	}
	p.Downloads, p.Percentile, p.Heat = s.Downloads, s.Percentile, s.Heat
}

// selfVariantAliases lists the "#alias" suffixes of the dependencies of a
// detail's entries that point back to the package itself, lower case.
func selfVariantAliases(d *Detail, identifier string) []string {
	base := strings.SplitN(normalizeIdentifier(identifier), "#", 2)[0]
	if base == "" {
		return nil
	}
	set := map[string]bool{}
	for _, ver := range d.Versions {
		for _, entries := range ver.Variants {
			for _, e := range entries {
				for k := range e.Deps {
					n := normalizeIdentifier(k)
					i := strings.Index(n, "#")
					if i < 0 || n[:i] != base {
						continue
					}
					if alias := strings.ToLower(strings.TrimSpace(n[i+1:])); alias != "" {
						set[alias] = true
					}
				}
			}
		}
	}
	out := make([]string, 0, len(set))
	for a := range set {
		out = append(out, a)
	}
	sort.Slice(out, func(i, j int) bool { return localeCompare(out[i], out[j]) < 0 })
	return out
}

// Index is the parsed catalogue.
type Index struct {
	// Packages are the packages that can be installed for the side and the
	// platform the index was built for, in the order of the details given to
	// Build (the catalogue index's order).
	Packages     []*Package
	SelfVariants []SelfVariantRelation
	byID         map[string]*Package
}

// Build is BuildFor for DefaultSide and DefaultPlatform. Client.Build uses
// the client's side and platform instead.
func Build(details []*Detail) *Index {
	return BuildFor(details, DefaultSide, DefaultPlatform())
}

// BuildFor parses details into an Index of the packages that can be installed
// for side and platform (parsePackageIndexResult). Packages keep the order of
// details, which is the catalogue index's order when they come from
// FetchDetails or the Cache: "relevance" without a search.
func BuildFor(details []*Detail, side, platform string) *Index {
	idx := &Index{Packages: []*Package{}, SelfVariants: []SelfVariantRelation{}, byID: map[string]*Package{}}
	rel := map[string]*SelfVariantRelation{}
	var relOrder []string
	for _, d := range details {
		if d == nil {
			continue
		}
		p, ok := ParsePackageFor(d, side, platform)
		if ok {
			if _, dup := idx.byID[p.Identifier]; !dup {
				p.Order = len(idx.Packages)
				idx.byID[p.Identifier] = p
				idx.Packages = append(idx.Packages, p)
			}
		}
		aliases := selfVariantAliases(d, d.ID)
		if len(aliases) == 0 {
			continue
		}
		id := strings.TrimSpace(d.ID)
		if ok {
			id = p.Identifier
		}
		if id == "" {
			continue
		}
		r := rel[id]
		if r == nil {
			name := id
			if ok {
				name = p.Name
			}
			r = &SelfVariantRelation{Identifier: id, PackageName: name}
			rel[id] = r
			relOrder = append(relOrder, id)
		}
		for _, a := range aliases {
			if !contains(r.Aliases, a) {
				r.Aliases = append(r.Aliases, a)
			}
		}
		sort.Slice(r.Aliases, func(i, j int) bool { return localeCompare(r.Aliases[i], r.Aliases[j]) < 0 })
	}
	for _, id := range relOrder {
		idx.SelfVariants = append(idx.SelfVariants, *rel[id])
	}
	idx.inheritRanges()
	sort.SliceStable(idx.SelfVariants, func(i, j int) bool {
		a, b := idx.SelfVariants[i], idx.SelfVariants[j]
		return localeCompare(firstNonEmpty(a.PackageName, a.Identifier), firstNonEmpty(b.PackageName, b.Identifier)) < 0
	})
	return idx
}

func firstNonEmpty(s ...string) string {
	for _, x := range s {
		if strings.TrimSpace(x) != "" {
			return x
		}
	}
	return ""
}

// Find looks a package up by identifier (exact, then without "#variant",
// then ignoring case), and also by lookup key so "owner/repo"
// finds "github.com/owner/repo".
func (idx *Index) Find(identifier string) (*Package, bool) {
	if idx == nil {
		return nil, false
	}
	target := strings.TrimSpace(identifier)
	if target == "" {
		return nil, false
	}
	if p, ok := idx.byID[target]; ok {
		return p, true
	}
	base := strings.SplitN(target, "#", 2)[0]
	if p, ok := idx.byID[base]; ok {
		return p, true
	}
	for id, p := range idx.byID {
		l := strings.ToLower(id)
		if l == strings.ToLower(target) || l == strings.ToLower(base) {
			return p, true
		}
	}
	key := LookupKey(target)
	if key == "" {
		return nil, false
	}
	for _, p := range idx.Packages {
		if LookupKey(p.Identifier) == key {
			return p, true
		}
	}
	return nil, false
}

// Add puts a package into the index (a detail fetched directly).
func (idx *Index) Add(p *Package) {
	if idx == nil || p == nil {
		return
	}
	if idx.byID == nil {
		idx.byID = map[string]*Package{}
	}
	if old, ok := idx.byID[p.Identifier]; ok {
		*old = *p
		return
	}
	idx.byID[p.Identifier] = p
	idx.Packages = append(idx.Packages, p)
}

// LookupKey is the key packages are compared by: lowercase, no scheme,
// "@version" or "#variant", and "owner/repo" as "github.com/owner/repo"
// (normalizeIdentifierLookupKey).
func LookupKey(v string) string {
	key := strings.ToLower(strings.TrimSpace(v))
	key = strings.TrimPrefix(key, "https://")
	key = strings.TrimPrefix(key, "http://")
	if i := strings.Index(key, "@"); i >= 0 {
		key = key[:i]
	}
	if i := strings.Index(key, "#"); i >= 0 {
		key = key[:i]
	}
	parts := splitNonEmpty(key, "/")
	if len(parts) == 2 && !strings.Contains(parts[0], ".") {
		return "github.com/" + strings.Join(parts, "/")
	}
	return strings.Join(parts, "/")
}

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
func ParseReference(s string) (Reference, bool) {
	s = strings.TrimSpace(s)
	if s == "" {
		return Reference{}, false
	}
	var r Reference
	if i := strings.LastIndex(s, "@"); i >= 0 {
		r.Version = strings.TrimSpace(s[i+1:])
		s = strings.TrimSpace(s[:i])
	}
	if i := strings.Index(s, "#"); i >= 0 {
		r.Variant = strings.TrimSpace(s[i+1:])
		r.HasVariant = true
		s = strings.TrimSpace(s[:i])
	}
	l := strings.ToLower(s)
	if strings.HasPrefix(l, "https://") {
		s = s[len("https://"):]
	} else if strings.HasPrefix(l, "http://") {
		s = s[len("http://"):]
	}
	parts := splitNonEmpty(strings.Trim(s, "/"), "/")
	switch {
	case len(parts) == 2 && !strings.Contains(parts[0], "."):
		r.ID = "github.com/" + parts[0] + "/" + parts[1]
	case len(parts) == 3 && strings.Contains(parts[0], "."):
		r.ID = strings.Join(parts, "/")
	default:
		return Reference{}, false
	}
	for _, p := range parts {
		if strings.ContainsAny(p, ` \:*?"<>|`) {
			return Reference{}, false
		}
	}
	return r, true
}

// DetailURL is the catalogue document of an identifier (buildPackageModDetailUrl).
func DetailURL(base, identifier string) string {
	path := strings.SplitN(strings.TrimSpace(identifier), "#", 2)[0]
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
