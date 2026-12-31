package engine

import (
	"context"
	"encoding/json"
	"fmt"
	"slices"
	"strings"

	lip "github.com/LiteLDev/lip/sdk/go"
	"github.com/LiteLDev/lip/sdk/go/internal/depkind"
	"github.com/LiteLDev/lip/sdk/go/internal/graph"
	"github.com/LiteLDev/lip/sdk/go/internal/install"
	"github.com/LiteLDev/lip/sdk/go/internal/pkgmodel"
	"github.com/LiteLDev/lip/sdk/go/internal/ref"
	"github.com/LiteLDev/lip/sdk/go/internal/semver"
	"github.com/LiteLDev/lip/sdk/go/versions"
)

const loaderSourceID = "github.com/LiteLDev/LeviLamina"

const loaderCatalog = "mods/" + loaderSourceID + "/index.json"

// readLoaderAhead reads what choosing the loader needs while the builds of
// the game are read.
func (e *Engine) readLoaderAhead(ws *workspace, wantGame string, hasLoader bool, loaderVer string) {
	if !hasLoader {
		return
	}
	r := ws.resolver
	if loaderVer != "" {
		if reqs, err := e.parseRequests([]string{loaderSourceID + "@" + loaderVer}); err == nil && r.mayReadAhead(reqs[0].source) {
			src := reqs[0].source
			r.background(func(ctx context.Context) {
				if src.GitRef == nil || r.provider.IsProvided(src.Target) {
					return
				}
				commit, err := r.commits.doCtx(ctx, ref.Fold(src.Target)+"@"+src.GitRef.String(), func() (string, error) {
					return r.provider.ResolveGitRef(ctx, src.Target, *src.GitRef)
				})
				if err == nil {
					r.readCommitAhead(ctx, src, commit)
				}
			})
		}
		return
	}
	r.background(func(ctx context.Context) { _, _ = e.levimc.get(ctx, loaderCatalog) })
	if wantGame == "" && r.mayReadAhead(ref.Ref{Kind: ref.KindSpec, Target: loaderSourceID}) {
		r.background(func(ctx context.Context) { _, _ = ws.provider.ListVersions(ctx, loaderSourceID, "") })
	}
}

// readCommitAhead reads the archive and package file of a version ref.
func (r *resolver) readCommitAhead(ctx context.Context, src ref.Ref, commit string) {
	if src.GitRef.Kind != ref.GitRefVersion {
		return
	}
	if v, err := semver.ParseStrict(src.GitRef.Name); err == nil &&
		r.installedFor(src, v, commit, src.Target+"@"+src.GitRef.String()) != nil {
		return
	}
	a, err := r.archives.doCtx(ctx, src.Target+"@"+src.GitRef.String()+" "+commit, func() (*archiveHandle, error) {
		h, err := r.provider.OpenCommit(quiet(ctx), src.Target, commit)
		if err != nil {
			return nil, err
		}
		named := *h
		named.Key = src.Target + "@" + src.GitRef.String()
		return &named, nil
	})
	if err == nil {
		_, _ = r.documents.doCtx(ctx, a.Key, func() (*packageDocument, error) { return readArchive(a) })
	}
}

// readSetupAhead reads the loader, the kept packages and the extra requests
// of a setup in parallel.
func (e *Engine) readSetupAhead(ws *workspace, req SetupRequest, hasLoader bool, chosenLoader string) func() {
	var sources []ref.Ref
	if hasLoader {
		if reqs, err := e.parseRequests([]string{loaderSourceID + "@" + chosenLoader}); err == nil {
			sources = append(sources, reqs[0].source)
		}
	}
	for i := range ws.lock.Packages {
		p := &ws.lock.Packages[i]
		if !p.Explicit || isLoaderID(install.LockedIdentity(p)) {
			continue
		}
		if src, err := parseRecordedSource(p); err == nil && src.Kind == ref.KindSpec {
			sources = append(sources, src)
		}
	}
	if reqs, err := e.parseRequests(req.ExtraRequests); err == nil {
		for _, r := range reqs {
			sources = append(sources, r.source)
		}
	}
	return ws.resolver.readAhead(sources)
}

