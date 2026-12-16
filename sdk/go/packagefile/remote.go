package packagefile

import (
	"slices"
	"strings"

	"github.com/LiteLDev/lip/sdk/go/catalog"
	"github.com/LiteLDev/lip/sdk/go/pkgmodel"
	"github.com/LiteLDev/lip/sdk/go/semver"
)

// PackageLookup is what the editor found out about a package on the
// network: its file of the catalogue (prot/lip-catalog.7.scd, "Files") when
// the catalogue lists it, otherwise the versions it has; or, in Error, why
// it could not find out ("" when it could).
type PackageLookup struct {
	Detail   *catalog.Detail
	Versions []semver.Version
	Error    string
}

// LookupDetail is the lookup of a package that the catalogue lists.
func LookupDetail(detail *catalog.Detail) PackageLookup { return PackageLookup{Detail: detail} }

// LookupVersions is the lookup of a package that the catalogue does not
// list, with its versions.
func LookupVersions(versions []semver.Version) PackageLookup {
	return PackageLookup{Versions: slices.Clone(versions)}
}

// LookupFailed is the lookup that could not be made, and why.
func LookupFailed(err string) PackageLookup { return PackageLookup{Error: err} }

// VersionsOf is the versions of the package that have the variant, from
// highest to lowest.
func (l PackageLookup) VersionsOf(variant string) []semver.Version {
	var out []semver.Version
	if l.Detail == nil {
		out = slices.Clone(l.Versions)
	} else {
		for i := range l.Detail.Versions {
			v := &l.Detail.Versions[i]
			if !hasVariant(v, variant) {
				continue
			}
			if parsed, err := semver.Parse(v.Version); err == nil {
				out = append(out, parsed)
			}
		}
	}
	slices.SortStableFunc(out, func(a, b semver.Version) int { return b.Compare(a) })
	return out
}

// listsVariants reports whether the file says which variants the version
// has: it has variants, even with no entry.
func listsVariants(v *catalog.DetailVersion) bool { return v.Variants != nil }

// hasVariant reports whether a version of the catalogue has an entry of the
// variant: a version whose variants the file does not list has the default
// one only. A version read from a tooth.json has the variant "client", or
// "client_" followed by y, when it has a client build: the catalogue lists
// that build under "", or y.
func hasVariant(v *catalog.DetailVersion, variant string) bool {
	if !listsVariants(v) {
		return variant == ""
	}
	if len(v.Variants[variant]) > 0 {
		return true
	}
	if v.Format != 4 {
		if base, ok := clientBuildBase(variant); ok {
			for _, e := range v.Variants[base] {
				if e.Side == SideClient {
					return true
				}
			}
		}
	}
	return false
}

func clientBuildBase(label string) (string, bool) {
	if label == "client" {
		return "", true
	}
	if rest, ok := strings.CutPrefix(label, "client_"); ok && rest != "" {
		return rest, true
	}
	return "", false
}

// RemoteStatus is how a check that reads the network came out.
type RemoteStatus int

const (
	RemoteValid RemoteStatus = iota
	RemoteInvalid
	// RemoteUnknown: the check could not be made, such as when the network
	// cannot be reached.
	RemoteUnknown
)

// RemoteReason is what a check of a dependency found.
type RemoteReason int

const (
	// RemoteNewestInRange: the highest version in the range is Detail.
	RemoteNewestInRange RemoteReason = iota
	// RemoteNoVersionInRange: no version is in the range; Detail is the
	// highest version, when there is one.
	RemoteNoVersionInRange
	// RemoteNotFound: the package has no version: it cannot be found.
	RemoteNotFound
	// RemoteNoVariant: the package has no variant Detail.
	RemoteNoVariant
	// RemoteCannotCheck: the check could not be made; Detail says why.
	RemoteCannotCheck
)

// RemoteCheck is what a check of a dependency that reads the network found.
type RemoteCheck struct {
	Status RemoteStatus
	Reason RemoteReason
	Detail string
}

// DependencyVariant is the variant of the key of a dependency: what follows
// its '#', or "".
func DependencyVariant(key string) string {
	_, variant, _ := strings.Cut(key, "#")
	return variant
}

// CheckDependency is the check of a dependency that reads the network,
// with what was found out about its package: whether the package exists,
// has its variant, and has a version in its range.
func CheckDependency(dependency *DependencyDraft, lookup PackageLookup) RemoteCheck {
	if lookup.Error != "" {
		return RemoteCheck{RemoteUnknown, RemoteCannotCheck, lookup.Error}
	}
	variant := DependencyVariant(dependency.Package)
	if lookup.Detail != nil && variant != "" && !slices.ContainsFunc(lookup.Detail.Versions,
		func(v catalog.DetailVersion) bool { return hasVariant(&v, variant) }) {
		return RemoteCheck{RemoteInvalid, RemoteNoVariant, variant}
	}
	versions := lookup.VersionsOf(variant)
	if len(versions) == 0 {
		return RemoteCheck{RemoteInvalid, RemoteNotFound, ""}
	}
	r, err := semver.ParseVersionRange(dependency.Range)
	if err != nil {
		// The range is wrong itself: the local check says so.
		return RemoteCheck{RemoteValid, RemoteNewestInRange, versions[0].String()}
	}
	for _, v := range versions {
		if r.Contains(v) {
			return RemoteCheck{RemoteValid, RemoteNewestInRange, v.String()}
		}
	}
	return RemoteCheck{RemoteInvalid, RemoteNoVersionInRange, versions[0].String()}
}

