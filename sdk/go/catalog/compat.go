package catalog

import (
	"regexp"
	"sort"
	"strconv"
	"strings"

	"github.com/LiteLDev/lip/sdk/go/internal/depkind"
	"github.com/LiteLDev/lip/sdk/go/internal/semver"
	"github.com/LiteLDev/lip/sdk/go/versions"
)

const (
	tomlFormat          = 4
	legacyClientVariant = "client"
	leviLaminaOwnerRepo = "liteldev/levilamina"
)

// LegacyClientBase returns the base variant of a legacy client variant
// (prot/lip-catalog.7.scd, "Legacy client variants").
func LegacyClientBase(variant string) (string, bool) {
	if variant == legacyClientVariant {
		return "", true
	}
	if rest, found := strings.CutPrefix(variant, legacyClientVariant+"_"); found && rest != "" {
		return rest, true
	}
	return "", false
}

func legacyClientVariantOf(variant string) string {
	if variant == "" {
		return legacyClientVariant
	}
	return legacyClientVariant + "_" + variant
}

func readsForClientOnly(v DetailVersion, name string) bool {
	if v.Format != nil && *v.Format == tomlFormat {
		return false
	}
	_, legacy := LegacyClientBase(name)
	return legacy
}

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

func variantOrderFor(v DetailVersion, explicitOrder []string) []string {
	out := []string{}
	for _, n := range explicitOrder {
		if _, ok := v.Variants[n]; ok && !containsStr(out, n) {
			out = append(out, n)
		}
	}
	var rest []string
	for n := range v.Variants {
		if !containsStr(out, n) {
			rest = append(rest, n)
		}
	}
	sort.Strings(rest)
	return append(out, rest...)
}