// SetupRequest requests a single-transaction atomic workspace setup
// (protocol/lip-setup.1.scd; protocol/lip-sdk.3.scd, "Workspace setup"): Build is "",
// "windows" or "linux".
type SetupRequest struct {
	Game          *string  `json:"game,omitempty"`
	Build         string   `json:"build"`
	Loader        bool     `json:"loader"`
	LoaderVersion *string  `json:"loaderVersion,omitempty"`
	ExtraRequests []string `json:"extraRequests"`
}

// SetupPlan is returned by Engine.PlanSetup (protocol/lip-sdk.3.scd, "Workspace
// setup"): Packages are the planned changes and LeftOut are identities of
// incompatible explicitly-installed kept packages that would be uninstalled.
type SetupPlan struct {
	Packages []PlannedPackage `json:"packages"`
	LeftOut  []string         `json:"leftOut"`
}

// PlanSetup computes the single-transaction atomic setup plan without
// modifying the workspace and without calling Confirmer (protocol/lip-setup.1.scd;
// protocol/lip-sdk.3.scd, "Workspace setup").
func (e *Engine) PlanSetup(ctx context.Context, request SetupRequest) (*SetupPlan, error) {
	var planned []PlannedPackage
	gotPlan := false
	op := operation{
		dryRun: true,
		onPlan: func(ws *workspace, cs changeSet, final *pkgmodel.LockFile) {
			gotPlan = true
			planned = plannedPackages(ws, cs, final)
		},
	}
	var leftOut []string
	err := e.configured(ctx, op, func(e *Engine, op operation) (err error) {
		leftOut, err = e.setupOp(ctx, request, op)
		return err
	})
	if err != nil {
		return nil, toLipError(err)
	}
	if !gotPlan {
		return nil, &lip.Error{Code: lip.CodeOperationFailed, Message: "internal error: setup dry run planned nothing"}
	}
	if planned == nil {
		planned = []PlannedPackage{}
	}
	if leftOut == nil {
		leftOut = []string{}
	}
	return &SetupPlan{Packages: planned, LeftOut: leftOut}, nil
}

// Setup carries out a single-transaction atomic workspace setup
// (protocol/lip-setup.1.scd; protocol/lip-sdk.3.scd, "Workspace setup"). Host confirms
// SetupPlan.LeftOut from PlanSetup before calling; Confirmer.ConfirmGame is
// asked before installing or changing the game.
func (e *Engine) Setup(ctx context.Context, request SetupRequest, options OperationOptions) error {
	op := operation{
		dryRun:         options.DryRun,
		ignoreScripts:  options.IgnoreScripts,
		noDependencies: options.NoDependencies,
	}
	return toLipError(e.configured(ctx, op, func(e *Engine, op operation) error {
		_, err := e.setupOp(ctx, request, op)
		return err
	}))
}

func isLoaderID(id string) bool {
	base, _, _ := strings.Cut(strings.TrimSpace(id), "#")
	return strings.EqualFold(base, loaderSourceID)
}

func normalizeSetupBuild(build, side string) (string, error) {
	b := strings.TrimSpace(build)
	if side == pkgmodel.SideServer {
		if b == "" {
			return "windows", nil
		}
		if b == "windows" || b == "linux" {
			return b, nil
		}
		return "", &engineError{
			Msg:  fmt.Sprintf("The build \"%s\" is neither \"windows\" nor \"linux\".", build),
			Code: lip.CodeInvalidArgument,
		}
	}
	if b != "" {
		return "", &engineError{
			Msg:  fmt.Sprintf("A client workspace has no server build \"%s\".", build),
			Code: lip.CodeInvalidArgument,
		}
	}
	return "", nil
}

