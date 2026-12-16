// Package catalog is the client of the levimc.org mod catalogue
// (prot/lip-catalog.7.scd) and the decisions a launcher makes with it:
// version and LeviLamina range matching, catalogue search, mapping installed
// mods to catalogue packages and planning an install.
package catalog

import (
	"regexp"
	"sort"
	"strconv"
	"strings"

	"github.com/LiteLDev/lip/sdk/go/pkgmodel"
	"github.com/LiteLDev/lip/sdk/go/semver"
	"github.com/LiteLDev/lip/sdk/go/versions"
)

// Semver is a parsed MAJOR.MINOR.PATCH[-PRE] version.
type Semver struct {
	Major, Minor, Patch uint64
	Pre                 []string
}

var semverPattern = regexp.MustCompile(`^(\d+)\.(\d+)\.(\d+)(?:-([0-9A-Za-z-]+(?:\.[0-9A-Za-z-]+)*))?$`)

// NormalizeSemverInput trims s and drops a leading "v" or "V".
func NormalizeSemverInput(s string) string {
	s = strings.TrimSpace(s)
	if len(s) > 0 && (s[0] == 'v' || s[0] == 'V') {
		s = s[1:]
	}
	return s
}

// ParseSemver parses a strict semantic version ("v" prefix allowed).
func ParseSemver(s string) (Semver, bool) {
	m := semverPattern.FindStringSubmatch(NormalizeSemverInput(s))
	if m == nil {
		return Semver{}, false
	}
	var v Semver
	var err error
	if v.Major, err = strconv.ParseUint(m[1], 10, 64); err != nil {
		return Semver{}, false
	}
	if v.Minor, err = strconv.ParseUint(m[2], 10, 64); err != nil {
		return Semver{}, false
	}
	if v.Patch, err = strconv.ParseUint(m[3], 10, 64); err != nil {
		return Semver{}, false
	}
	if m[4] != "" {
		v.Pre = strings.Split(m[4], ".")
	}
	return v, true
}

func cmpUint(a, b uint64) int {
	switch {
	case a > b:
		return 1
	case a < b:
		return -1
	}
	return 0
}

func compareCore(a, b Semver) int {
	if c := cmpUint(a.Major, b.Major); c != 0 {
		return c
	}
	if c := cmpUint(a.Minor, b.Minor); c != 0 {
		return c
	}
	return cmpUint(a.Patch, b.Patch)
}

var digits = regexp.MustCompile(`^[0-9]+$`)

// Compare orders two versions: a release is above its pre-releases, and
// pre-release identifiers compare numerically when both are numbers.
func (a Semver) Compare(b Semver) int {
	if c := compareCore(a, b); c != 0 {
		return c
	}
	aRel, bRel := len(a.Pre) == 0, len(b.Pre) == 0
	switch {
	case aRel && bRel:
		return 0
	case aRel:
		return 1
	case bRel:
		return -1
	}
	for i := 0; ; i++ {
		if i >= len(a.Pre) && i >= len(b.Pre) {
			return 0
		}
		if i >= len(a.Pre) {
			return -1
		}
		if i >= len(b.Pre) {
			return 1
		}
		ap, bp := a.Pre[i], b.Pre[i]
		an, bn := digits.MatchString(ap), digits.MatchString(bp)
		switch {
		case an && bn:
			x, _ := strconv.ParseUint(ap, 10, 64)
			y, _ := strconv.ParseUint(bp, 10, 64)
			if c := cmpUint(x, y); c != 0 {
				return c
			}
		case an:
			return -1
		case bn:
			return 1
		case ap != bp:
			if ap > bp {
				return 1
			}
			return -1
		}
	}
}

// localeCompare approximates JavaScript's String.prototype.localeCompare
// for the ASCII identifiers the catalogue uses: case-insensitive first,
// then by case.
func localeCompare(a, b string) int {
	if c := strings.Compare(strings.ToLower(a), strings.ToLower(b)); c != 0 {
		return c
	}
	return strings.Compare(b, a) // lower case sorts before upper case
}

// CompareSemverLike orders package versions: valid semantic versions above
// anything else, others by text.
func CompareSemverLike(a, b string) int {
	pa, okA := ParseSemver(a)
	pb, okB := ParseSemver(b)
	switch {
	case okA && okB:
		return pa.Compare(pb)
	case okA:
		return 1
	case okB:
		return -1
	}
	return localeCompare(NormalizeSemverInput(a), NormalizeSemverInput(b))
}

// CompareVersions is a dotted numeric compare: missing parts count as 0,
// numeric parts compare as numbers, others as text.
func CompareVersions(a, b string) int {
	as, bs := strings.Split(a, "."), strings.Split(b, ".")
	n := max(len(as), len(bs))
	for i := 0; i < n; i++ {
		ai, bi := "0", "0"
		if i < len(as) {
			ai = as[i]
		}
		if i < len(bs) {
			bi = bs[i]
		}
		if digits.MatchString(ai) && digits.MatchString(bi) {
			x, _ := strconv.ParseUint(ai, 10, 64)
			y, _ := strconv.ParseUint(bi, 10, 64)
			if c := cmpUint(x, y); c != 0 {
				return c
			}
			continue
		}
		if ai != bi {
			return localeCompare(ai, bi)
		}
	}
	return 0
}

