package pkgmodel

import (
	"strconv"
	"strings"
)

// IsClientGame reports whether a dependency key or a source names the client
// game (MinecraftID, lip-package(7), "The client game"): its location
// (without "#<variant>" and "@<ref>") is MinecraftID, compared ASCII
// case-insensitively. Unlike IsGameDependency, it is true for a variant too.
func IsClientGame(key string) bool {
	location := strings.TrimSpace(key)
	if i := strings.IndexAny(location, "#@"); i >= 0 {
		location = location[:i]
	}
	return strings.EqualFold(location, MinecraftID)
}

// ClientGameVersions are the versions of the package of the client game that
// a game version of an instance is, written as lip-package(7), "The server",
// writes the versions of a build a.b.c.d: a.b.c (release) and
// a.b.c-patch.d (patch), leading zeros dropped (protocol/lip-catalog.md,
// "Compatibility of the client"). The game version is three or four decimal
// numbers separated by ".", optionally after "v" or "V", as given (white
// space is not trimmed): "1.21.50.07", "v1.21.50.07" or "1.26.60". When the
// third number c is 1000 or more it packs the patch and the hotfix, of a game
// of three numbers or of four ("1.21.13001.0" and "1.21.13001" are 1.21.130
// and 1.21.130-patch.1), whatever the fourth number is. patch is "" for a
// game of three numbers with c below 1000. ok is false when game is not of
// these forms.
func ClientGameVersions(game string) (release, patch string, ok bool) {
	s := game
	if len(s) > 0 && (s[0] == 'v' || s[0] == 'V') {
		s = s[1:]
	}
	parts := strings.Split(s, ".")
	if len(parts) < 3 || len(parts) > 4 {
		return "", "", false
	}
	nums := make([]uint64, len(parts))
	for i, p := range parts {
		n, err := strconv.ParseUint(p, 10, 64)
		if err != nil {
			return "", "", false
		}
		nums[i] = n
	}
	c := nums[2]
	hotfix, hasHotfix := uint64(0), false
	switch {
	case c >= 1000:
		c, hotfix, hasHotfix = c/100, c%100, true
	case len(nums) == 4:
		hotfix, hasHotfix = nums[3], true
	}
	release = strconv.FormatUint(nums[0], 10) + "." + strconv.FormatUint(nums[1], 10) + "." + strconv.FormatUint(c, 10)
	if hasHotfix {
		patch = release + "-patch." + strconv.FormatUint(hotfix, 10)
	}
	return release, patch, true
}

// ClientGameSatisfies reports whether the game version of an instance
// satisfies the range of a dependency on the client game, contains(version,
// rng) telling whether a version satisfies a range: its release version
// does, or, for a range that contains "-patch" (compared exactly), its
// patch version does; the patch is compared with no other range. A string
// that is not a game (ClientGameVersions) satisfies no range
// (protocol/lip-catalog.md, "Compatibility of the client";
// conformance/catalog/clientgame.json).
func ClientGameSatisfies(game, rng string, contains func(version, rng string) bool) bool {
	release, patch, ok := ClientGameVersions(game)
	if !ok {
		return false
	}
	if contains(release, rng) {
		return true
	}
	return patch != "" && strings.Contains(rng, "-patch") && contains(patch, rng)
}