func (e *Engine) setupOp(ctx context.Context, req SetupRequest, op operation) ([]string, error) {
	if ctx != nil {
		if err := ctx.Err(); err != nil {
			return nil, err
		}
	}
	var leftOut []string
	err := e.run(ctx, op, true, func(e *Engine, ctx context.Context, op operation) error {
		var err error
		leftOut, err = e.setupLocked(ctx, req, op)
		return err
	})
	return leftOut, err
}

func (e *Engine) setupLocked(ctx context.Context, req SetupRequest, op operation) ([]string, error) {

	ws, err := e.openWorkspace(ctx)
	if err != nil {
		return nil, err
	}

	build, err := normalizeSetupBuild(req.Build, ws.env.Side)
	if err != nil {
		return nil, err
	}
	loaderVer := ""
	if req.LoaderVersion != nil {
		loaderVer = strings.TrimSpace(*req.LoaderVersion)
	}
	hasLoader := req.Loader || loaderVer != ""
	if build == "linux" && hasLoader {
		return nil, &engineError{
			Msg:  "LeviLamina is not available for the \"linux\" build of the server.",
			Code: lip.CodeInvalidArgument,
		}
	}
	wantGame := ""
	if req.Game != nil {
		wantGame = strings.TrimSpace(*req.Game)
	}

	e.readLoaderAhead(ws, wantGame, hasLoader, loaderVer)
	targetBuild, chosenLoader, err := e.chooseSetupTargets(ctx, ws, build, wantGame, hasLoader, loaderVer)
	if err != nil {
		return nil, err
	}

	// Determine whether the workspace keeps its installed game or installs a new one.
	var gc *gameChange
	activeGame := targetBuild
	if ws.installedGameVersion != nil && sameSetupGame(ws.installedGameVersion, targetBuild, wantGame, build, ws.env.Side) {
		activeGame = ws.installedGame
	} else {
		if e.opts.Game == nil {
			return nil, &engineError{
				Msg:  fmt.Sprintf("Cannot set up %s %s: %s sets up no game.", gameName, targetBuild, e.appName()),
				Code: lip.CodeGameVersionUnsupported,
			}
		}
		gc = &gameChange{Version: targetBuild, BuildHint: build, Installed: ws.installedGame}
	}
	ws.setGame(activeGame)

	defer e.readSetupAhead(ws, req, hasLoader, chosenLoader)()

	// Build base requests: loader (if any) + extra requests.
	var loaderReq *request
	if hasLoader {
		arg := loaderSourceID + "@" + chosenLoader
		parsed, err := e.parseRequests([]string{arg})
		if err != nil {
			return nil, err
		}
		// Verify first candidate of loader request exists and fits targetBuild.
		cand, err := e.firstCandidate(ctx, ws, parsed[0])
		if err != nil {
			return nil, &engineError{
				Msg:  fmt.Sprintf("Loader %s does not fit %s %s.", arg, gameName, activeGame),
				Err:  err,
				Code: lip.CodeLLVersionUnsupported,
			}
		}
		if !candidateFitsGame(cand, activeGame) {
			return nil, &engineError{
				Msg:  fmt.Sprintf("Loader %s does not fit %s %s.", arg, gameName, activeGame),
				Code: lip.CodeLLVersionUnsupported,
			}
		}
		loaderReq = &parsed[0]
	}

	extraReqs, err := e.parseRequests(req.ExtraRequests)
	if err != nil {
		return nil, err
	}
	// Extra requests cannot request the game (SetupRequest.Game handles that).
	if extraReqs, extraGame, err := splitGameRequests(extraReqs, ws.env.Side); err != nil {
		return nil, err
	} else if extraGame != nil {
		return nil, &engineError{
			Msg:  fmt.Sprintf("Extra request '%s' names the game; pass SetupRequest.Game instead.", extraGame.arg),
			Code: lip.CodeInvalidArgument,
		}
	} else {
		_ = extraReqs
	}

	extraTargets := map[string]bool{}
	for _, r := range extraReqs {
		if r.source.Kind == ref.KindSpec {
			extraTargets[ref.Fold(ref.Identity(r.source.Target, r.source.Variant))] = true
		}
	}

	// Build preferred candidates from currently installed packages so kept packages
	// keep their versions when they still satisfy the setup constraints.
	var preferred []graph.Candidate
	for i := range ws.lock.Packages {
		p := &ws.lock.Packages[i]
		if !hasLoader && isLoaderID(install.LockedIdentity(p)) {
			continue
		}
		if c, err := e.pinnedCandidate(ctx, ws, p); err == nil && !ws.unfitForChosenGame(c) {
			preferred = append(preferred, c)
		}
	}

	// The explicitly-installed packages to keep (excluding the loader).
	var keptReqs []request
	var leftOut []string
	for i := range ws.lock.Packages {
		p := &ws.lock.Packages[i]
		if !p.Explicit {
			continue
		}
		ident := install.LockedIdentity(p)
		if isLoaderID(ident) {
			continue
		}
		if extraTargets[ref.Fold(ident)] {
			continue
		}
		src, err := parseRecordedSource(p)
		if err != nil {
			return nil, err
		}
		keptReqs = append(keptReqs, request{arg: ident, source: src})
	}

	// Solve the combined setup set: loader + kept packages + extraRequests.
	solveWith := func(kept []request, extra []request) (*plan, error) {
		var all []request
		if loaderReq != nil {
			all = append(all, *loaderReq)
		}
		all = append(all, kept...)
		all = append(all, extra...)
		return e.solveSetupSet(ctx, ws, all, preferred, hasLoader)
	}
	finalPlan, err := solveWith(keptReqs, extraReqs)
	if err != nil && len(keptReqs) > 0 {
		if ctxErr := ctx.Err(); ctxErr != nil {
			return nil, ctxErr
		}
		// Leave out each kept package that cannot be kept on its own.
		var fitting []request
		for _, keptReq := range keptReqs {
			testPlan, err := solveWith([]request{keptReq}, nil)
			if err != nil || testPlan == nil {
				leftOut = append(leftOut, keptReq.arg)
				continue
			}
			fitting = append(fitting, keptReq)
		}
		if len(leftOut) > 0 {
			finalPlan, err = solveWith(fitting, extraReqs)
		}
	}
	if err != nil {
		return leftOut, err
	}

	// Ensure the loader records the source of the loader request.
	if loaderReq != nil {
		for i, m := range finalPlan.members {
			if isLoaderID(m.Identity()) {
				finalPlan.members[i] = m.withSource(ws.resolver, loaderReq.source)
			}
		}
	}

	cs := e.changes(ws, op, finalPlan)
	cs.game = gc
	if err := e.execute(ctx, ws, op, cs); err != nil {
		return leftOut, err
	}
	return leftOut, nil
}

