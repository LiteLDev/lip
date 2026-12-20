// Package versions provides SemVer versions, version ranges and game versions
// (protocol/lip-sdk.3.scd, "versions").
package versions

import (
	"strconv"
	"strings"

	"github.com/LiteLDev/lip/sdk/go/internal/semver"
)

// SemVer is a parsed SemVer 2.0.0 version without a leading "v".
type SemVer struct {
	Major      int64    `json:"major"`
	Minor      int64    `json:"minor"`
	Patch      int64    `json:"patch"`
	Prerelease []string `json:"prerelease"`
	Build      []string `json:"build"`
}

// GameVersion is a build of the game (protocol/lip-sdk.3.scd, "Game versions";
// protocol/lip-package.7.scd, "Game versions").
type GameVersion struct {
	Build     string  `json:"build"`
	Release   string  `json:"release"`
	Patch     *string `json:"patch,omitempty"`
	BuildHint string  `json:"buildHint"`
	Preview   bool    `json:"preview"`
}

// Parse parses a strict SemVer 2.0.0 version without a leading "v".
func Parse(version string) (SemVer, bool) {
	v, err := semver.ParseStrict(version)
	if err != nil {
		return SemVer{}, false
	}
	major, err1 := strconv.ParseInt(v.Major.String(), 10, 64)
	minor, err2 := strconv.ParseInt(v.Minor.String(), 10, 64)
	patch, err3 := strconv.ParseInt(v.Patch.String(), 10, 64)
	if err1 != nil || err2 != nil || err3 != nil {
		return SemVer{}, false
	}
	pre := []string{}
	if len(v.Prerelease) > 0 {
		pre = append([]string(nil), v.Prerelease...)
	}
	build := []string{}
	if len(v.Metadata) > 0 {
		build = append([]string(nil), v.Metadata...)
	}
	return SemVer{
		Major:      major,
		Minor:      minor,
		Patch:      patch,
		Prerelease: pre,
		Build:      build,
	}, true
}

// Compare compares two SemVer versions by precedence: negative, 0 or positive.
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

// IsPrerelease reports whether version is a prerelease
// (protocol/lip-catalog.7.scd, "Versions and variants").
func IsPrerelease(version string) bool {
	v, err := semver.ParseStrict(version)
	return err == nil && v.IsPrerelease()
}

// IsStable reports whether version is not a prerelease
// (protocol/lip-catalog.7.scd, "Versions and variants").
func IsStable(version string) bool {
	v, err := semver.ParseStrict(version)
	return err == nil && !v.IsPrerelease()
}

// Satisfies reports whether version satisfies range (protocol/lip-package.7.scd,
// "Terms", range). An invalid range is satisfied by no version.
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

// ParseGame parses a build of the game, one rule for the server and the client
// (protocol/lip-package.7.scd, "Game versions").
func ParseGame(build string) (GameVersion, bool) {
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
	release := strconv.FormatUint(nums[0], 10) + "." + strconv.FormatUint(nums[1], 10) + "." +
		strconv.FormatUint(c, 10)
	var patch *string
	if hasD {
		p := release + "-patch." + strconv.FormatUint(d, 10)
		patch = &p
	}
	return GameVersion{
		Build:   build,
		Release: release,
		Patch:   patch,
	}, true
}

// GameSatisfies reports whether game satisfies a game dependency range
// (protocol/lip-package.7.scd, "Game versions").
func GameSatisfies(game GameVersion, rng string) bool {
	if game.Release == "" {
		if parsed, ok := ParseGame(game.Build); ok {
			game = parsed
		} else {
			return false
		}
	}
	if Satisfies(game.Release, rng) {
		return true
	}
	return game.Patch != nil && *game.Patch != "" && strings.Contains(rng, "-patch") && Satisfies(*game.Patch, rng)
}

// GamesEqual reports whether two game build strings name the same build
// (protocol/lip-package.7.scd, "Game versions").
func GamesEqual(a, b string) bool {
	if _, ok := ParseGame(a); !ok {
		return false
	}
	if _, ok := ParseGame(b); !ok {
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