func offeredVariantsOrdered(v DetailVersion, order []string, side, platform string) []string {
	if side != "server" {
		out := []string{}
		for name, entries := range v.Variants {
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
	for _, n := range variantOrderFor(v, order) {
		if n != "" && offers(n) {
			out = append(out, n)
		}
	}
	return out
}

// OfferedVariants returns the offered variants of version for side and
// platform (prot/lip-catalog.7.scd, "Offered variants").
func OfferedVariants(version DetailVersion, side, platform string) []string {
	return offeredVariantsOrdered(version, nil, side, platform)
}

// InstallVariant returns the variant to request from the engine when
// installing variant of version of detail (prot/lip-catalog.7.scd, "Legacy
// client variants").
func InstallVariant(detail Detail, version, variant string) string {
	if _, legacy := LegacyClientBase(variant); legacy {
		return variant
	}
	want := normalizeSemver(version)
	if want == "" {
		return variant
	}
	legacy := legacyClientVariantOf(variant)
	for _, v := range detail.Versions {
		if !strings.EqualFold(normalizeSemver(v.Version), want) {
			continue
		}
		if v.Format != nil && *v.Format == tomlFormat {
			return variant
		}
		if _, own := v.Variants[legacy]; own {
			return variant
		}
		return legacy
	}
	return variant
}

// Fits reports whether variant of version fits a server workspace with game
// and loader (prot/lip-catalog.7.scd, "Compatibility of the server").
func Fits(version DetailVersion, variant string, game *versions.GameVersion, loader *string) bool {
	if !containsStr(OfferedVariants(version, "server", ""), variant) {
		return false
	}
	hasServerGames := version.Games != nil && version.Games.Server != nil
	if hasServerGames {
		if game == nil {
			return false
		}
		rel := gameReleaseOf(*game)
		if rel == "" || !gamesInclude(version.Games.Server, rel) {
			return false
		}
	}
	if version.Variants == nil {
		return true
	}
	entries := version.Variants[variant]
	var matching []Entry
	for _, e := range entries {
		if e.Side == "server" && (e.Platform == "" || strings.EqualFold(e.Platform, "win-x64")) {
			matching = append(matching, e)
		}
	}
	if len(matching) == 0 {
		return false
	}
	for _, e := range matching {
		if entryFitsServer(e, hasServerGames, game, loader) {
			return true
		}
	}
	return false
}

func entryFitsServer(e Entry, hasServerGames bool, game *versions.GameVersion, loader *string) bool {
	for k, rng := range e.Deps {
		ck := depkind.ClassifyDependency(k)
		switch ck.Kind {
		case depkind.KindFake, depkind.KindIgnored:
			continue
		case depkind.KindVirtual:
			if hasServerGames {
				continue
			}
			if game == nil {
				return false
			}
			if _, err := semver.ParseRange(rng); err != nil {
				continue // invalid range rules nothing out
			}
			g := *game
			if g.Release == "" {
				parsed, ok := versions.ParseGame(g.Build)
				if !ok {
					continue // invalid game rules nothing out
				}
				g = parsed
			}
			if !versions.GameSatisfies(g, rng) {
				return false
			}
		default:
			if !isLeviLamina(ck.Expanded) {
				continue
			}
			if loader == nil || strings.TrimSpace(*loader) == "" {
				return false
			}
			if _, err := semver.ParseRange(rng); err != nil {
				continue
			}
			lv := normalizeSemver(*loader)
			if _, err := semver.Parse(lv); err != nil {
				continue // invalid loader version rules nothing out
			}
			if !inRange(lv, rng) {
				return false
			}
		}
	}
	return true
}

// RunsOn reports whether variant of version runs on client game with loaders
// (prot/lip-catalog.7.scd, "Compatibility of the client").
func RunsOn(version DetailVersion, variant string, game versions.GameVersion, loaders *LoaderList) bool {
	entries := version.Variants[variant]
	var loaderRanges, gameRanges []string
	for _, e := range entries {
		if e.Side != "client" {
			continue
		}
		for k, rng := range e.Deps {
			rng = strings.TrimSpace(rng)
			if rng == "" {
				continue
			}
			ck := depkind.ClassifyDependency(k)
			switch ck.Kind {
			case depkind.KindFake, depkind.KindIgnored:
			case depkind.KindVirtual:
				if !containsStr(gameRanges, rng) {
					gameRanges = append(gameRanges, rng)
				}
			default:
				if isLeviLamina(ck.Expanded) && !containsStr(loaderRanges, rng) {
					loaderRanges = append(loaderRanges, rng)
				}
			}
		}
	}
	return runsOnRanges(version.Games, loaderRanges, gameRanges, game, loaders)
}

func runsOnRanges(games *Games, loaderRanges, gameRanges []string, game versions.GameVersion, loaders *LoaderList) bool {
	var clientGames []string
	hasClientGames := games != nil && games.Client != nil
	if hasClientGames {
		clientGames = games.Client
	}
	return runsOnClient(clientGames, hasClientGames, loaderRanges, gameRanges, game, loaders)
}

func runsOnClient(clientGames []string, hasClientGames bool, loaderRanges, gameRanges []string, game versions.GameVersion, loaders *LoaderList) bool {
	g := game
	if g.Release == "" && g.Build != "" {
		if parsed, ok := versions.ParseGame(g.Build); ok {
			g = parsed
		}
	}
	if hasClientGames {
		rel := gameReleaseOf(g)
		if rel == "" || !gamesInclude(clientGames, rel) {
			return false
		}
		if len(loaderRanges) == 0 || loaders == nil || len(loaders.byGame) == 0 {
			return true
		}
		return compatibleWithAny(loaderRanges, loaders.Versions(g.Build))
	}
	if len(gameRanges) > 0 {
		matched := false
		for _, r := range gameRanges {
			if versions.GameSatisfies(g, r) {
				matched = true
				break
			}
		}
		if !matched {
			return false
		}
	}
	if len(loaderRanges) == 0 {
		return true
	}
	if loaders == nil || len(loaders.byGame) == 0 || g.Build == "" {
		return false
	}
	return compatibleWithAny(loaderRanges, loaders.Versions(g.Build))
}

func gameReleaseOf(g versions.GameVersion) string {
	if g.Release != "" {
		return g.Release
	}
	if parsed, ok := versions.ParseGame(g.Build); ok {
		return parsed.Release
	}
	s := strings.TrimSpace(g.Build)
	s, _, _ = strings.Cut(s, "-")
	parts := strings.Split(s, ".")
	if len(parts) > 3 {
		parts = parts[:3]
	}
	return strings.Join(parts, ".")
}

func gamesInclude(games []string, release string) bool {
	if release == "" {
		return false
	}
	for _, g := range games {
		gr := g
		if parsed, ok := versions.ParseGame(g); ok {
			gr = parsed.Release
		}
		if versionEqual(gr, release) {
			return true
		}
	}
	return false
}

// LoaderList methods

// Versions returns the LeviLamina versions listed for game, in file order.
func (l *LoaderList) Versions(game string) []string {
	if l == nil || len(l.byGame) == 0 {
		return nil
	}
	if _, ok := versions.ParseGame(game); !ok {
		return nil
	}
	var keys []string
	for g := range l.byGame {
		if versions.GamesEqual(g, game) {
			keys = append(keys, g)
		}
	}
	switch len(keys) {
	case 0:
		return nil
	case 1:
		return append([]string(nil), l.byGame[keys[0]]...)
	}
	sort.Strings(keys)
	return mergeLoaderOrders(l.byGame, keys)
}

func mergeLoaderOrders(byGame map[string][]string, keys []string) []string {
	after := map[string][]string{}
	before := map[string]int{}
	var all []string
	for _, k := range keys {
		for i, v := range byGame[k] {
			if _, ok := before[v]; !ok {
				before[v] = 0
				all = append(all, v)
			}
			if i > 0 {
				prev := byGame[k][i-1]
				if !containsStr(after[prev], v) {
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
			if next == "" || compareSemverLike(v, next) > 0 {
				next = v
			}
		}
		if next == "" {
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

// Games returns the game builds in the loader list.
func (l *LoaderList) Games() []string {
	if l == nil || len(l.byGame) == 0 {
		return []string{}
	}
	out := make([]string, 0, len(l.byGame))
	for g := range l.byGame {
		out = append(out, g)
	}
	sort.Slice(out, func(i, j int) bool {
		if c := compareVersionsDotted(normalizeSemver(out[i]), normalizeSemver(out[j])); c != 0 {
			return c > 0
		}
		return out[i] > out[j]
	})
	return out
}

// Internal version/identifier helpers

func isLeviLamina(v string) bool {
	s := strings.ToLower(strings.TrimSpace(v))
	s = strings.TrimPrefix(s, "https://")
	s = strings.TrimPrefix(s, "http://")
	s = strings.Trim(s, "/")
	if s == "" {
		return false
	}
	base := strings.SplitN(s, "#", 2)[0]
	if base == leviLaminaOwnerRepo {
		return true
	}
	parts := splitNonEmpty(base, "/")
	if len(parts) >= 2 && parts[len(parts)-2]+"/"+parts[len(parts)-1] == leviLaminaOwnerRepo {
		return true
	}
	return false
}

func normalizeSemver(s string) string {
	s = strings.TrimSpace(s)
	if len(s) > 0 && (s[0] == 'v' || s[0] == 'V') {
		s = s[1:]
	}
	return s
}

func isCatalogStable(v string) bool { return !strings.Contains(strings.TrimSpace(v), "-") }

func inRange(version, expr string) bool {
	v, err := semver.Parse(normalizeSemver(version))
	if err != nil {
		return false
	}
	r, err := semver.ParseRange(expr)
	if err != nil {
		return false
	}
	return r.Contains(v)
}

func compatible(version string, ranges []string) bool {
	if len(ranges) == 0 || strings.TrimSpace(version) == "" {
		return false
	}
	for _, r := range ranges {
		if inRange(strings.TrimSpace(version), r) {
			return true
		}
	}
	return false
}

func compatibleWithAny(ranges, vers []string) bool {
	for _, v := range vers {
		if compatible(v, ranges) {
			return true
		}
	}
	return false
}

var digitsRe = regexp.MustCompile(`^[0-9]+$`)

func compareSemverLike(a, b string) int {
	va, ea := semver.Parse(normalizeSemver(a))
	vb, eb := semver.Parse(normalizeSemver(b))
	switch {
	case ea == nil && eb == nil:
		return va.Compare(vb)
	case ea == nil:
		return 1
	case eb == nil:
		return -1
	}
	return localeCompare(normalizeSemver(a), normalizeSemver(b))
}

func compareVersionsDotted(a, b string) int {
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
		if digitsRe.MatchString(ai) && digitsRe.MatchString(bi) {
			x, _ := strconv.ParseUint(ai, 10, 64)
			y, _ := strconv.ParseUint(bi, 10, 64)
			if x > y {
				return 1
			}
			if x < y {
				return -1
			}
			continue
		}
		if ai != bi {
			return localeCompare(ai, bi)
		}
	}
	return 0
}

func versionEqual(a, b string) bool {
	sa := strings.Split(strings.TrimSpace(a), ".")
	sb := strings.Split(strings.TrimSpace(b), ".")
	if len(sa) != len(sb) {
		return false
	}
	for i := range sa {
		na, ea := strconv.Atoi(sa[i])
		nb, eb := strconv.Atoi(sb[i])
		if ea == nil && eb == nil {
			if na != nb {
				return false
			}
		} else if !strings.EqualFold(sa[i], sb[i]) {
			return false
		}
	}
	return true
}

func localeCompare(a, b string) int {
	if c := strings.Compare(strings.ToLower(a), strings.ToLower(b)); c != 0 {
		return c
	}
	return strings.Compare(b, a)
}