func (e *Engine) solveSetupSet(ctx context.Context, ws *workspace, requests []request, preferred []graph.Candidate, allowLoader bool) (*plan, error) {
	if len(requests) == 0 {
		return &plan{
			members:     []*candidate{},
			explicit:    map[string]bool{},
			overridable: map[string]map[string]bool{},
		}, nil
	}
	greqs := make([]graph.Request, len(requests))
	for i, r := range requests {
		greqs[i] = graph.Request{Source: ws.resolver.graphRef(r.source)}
	}
	solution, err := e.solve(ctx, ws, greqs, nil, preferred)
	if err != nil {
		return nil, err
	}

	needed := map[int]bool{}
	var pending []int
	for _, i := range solution.RequestSatisfiers {
		if i >= 0 {
			pending = append(pending, i)
		}
	}
	for len(pending) > 0 {
		index := pending[len(pending)-1]
		pending = pending[:len(pending)-1]
		if !needed[index] {
			needed[index] = true
			pending = append(pending, solution.Dependencies[index]...)
		}
	}

	explicit := map[string]bool{}
	for _, i := range solution.RequestSatisfiers {
		if i >= 0 {
			explicit[ref.Fold(solution.Order[i].Identity())] = true
		}
	}

	p := &plan{
		explicit:    explicit,
		overridable: overridableOwners(solution.Order, solution.Dependencies, needed),
	}
	for i, c := range solution.Order {
		if !needed[i] {
			continue
		}
		cand := c.(*candidate)
		if !allowLoader && isLoaderID(cand.Identity()) {
			return nil, &engineError{
				Msg:  fmt.Sprintf("Package '%s' requires %s, which cannot be installed when setup has no loader.", cand.Identity(), loaderSourceID),
				Code: lip.CodeUnresolved,
			}
		}
		p.members = append(p.members, cand)
	}
	return p, nil
}