// PredictionOutcome is how the installation of a package is expected to go.
type PredictionOutcome int

const (
	PredictInstalls PredictionOutcome = iota
	PredictFails
	// PredictUnknown: what the catalogue says is not enough to tell.
	PredictUnknown
)

// PredictionReason is why the installation of a package is expected to go
// as it does.
type PredictionReason int

const (
	// ReasonHasEntry: the package has an entry for the server on win-x64 in
	// the variant.
	ReasonHasEntry PredictionReason = iota
	// ReasonNoEntry: the package has no entry for the server on win-x64 in
	// the variant.
	ReasonNoEntry
	// ReasonGameInRange: the game version chosen is in the range Detail.
	ReasonGameInRange
	// ReasonGameOutOfRange: the game version chosen is not in the range
	// Detail.
	ReasonGameOutOfRange
	// ReasonLoaderInRange: the LeviLamina version chosen is in the range
	// Detail.
	ReasonLoaderInRange
	// ReasonLoaderOutOfRange: the LeviLamina version chosen is not in the
	// range Detail.
	ReasonLoaderOutOfRange
	// ReasonNoLoader: no LeviLamina is chosen, and the package depends on it.
	ReasonNoLoader
	// ReasonLoaderNotForGame: the LeviLamina version chosen is not for the
	// game version chosen.
	ReasonLoaderNotForGame
	// ReasonWouldInstall: the version Detail would be installed.
	ReasonWouldInstall
	// ReasonNoVersionInRange: no version is in the range.
	ReasonNoVersionInRange
	// ReasonNoVersionFits: no version in the range fits the game and the
	// LeviLamina chosen; Detail is the highest version in the range.
	ReasonNoVersionFits
	// ReasonCompatibilityUnknown: the version Detail is in the range, but the
	// catalogue does not list the package, so whether it fits is not known.
	ReasonCompatibilityUnknown
	// ReasonCannotCheck: what the package is could not be found out; Detail
	// says why.
	ReasonCannotCheck
)

// Prediction is what is expected of a package when it is installed:
// Package names it.
type Prediction struct {
	Package string
	Outcome PredictionOutcome
	Reason  PredictionReason
	Detail  string
}

// What is expected when the package of a draft is installed in a workspace
// with a game version and a LeviLamina version, as the catalogue tells: for
// the package itself, and for each of its dependencies. Only the
// dependencies of the package are looked at, not theirs; lip install
// decides.
const (
	// PredictionSide and PredictionPlatform are the side and the platform
	// that the interface installs for (prot/lip.1.scd, "Environment").
	PredictionSide     = SideServer
	PredictionPlatform = "win-x64"
)

// PredictEntry is the entry of a variant of the draft that would be
// installed: that for the server on win-x64, or nil.
func PredictEntry(draft *PackageDraft, variant string) *EntryDraft {
	for _, v := range draft.Variants {
		if v.Name != variant {
			continue
		}
		for _, e := range v.Entries {
			if e.Side == PredictionSide && e.Platform == PredictionPlatform {
				return e
			}
		}
		return nil
	}
	return nil
}

// PredictSelf is what is expected of the package of the draft itself, in
// the variant.
func PredictSelf(draft *PackageDraft, variant string) Prediction {
	name := draft.ID
	if variant != "" {
		name += "#" + variant
	}
	if PredictEntry(draft, variant) == nil {
		return Prediction{name, PredictFails, ReasonNoEntry, ""}
	}
	return Prediction{name, PredictInstalls, ReasonHasEntry, ""}
}

// isLoader reports whether a package id is LeviLamina.
func isLoader(id string) bool { return equalFoldASCII(id, catalog.LeviLaminaID) }

// isGame reports whether a package id is the game (prot/lip-package.7.scd,
// "Dependency kinds").
func isGame(id string) bool {
	return equalFoldASCII(id, pkgmodel.MinecraftID) || equalFoldASCII(id, pkgmodel.BDSID)
}

