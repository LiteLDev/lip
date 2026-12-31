package engine

import (
	"context"
	"fmt"
	"slices"
	"strconv"
	"strings"

	lip "github.com/LiteLDev/lip/sdk/go"
	"github.com/LiteLDev/lip/sdk/go/host"
	"github.com/LiteLDev/lip/sdk/go/internal/pkgfile"
	"github.com/LiteLDev/lip/sdk/go/internal/pkgmodel"
	"github.com/LiteLDev/lip/sdk/go/internal/ref"
	"github.com/LiteLDev/lip/sdk/go/internal/semver"
	"github.com/LiteLDev/lip/sdk/go/versions"
)

const gameName = "Minecraft"

func isGameID(id string) bool {
	return strings.EqualFold(id, pkgmodel.MinecraftID) || strings.EqualFold(id, pkgmodel.BDSID)
}

func isGameKey(key string) bool {
	location := pkgmodel.ExpandBare(strings.TrimSpace(key))
	if i := strings.IndexAny(location, "#@"); i >= 0 {
		location = location[:i]
	}
	return isGameID(location)
}

func gameKeyProblem(source ref.Ref, side string) string {
	switch {
	case source.Variant == "":
		return ""
	case side == pkgmodel.SideClient:
		return fmt.Sprintf("the game of the client has no build \"%s\"", source.Variant)
	case source.Variant == "windows" || source.Variant == "linux":
		return ""
	}
	return fmt.Sprintf("the variant of the game is its build, \"windows\" or \"linux\", not \"%s\"", source.Variant)
}

type gameDep struct {
	rng, hint string
}

func gameDeps(entry *pkgmodel.Entry) []gameDep {
	if entry == nil {
		return nil
	}
	var out []gameDep
	if entry.Game != "" {
		out = append(out, gameDep{rng: entry.Game, hint: entry.GameVariant})
	}
	for _, d := range entry.Deps {
		if !isGameKey(d.Key) {
			continue
		}
		source, err := ref.Parse(pkgmodel.ExpandBare(d.Key), false)
		if err != nil || source.Variant == "" {
			continue
		}
		out = append(out, gameDep{rng: d.Range, hint: source.Variant})
	}
	return out
}

type gameChange struct {
	Version   string
	BuildHint string
	Installed string
}

type gameRequest struct {
	arg     string
	version string
	hint    string
}

func splitGameRequests(requests []request, side string) ([]request, *gameRequest, error) {
	var out []request
	var game *gameRequest
	for _, r := range requests {
		if r.source.Kind != ref.KindSpec || !isGameID(r.source.Target) {
			out = append(out, r)
			continue
		}
		if game != nil {
			return nil, nil, &engineError{Msg: fmt.Sprintf("The arguments '%s' and '%s' both name the game. Request it"+
				" once.", game.arg, r.arg), Code: lip.CodeAlreadyInstalled}
		}
		g := &gameRequest{arg: r.arg, hint: r.source.Variant}
		if problem := gameKeyProblem(r.source, side); problem != "" {
			return nil, nil, &engineError{Msg: fmt.Sprintf("Cannot request '%s': %s.", r.arg, problem),
				Code: lip.CodeInvalidArgument}
		}
		if r.source.GitRef != nil {
			if r.source.GitRef.Kind != ref.GitRefVersion {
				return nil, nil, &engineError{Msg: fmt.Sprintf("Cannot request '%s': the game is requested by version"+
					" (e.g. 'minecraft@1.21.130'), not by branch, tag or commit.", r.arg),
					Code: lip.CodeInvalidArgument}
			}
			g.version = r.source.GitRef.Name
		}
		game = g
	}
	return out, game, nil
}

func (e *Engine) parseRequests(packages []string) ([]request, error) {
	out := make([]request, 0, len(packages))
	for _, p := range packages {
		source, err := ref.ParsePackageArgument(p, e.dir)
		if err != nil {
			full := pkgmodel.ExpandBare(p)
			if full == p {
				return nil, err
			}
			var err2 error
			if source, err2 = ref.ParsePackageArgument(full, e.dir); err2 != nil {
				return nil, err
			}
		}
		out = append(out, request{arg: p, source: source})
	}
	return out, nil
}

func (e *Engine) installedGame(ctx context.Context, recorded *pkgmodel.LockFile) (*versions.GameVersion, string, error) {
	if e.opts.Game == nil {
		if recorded == nil || recorded.Game == nil {
			return nil, "", nil
		}
		g := gameOfBuild(recorded.Game.Build, recorded.Game.BuildHint)
		return &g, gameString(&g), nil
	}
	game, err := e.opts.Game.Installed(ctx, e.dir)
	if err != nil {
		if ctx != nil && ctx.Err() != nil {
			return nil, "", ctx.Err()
		}
		return nil, "", &hostErr{err: err}
	}
	return game, gameString(game), nil
}