func sameSetupGame(installed *versions.GameVersion, targetBuild, wantGame, build, side string) bool {
	if installed == nil {
		return false
	}
	instHint := installed.BuildHint
	if side == pkgmodel.SideServer && instHint == "" {
		instHint = "windows"
	}
	if !strings.EqualFold(instHint, build) {
		return false
	}
	instBuild := gameString(installed)
	if instBuild == targetBuild || versions.GamesEqual(instBuild, targetBuild) {
		return true
	}
	if wantGame != "" {
		g, ok := versions.ParseGame(instBuild)
		if !ok {
			g = *installed
		}
		if g.Release == wantGame || (g.Patch != nil && *g.Patch == wantGame) {
			return true
		}
	}
	return false
}

func candidateFitsGame(c *candidate, build string) bool {
	if c == nil || c.entry == nil {
		return false
	}
	deps := gameDeps(c.entry)
	if len(deps) == 0 {
		return false
	}
	for _, d := range deps {
		if !pkgmodel.ClientGameSatisfies(build, d.rng, semverContains) {
			return false
		}
	}
	return true
}

func (e *Engine) chooseSetupTargets(ctx context.Context, ws *workspace, build, wantGame string, hasLoader bool, loaderVer string) (targetBuild, chosenLoader string, err error) {
	rawBuilds, err := e.levimc.gameBuilds(ctx, ws.env.Side, ws.env.Platform, build)
	if err != nil {
		return "", "", err
	}
	parsedBuilds := parseSortedGameBuilds(rawBuilds)
	if len(parsedBuilds) == 0 {
		return "", "", &engineError{
			Msg:  fmt.Sprintf("No builds of %s are available for (%s, %s).", gameName, ws.env.Side, ws.env.Platform),
			Code: lip.CodeVersionNotFound,
		}
	}

	// Case A: wantGame is specified
	if wantGame != "" {
		found := ""
		for _, gb := range parsedBuilds {
			if gb.build == wantGame || versions.GamesEqual(gb.build, wantGame) ||
				gb.release.String() == wantGame || (gb.hasPatch && gb.patch.String() == wantGame) {
				found = gb.build
				break
			}
		}
		if found == "" {
			return "", "", &engineError{
				Msg:  fmt.Sprintf("Game version '%s' is not a build of %s for (%s, %s).", wantGame, gameName, ws.env.Side, ws.env.Platform),
				Code: lip.CodeVersionNotFound,
			}
		}
		if !hasLoader {
			return found, "", nil
		}
		if loaderVer != "" {
			return found, loaderVer, nil
		}
		// Pick loader from LeviLamina's catalogue file for `found`.
		lv, err := e.pickLoaderForGame(ctx, ws.env.Side, found, build)
		if err != nil {
			return "", "", err
		}
		return found, lv, nil
	}

	// Case B: wantGame is omitted
	if !hasLoader {
		// First non-prerelease build of B (newest release build).
		for _, gb := range parsedBuilds {
			if !gb.release.IsPrerelease() {
				return gb.build, "", nil
			}
		}
		return parsedBuilds[0].build, "", nil
	}

	if loaderVer != "" {
		// Resolve first candidate of LeviLamina@loaderVer ignoring current game.
		savedGame := ws.env.GameVersion
		ws.setGame("")
		reqs, err := e.parseRequests([]string{loaderSourceID + "@" + loaderVer})
		if err != nil {
			ws.setGame(savedGame)
			return "", "", err
		}
		cand, err := e.firstCandidate(ctx, ws, reqs[0])
		ws.setGame(savedGame)
		if err != nil {
			return "", "", &engineError{
				Msg:  fmt.Sprintf("Loader version '%s' of %s was not found.", loaderVer, loaderSourceID),
				Err:  err,
				Code: lip.CodeLLVersionUnsupported,
			}
		}
		deps := gameDeps(cand.entry)
		if len(deps) == 0 {
			return "", "", &engineError{
				Msg:  fmt.Sprintf("Loader version '%s' of %s declares no game dependency.", loaderVer, loaderSourceID),
				Code: lip.CodeLLVersionUnsupported,
			}
		}
		for _, gb := range parsedBuilds {
			fits := true
			for _, d := range deps {
				if !pkgmodel.ClientGameSatisfies(gb.build, d.rng, semverContains) {
					fits = false
					break
				}
			}
			if fits {
				return gb.build, loaderVer, nil
			}
		}
		return "", "", &engineError{
			Msg:  fmt.Sprintf("No build of %s satisfies loader %s@%s.", gameName, loaderSourceID, loaderVer),
			Code: lip.CodeGameVersionUnsupported,
		}
	}

	// Both game and loaderVersion omitted, with loader=true:
	// First pair (V, G) where V is in LeviLamina's catalogue file AND is a version tag
	// of LeviLamina's repository (non-prereleases first, in file order), and G is
	// the newest build of B that V is for.
	detailVers, err := e.fetchLeviLaminaCatalogVersions(ctx)
	if err != nil {
		return "", "", err
	}
	repoTags, err := ws.provider.ListVersions(ctx, loaderSourceID, "")
	if err != nil {
		return "", "", &engineError{
			Msg:  fmt.Sprintf("Could not list version tags of %s.", loaderSourceID),
			Err:  err,
			Code: lip.CodeDownloadFailed,
		}
	}
	tagSet := map[string]bool{}
	for _, t := range repoTags {
		tagSet[t.Version.String()] = true
	}
	orderedVers := sortStableFirstFileOrder(detailVers)
	for _, dv := range orderedVers {
		if !tagSet[dv.Version] {
			continue
		}
		for _, gb := range parsedBuilds {
			if loaderCatalogVersionFits(dv, ws.env.Side, gb.build, build) {
				return gb.build, dv.Version, nil
			}
		}
	}
	return "", "", &engineError{
		Msg:  fmt.Sprintf("No compatible pair of %s and %s was found.", gameName, loaderSourceID),
		Code: lip.CodeLLNoCompatibleVersion,
	}
}

