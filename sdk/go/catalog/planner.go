package catalog

import (
	"sort"
	"strings"

	lip "github.com/LiteLDev/lip/sdk/go"
	"github.com/LiteLDev/lip/sdk/go/versions"
)

func strPtr(s string) *string { return &s }

func sortedVariantVersions(v Variant) []VariantVersion {
	out := append([]VariantVersion(nil), v.Versions...)
	sort.SliceStable(out, func(i, j int) bool {
		return compareSemverLike(out[i].Version, out[j].Version) > 0
	})
	return out
}

func comparePlanVersions(a, b string) int {
	if _, okA := versions.Parse(normalizeSemver(a)); okA {
		if _, okB := versions.Parse(normalizeSemver(b)); okB {
			return compareSemverLike(a, b)
		}
	}
	return compareVersionsDotted(a, b)
}

func variantVersionSupportsGame(vv VariantVersion, game *versions.GameVersion, loaders *LoaderList) bool {
	if game == nil {
		if len(vv.Games) > 0 || len(vv.GameRanges) > 0 || len(vv.LoaderRanges) > 0 {
			return false
		}
		return true
	}
	return runsOnClient(vv.Games, len(vv.Games) > 0, vv.LoaderRanges, vv.GameRanges, *game, loaders)
}

// Decide decides what installing a variant from the catalogue does
// (prot/lip-catalog.7.scd, "Installing from the catalogue").
func Decide(input PlanInput) InstallPlan {
	vers := sortedVariantVersions(input.Variant)
	p := InstallPlan{
		LoaderChoices: []string{},
		Action:        "install",
	}

	var chosen *VariantVersion
	want := ""
	if input.Version != nil {
		want = strings.TrimSpace(*input.Version)
	}
	if want != "" {
		for i := range vers {
			if strings.EqualFold(normalizeSemver(vers[i].Version), normalizeSemver(want)) {
				chosen = &vers[i]
				break
			}
		}
		if chosen == nil {
			p.Version = strPtr(want)
			p.Blocker = strPtr(lip.CodeVersionNotFound)
			return p
		}
	} else {
		for i := range vers {
			if isCatalogStable(vers[i].Version) && variantVersionSupportsGame(vers[i], input.Game, input.Loaders) {
				chosen = &vers[i]
				break
			}
		}
		for i := 0; chosen == nil && i < len(vers); i++ {
			if variantVersionSupportsGame(vers[i], input.Game, input.Loaders) {
				chosen = &vers[i]
			}
		}
		if chosen == nil && len(vers) > 0 {
			chosen = &vers[0]
		}
		if chosen == nil {
			p.Blocker = strPtr(lip.CodeVersionNotFound)
			return p
		}
	}

	p.Version = strPtr(chosen.Version)
	requiresLoader := len(chosen.LoaderRanges) > 0
	gameCompatible := variantVersionSupportsGame(*chosen, input.Game, input.Loaders)

	installedLoader := ""
	if input.Loader.Version != nil {
		installedLoader = strings.TrimSpace(*input.Loader.Version)
	}
	loaderCompatible := input.Loader.Installed && installedLoader != "" && compatible(installedLoader, chosen.LoaderRanges)
	checkFailed := requiresLoader && !input.Loader.Installed && input.Loader.Error != nil && strings.TrimSpace(*input.Loader.Error) != ""
	p.NeedsLoader = requiresLoader && !checkFailed && !loaderCompatible
	replacesLoader := p.NeedsLoader && input.Loader.Installed

	hasLoaders := input.Loaders != nil && len(input.Loaders.byGame) > 0
	if requiresLoader && input.Game != nil && hasLoaders {
		for _, v := range input.Loaders.Versions(input.Game.Build) {
			if compatible(v, chosen.LoaderRanges) {
				p.LoaderChoices = append(p.LoaderChoices, v)
			}
		}
	}
	if p.NeedsLoader {
		wantLoader := ""
		if input.LoaderVersion != nil {
			wantLoader = strings.TrimSpace(*input.LoaderVersion)
		}
		if wantLoader != "" {
			for _, v := range p.LoaderChoices {
				if strings.EqualFold(normalizeSemver(v), normalizeSemver(wantLoader)) {
					p.LoaderVersion = strPtr(v)
				}
			}
		} else {
			for _, v := range p.LoaderChoices {
				if isCatalogStable(v) {
					p.LoaderVersion = strPtr(v)
					break
				}
			}
			if p.LoaderVersion == nil && len(p.LoaderChoices) > 0 {
				p.LoaderVersion = strPtr(p.LoaderChoices[0])
			}
		}
		if replacesLoader && installedLoader != "" && p.LoaderVersion != nil {
			p.LoaderDowngrade = comparePlanVersions(*p.LoaderVersion, installedLoader) < 0
		}
	}

	installedPkgVer := ""
	if input.Package.Version != nil {
		installedPkgVer = strings.TrimSpace(*input.Package.Version)
	}
	switch {
	case !input.Package.Installed:
		p.Action = "install"
	case installedPkgVer == "":
		p.Action = "reinstall"
	default:
		switch d := comparePlanVersions(chosen.Version, installedPkgVer); {
		case d > 0:
			p.Action = "upgrade"
		case d < 0:
			p.Action = "downgrade"
		case !input.Package.Explicit:
			p.Action = "mark"
		default:
			p.Action = "reinstall"
		}
	}

	switch {
	case requiresLoader && !hasLoaders:
		p.Blocker = strPtr(lip.CodeFetchLLDB)
	case (requiresLoader || len(chosen.GameRanges) > 0 || len(chosen.Games) > 0) && !gameCompatible:
		p.Blocker = strPtr(lip.CodeGameVersionUnsupported)
	case checkFailed:
		p.Blocker = strPtr(lip.CodeQueryFailed)
	case p.NeedsLoader && len(p.LoaderChoices) == 0:
		p.Blocker = strPtr(lip.CodeLLNoCompatibleVersion)
	case p.NeedsLoader && p.LoaderVersion == nil:
		p.Blocker = strPtr(lip.CodeLLVersionUnsupported)
	}
	return p
}