func gameString(g *versions.GameVersion) string {
	if g == nil {
		return ""
	}
	if b := strings.TrimSpace(g.Build); b != "" {
		return b
	}
	if g.Patch != nil && strings.TrimSpace(*g.Patch) != "" {
		v := strings.TrimSpace(*g.Patch)
		if release, patch, ok := strings.Cut(v, "-patch."); ok {
			return release + "." + patch
		}
		return v
	}
	return strings.TrimSpace(g.Release)
}

type gameBuild struct {
	build          string
	release, patch semver.Version
	hasPatch       bool
}

func (e *Engine) newestBuild(ctx context.Context, ws *workspace, ranges []string, hint string) (string, error) {
	builds, err := e.levimc.gameBuilds(ctx, ws.env.Side, ws.env.Platform, hint)
	if err != nil {
		return "", err
	}
	var fit []gameBuild
	for _, b := range builds {
		release, patch, ok := pkgmodel.ClientGameVersions(b)
		if !ok {
			continue
		}
		satisfies := true
		for _, rng := range ranges {
			if !pkgmodel.ClientGameSatisfies(b, rng, semverContains) {
				satisfies = false
				break
			}
		}
		if !satisfies {
			continue
		}
		g := gameBuild{build: b}
		if g.release, err = semver.ParseStrict(release); err != nil {
			continue
		}
		if patch != "" {
			if g.patch, err = semver.ParseStrict(patch); err != nil {
				continue
			}
			g.hasPatch = true
		}
		fit = append(fit, g)
	}
	if len(fit) == 0 {
		return "", &engineError{Msg: fmt.Sprintf("No build of %s for this workspace (%s, %s) satisfies %s.", gameName,
			ws.env.Side, ws.env.Platform, strings.Join(ranges, " and ")), kind: errNoPackageFound,
			Code: lip.CodeVersionNotFound}
	}
	slices.SortStableFunc(fit, func(a, b gameBuild) int {
		if c := b.release.Compare(a.release); c != 0 {
			return c
		}
		return comparePatch(b, a)
	})
	return fit[0].build, nil
}

func comparePatch(a, b gameBuild) int {
	switch {
	case !a.hasPatch && !b.hasPatch:
		return 0
	case !a.hasPatch:
		return -1
	case !b.hasPatch:
		return 1
	}
	return a.patch.Compare(b.patch)
}

func gameRange(version string) string {
	if _, err := semver.ParseVersionRange(version); err == nil {
		return version
	}
	if release, patch, ok := pkgmodel.ClientGameVersions(version); ok {
		if patch != "" {
			return patch
		}
		return release
	}
	return version
}

func (e *Engine) targetGame(ctx context.Context, ws *workspace, g *gameRequest) (string, error) {
	if e.opts.Game == nil {
		return "", &engineError{Msg: fmt.Sprintf("Cannot install '%s': %s sets up no game.", g.arg, e.appName()),
			Code: lip.CodeGameVersionUnsupported}
	}
	var ranges []string
	if g.version != "" {
		ranges = append(ranges, gameRange(g.version))
	}
	return e.newestBuild(ctx, ws, ranges, g.hint)
}

func (ws *workspace) setGame(build string) {
	ws.env.GameVersion = build
	ws.resolver.env.GameVersion = build
	ws.installed.checkGame = true
	ws.resolver.checkGame = true
}