func parseSortedGameBuilds(builds []string) []gameBuild {
	var out []gameBuild
	for _, b := range builds {
		release, patch, ok := pkgmodel.ClientGameVersions(b)
		if !ok {
			continue
		}
		g := gameBuild{build: b}
		var err error
		if g.release, err = semver.ParseStrict(release); err != nil {
			continue
		}
		if patch != "" {
			if g.patch, err = semver.ParseStrict(patch); err != nil {
				continue
			}
			g.hasPatch = true
		}
		out = append(out, g)
	}
	slices.SortStableFunc(out, func(a, b gameBuild) int {
		if c := b.release.Compare(a.release); c != 0 {
			return c
		}
		return comparePatch(b, a)
	})
	return out
}

type loaderCatalogEntry struct {
	Side     string            `json:"side"`
	Platform string            `json:"platform"`
	Deps     map[string]string `json:"deps"`
}

type loaderCatalogGames struct {
	Server []string `json:"server,omitempty"`
	Client []string `json:"client,omitempty"`
}

type loaderCatalogVersion struct {
	Version      string                          `json:"version"`
	Format       *int                            `json:"format"`
	Variants     map[string][]loaderCatalogEntry `json:"variants"`
	Games        *loaderCatalogGames             `json:"games"`
	ClientBuilds []string
}

