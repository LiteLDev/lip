package engine

import (
	"context"
	"fmt"
	"slices"
	"strconv"
	"strings"

	lip "github.com/LiteLDev/lip/sdk/go"
	"github.com/LiteLDev/lip/sdk/go/host"
	"github.com/LiteLDev/lip/sdk/go/pkgfile"
	"github.com/LiteLDev/lip/sdk/go/pkgmodel"
	"github.com/LiteLDev/lip/sdk/go/ref"
	"github.com/LiteLDev/lip/sdk/go/report"
	"github.com/LiteLDev/lip/sdk/go/semver"
)

// The game of a workspace (prot/lip-package.7.scd, "Dependency kinds"): the
// virtual dependencies github.com/LiteLDev/minecraft[#<build>], the
// canonical name, and github.com/LiteLDev/bds[#<build>], its legacy alias,
// are never resolved from a repository and have no archives. The game that
// the host reports (Options.Game, host.GameProvider) satisfies them. When an
// install or update needs a game the workspace does not have, the host is
// asked (host.Confirmer.ConfirmGame) and then installs it, before the
// transaction of the operation. The SDK never removes the game.

// gameName is the name of the game in messages.
const gameName = "Minecraft"

// isGameID reports whether a package id names the game:
// github.com/LiteLDev/minecraft or github.com/LiteLDev/bds, compared ASCII
// case-insensitively.
func isGameID(id string) bool {
	return strings.EqualFold(id, pkgmodel.MinecraftID) || strings.EqualFold(id, pkgmodel.BDSID)
}

// isGameKey reports whether a dependency key or a package source names the
// game, with any variant or ref; a key without a path prefix is expanded
// first ("bds", "minecraft").
func isGameKey(key string) bool {
	location := pkgmodel.ExpandBare(strings.TrimSpace(key))
	if i := strings.IndexAny(location, "#@"); i >= 0 {
		location = location[:i]
	}
	return isGameID(location)
}

// gameKeyProblem is why the variant of a source of the game is invalid in a
// workspace of side, "" when it is valid: the variant of minecraft (and of
// bds, read as minecraft) is the build of the game for the server,
// "windows" or "linux"; the client takes only "".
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

// gameDep is a dependency of an entry on the game: its range and the build
// hint (its variant).
type gameDep struct {
	rng, hint string
}

// gameDeps are the dependencies of an entry on the game: the one the
// package file reads as its game dependency (pkgmodel.Entry.Game, its build
// hint Entry.GameVariant) and any on the game that it keeps among its
// dependencies.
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

// gameChange is the game that an operation installs through the host's
// GameProvider (Plan reports it as its first PlannedPackage).
type gameChange struct {
	// Version is the build of the game installed (e.g. "1.21.130.3").
	Version string
	// BuildHint is the variant of the dependency on the game that asked for
	// the build ("windows", "linux"), "" for none.
	BuildHint string
	// Installed is the game installed before (its build, else its version;
	// "" for none).
	Installed string
}

// gameRequest is a package argument that names the game.
type gameRequest struct {
	arg string
	// version is the version asked for ("" for the newest build).
	version string
	hint    string
}

// splitGameRequests takes the package arguments that name the game out of
// requests. At most one may name it, by version only.
func splitGameRequests(requests []request, side string) ([]request, *gameRequest, error) {
	var out []request
	var game *gameRequest
	for _, r := range requests {
		if r.source.Kind != ref.KindSpec || !isGameID(r.source.Target) {
			out = append(out, r)
			continue
		}
		if game != nil {
			return nil, nil, &Error{Msg: fmt.Sprintf("The arguments '%s' and '%s' both name the game. Request it"+
				" once.", game.arg, r.arg), Code: lip.CodeAlreadyInstalled}
		}
		g := &gameRequest{arg: r.arg, hint: r.source.Variant}
		if problem := gameKeyProblem(r.source, side); problem != "" {
			return nil, nil, &Error{Msg: fmt.Sprintf("Cannot request '%s': %s.", r.arg, problem),
				Code: lip.CodeInvalidArgument}
		}
		if r.source.GitRef != nil {
			if r.source.GitRef.Kind != ref.GitRefVersion {
				return nil, nil, &Error{Msg: fmt.Sprintf("Cannot request '%s': the game is requested by version"+
					" (e.g. 'minecraft@1.21.130'), not by branch, tag or commit.", r.arg),
					Code: lip.CodeInvalidArgument}
			}
			g.version = r.source.GitRef.Name
		}
		game = g
	}
	return out, game, nil
}