// PredictDependency is what is expected of a dependency, with what was
// found out about its package (lookup), and about LeviLamina (loaderLookup;
// lookup when nil). loader is nil when no LeviLamina is chosen.
func PredictDependency(dependency *DependencyDraft, game semver.Version, loader *semver.Version,
	lookup PackageLookup, loaderLookup *PackageLookup) Prediction {
	name := dependency.Package
	r, err := semver.ParseVersionRange(dependency.Range)
	if err != nil {
		return Prediction{name, PredictFails, ReasonNoVersionInRange, ""}
	}
	id := dependency.ID()
	if isGame(id) {
		if r.Contains(game) {
			return Prediction{name, PredictInstalls, ReasonGameInRange, r.Text}
		}
		return Prediction{name, PredictFails, ReasonGameOutOfRange, r.Text}
	}
	if isLoader(id) {
		if loader == nil {
			return Prediction{name, PredictFails, ReasonNoLoader, ""}
		}
		if !r.Contains(*loader) {
			return Prediction{name, PredictFails, ReasonLoaderOutOfRange, r.Text}
		}
		l := lookup
		if loaderLookup != nil {
			l = *loaderLookup
		}
		if fits, known := loaderFits(*loader, game, l); known && !fits {
			return Prediction{name, PredictFails, ReasonLoaderNotForGame, ""}
		}
		return Prediction{name, PredictInstalls, ReasonLoaderInRange, r.Text}
	}
	if lookup.Error != "" {
		return Prediction{name, PredictUnknown, ReasonCannotCheck, lookup.Error}
	}
	variant := DependencyVariant(dependency.Package)
	var inRange []semver.Version
	for _, v := range lookup.VersionsOf(variant) {
		if r.Contains(v) {
			inRange = append(inRange, v)
		}
	}
	if len(inRange) == 0 {
		return Prediction{name, PredictFails, ReasonNoVersionInRange, ""}
	}
	if lookup.Detail == nil {
		return Prediction{name, PredictUnknown, ReasonCompatibilityUnknown, inRange[0].String()}
	}
	gameText := game.String()
	var loaderText *string
	if loader != nil {
		s := loader.String()
		loaderText = &s
	}
	for _, v := range inRange {
		if listed := findVersion(lookup.Detail, v); listed != nil &&
			serverCompatible(listed, variant, &gameText, loaderText) {
			return Prediction{name, PredictInstalls, ReasonWouldInstall, v.String()}
		}
	}
	return Prediction{name, PredictFails, ReasonNoVersionFits, inRange[0].String()}
}

func findVersion(d *catalog.Detail, v semver.Version) *catalog.DetailVersion {
	for i := range d.Versions {
		if parsed, err := semver.Parse(d.Versions[i].Version); err == nil && parsed.Compare(v) == 0 {
			return &d.Versions[i]
		}
	}
	return nil
}

// loaderFits reports whether a version of LeviLamina is for a game version,
// as its file of the catalogue tells; known is false when the file does not
// list it.
func loaderFits(loader, game semver.Version, lookup PackageLookup) (fits, known bool) {
	if lookup.Detail == nil {
		return false, false
	}
	listed := findVersion(lookup.Detail, loader)
	if listed == nil {
		return false, false
	}
	g := game.String()
	return serverCompatible(listed, "", &g, nil), true
}

// offeredVariants are the variants that a version offers to lip
// (prot/lip-catalog.7.scd, "Offered variants"), as a set.
func offersVariant(v *catalog.DetailVersion, variant string) bool {
	if !listsVariants(v) {
		return variant == ""
	}
	if _, client := clientBuildBase(variant); client && v.Format != 4 {
		return false
	}
	for _, e := range v.Variants[variant] {
		if e.Side == SideServer {
			return true
		}
	}
	return false
}

// serverCompatible is whether a variant of a version of a mod fits the game
// and the LeviLamina of a workspace of the server (prot/lip-catalog.7.scd,
// "Compatibility of the server"): the version must offer the variant, and
// in one of its entries for a server on win-x64, every range of a
// dependency on LeviLamina or on the game must contain the installed
// version of it. When the catalogue says which games the version runs on as
// a server, the game must be one of them instead. A version whose variants
// the file does not list fits, and a range that cannot be read rules
// nothing out.
func serverCompatible(v *catalog.DetailVersion, variant string, game, loader *string) bool {
	if !offersVariant(v, variant) {
		return false
	}
	serverGames := v.Games != nil && v.Games.Server != nil
	if serverGames && !runsOn(v.Games.Server, game) {
		return false
	}
	if !listsVariants(v) {
		return true
	}
	for _, e := range v.Variants[variant] {
		if e.Side != SideServer || (e.Platform != "" && e.Platform != PredictionPlatform) {
			continue
		}
		ok := true
		for key, rng := range e.Deps {
			id, _, _ := strings.Cut(pkgmodel.ExpandBare(key), "#")
			if isLoader(id) && !contains(rng, loader) {
				ok = false
			}
			if isGame(id) && !serverGames && !contains(rng, game) {
				ok = false
			}
		}
		if e.Game != "" && !serverGames && !contains(e.Game, game) {
			ok = false
		}
		if ok {
			return true
		}
	}
	return false
}

// runsOn reports whether a game version, such as 1.21.50 or
// 1.21.50-patch.1, is one of games, a.b.c each; false for no game.
func runsOn(games []string, game *string) bool {
	if game == nil {
		return false
	}
	v, err := semver.ParseAny(*game)
	if err != nil {
		return false
	}
	release := v.Major.String() + "." + v.Minor.String() + "." + v.Patch.String()
	return slices.Contains(games, release)
}

func contains(rng string, installed *string) bool {
	if installed == nil {
		return false
	}
	r, err := semver.ParseVersionRange(rng)
	if err != nil {
		return true
	}
	v, err := semver.ParseAny(*installed)
	if err != nil {
		return true
	}
	return r.Contains(v)
}
