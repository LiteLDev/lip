package pkgmodel

import (
	"github.com/LiteLDev/lip/sdk/go/internal/versions"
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
// a.b.c-patch.d (patch), leading zeros dropped (protocol/lip-catalog.7.scd,
// "Compatibility of the client"). The game version is three or four decimal
// numbers separated by ".", optionally after "v" or "V", as given (white
// space is not trimmed): "1.21.50.07", "v1.21.50.07" or "1.26.60". When the
// third number c is 1000 or more it packs the patch and the hotfix, of a game
// of three numbers or of four ("1.21.13001.0" and "1.21.13001" are 1.21.130
// and 1.21.130-patch.1), whatever the fourth number is. patch is "" for a
// game of three numbers with c below 1000. ok is false when game is not of
// these forms.
//
// Deprecated: use versions.ParseGame.
func ClientGameVersions(game string) (release, patch string, ok bool) {
	g, ok := versions.ParseGame(game)
	if !ok {
		return "", "", false
	}
	if g.Patch != nil {
		return g.Release, *g.Patch, true
	}
	return g.Release, "", true
}

// ClientGameSatisfies reports whether the game version of an instance
// satisfies the range of a dependency on the client game, contains(version,
// rng) telling whether a version satisfies a range: its release version
// does, or, for a range that contains "-patch" (compared exactly), its
// patch version does; the patch is compared with no other range. A string
// that is not a game (ClientGameVersions) satisfies no range
// (protocol/lip-catalog.7.scd, "Compatibility of the client";
// tests/sdk/conformance/catalog/clientgame.json).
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
