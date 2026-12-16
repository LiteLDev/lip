package packagefile

import (
	"math/big"
	"strings"

	"github.com/LiteLDev/lip/sdk/go/semver"
)

// RangePreset is a range that the editor offers for a dependency on a
// version that the user chose (prot/lip-package.7.scd, "Terms").
type RangePreset int

const (
	// RangePatch is every version from the one chosen up to the next minor
	// version: its patch versions that are not lower than it, as ~ means:
	// ~1.4.2. What the editor recommends.
	RangePatch RangePreset = iota
	// RangeMinor is every version from the one chosen up to the next major
	// version, as ^ means: ^1.4.2.
	RangeMinor
	// RangeAtLeast is the version chosen or any higher one: >=1.4.2.
	RangeAtLeast
	// RangeExact is the version chosen only: 1.4.2.
	RangeExact
	// RangeAny is any version: *.
	RangeAny
)

// RangePresets are the presets in the order the editor offers them, the
// recommended one first.
var RangePresets = []RangePreset{RangePatch, RangeMinor, RangeAtLeast, RangeExact, RangeAny}

// String is the name of the preset, as the C# SDK names it.
func (p RangePreset) String() string {
	switch p {
	case RangePatch:
		return "Patch"
	case RangeMinor:
		return "Minor"
	case RangeAtLeast:
		return "AtLeast"
	case RangeExact:
		return "Exact"
	}
	return "Any"
}

func withoutMetadata(v semver.Version) string {
	v.Metadata = nil
	return v.String()
}

// Of is the range of a preset for a version.
func (p RangePreset) Of(version semver.Version) string {
	text := withoutMetadata(version)
	switch p {
	case RangePatch:
		return "~" + text
	case RangeMinor:
		return "^" + text
	case RangeAtLeast:
		return ">=" + text
	case RangeExact:
		return text
	}
	return "*"
}

// MatchRangePreset is the preset that gives a range for a version; ok is
// false when none does.
func MatchRangePreset(rng string, version semver.Version) (preset RangePreset, ok bool) {
	text := strings.TrimSpace(rng)
	for _, p := range RangePresets {
		if p.Of(version) == text {
			return p, true
		}
	}
	// How the editor used to write RangePatch, which matches the same
	// versions as ~.
	minor, _ := new(big.Int).SetString(version.Minor.String(), 10)
	next := new(big.Int).Add(minor, big.NewInt(1))
	if text == ">="+withoutMetadata(version)+" <"+version.Major.String()+"."+next.String()+".0" {
		return RangePatch, true
	}
	return 0, false
}

// RangeStart is the version that a range starts at, when it is one that a
// preset gives: what the editor takes as the version chosen for a
// dependency that was read. ok is false when it starts at none.
func RangeStart(rng string) (version semver.Version, ok bool) {
	text := strings.TrimSpace(rng)
	for _, prefix := range []string{">=", "^", "~", "="} {
		if rest, found := strings.CutPrefix(text, prefix); found {
			text = rest
			break
		}
	}
	fields := strings.Fields(text)
	if len(fields) == 0 {
		return semver.Version{}, false
	}
	v, err := semver.Parse(fields[0])
	if err != nil {
		return semver.Version{}, false
	}
	return v, true
}