// InRange reports whether version, a SemVer version (a leading "v" allowed),
// satisfies the range expr, read as lip reads the range of a dependency
// (prot/lip-package.7.scd, "Terms": SemVersionRange.Parse of Semver for
// .NET with its default options). A version or a range that does not parse
// satisfies nothing.
func InRange(version, expr string) bool {
	v, err := semver.Parse(NormalizeSemverInput(version))
	if err != nil {
		return false
	}
	r, err := semver.ParseRange(expr)
	if err != nil {
		return false
	}
	return r.Contains(v)
}

// Compatible reports whether version satisfies any of ranges.
func Compatible(version string, ranges []string) bool {
	if len(ranges) == 0 || strings.TrimSpace(version) == "" {
		return false
	}
	for _, r := range ranges {
		if InRange(strings.TrimSpace(version), r) {
			return true
		}
	}
	return false
}

// GameCompatible reports whether the game version of an instance
// ("1.21.50.07") satisfies any of the ranges of dependencies on the client
// game: as pkgmodel.ClientGameSatisfies, its version a.b.c, or a.b.c-patch.d
// for a range naming a patch, in a range read as InRange reads one.
func GameCompatible(game string, ranges []string) bool {
	if strings.TrimSpace(game) == "" {
		return false
	}
	for _, r := range ranges {
		if pkgmodel.ClientGameSatisfies(game, r, InRange) {
			return true
		}
	}
	return false
}

// GameSatisfiesAll reports whether the game version of an instance
// satisfies every one of ranges (GameCompatible of each), as setting up an
// instance requires (prot/lip-catalog.7.scd, "Setting up an instance").
func GameSatisfiesAll(game string, ranges []string) bool {
	if strings.TrimSpace(game) == "" {
		return false
	}
	for _, r := range ranges {
		if !pkgmodel.ClientGameSatisfies(game, r, InRange) {
			return false
		}
	}
	return true
}

// CompatibleWithAny reports whether any of versions satisfies ranges.
func CompatibleWithAny(ranges, versions []string) bool {
	for _, v := range versions {
		if Compatible(v, ranges) {
			return true
		}
	}
	return false
}

// SupportedGameVersions lists the game versions of db (its keys), newest
// first, that have a LeviLamina version (LoaderDB.Versions) satisfying
// ranges.
func SupportedGameVersions(ranges []string, db LoaderDB) []string {
	if len(ranges) == 0 {
		return []string{}
	}
	out := []string{}
	for _, game := range db.GameVersions() {
		if strings.TrimSpace(game) != "" && CompatibleWithAny(ranges, db.Versions(game)) {
			out = append(out, strings.TrimSpace(game))
		}
	}
	return out
}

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
func LoaderDBFromDetail(d *Detail) LoaderDB {
	out := LoaderDB{}
	if d == nil {
		return out
	}
	for _, v := range d.Versions {
		version := strings.TrimSpace(v.Version)
		if version == "" || v.Builds == nil {
			continue
		}
		for _, build := range v.Builds.Client {
			if IsGame(build) && !contains(out[build], version) {
				out[build] = append(out[build], version)
			}
		}
	}
	return out
}

// IsGame reports whether s is a game of an instance (prot/lip-catalog.7.scd,
// "Compatibility of the client"): three or four decimal numbers separated by
// ".", optionally after "v" or "V", as given (white space is not trimmed).
func IsGame(s string) bool {
	_, ok := versions.ParseGame(s)
	return ok
}

// GamesEqual reports whether two games of an instance are equal
// (prot/lip-catalog.7.scd, "Compatibility of the client"): as many numbers,
// each equal as a number, a leading "v" or "V" left out. "1.21.132.1" equals
// "1.21.132.01" and not "1.21.132". A string that is not a game equals
// nothing.
func GamesEqual(a, b string) bool {
	if !IsGame(a) || !IsGame(b) {
		return false
	}
	sa := strings.Split(strings.TrimLeft(a[:1], "vV")+a[1:], ".")
	sb := strings.Split(strings.TrimLeft(b[:1], "vV")+b[1:], ".")
	if len(sa) != len(sb) {
		return false
	}
	for i := range sa {
		x, _ := strconv.ParseUint(sa[i], 10, 64)
		y, _ := strconv.ParseUint(sb[i], 10, 64)
		if x != y {
			return false
		}
	}
	return true
}

// Versions returns the LeviLamina versions the loader list has for a game
// of an instance (prot/lip-catalog.7.scd, "Compatibility of the client"):
// those of the games equal to it (GamesEqual), each once, in the list's
// order; nil when there are none or gameVersion is not a game (white space
// included: " 1.21.50.07" is not a game).
func (db LoaderDB) Versions(gameVersion string) []string {
	if !IsGame(gameVersion) {
		return nil
	}
	var keys []string
	for g := range db {
		if GamesEqual(g, gameVersion) {
			keys = append(keys, g)
		}
	}
	switch len(keys) {
	case 0:
		return nil
	case 1:
		return db[keys[0]]
	}
	sort.Strings(keys)
	return mergeOrders(db, keys)
}

