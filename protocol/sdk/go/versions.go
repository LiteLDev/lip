// The declarations of the lip SDK for Go. What they do is defined by
// protocol/lip-sdk.3.scd.

// Package versions provides SemVer versions, version ranges and game versions.
package versions // import "github.com/LiteLDev/lip/sdk/go/versions"

// SemVer is a parsed SemVer 2.0.0 version without a leading "v".
type SemVer struct {
	Major      int64    `json:"major"`
	Minor      int64    `json:"minor"`
	Patch      int64    `json:"patch"`
	Prerelease []string `json:"prerelease"`
	Build      []string `json:"build"`
}

// GameVersion is a build of the game.
type GameVersion struct {
	Build     string  `json:"build"`
	Release   string  `json:"release"`
	Patch     *string `json:"patch,omitempty"`
	BuildHint string  `json:"buildHint"`
	Preview   bool    `json:"preview"`
}

// Parse parses a strict SemVer 2.0.0 version without a leading "v".
func Parse(version string) (SemVer, bool) { panic("stub") }

// Compare compares two SemVer versions by precedence: negative, 0 or positive.
func Compare(a, b string) int { panic("stub") }

// IsPrerelease reports whether version is a prerelease.
func IsPrerelease(version string) bool { panic("stub") }

// IsStable reports whether version is not a prerelease.
func IsStable(version string) bool { panic("stub") }

// Satisfies reports whether version satisfies range. An invalid range is
// satisfied by no version.
func Satisfies(version, rng string) bool { panic("stub") }

// ParseGame parses a build of the game, one rule for the server and the client.
func ParseGame(build string) (GameVersion, bool) { panic("stub") }

// GameSatisfies reports whether game satisfies a game dependency range.
func GameSatisfies(game GameVersion, rng string) bool { panic("stub") }

// GamesEqual reports whether two game build strings name the same build.
func GamesEqual(a, b string) bool { panic("stub") }