func (e *Engine) planGame(ctx context.Context, ws *workspace, op operation, entries []*pkgmodel.Entry) (*gameChange, error) {
	if e.opts.Game == nil || op.uninstall {
		return nil, nil
	}
	hint := ""
	if ws.game != nil {
		hint = ws.game.hint
	}
	var ranges []string
	for _, entry := range entries {
		for _, d := range gameDeps(entry) {
			if !slices.Contains(ranges, d.rng) {
				ranges = append(ranges, d.rng)
			}
			if d.hint != "" && hint != "" && !strings.EqualFold(d.hint, hint) {
				return nil, &engineError{Msg: fmt.Sprintf("The packages ask for both the \"%s\" and the \"%s\" build"+
					" of %s.", hint, d.hint, gameName), Code: lip.CodeUnresolved}
			}
			if hint == "" {
				hint = d.hint
			}
		}
	}
	if ws.game != nil {
		for _, rng := range ranges {
			if !pkgmodel.ClientGameSatisfies(ws.gameTarget, rng, semverContains) {
				return nil, &engineError{Msg: fmt.Sprintf("Cannot install %s %s: a package of the workspace needs %s %s."+
					" Update or uninstall it first.", gameName, ws.gameTarget, gameName, rng), Code: lip.CodeVersionNotFound}
			}
		}
		if gameIs(ws.installedGameVersion, ws.gameTarget) {
			e.info(fmt.Sprintf("%s %s is already installed in this workspace.", gameName, ws.gameTarget))
			return nil, nil
		}
		return &gameChange{Version: ws.gameTarget, BuildHint: hint, Installed: ws.installedGame}, nil
	}
	if len(ranges) == 0 {
		return nil, nil
	}
	if ws.installedGame != "" {
		satisfied := true
		for _, rng := range ranges {
			satisfied = satisfied && pkgmodel.ClientGameSatisfies(ws.installedGame, rng, semverContains)
		}
		if satisfied {
			return nil, nil
		}
	}
	build, err := e.newestBuild(ctx, ws, ranges, hint)
	if err != nil {
		return nil, err
	}
	return &gameChange{Version: build, BuildHint: hint, Installed: ws.installedGame}, nil
}

func gameIs(installed *versions.GameVersion, target string) bool {
	if installed == nil {
		return false
	}
	if b := strings.TrimSpace(installed.Build); b != "" {
		return b == target
	}
	wanted := gameOfBuild(target, "")
	if installed.Patch != nil && wanted.Patch != nil {
		return *installed.Patch == *wanted.Patch
	}
	return strings.TrimSpace(installed.Release) == wanted.Release
}

func (e *Engine) plannedEntries(ws *workspace, cs changeSet) []*pkgmodel.Entry {
	var entries []*pkgmodel.Entry
	removed := map[int]bool{}
	for _, c := range cs.changes {
		switch {
		case c.kind == installChange && c.candidate.entry != nil:
			entries = append(entries, c.candidate.entry)
		case c.kind == uninstallChange:
			removed[c.origin] = true
		}
	}
	for i := range ws.lock.Packages {
		if !removed[i] {
			if entry, err := ws.entry(&ws.lock.Packages[i]); err == nil {
				entries = append(entries, entry)
			}
		}
	}
	return entries
}

func (e *Engine) requestGame(ctx context.Context, ws *workspace, op operation, requests []request) ([]request, error) {
	requests, game, err := splitGameRequests(requests, ws.env.Side)
	if err != nil || game == nil {
		return requests, err
	}
	ws.game = game
	if op.uninstall {
		return nil, &engineError{Msg: fmt.Sprintf("Cannot uninstall '%s': %s never removes the game of a workspace;"+
			" uninstalling packages leaves it as it is.", game.arg, e.appName()), Code: lip.CodeInvalidArgument}
	}
	if ws.gameTarget, err = e.targetGame(ctx, ws, game); err != nil {
		return nil, err
	}
	ws.setGame(ws.gameTarget)
	return requests, nil
}

func (g *gameChange) describe() string {
	s := gameName + " " + g.Version
	if g.BuildHint != "" {
		s += " (" + strconv.Quote(g.BuildHint) + " build)"
	}
	if g.Installed != "" {
		s += ", replacing " + g.Installed
	}
	return s
}

func (e *Engine) confirmGame(ctx context.Context, ws *workspace, g *gameChange) error {
	confirmer := e.opts.Confirmer
	if confirmer == nil {
		confirmer = host.Unattended
	}
	yes, err := confirmer.ConfirmGame(ctx, ws.installedGameVersion, gameOfBuild(g.Version, g.BuildHint))
	if err != nil {
		if ctxErr := ctx.Err(); ctxErr != nil {
			return ctxErr
		}
		return &hostErr{err: err}
	}
	if !yes {
		return &engineError{Msg: fmt.Sprintf("The operation needs %s, which was not installed: it was declined.",
			g.describe()), Code: lip.CodeGameVersionUnsupported}
	}
	return nil
}

func (e *Engine) applyGame(ctx context.Context, ws *workspace, g *gameChange) error {
	e.info("Installing " + g.describe())
	wanted := gameOfBuild(g.Version, g.BuildHint)
	if err := e.opts.Game.Install(ctx, e.dir, wanted, g.BuildHint, e.rep); err != nil {
		if ctxErr := ctx.Err(); ctxErr != nil {
			return ctxErr
		}
		return &hostErr{err: err}
	}
	ws.lock.Game = &pkgmodel.LockedGame{Build: g.Version, BuildHint: g.BuildHint}
	return pkgfile.SaveWorkspace(ws.root, lockWith(ws, ws.lock.Packages))
}