// parseRequests parses package arguments, local paths relative to the
// workspace root. A name without a path prefix is github.com/LiteLDev/<name>
// ("bds", "minecraft", "LeviLamina").
func (e *Engine) parseRequests(packages []string) ([]request, error) {
	out := make([]request, 0, len(packages))
	for _, p := range packages {
		source, err := ref.ParsePackageArgument(p, e.Dir)
		if err != nil {
			full := pkgmodel.ExpandBare(p)
			if full == p {
				return nil, err
			}
			var err2 error
			if source, err2 = ref.ParsePackageArgument(full, e.Dir); err2 != nil {
				return nil, err
			}
		}
		out = append(out, request{arg: p, source: source})
	}
	return out, nil
}

// installedGame asks the host for the game of the workspace, as a build
// that pkgmodel.ClientGameVersions reads (gameString); "" when it has none.
// Without a GameProvider it is the game that the state file records, if any.
func (e *Engine) installedGame(ctx context.Context, recorded *pkgmodel.LockFile) (*host.GameVersion, string, error) {
	if e.opts.Game == nil {
		if recorded == nil || recorded.Game == nil {
			return nil, "", nil
		}
		g := gameVersionOf(recorded.Game.Build)
		g.BuildHint = recorded.Game.BuildHint
		return &g, gameString(&g), nil
	}
	game, err := e.opts.Game.Installed(ctx, e.Dir)
	if err != nil {
		return nil, "", &Error{Msg: fmt.Sprintf("%s could not tell which %s is installed in the workspace.",
			host.AppName(), gameName), Err: err}
	}
	return game, gameString(game), nil
}

// gameString is a game as a build: its build when known, else its version
// a.b.c or a.b.c-patch.d written a.b.c or a.b.c.d; "" for none.
func gameString(g *host.GameVersion) string {
	if g == nil {
		return ""
	}
	if b := strings.TrimSpace(g.Build); b != "" {
		return b
	}
	v := strings.TrimSpace(g.Version)
	if release, patch, ok := strings.Cut(v, "-patch."); ok {
		return release + "." + patch
	}
	return v
}

// gameVersionOf is the GameVersion of a build.
func gameVersionOf(build string) host.GameVersion {
	release, patch, _ := pkgmodel.ClientGameVersions(build)
	if patch != "" {
		release = patch
	}
	return host.GameVersion{Version: release, Build: build}
}

// gameBuild is a build of the game with its versions.
type gameBuild struct {
	build          string
	release, patch semver.Version
	hasPatch       bool
}

// newestBuild is the newest build of the game for the workspace that
// satisfies every range, the build hint selecting the builds of the server.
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
		return "", &Error{Msg: fmt.Sprintf("No build of %s for this workspace (%s, %s) satisfies %s.", gameName,
			ws.env.Side, ws.env.Platform, strings.Join(ranges, " and ")), kind: ErrNoPackageFound,
			Code: CodeVersionNotFound}
	}
	slices.SortStableFunc(fit, func(a, b gameBuild) int {
		if c := b.release.Compare(a.release); c != 0 {
			return c
		}
		return comparePatch(b, a)
	})
	return fit[0].build, nil
}

// comparePatch orders the builds of one release by their patch: a build
// without one first.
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

// gameRange is the range of a version of the game asked for: a version
// range ("1.21.130", ">=1.21.120"), or a build ("1.21.130.3") as its patch.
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

// targetGame is the build an explicit request of the game installs.
func (e *Engine) targetGame(ctx context.Context, ws *workspace, g *gameRequest) (string, error) {
	if e.opts.Game == nil {
		return "", &Error{Msg: fmt.Sprintf("Cannot install '%s': %s sets up no game.", g.arg, host.AppName()),
			Code: lip.CodeGameVersionUnsupported}
	}
	var ranges []string
	if g.version != "" {
		ranges = append(ranges, gameRange(g.version))
	}
	return e.newestBuild(ctx, ws, ranges, g.hint)
}

// setGame makes build the game the resolver satisfies the dependencies on
// the game with.
func (ws *workspace) setGame(build string) {
	ws.env.GameVersion = build
	ws.resolver.env.GameVersion = build
}

