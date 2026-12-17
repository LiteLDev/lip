// Package versions holds the versions of lip-sdk(3) beyond SemVer itself
// (package semver: strict SemVer 2.0.0 versions and the ranges of
// lip.toml(5)): the versions of the game, which one rule gives for the
// server and the client (prot/lip-package.7.scd, "The server";
// prot/lip-catalog.7.scd, "Compatibility of the client"), comparing
// versions, and whether a version is a prerelease.
package versions

import (
	"strconv"
	"strings"

	"github.com/LiteLDev/lip/sdk/go/semver"
)

// GameVersion is a build of the game read as versions of its package
// (ParseGame).
type GameVersion struct {
	// Build is the build as given, such as "1.21.130.4" or "1.26.70.03".
	Build string `json:"build"`
	// Release is a.b.c, leading zeros dropped.
	Release string `json:"release"`
	// Patch is a.b.c-patch.d, or "" when the build has no d.
	Patch string `json:"patch,omitempty"`
}

// Versions are the versions of the package of the game that the build is:
// Release, then Patch when there is one.
func (g GameVersion) Versions() []string {
	if g.Patch == "" {
		return []string{g.Release}
	}
	return []string{g.Release, g.Patch}
}

// ParseGame reads a build of the game, of the server or of the client, as
// the versions of the package of the game: a build is three or four decimal
// numbers a.b.c[.d] separated by ".", optionally after one "v" or "V", as
// given (white space is not trimmed). It is the release a.b.c and, when it
// has d, the patch a.b.c-patch.d, leading zeros dropped. When c is 1000 or
// more it packs the patch: c is c/100 and d is c%100, whatever the fourth
// number is, and a build of three numbers has a patch then ("1.21.13001" is
// 1.21.130 and 1.21.130-patch.1). ok is false for anything else.
func ParseGame(build string) (g GameVersion, ok bool) {
	s := build
	if len(s) > 0 && (s[0] == 'v' || s[0] == 'V') {
		s = s[1:]
	}
	parts := strings.Split(s, ".")
	if len(parts) < 3 || len(parts) > 4 {
		return GameVersion{}, false
	}
	nums := make([]uint64, len(parts))
	for i, p := range parts {
		if p == "" || strings.Trim(p, "0123456789") != "" {
			return GameVersion{}, false
		}
		n, err := strconv.ParseUint(p, 10, 64)
		if err != nil {
			return GameVersion{}, false
		}
		nums[i] = n
	}
	c := nums[2]
	d, hasD := uint64(0), false
	switch {
	case c >= 1000:
		c, d, hasD = c/100, c%100, true
	case len(nums) == 4:
		d, hasD = nums[3], true
	}
	g.Build = build
	g.Release = strconv.FormatUint(nums[0], 10) + "." + strconv.FormatUint(nums[1], 10) + "." +
		strconv.FormatUint(c, 10)
	if hasD {
		g.Patch = g.Release + "-patch." + strconv.FormatUint(d, 10)
	}
	return g, true
}

// GameSatisfies reports whether a build of the game satisfies the range of a
// dependency on the game (prot/lip-catalog.7.scd, "Compatibility of the
// client"): its release does, or, for a range that contains "-patch"
// (compared exactly), its patch does. A string that is not a build
// (ParseGame), or a range that is not valid, is satisfied by nothing.
func GameSatisfies(build, rng string) bool {
	g, ok := ParseGame(build)
	if !ok {
		return false
	}
	if Satisfies(g.Release, rng) {
		return true
	}
	return g.Patch != "" && strings.Contains(rng, "-patch") && Satisfies(g.Patch, rng)
}

// Satisfies reports whether a strict SemVer version satisfies a version
// range of lip.toml(5); false when either is not valid.
func Satisfies(version, rng string) bool {
	v, err := semver.ParseStrict(version)
	if err != nil {
		return false
	}
	r, err := semver.ParseRange(rng)
	if err != nil {
		return false
	}
	return r.Contains(v)
}

// Compare compares two strict SemVer versions by precedence: -1, 0 or 1.
// A version that is not valid is lower than any valid one; two of them
// compare as strings.
func Compare(a, b string) int {
	va, ea := semver.ParseStrict(a)
	vb, eb := semver.ParseStrict(b)
	switch {
	case ea != nil && eb != nil:
		return strings.Compare(a, b)
	case ea != nil:
		return -1
	case eb != nil:
		return 1
	}
	return semver.ComparePrecedence(va, vb)
}

// IsPrerelease reports whether a strict SemVer version has a prerelease
// part (such as "-rc.1" or "-patch.3"); false when it is not valid.
func IsPrerelease(version string) bool {
	v, err := semver.ParseStrict(version)
	return err == nil && v.IsPrerelease()
}

// IsStable reports whether a strict SemVer version is valid and has no
// prerelease part.
func IsStable(version string) bool {
	v, err := semver.ParseStrict(version)
	return err == nil && !v.IsPrerelease()
}