// mergeOrders joins the versions of several spellings of one game, each
// once. Each list keeps the order of the file, so a version comes after
// every version that precedes it in some list; of the versions that can
// come next, the newest (CompareSemverLike) comes first, so that versions
// the lists do not order are newest first, as LeviLamina's file lists them.
func mergeOrders(db LoaderDB, keys []string) []string {
	after := map[string][]string{} // version -> the versions right after it in a list
	before := map[string]int{}     // version -> how many lists put a version right before it
	var all []string
	for _, k := range keys {
		for i, v := range db[k] {
			if _, ok := before[v]; !ok {
				before[v] = 0
				all = append(all, v)
			}
			if i > 0 {
				prev := db[k][i-1]
				if !contains(after[prev], v) {
					after[prev] = append(after[prev], v)
					before[v]++
				}
			}
		}
	}
	out := make([]string, 0, len(all))
	done := map[string]bool{}
	for len(out) < len(all) {
		next := ""
		for _, v := range all {
			if done[v] || before[v] > 0 {
				continue
			}
			if next == "" || CompareSemverLike(v, next) > 0 {
				next = v
			}
		}
		if next == "" { // the lists disagree on an order: the rest as found
			for _, v := range all {
				if !done[v] {
					done[v] = true
					out = append(out, v)
				}
			}
			break
		}
		done[next] = true
		out = append(out, next)
		for _, w := range after[next] {
			before[w]--
		}
	}
	return out
}

// Supports reports whether LeviLamina supports a game version.
func (db LoaderDB) Supports(gameVersion string) bool { return len(db.Versions(gameVersion)) > 0 }

// GameVersions lists the supported game versions, newest first.
func (db LoaderDB) GameVersions() []string {
	out := make([]string, 0, len(db))
	for g := range db {
		out = append(out, g)
	}
	sort.Slice(out, func(i, j int) bool {
		if c := CompareVersions(NormalizeSemverInput(out[i]), NormalizeSemverInput(out[j])); c != 0 {
			return c > 0
		}
		return out[i] > out[j]
	})
	return out
}

// ResolveGame finds the game version key matching spec: "latest" (the
// newest), an exact version (also "1.21.50.7" for "1.21.50.07"), else the
// newest key with spec as a dotted prefix on segment boundaries. ok is
// false when none matches.
func (db LoaderDB) ResolveGame(spec string) (string, bool) {
	spec = NormalizeSemverInput(spec)
	games := db.GameVersions()
	if strings.EqualFold(spec, "latest") {
		if len(games) == 0 {
			return "", false
		}
		return games[0], true
	}
	if _, ok := db[spec]; ok {
		return spec, true
	}
	for _, g := range games {
		if VersionEqual(g, spec) {
			return g, true
		}
	}
	for _, g := range games {
		if HasVersionPrefix(g, spec) {
			return g, true
		}
	}
	return "", false
}

func versionSegments(v string) []string { return strings.Split(strings.TrimSpace(v), ".") }

func segmentEqual(a, b string) bool {
	na, ea := strconv.Atoi(a)
	nb, eb := strconv.Atoi(b)
	if ea == nil && eb == nil {
		return na == nb
	}
	return strings.EqualFold(a, b)
}

// VersionEqual reports whether two dotted versions are the same build
// number, segment by segment, so "1.21.50.7" equals "1.21.50.07".
func VersionEqual(a, b string) bool {
	sa, sb := versionSegments(a), versionSegments(b)
	if len(sa) != len(sb) {
		return false
	}
	for i := range sa {
		if !segmentEqual(sa[i], sb[i]) {
			return false
		}
	}
	return true
}

// HasVersionPrefix reports whether prefix names version on dotted segment
// boundaries: "1.21.50" matches "1.21.50.07", "1.21.5" does not, and a
// version is a prefix of itself.
func HasVersionPrefix(version, prefix string) bool {
	sv, sp := versionSegments(version), versionSegments(prefix)
	if strings.TrimSpace(prefix) == "" || len(sp) > len(sv) {
		return false
	}
	for i := range sp {
		if !segmentEqual(sv[i], sp[i]) {
			return false
		}
	}
	return true
}

// IsPrerelease reports whether a LeviLamina version is a pre-release
// ("1.8.0-rc.1"): a semver pre-release part, or "rc" anywhere, as a
// release-candidate warning checks.
func IsPrerelease(v string) bool {
	if s, ok := ParseSemver(v); ok && len(s.Pre) > 0 {
		return true
	}
	return IsReleaseCandidate(v)
}

// IsStable reports whether a package version is a release (no "-").
func IsStable(v string) bool { return !strings.Contains(strings.TrimSpace(v), "-") }

// IsReleaseCandidate reports whether a LeviLamina version is an rc ("rc"
// anywhere, in any case).
func IsReleaseCandidate(v string) bool { return strings.Contains(strings.ToLower(v), "rc") }