// planGame is the change of the game that an operation makes: for an
// explicit request of the game, the build it asked for (ws.gameTarget) or
// its uninstall; for an install or update of a workspace without a game,
// the newest build that satisfies every dependency on it of the entries of
// the packages planned; nil when the game stays as it is.
func (e *Engine) planGame(ctx context.Context, ws *workspace, op operation, entries []*pkgmodel.Entry) (
	*gameChange, error) {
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
				return nil, &Error{Msg: fmt.Sprintf("The packages ask for both the \"%s\" and the \"%s\" build"+
					" of %s.", hint, d.hint, gameName), Code: lip.CodeUnresolved}
			}
			if hint == "" {
				hint = d.hint
			}
		}
	}
	if ws.game != nil {
		// The packages that stay must run on the game asked for.
		for _, rng := range ranges {
			if !pkgmodel.ClientGameSatisfies(ws.gameTarget, rng, semverContains) {
				return nil, &Error{Msg: fmt.Sprintf("Cannot install %s %s: a package of the workspace needs %s %s."+
					" Update or uninstall it first.", gameName, ws.gameTarget, gameName, rng), Code: CodeVersionNotFound}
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

// gameIs reports whether the installed game is the build target: by build,
// or by version when the host knows no build.
func gameIs(installed *host.GameVersion, target string) bool {
	if installed == nil {
		return false
	}
	if b := strings.TrimSpace(installed.Build); b != "" {
		return b == target
	}
	return strings.TrimSpace(installed.Version) == gameVersionOf(target).Version
}

// plannedEntries are the entries of the packages that an operation leaves
// installed: those it installs and those it keeps.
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
			if entry, err := lockedEntry(&ws.lock.Packages[i], ws.env); err == nil {
				entries = append(entries, entry)
			}
		}
	}
	return entries
}

// requestGame takes the request of the game out of the requests of an
// operation and records it on the workspace; for an install or update, the
// build it installs then satisfies the dependencies on the game while
// solving.
func (e *Engine) requestGame(ctx context.Context, ws *workspace, op operation, requests []request) ([]request, error) {
	requests, game, err := splitGameRequests(requests, ws.env.Side)
	if err != nil || game == nil {
		return requests, err
	}
	ws.game = game
	if op.uninstall {
		return nil, &Error{Msg: fmt.Sprintf("Cannot uninstall '%s': %s never removes the game of a workspace;"+
			" uninstalling packages leaves it as it is.", game.arg, host.AppName()), Code: lip.CodeInvalidArgument}
	}
	if ws.gameTarget, err = e.targetGame(ctx, ws, game); err != nil {
		return nil, err
	}
	ws.setGame(ws.gameTarget)
	return requests, nil
}

// describe is how messages name a change of the game.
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

// confirmGame asks the host whether to install the game of a change
// (Options.Confirmer; nil is host.Unattended, which declines). Declined, the operation fails with
// CodeGameVersionUnsupported before it changes anything.
func (e *Engine) confirmGame(ctx context.Context, ws *workspace, g *gameChange) error {
	confirmer := e.opts.Confirmer
	if confirmer == nil {
		confirmer = host.Unattended
	}
	yes, err := confirmer.ConfirmGame(ctx, ws.installedGameVersion, gameVersionOf(g.Version))
	if err != nil {
		if ctxErr := ctx.Err(); ctxErr != nil {
			return ctxErr
		}
		return &Error{Msg: fmt.Sprintf("Could not ask whether to install %s.", g.describe()), Err: err}
	}
	if !yes {
		return &Error{Msg: fmt.Sprintf("The operation needs %s, which was not installed: it was declined.",
			g.describe()), Code: CodeGameVersionUnsupported}
	}
	return nil
}

// applyGame installs the game of a change through the host, then writes the
// state file with the new game and the packages as before
// (prot/lip-workspace.7.scd, "The game").
func (e *Engine) applyGame(ctx context.Context, ws *workspace, g *gameChange) error {
	e.info("Installing " + g.describe())
	progress := func(p report.Progress) { e.rep.Progress(p) }
	if err := e.opts.Game.Install(ctx, e.Dir, g.Version, g.BuildHint, progress); err != nil {
		if ctxErr := ctx.Err(); ctxErr != nil {
			return ctxErr
		}
		return &Error{Msg: fmt.Sprintf("Could not install %s.", g.describe()), Err: err}
	}
	ws.lock.Game = &pkgmodel.LockedGame{Build: g.Version, BuildHint: g.BuildHint}
	return pkgfile.SaveWorkspace(ws.root, lockWith(ws, ws.lock.Packages))
}