func (e *Engine) fetchLeviLaminaCatalogVersions(ctx context.Context) ([]loaderCatalogVersion, error) {
	body, err := e.levimc.get(ctx, loaderCatalog)
	if err != nil {
		return nil, &engineError{
			Msg:  "Could not read LeviLamina's catalogue file.",
			Err:  err,
			Code: lip.CodeFetchLLDB,
		}
	}
	var raw struct {
		Versions []struct {
			Version  string                          `json:"version"`
			Format   *int                            `json:"format"`
			Variants map[string][]loaderCatalogEntry `json:"variants"`
			Games    *loaderCatalogGames             `json:"games"`
			Builds   *struct {
				Client []string `json:"client"`
			} `json:"builds"`
		} `json:"versions"`
	}
	if err := json.Unmarshal(body, &raw); err != nil {
		return nil, &engineError{
			Msg:  "LeviLamina's catalogue file could not be parsed.",
			Err:  err,
			Code: lip.CodeFetchLLDB,
		}
	}
	out := make([]loaderCatalogVersion, 0, len(raw.Versions))
	for _, v := range raw.Versions {
		if v.Version == "" {
			continue
		}
		dv := loaderCatalogVersion{
			Version:  v.Version,
			Format:   v.Format,
			Variants: v.Variants,
			Games:    v.Games,
		}
		if v.Builds != nil {
			dv.ClientBuilds = v.Builds.Client
		}
		out = append(out, dv)
	}
	return out, nil
}

func sortStableFirstFileOrder(vers []loaderCatalogVersion) []loaderCatalogVersion {
	var stable, pre []loaderCatalogVersion
	for _, v := range vers {
		if strings.Contains(v.Version, "-") {
			pre = append(pre, v)
		} else {
			stable = append(stable, v)
		}
	}
	return append(stable, pre...)
}

func loaderCatalogVersionFits(dv loaderCatalogVersion, side, build, hint string) bool {
	if side == pkgmodel.SideClient {
		for _, cb := range dv.ClientBuilds {
			if versions.GamesEqual(cb, build) {
				return true
			}
		}
		return false
	}
	gv := gameOfBuild(build, hint)
	hasServerGames := dv.Games != nil && dv.Games.Server != nil
	if hasServerGames {
		rel := gv.Release
		if rel == "" {
			return false
		}
		found := false
		for _, g := range dv.Games.Server {
			gr := g
			if parsed, ok := versions.ParseGame(g); ok {
				gr = parsed.Release
			}
			if versions.GamesEqual(gr, rel) || strings.EqualFold(gr, rel) {
				found = true
				break
			}
		}
		if !found {
			return false
		}
	}
	if dv.Variants == nil {
		return true
	}
	entries := dv.Variants[""]
	for _, e := range entries {
		if e.Side != pkgmodel.SideServer || (e.Platform != "" && !strings.EqualFold(e.Platform, "win-x64")) {
			continue
		}
		ok := true
		for k, rng := range e.Deps {
			ck := depkind.ClassifyDependency(k)
			if ck.Kind != depkind.KindVirtual || hasServerGames {
				continue
			}
			if _, err := semver.ParseRange(rng); err != nil {
				continue
			}
			if !versions.GameSatisfies(gv, rng) {
				ok = false
				break
			}
		}
		if ok {
			return true
		}
	}
	return false
}

func (e *Engine) pickLoaderForGame(ctx context.Context, side, build, hint string) (string, error) {
	vers, err := e.fetchLeviLaminaCatalogVersions(ctx)
	if err != nil {
		return "", err
	}
	for _, dv := range sortStableFirstFileOrder(vers) {
		if loaderCatalogVersionFits(dv, side, build, hint) {
			return dv.Version, nil
		}
	}
	return "", &engineError{
		Msg:  fmt.Sprintf("No version of %s is compatible with %s %s.", loaderSourceID, gameName, build),
		Code: lip.CodeLLNoCompatibleVersion,
	}
}