func gameSatisfiesAll(g versions.GameVersion, ranges []string) bool {
	if g.Release == "" && g.Build != "" {
		if parsed, ok := versions.ParseGame(g.Build); ok {
			g = parsed
		}
	}
	for _, r := range ranges {
		if !versions.GameSatisfies(g, r) {
			return false
		}
	}
	return true
}

// FindSetupTarget picks the game and optional loader for setting up an
// instance or server (spelled catalog.setupTarget in prot/lip-sdk.3.scd; named
// FindSetupTarget in Go so SetupTarget is the struct).
func FindSetupTarget(loaderRanges, gameRanges []string, loaders *LoaderList, games []versions.GameVersion) (SetupTarget, bool) {
	var avail []versions.GameVersion
	for _, g := range games {
		if g.Preview {
			continue
		}
		if g.Release == "" && g.Build != "" {
			if parsed, ok := versions.ParseGame(g.Build); ok {
				parsed.BuildHint = g.BuildHint
				g = parsed
			}
		}
		avail = append(avail, g)
	}
	if len(avail) == 0 {
		return SetupTarget{}, false
	}

	if len(loaderRanges) > 0 {
		if loaders == nil || len(loaders.byGame) == 0 {
			return SetupTarget{}, false
		}
		seen := map[string]bool{}
		var candLoaders []string
		for _, g := range loaders.Games() {
			for _, v := range loaders.byGame[g] {
				if !seen[v] && compatible(v, loaderRanges) {
					seen[v] = true
					candLoaders = append(candLoaders, v)
				}
			}
		}
		sort.SliceStable(candLoaders, func(i, j int) bool {
			if a, b := isCatalogStable(candLoaders[i]), isCatalogStable(candLoaders[j]); a != b {
				return a
			}
			return compareSemverLike(candLoaders[i], candLoaders[j]) > 0
		})

		sortedAvail := append([]versions.GameVersion(nil), avail...)
		sort.SliceStable(sortedAvail, func(i, j int) bool {
			return compareVersionsDotted(normalizeSemver(sortedAvail[i].Build), normalizeSemver(sortedAvail[j].Build)) > 0
		})
		for _, l := range candLoaders {
			for _, g := range sortedAvail {
				if !gameSatisfiesAll(g, gameRanges) {
					continue
				}
				if containsStr(loaders.Versions(g.Build), l) {
					lv := l
					return SetupTarget{Game: g, Loader: &lv}, true
				}
			}
		}
		return SetupTarget{}, false
	}

	if len(gameRanges) == 0 {
		return SetupTarget{}, false
	}
	sortedAvail := append([]versions.GameVersion(nil), avail...)
	sort.SliceStable(sortedAvail, func(i, j int) bool {
		return compareVersionsDotted(normalizeSemver(sortedAvail[i].Build), normalizeSemver(sortedAvail[j].Build)) > 0
	})
	for _, g := range sortedAvail {
		if gameSatisfiesAll(g, gameRanges) {
			return SetupTarget{Game: g}, true
		}
	}
	return SetupTarget{}, false
}
