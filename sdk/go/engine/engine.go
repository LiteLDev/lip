package engine

import (
	"context"
	"crypto/rand"
	"encoding/hex"
	"errors"
	"fmt"
	"net/http"
	"os"
	"path/filepath"
	"slices"
	"strings"
	"sync"
	"unicode/utf16"

	lip "github.com/LiteLDev/lip/sdk/go"
	"github.com/LiteLDev/lip/sdk/go/archive"
	"github.com/LiteLDev/lip/sdk/go/compat"
	"github.com/LiteLDev/lip/sdk/go/dirs"
	"github.com/LiteLDev/lip/sdk/go/fetch"
	"github.com/LiteLDev/lip/sdk/go/gitproto"
	"github.com/LiteLDev/lip/sdk/go/graph"
	"github.com/LiteLDev/lip/sdk/go/host"
	"github.com/LiteLDev/lip/sdk/go/httpclient"
	"github.com/LiteLDev/lip/sdk/go/install"
	"github.com/LiteLDev/lip/sdk/go/pkgfile"
	"github.com/LiteLDev/lip/sdk/go/pkgmodel"
	"github.com/LiteLDev/lip/sdk/go/ref"
	"github.com/LiteLDev/lip/sdk/go/report"
	"github.com/LiteLDev/lip/sdk/go/semver"
	"github.com/LiteLDev/lip/sdk/go/txn"
)

// Options configure an Engine.
type Options struct {
	// GithubProxy is the github_proxy setting (prot/config.toml.5.scd);
	// "" means none. The caller resolves the configuration and any override.
	GithubProxy string
	// HTTPClient carries git requests and downloads; nil is the default
	// client with httpclient.CheckRedirect.
	HTTPClient *http.Client
	// Side is the side of the workspace; "" is "client", the side of the
	// launchers' instances (prot/lip-workspace.7.scd, "Workspaces of the
	// client").
	Side string
	// Platform overrides the platform (a .NET runtime identifier) of the
	// environment (the --platform option); "" is the platform the state file
	// records, else host.Platform().
	Platform string
	// LegacyRoleVariants turns on the role variants of client workspaces
	// for tooth.json dependencies on "X#client" (prot/lip-workspace.7.scd,
	// "Role variants"; client workspaces only; see
	// compat_legacy_variants.go). Off by default: every dependency is read as
	// it is written.
	LegacyRoleVariants bool
	// BedrockLayout is where the assets of the types "mcpack", "mcaddon" and
	// "mcworld" go and which worlds activating packs changes; nil is the
	// server layout (install.ServerLayout). An application that manages
	// client workspaces sets its client layout.
	BedrockLayout *install.BedrockLayout
	// CurseForgeAPIKey is the application's key of the CurseForge API, sent
	// as the header x-api-key, for the packages of curseforge.com/<project>
	// (curseforge.go); "" means they cannot be read.
	CurseForgeAPIKey string
	// Game sets up the game of the workspace, which satisfies the virtual
	// dependencies on github.com/LiteLDev/minecraft and on its legacy alias
	// github.com/LiteLDev/bds (game.go). nil: the game of the workspace is
	// unknown, so it satisfies every such dependency, and the game cannot
	// be installed. The SDK never removes the game.
	Game host.GameProvider
	// Runner runs the hook commands of packages with the host's shell; nil
	// fails every hook command that would run.
	Runner host.CommandRunner
	// Confirmer asks the user, once for all of them, whether to run the
	// hook commands of the packages that need a confirmation (lip's
	// prot/lip-workspace.7.scd, "Confirming hook commands"; false skips
	// them and the operation goes on), and whether to install or upgrade the
	// game (false fails the operation). nil is host.Unattended: hook
	// commands run, and no game is installed. It is never called in a dry
	// run, nor about hooks when the operation runs none (ignoreScripts).
	Confirmer host.Confirmer
}

// HookConfirmation is a package whose hook commands need a confirmation
// (host.HookConfirmation).
type HookConfirmation = host.HookConfirmation

// InstalledPackage is a package of the state file (prot/lip-sdk.3.scd,
// "engine", Engine.packages).
type InstalledPackage struct {
	// Identity is the package id, then '#' and the variant when not "".
	Identity string `json:"identity"`
	ID       string `json:"id"`
	Variant  string `json:"variant"`
	Version  string `json:"version"`
	// Name is the name its package file gives it (info.name); "" for none.
	Name string `json:"name"`
	// Description, Logo and Tags are the info.description, info.logo (an
	// https URL) and info.tags of its package file; empty for none.
	Description string   `json:"description"`
	Logo        string   `json:"logo"`
	Tags        []string `json:"tags"`
	// Explicit is whether a request named it (as opposed to a dependency).
	Explicit bool `json:"explicit"`
	// Ref is the source it was installed from: the source of the request or
	// the key of the dependency it was resolved for.
	Ref string `json:"ref"`
	// Files are the workspace-relative paths the state file records as the
	// package's, e.g. "mods/foo/foo.dll". Empty when it records none (a
	// workspace derived from tooth_lock.json without files).
	Files []string `json:"files"`
	// FromToothJSON is whether its package file was read from a tooth.json,
	// as the state file records it (prot/state.json.5.scd, "The origin of a
	// package file"); false when it records nothing.
	FromToothJSON bool `json:"fromToothJson"`
}

// InstalledList is what List gives (prot/lip-list.1.scd): the explicitly
// and the implicitly installed packages, as "<identity>@<version>".
type InstalledList struct {
	Explicit []string `json:"explicit"`
	Implicit []string `json:"implicit"`
}

// Engine is the package service for one workspace: install, update, uninstall
// and list (prot/lip-workspace.7.scd, prot/lip-install.1.scd,
// prot/lip-update.1.scd, prot/lip-uninstall.1.scd, prot/lip-list.1.scd).
type Engine struct {
	// Dir is the absolute workspace root.
	Dir string

	opts   Options
	side   string
	rep    host.Reporter
	client *http.Client
	cache  *fetch.HTTPCache
	git    gitRemote
	inst   *install.Installer
	// newID returns the id of a new progress bar.
	newID func() string
	// levimc reads levimc.org (levimc.go); readCurseForge reads the
	// CurseForge API with the application's key, nil without one.
	levimc         *levimcClient
	readCurseForge CurseForgeReader
}

// New returns an engine for the workspace dir with Options, which also take
// an HTTP client and the CurseForge API key; Open is New with the options
// of prot/lip-sdk.3.scd.
func New(dir string, opts Options, r host.Reporter) *Engine {
	abs, err := filepath.Abs(dir)
	if err != nil {
		abs = dir
	}
	rep := orNop(r)
	client := httpclient.WithRedirects(opts.HTTPClient)
	side := opts.Side
	if side == "" {
		side = pkgmodel.SideClient
	}
	// The download cache and the directory of fetched git packs: "" when the
	// cache directory is not known, so that what needs it fails
	// (dirs.ErrNoCacheDir) instead of using the system temporary directory.
	cacheDir := dirs.CacheDir()
	e := &Engine{
		Dir:    abs,
		opts:   opts,
		side:   side,
		rep:    rep,
		client: client,
		cache:  fetch.NewHTTPCache(cacheDir, rep),
		inst:   &install.Installer{Reporter: rep, Runner: opts.Runner, Layout: opts.BedrockLayout},
		newID:  newGUID,
		levimc: &levimcClient{client: client},
	}
	if opts.CurseForgeAPIKey != "" {
		e.readCurseForge = curseForgeKeyReader(client, opts.CurseForgeAPIKey)
	}
	e.git = &remoteGit{
		client: &gitproto.RemoteClient{HTTP: client, GithubProxy: opts.GithubProxy, TempDir: cacheDir,
			Objects: gitproto.SharedObjects},
		rep: rep,
		ids: func() string { return e.newID() },
	}
	return e
}

// HTTPClient is the client of the engine's git requests and downloads.
func (e *Engine) HTTPClient() *http.Client { return e.client }

// Close releases the engine. It must not be used afterwards.
func (e *Engine) Close() error { return nil }

// isWindowsPlatform reports whether a platform (a .NET runtime identifier)
// is a Windows one, such as "win-x64".
func isWindowsPlatform(platform string) bool { return strings.HasPrefix(platform, "win") }

// CurrentPlatform is host.Platform(): the platform the host's Environment
// names, a .NET runtime identifier such as "win-x64", else
// host.DefaultPlatform.
func CurrentPlatform() string { return host.Platform() }

// newGUID returns a random version 4 GUID in .NET "D" format.
func newGUID() string {
	var b [16]byte
	_, _ = rand.Read(b[:])
	b[6] = (b[6] & 0x0f) | 0x40
	b[8] = (b[8] & 0x3f) | 0x80
	h := hex.EncodeToString(b[:])
	return h[0:8] + "-" + h[8:12] + "-" + h[12:16] + "-" + h[16:20] + "-" + h[20:32]
}

func (e *Engine) info(msg string)    { e.rep.Info(msg) }
func (e *Engine) warning(msg string) { e.rep.Warning(msg) }

// operation is OperationOptions.
type operation struct {
	dryRun, ignoreScripts, noDependencies bool
	// onPlan receives what a dry run would do (OperationOptions.onPlan).
	onPlan func(ws *workspace, cs changeSet, final *pkgmodel.LockFile)
	// uninstall: the operation is an uninstall.
	uninstall bool
}

// request is a package argument and the request it makes (PackageRequest,
// whose range is always "any version" for a package argument).
type request struct {
	arg    string
	source ref.Ref
}

// workspace is McmodService.Workspace: what an operation works on.
type workspace struct {
	root     string
	lock     *pkgmodel.LockFile
	env      environment
	provider archiveProvider
	resolver *resolver
	// asInstalled maps the candidates the solver sees (AsInstalled).
	asInstalled func(ctx context.Context, c *candidate) (*candidate, error)
	// installedGame is the game the host reports installed, as a build
	// (gameString), "" for none; game is the request of the game of the operation, if
	// any, and gameTarget the build it installs (game.go).
	installedGame        string
	installedGameVersion *host.GameVersion
	game                 *gameRequest
	gameTarget           string
}

// solverResolver is the resolver of the graph solver
// (InstalledPackageResolver): the resolver of the workspace with every
// candidate that is an installed package replaced by that package
// (asInstalled). Diagnostics, with their causes, pass through.
func (ws *workspace) solverResolver() graph.Resolver {
	return &installedPackageResolver{ws: ws}
}

type installedPackageResolver struct{ ws *workspace }

func (r *installedPackageResolver) ResolveLazy(ctx context.Context, source graph.Ref, rng graph.Constraint,
	onDiagnostic func(graph.Diagnostic)) graph.Sequence {
	return &mappedSequence{inner: r.ws.resolver.ResolveLazy(ctx, source, rng, onDiagnostic), ws: r.ws}
}

// BeginSpeculation and Prefetch: reading ahead is the wrapped resolver's
// (speculation.go).
func (r *installedPackageResolver) BeginSpeculation() func() { return r.ws.resolver.BeginSpeculation() }

func (r *installedPackageResolver) Prefetch(source graph.Ref, rng graph.Constraint) {
	r.ws.resolver.Prefetch(source, rng)
}

type mappedSequence struct {
	inner graph.Sequence
	ws    *workspace
}

func (s *mappedSequence) Next(ctx context.Context) (graph.Candidate, bool, error) {
	c, ok, err := s.inner.Next(ctx)
	if err != nil || !ok {
		return c, ok, err
	}
	mapped, err := s.ws.asInstalled(ctx, c.(*candidate))
	if err != nil {
		return nil, false, err
	}
	return mapped, true, nil
}

// newProvider returns the archive provider of one operation.
func (e *Engine) newProvider() archiveProvider {
	p := newProvider(e.git, e.cache, e.opts.GithubProxy, e.client)
	p.readCurseForge = e.readCurseForge
	p.platform = e.opts.Platform
	if p.platform == "" {
		p.platform = host.Platform()
	}
	return p
}

// OperationOptions are the options of an operation (prot/lip-sdk.3.scd,
// "engine"): a dry run (prot/lip.1.scd, "Dry run"); running no hook command
// (prot/lip-workspace.7.scd, "Confirming hook commands"); installing or
// uninstalling the requested packages without their dependencies (Update
// ignores it). Whether an install or an update may install or upgrade the
// game is the answer of Options.Confirmer (host.Confirmer.ConfirmGame).
type OperationOptions struct {
	DryRun         bool `json:"dryRun"`
	IgnoreScripts  bool `json:"ignoreScripts"`
	NoDependencies bool `json:"noDependencies"`

	// onPlan receives what a dry run would do (plan.go, Plan).
	onPlan func(ws *workspace, cs changeSet, final *pkgmodel.LockFile)
}

// Install is McmodService.Install (prot/lip-install.1.scd).
func (e *Engine) Install(ctx context.Context, packages []string, options OperationOptions) error {
	noDependencies := options.NoDependencies
	op := operation{dryRun: options.DryRun, ignoreScripts: options.IgnoreScripts, noDependencies: noDependencies,
		onPlan: options.onPlan}
	release, err := e.beginOperation(op)
	if err != nil {
		return err
	}
	defer release()
	ws, err := e.openWorkspace(ctx)
	if err != nil {
		return err
	}
	requests, err := e.parseRequests(packages)
	if err != nil {
		return err
	}
	if requests, err = e.requestGame(ctx, ws, op, requests); err != nil {
		return err
	}
	if len(requests) == 0 && ws.game != nil {
		return e.execute(ctx, ws, op, changeSet{})
	}

	if noDependencies {
		return e.installWithoutDependencies(ctx, ws, requests, op)
	}

	candidates, err := e.requestedCandidates(ctx, ws, requests, false)
	if err != nil {
		return err
	}
	for i, c := range candidates {
		identity := c.Identity()
		for j := range ws.lock.Packages {
			p := &ws.lock.Packages[j]
			if p.Explicit && ref.NamesEqual(install.LockedIdentity(p), identity) {
				return &Error{Msg: fmt.Sprintf("Cannot install '%s': package '%s' is already explicitly"+
					" installed (version %s). To change its version, update '%s' instead.",
					requests[i].arg, identity, install.LockedVersion(p), requests[i].arg),
					kind: ErrAlreadyExplicitlyInstalled}
			}
		}
	}

	// A requested dependency package keeps its version when it satisfies its
	// request (prot/lip-install.1.scd), recording the source of the request
	// when it is one of the request's candidates; otherwise it is chosen again.
	requested := map[string]*candidate{}
	var unpinned []string
	for i, c := range candidates {
		identity := c.Identity()
		var dependency *pkgmodel.LockedPackage
		for j := range ws.lock.Packages {
			if ref.NamesEqual(install.LockedIdentity(&ws.lock.Packages[j]), identity) {
				dependency = &ws.lock.Packages[j]
				break
			}
		}
		if dependency == nil {
			continue
		}
		installed, err := e.pinnedCandidate(ctx, ws, dependency)
		if err != nil {
			return err
		}
		satisfier, err := graph.RequestCandidate(ctx, ws.solverResolver(),
			graph.Request{Source: ws.resolver.graphRef(requests[i].source)}, installed)
		if err != nil {
			return err
		}
		if satisfier != nil {
			requested[ref.Fold(identity)] = installed.withSource(ws.resolver, satisfier.(*candidate).source)
		} else {
			unpinned = append(unpinned, identity)
		}
	}

	// compat_legacy_variants.go: without it, explicitIdentities(ws.lock) and
	// no replacedRoles.
	replacedRoles := ws.roleRecordsReplacedBy(candidates)
	p, err := e.makePlan(ctx, ws, requests, append(unpinned, replacedRoles...),
		withoutIdentities(explicitIdentities(ws.lock), replacedRoles), requested, false)
	if err != nil {
		return err
	}
	return e.execute(ctx, ws, op, e.changes(ws, op, p))
}

// Uninstall is McmodService.Uninstall (prot/lip-uninstall.1.scd).
func (e *Engine) Uninstall(ctx context.Context, packages []string, options OperationOptions) error {
	op := operation{dryRun: options.DryRun, ignoreScripts: options.IgnoreScripts,
		noDependencies: options.NoDependencies, uninstall: true}
	release, err := e.beginOperation(op)
	if err != nil {
		return err
	}
	defer release()
	ws, err := e.openWorkspace(ctx)
	if err != nil {
		return err
	}
	var gameArgs []request
	var rest []string
	for _, arg := range packages {
		// A state file of an older lip that records bds as a package is read
		// with the game instead (pkgfile, readLegacyServer).
		if isGameKey(arg) {
			source, err := ref.Parse(pkgmodel.ExpandBare(arg), false)
			if err != nil {
				return err
			}
			gameArgs = append(gameArgs, request{arg: arg, source: source})
		} else {
			rest = append(rest, arg)
		}
	}
	if _, err := e.requestGame(ctx, ws, op, gameArgs); err != nil {
		return err
	}
	packages = rest
	if len(packages) == 0 && ws.game != nil {
		return e.execute(ctx, ws, op, changeSet{})
	}

	var targets []int
	for _, arg := range packages {
		matched, err := e.matchInstalled(ws, arg)
		if err != nil {
			return err
		}
		if len(matched) == 0 {
			return &Error{Msg: fmt.Sprintf("Package '%s' is not installed in this workspace, so it cannot be"+
				" uninstalled. List the installed packages to see their identities.", arg), Code: lip.CodeNotInstalled}
		}
		if !op.noDependencies {
			for _, i := range matched {
				if p := &ws.lock.Packages[i]; !p.Explicit {
					return &Error{Msg: fmt.Sprintf("Package '%s' was installed as a dependency of other"+
						" packages, not requested by you, so the package manager uninstalls it by itself once no package"+
						" needs it. To uninstall it anyway, pass --no-dependencies (the packages that need"+
						" it may then stop working).", install.LockedIdentity(p)), Code: lip.CodeNotInstalled}
				}
			}
		}
		for _, i := range matched {
			if !slices.Contains(targets, i) {
				targets = append(targets, i)
			}
		}
	}

	if op.noDependencies {
		e.warning("--no-dependencies is enabled. This operation may result in a broken workspace.")
		var changes []change
		for i := len(ws.lock.Packages) - 1; i >= 0; i-- {
			if slices.Contains(targets, i) {
				changes = append(changes, change{kind: uninstallChange, origin: i})
			}
		}
		// Without a package of a cycle, the others may need another order
		// (prot/lip-workspace.7.scd, "Operations"; prot/state.json.5.scd).
		return e.execute(ctx, ws, op, changeSet{changes: changes,
			finish: func(remaining []pkgmodel.LockedPackage) []pkgmodel.LockedPackage {
				return ws.inInstallationOrder(remaining)
			}})
	}

	removed := map[string]bool{}
	for _, i := range targets {
		removed[ref.Fold(install.LockedIdentity(&ws.lock.Packages[i]))] = true
	}
	var explicit []string
	for _, id := range explicitIdentities(ws.lock) {
		if !removed[ref.Fold(id)] {
			explicit = append(explicit, id)
		}
	}
	p, err := e.makePlan(ctx, ws, nil, nil, explicit, nil, false)
	if err != nil {
		return err
	}
	for _, kept := range p.members {
		if removed[ref.Fold(kept.Identity())] {
			e.info(fmt.Sprintf("Package '%s' is still required by other packages; keeping it as a dependency.",
				kept.Identity()))
		}
	}
	return e.execute(ctx, ws, op, e.changes(ws, op, p))
}

// Update is McmodService.Update (prot/lip-update.1.scd).
func (e *Engine) Update(ctx context.Context, packages []string, options OperationOptions) error {
	op := operation{dryRun: options.DryRun, ignoreScripts: options.IgnoreScripts, onPlan: options.onPlan}
	release, err := e.beginOperation(op)
	if err != nil {
		return err
	}
	defer release()
	ws, err := e.openWorkspace(ctx)
	if err != nil {
		return err
	}

	var requests []request
	if len(packages) > 0 {
		if requests, err = e.parseRequests(packages); err != nil {
			return err
		}
		if requests, err = e.requestGame(ctx, ws, op, requests); err != nil {
			return err
		}
		if len(requests) == 0 {
			return e.execute(ctx, ws, op, changeSet{})
		}
	}
	// Without arguments, the identities of the packages kept as they are,
	// which stay pinned even when another request gives a package of their
	// identity (prot/lip-update.1.scd).
	var keptAsIs []string
	if len(packages) == 0 {
		// Every explicitly installed package, requested again by its source: a
		// remote repository at its newest version, a branch at its head, a tag
		// where it points now, a rev as it is, a URL downloaded again and a
		// local path with its current content.
		for i := range ws.lock.Packages {
			p := &ws.lock.Packages[i]
			if !p.Explicit {
				continue
			}
			source, err := parseRecordedSource(p)
			if err != nil {
				return err
			}
			if source.Kind == ref.KindFile {
				path, err := source.LocalPath()
				if err != nil {
					return err
				}
				if _, err := os.Stat(path); err != nil {
					e.warning(fmt.Sprintf("Keeping package '%s' as it is: %s, which it was installed from,"+
						" does not exist any more.", install.LockedIdentity(p), path))
					keptAsIs = append(keptAsIs, install.LockedIdentity(p))
					continue
				}
			}
			requests = append(requests, request{arg: install.LockedIdentity(p), source: source})
		}
	}

	// A URL is downloaded again (prot/lip-workspace.7.scd, "Operations").
	for _, r := range requests {
		if r.source.Kind == ref.KindURL {
			if err := ws.provider.Forget(r.source.Target); err != nil {
				return err
			}
		}
	}

	candidates, err := e.requestedCandidates(ctx, ws, requests, true)
	if err != nil {
		return err
	}
	var identities []string
	var requested []request
	// Without arguments, the identities of the packages whose source now
	// gives a package of another identity, which replaces them
	// (prot/lip-workspace.7.scd, "Operations").
	var replaced []string
	for i, c := range candidates {
		identity := c.Identity()
		if len(packages) == 0 {
			if !ref.NamesEqual(requests[i].arg, identity) {
				replaced = append(replaced, requests[i].arg)
			}
		} else if installedPackage(ws.lock, identity) == nil && len(ws.roleRecordsReplacedBy([]*candidate{c})) == 0 {
			// (compat_legacy_variants.go: the second test.)
			return &Error{Msg: fmt.Sprintf("Cannot update '%s': package '%s' is not installed in this"+
				" workspace. To install it, install '%s'.", requests[i].arg, identity, requests[i].arg),
				Code: lip.CodeNotInstalled}
		}
		// Every request goes to the solver, which fails when no one package
		// satisfies all the requests giving an identity
		// (prot/lip-workspace.7.scd, "Valid states").
		if !containsIdentity(identities, identity) && !containsIdentity(keptAsIs, identity) {
			identities = append(identities, identity)
		}
		requested = append(requested, requests[i])
	}

	// compat_legacy_variants.go: without it, no replacedRoles.
	replacedRoles := ws.roleRecordsReplacedBy(candidates)
	replaced = append(replaced, replacedRoles...)
	var explicit []string
	for _, id := range explicitIdentities(ws.lock) {
		if !containsIdentity(replaced, id) {
			explicit = append(explicit, id)
		}
	}
	// A requested package gets its earliest candidate that "Valid states" allows,
	// so the installed dependency packages keep their versions only where
	// they fit it (prot/lip-workspace.7.scd, "Operations",
	// prot/lip-update.1.scd).
	p, err := e.makePlan(ctx, ws, requested, append(identities, replaced...), explicit, nil, true)
	if err != nil {
		return err
	}

	// The source a requested package is recorded with: an installed package
	// that its recorded source gives again is not replaced, so it keeps that
	// source even when another request gives the same package
	// (prot/lip-workspace.7.scd, "Operations"); but a request with a ref that
	// gives it wins, since only its own candidates satisfy it
	// (prot/lip-workspace.7.scd, "Valid states").
	members := slices.Clone(p.members)
	for _, byRecordedSource := range []bool{true, false} {
		for _, c := range candidates {
			member := slices.IndexFunc(members, func(m *candidate) bool {
				return ref.NamesEqual(m.Identity(), c.Identity())
			})
			if member < 0 || !isSameCandidate(c, members[member]) {
				continue
			}
			var matches bool
			if byRecordedSource {
				installed := installedPackage(ws.lock, c.Identity())
				matches = installed != nil && (installed.Ref == c.source.String() || installed.Ref == c.recordRef) &&
					isSamePackage(installed, c)
			} else {
				matches = c.source.Kind == ref.KindSpec && c.source.GitRef != nil
			}
			if matches {
				// The planned package keeps its package file, which may be the
				// installed one's.
				members[member] = members[member].withSource(ws.resolver, c.source)
			}
		}
	}
	p.members = members
	return e.execute(ctx, ws, op, e.changes(ws, op, p))
}

// List returns the packages of the state file as "<identity>@<version>",
// in installation order, explicitly installed packages and dependency
// packages apart (prot/lip-list.1.scd; ReferenceClient.List).
func (e *Engine) List(ctx context.Context) (*InstalledList, error) {
	packages, err := e.Packages(ctx)
	if err != nil {
		return nil, err
	}
	explicit, implicit := []string{}, []string{}
	for _, p := range packages {
		s := p.Identity + "@" + p.Version
		if p.Explicit {
			if !slices.Contains(explicit, s) {
				explicit = append(explicit, s)
			}
		} else if !slices.Contains(implicit, s) {
			implicit = append(implicit, s)
		}
	}
	return &InstalledList{Explicit: explicit, Implicit: implicit}, nil
}

// Packages is McmodService.List: the packages of the state file. The
// state file derived from a tooth_lock.json is only read, for the
// environment a workspace operation would give it, without the commits it
// would record.
func (e *Engine) Packages(ctx context.Context) ([]InstalledPackage, error) {
	lf, exists, err := pkgfile.LoadWorkspace(e.Dir)
	if err != nil {
		return nil, err
	}
	if !exists {
		// DetermineEnvironment(null, null): list takes no platform override.
		env := environment{Side: e.side, Platform: host.Platform()}
		if lf, err = e.readToothLock(ctx, e.Dir, env, nil, false); err != nil {
			return nil, err
		}
	}
	out := []InstalledPackage{}
	if lf == nil {
		return out, nil
	}
	for i := range lf.Packages {
		p := &lf.Packages[i]
		out = append(out, InstalledPackage{
			Identity:      install.LockedIdentity(p),
			ID:            stringMember(p.Manifest, "id"),
			Variant:       p.Variant,
			Version:       install.LockedVersion(p),
			Name:          stringMember(objectMember(p.Manifest, "info"), "name"),
			Logo:          stringMember(objectMember(p.Manifest, "info"), "logo"),
			Description:   stringMember(objectMember(p.Manifest, "info"), "description"),
			Tags:          stringsMember(objectMember(p.Manifest, "info"), "tags"),
			Explicit:      p.Explicit,
			Ref:           p.Ref,
			Files:         slices.Clone(p.Files),
			FromToothJSON: recordedFromTooth(p),
		})
	}
	return out, nil
}

// CacheClean deletes the package cache (prot/lip-cache.1.scd), reporting one
// cache_clean bar: entries deleted out of the entries counted by a walk
// done before deleting, ended with Done whether the clean succeeded or not.
func (e *Engine) CacheClean(ctx context.Context) error {
	var bar *report.Progress
	err := e.cache.CleanProgress(ctx, func(done, total int64) {
		if bar == nil {
			bar = &report.Progress{ID: "cache_clean", Stage: report.StageCacheClean,
				Message: "Cleaning the download cache", Unit: report.UnitFiles}
		}
		bar.Current, bar.Total = done, total
		e.rep.Progress(*bar)
	})
	if bar != nil {
		bar.Done = true
		e.rep.Progress(*bar)
	}
	return err
}

// #region Planning

// openWorkspace is OpenWorkspace.
func (e *Engine) openWorkspace(ctx context.Context) (*workspace, error) {
	root := e.Dir
	recorded, exists, err := pkgfile.LoadWorkspace(root)
	if err != nil {
		return nil, err
	}
	if !exists {
		recorded = nil
	}
	env, err := e.determineEnvironment(recorded)
	if err != nil {
		return nil, err
	}
	e.inst.WindowsNames = isWindowsPlatform(env.Platform)
	gameVersion, game, err := e.installedGame(ctx, recorded)
	if err != nil {
		return nil, err
	}
	env.GameVersion = game
	p := e.newProvider()
	if pp, ok := p.(*provider); ok {
		pp.platform = env.Platform // the platform of the entries of CurseForge
		pp.gameVersion = game      // the files of CurseForge made for it
	}
	if recorded == nil {
		if recorded, err = e.readToothLock(ctx, root, env, p, true); err != nil {
			return nil, err
		}
	}
	// A workspace without a state file gets the environment of its first
	// operation.
	lf := recorded
	if lf == nil {
		lf = &pkgmodel.LockFile{Format: pkgmodel.Format, Side: env.Side, Platform: env.Platform}
	}
	res := newResolver(ctx, p, env, e.warning)
	res.compat = e.legacyVariantsOn(env) // compat_legacy_variants.go
	res.installedLocal = func(id string) []ref.Ref { return installedLocalSources(lf.Packages, id) }
	for i := range lf.Packages {
		pkg := &lf.Packages[i]
		if pkg.Commit == "" {
			continue
		}
		if source, _, ok := ref.TryParse(pkg.Ref, true); ok {
			res.PinCommit(source, pkg.Commit)
		}
	}
	ws := &workspace{root: root, lock: lf, env: env, provider: p, resolver: res, installedGame: game,
		installedGameVersion: gameVersion}
	ws.asInstalled = func(ctx context.Context, c *candidate) (*candidate, error) {
		return e.asInstalled(ctx, ws, c)
	}
	// The installed packages are the candidates of the tags that still point
	// to their commits, which the resolver then need not read again (an
	// uninstall, above all, reads only tags). Packages that the
	// compatibility of tooth.json may read otherwise are left out.
	if recorded != nil && recorded.Side == env.Side && recorded.Platform == env.Platform {
		for i := range lf.Packages {
			pkg := &lf.Packages[i]
			if res.compat && (ws.knownOrigin(pkg) != originPackageToml || isRoleVariant(pkg.Variant) ||
				ws.recordDependsOnRole(pkg)) {
				continue
			}
			if c, err := e.pinnedCandidate(ctx, ws, pkg); err == nil {
				res.knowInstalled(c)
			}
		}
	}
	return ws, nil
}

// asInstalled is AsInstalled: the installed package with the identity,
// version and commit of a candidate, with the source of the candidate;
// otherwise the candidate. Such a package is not replaced
// (prot/lip-workspace.7.scd, "Operations"), so it is planned with the package
// file the state file records, whatever the package file of the candidate says.
func (e *Engine) asInstalled(ctx context.Context, ws *workspace, c *candidate) (*candidate, error) {
	for i := range ws.lock.Packages {
		if isSamePackage(&ws.lock.Packages[i], c) {
			installed, err := e.pinnedCandidate(ctx, ws, &ws.lock.Packages[i])
			if err != nil {
				return nil, err
			}
			return installed.withSource(ws.resolver, c.source), nil
		}
	}
	return c, nil
}

// readToothLock is ReadToothLock: the state file
// prot/lip-compatibility.7.scd, "tooth_lock.json" derives from the
// tooth_lock.json of a workspace without a state file, for its environment; nil
// when it has none that section reads. With resolveCommits, the commit of
// each package is that of the tag "v<version>" of its remote repository, and it
// fails when that cannot be obtained.
func (e *Engine) readToothLock(ctx context.Context, root string, env environment, p archiveProvider,
	resolveCommits bool) (*pkgmodel.LockFile, error) {
	tl, ok := compat.ReadToothLock(root)
	if !ok {
		return nil, nil
	}
	var commitOf compat.CommitOf
	if resolveCommits {
		e.info("Migrating " + compat.ToothLockFileName + " (format 3) to the state file.")
		commitOf = func(repo, tag string) (string, error) {
			g, _, ok := ref.TryParseGitRef(strings.TrimPrefix(tag, "v"))
			// The server is read as the game (pkgfile.ReadLegacyServer): its
			// repository is never read.
			if !ok || isGameID(repo) {
				return "", nil
			}
			commit, err := p.ResolveGitRef(ctx, repo, g)
			if err != nil {
				if isUnavailable(err) {
					return "", nil
				}
				return "", err
			}
			return commit, nil
		}
	}
	lf, err := compat.DeriveWorkspace(tl, root, env.Side, env.Platform, commitOf)
	if err != nil || lf == nil {
		return lf, err
	}
	return pkgfile.ReadLegacyServer(lf)
}

// beginOperation is BeginOperation: takes the workspace lock, then finishes
// or undoes what an interrupted operation left in the journal. A dry run
// writes nothing, so it takes no lock and only reports the journal.
func (e *Engine) beginOperation(op operation) (release func(), err error) {
	root := e.Dir
	if op.dryRun {
		if err := e.recoverInterrupted(root, op); err != nil {
			return nil, err
		}
		return func() {}, nil
	}
	if err := txn.EnsureMetaDir(root); err != nil {
		return nil, err
	}
	mutex, err := txn.Lock(root)
	if err != nil {
		return nil, err
	}
	if err := e.recoverInterrupted(root, op); err != nil {
		mutex.Close()
		return nil, err
	}
	return func() { mutex.Close() }, nil
}

func (e *Engine) recoverInterrupted(root string, op operation) error {
	if !txn.HasJournal(root) {
		return nil
	}
	journal := filepath.Join(root, txn.MetaDirectory, txn.JournalFile)
	if op.dryRun {
		e.warning("An interrupted operation left changes in this workspace, which the next install," +
			" uninstall or update finishes or undoes. The dry run plans with the workspace as it is now.")
		return nil
	}

	result, err := txn.RecoverWith(root, pkgfile.RecoverHooks(root))
	if err != nil {
		return err
	}
	if result == nil {
		return nil
	}
	started := ""
	if result.Started != "" {
		started = fmt.Sprintf(" (it started at %s)", result.Started)
	}
	var errs strings.Builder
	for _, err := range result.Errors {
		errs.WriteString("\n  - " + err.Error())
	}
	if result.Committed {
		e.info(fmt.Sprintf("Finished an interrupted operation that had completed%s: deleted the"+
			" backups it left.", started))
		if len(result.Errors) > 0 {
			e.warning("Some of them could not be deleted:" + errs.String())
		}
		return nil
	}

	if len(result.Errors) > 0 {
		// The errors behind the list, so that the report and the hints see them.
		var cause error = result.Errors[0]
		if len(result.Errors) > 1 {
			cause = &fetch.AggregateError{Message: "The changes that could not be undone.", Errs: result.Errors}
		}
		return &Error{Msg: fmt.Sprintf("A operation on this workspace was interrupted%s, and the package manager"+
			" cannot undo all of its changes yet:%s\nFix the problem (e.g. stop the server and other"+
			" programs using these files), then run the package manager again; it retries the rest. Do not delete"+
			" '%s': it records what is left to undo.", started, errs.String(), journal), Err: cause,
			Code: lip.CodeInterrupted}
	}

	e.warning(fmt.Sprintf("A operation on this workspace was interrupted%s; undid its %d changes."+
		" The workspace and its state file are as they were before it.", started, result.Changes))
	return nil
}

// determineEnvironment is DetermineEnvironment (prot/lip.1.scd,
// "Environment"): the side of the engine, which a state file must record when
// it has one; the platform is the override, then the state file's, then the RID
// the engine runs on.
func (e *Engine) determineEnvironment(lf *pkgmodel.LockFile) (environment, error) {
	if lf != nil && lf.Side != e.side {
		var msg string
		if e.side == pkgmodel.SideServer {
			msg = fmt.Sprintf("The state file %s records the side \"%s\" in its \"side\" field,"+
				" but %s manages server workspaces only (\"%s\"). Client workspaces are managed by"+
				" launchers.", pkgmodel.WorkspaceFile, lf.Side, host.AppName(), e.side)
		} else {
			msg = fmt.Sprintf("The state file %s records the side \"%s\" in its \"side\" field,"+
				" but %s manages %s workspaces only (\"%s\"). Server workspaces are managed"+
				" by the package manager.", pkgmodel.WorkspaceFile, lf.Side, host.AppName(), e.side, e.side)
		}
		return environment{}, &Error{Msg: msg, Code: lip.CodeInvalidState}
	}
	platform := e.opts.Platform
	if platform == "" && lf != nil {
		platform = lf.Platform
	}
	if platform == "" {
		platform = host.Platform()
	}
	return environment{Side: e.side, Platform: platform}, nil
}

// requestedCandidates is RequestedCandidates: the first candidate of every
// request. Fails when a request has no candidate, or, unless
// allowSameIdentity, when two requests name the same package
// (prot/lip-install.1.scd).
func (e *Engine) requestedCandidates(ctx context.Context, ws *workspace, requests []request,
	allowSameIdentity bool) ([]*candidate, error) {
	var bar *engineBar
	if len(requests) > 0 {
		bar = e.newBar(report.StageResolve, report.UnitPackages, "Resolving packages", int64(len(requests)))
		defer bar.done()
	}
	var out []*candidate
	for _, r := range requests {
		bar.update(int64(len(out)), r.arg)
		c, err := e.firstCandidate(ctx, ws, r)
		if err != nil {
			return nil, err
		}
		if err := ws.checkClientBuild(r, c); err != nil { // compat_legacy_variants.go
			return nil, err
		}
		identity := c.Identity()
		earlier := -1
		for i, o := range out {
			if ref.NamesEqual(o.Identity(), identity) {
				earlier = i
				break
			}
		}
		if !allowSameIdentity && earlier >= 0 {
			return nil, &Error{Msg: fmt.Sprintf("The arguments '%s' and '%s' both name the package '%s'."+
				" Request each package once.", requests[earlier].arg, r.arg, identity), Code: lip.CodeAlreadyInstalled}
		}
		out = append(out, c)
	}
	bar.update(int64(len(out)), "")
	return out, nil
}

func (e *Engine) firstCandidate(ctx context.Context, ws *workspace, r request) (*candidate, error) {
	e.info("Resolving " + r.arg + "...")
	var diagnostics []graph.Diagnostic
	seq := ws.resolver.resolve(r.source, nil, func(d graph.Diagnostic) {
		diagnostics = append(diagnostics, d)
	})
	c, err := seq.nextCandidate(ctx)
	if err != nil {
		return nil, err
	}
	if c != nil {
		return c, nil
	}
	missingRole, roleNote := ws.missingRoleKind(&seq.w, r.source) // compat_legacy_variants.go

	const shown = 10
	summary := fmt.Sprintf("No package found for '%s' that can be installed in this workspace (%s, %s).",
		r.arg, ws.env.Side, ws.env.Platform)
	message := summary
	if len(diagnostics) > 0 {
		message += " Every place the package manager looked failed:"
		for _, d := range diagnostics[:min(shown, len(diagnostics))] {
			message += "\n  - " + d.Message
		}
	}
	if len(diagnostics) > shown {
		message += fmt.Sprintf("\n  ... and %d more", len(diagnostics)-shown)
	}
	// The errors behind the diagnostics are kept as causes, so that the
	// failure report shows them and their hints apply.
	var causes []error
	for _, d := range diagnostics {
		if d.Cause != nil {
			causes = append(causes, d.Cause)
		}
	}
	if len(causes) == 0 {
		// When the package was found, the reasons above say what is wrong;
		// spelling advice fits only when nothing (or a repository without
		// versions, maybe the wrong one) was found.
		notFound := true
		for _, d := range diagnostics {
			if !strings.Contains(d.Message, "has no version tags") {
				notFound = false
				break
			}
		}
		if notFound {
			message += "\nCheck the spelling of the package and the version you asked for."
		}
		// compatKind: compat_legacy_variants.go.
		return nil, &Error{Msg: message + roleNote, kind: ErrNoPackageFound, compatKind: missingRole}
	}
	return nil, &Error{Msg: message, Err: &fetch.AggregateError{Message: summary, Errs: causes},
		kind: ErrNoPackageFound}
}

// plan is McmodService.Plan: the new package set in installation order, and
// the folded identities of its explicitly installed members.
type plan struct {
	members  []*candidate
	explicit map[string]bool
	// overridable gives, by folded identity of a member, the folded
	// identities of the members whose files it may override: its strict
	// transitive dependencies (prot/lip-workspace.7.scd, "Installing and
	// uninstalling").
	overridable map[string]map[string]bool
}

// makePlan is MakePlan: solves the requests with the installed packages
// pinned, except the unpinned identities; pinnedAs gives, by folded
// identity, the candidate an installed package is pinned as. When that
// fails, solves them again with only the explicitly installed packages
// pinned, trying the installed versions of the dependency packages first.
// With preferDependencyPackages, the dependency packages are only tried
// first from the start, so that they give way to the requested packages'
// earlier candidates.
func (e *Engine) makePlan(ctx context.Context, ws *workspace, requests []request, unpinned,
	explicitIdentities []string, pinnedAs map[string]*candidate, preferDependencyPackages bool) (*plan, error) {
	unpinnedSet := foldSet(unpinned)
	explicitSet := foldSet(explicitIdentities)

	var pinnedAll []graph.Candidate
	for i := range ws.lock.Packages {
		p := &ws.lock.Packages[i]
		key := ref.Fold(install.LockedIdentity(p))
		if unpinnedSet[key] {
			continue
		}
		if c, ok := pinnedAs[key]; ok {
			pinnedAll = append(pinnedAll, c)
			continue
		}
		c, err := e.pinnedCandidate(ctx, ws, p)
		if err != nil {
			return nil, err
		}
		pinnedAll = append(pinnedAll, c)
	}
	var pinnedExplicit, preferred []graph.Candidate
	for _, c := range pinnedAll {
		if explicitSet[ref.Fold(c.Identity())] {
			pinnedExplicit = append(pinnedExplicit, c)
		} else {
			preferred = append(preferred, c)
		}
	}
	greqs := make([]graph.Request, len(requests))
	for i, r := range requests {
		greqs[i] = graph.Request{Source: ws.resolver.graphRef(r.source)}
	}

	var solution *graph.Solution
	var err error
	if preferDependencyPackages {
		solution, err = e.solve(ctx, ws, greqs, pinnedExplicit, preferred)
	} else {
		solution, err = e.solve(ctx, ws, greqs, pinnedAll, nil)
	}
	if withInstalled, ok := err.(*graph.ResolutionError); ok {
		if preferDependencyPackages || len(preferred) == 0 {
			return nil, err
		}
		lines := strings.Split(withInstalled.Message, "\n")
		reason := strings.TrimRight(withInstalled.Message, ".")
		if len(lines) > 1 {
			reason = strings.Trim(lines[1], " -:.")
		}
		e.info(fmt.Sprintf("The installed dependency packages do not fit the request (%s); choosing their"+
			" versions again.", reason))
		solution, err = e.solve(ctx, ws, greqs, pinnedExplicit, preferred)
	}
	if err != nil {
		return nil, err
	}

	// Keep what the requests and the explicitly installed packages need.
	needed := map[int]bool{}
	var pending []int
	for _, i := range solution.RequestSatisfiers {
		if i >= 0 {
			pending = append(pending, i)
		}
	}
	for i, c := range solution.Order {
		if explicitSet[ref.Fold(c.Identity())] {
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

	finalExplicit := map[string]bool{}
	for k := range explicitSet {
		finalExplicit[k] = true
	}
	for _, i := range solution.RequestSatisfiers {
		if i >= 0 {
			finalExplicit[ref.Fold(solution.Order[i].Identity())] = true
		}
	}
	p := &plan{explicit: finalExplicit, overridable: overridableOwners(solution.Order, solution.Dependencies, needed)}
	for i, c := range solution.Order {
		if needed[i] {
			p.members = append(p.members, c.(*candidate))
		}
	}
	return p, nil
}

// overridableOwners gives, for each needed member P by folded identity, the
// folded identities of the needed members O that P may override: P reaches O
// in the dependency graph and O does not reach P.
func overridableOwners[T interface{ Identity() string }](order []T, dependencies [][]int,
	needed map[int]bool) map[string]map[string]bool {
	reachable := map[int]map[int]bool{}
	for start := range needed {
		visited := map[int]bool{}
		stack := append([]int(nil), dependencies[start]...)
		for len(stack) > 0 {
			dep := stack[len(stack)-1]
			stack = stack[:len(stack)-1]
			if needed[dep] && !visited[dep] {
				visited[dep] = true
				stack = append(stack, dependencies[dep]...)
			}
		}
		reachable[start] = visited
	}
	out := map[string]map[string]bool{}
	for i := range needed {
		strict := map[string]bool{}
		for j := range reachable[i] {
			if j != i && !reachable[j][i] {
				strict[ref.Fold(order[j].Identity())] = true
			}
		}
		out[ref.Fold(order[i].Identity())] = strict
	}
	return out
}

// solve runs the graph solver under an indeterminate resolve bar counting
// the package files read.
func (e *Engine) solve(ctx context.Context, ws *workspace, requests []graph.Request, pinned,
	preferred []graph.Candidate) (*graph.Solution, error) {
	bar := e.newBar(report.StageResolve, report.UnitPackages, "Resolving dependencies", 0)
	defer bar.done()
	var mu sync.Mutex
	read, finished := int64(0), false
	onRead := func(key string) {
		mu.Lock()
		defer mu.Unlock()
		if !finished { // a read ahead may end after the search
			read++
			bar.update(read, key)
		}
	}
	ws.resolver.onRead.Store(&onRead)
	defer func() {
		ws.resolver.onRead.Store(nil)
		mu.Lock()
		finished = true
		mu.Unlock()
	}()
	return graph.Solve(ctx, graph.Problem{Requests: requests, Pinned: pinned, Preferred: preferred,
		Resolver: ws.solverResolver()})
}

// #endregion

// #region Applying

type changeKind int

const (
	uninstallChange changeKind = iota
	installChange
	markExplicitChange
)

// change is a Change: uninstalling or marking an installed package (origin,
// its index in the state file), or installing a candidate.
type change struct {
	kind      changeKind
	origin    int
	candidate *candidate
	explicit  bool
	// overridable are, for an install, the folded identities of the
	// packages whose files it may override.
	overridable map[string]bool
}

// changeSet is ChangeSet: what an operation changes, in order, and how the
// state file entries left at the end are ordered and marked (finish;
// nil keeps them as they are).
type changeSet struct {
	changes []change
	finish  func(remaining []pkgmodel.LockedPackage) []pkgmodel.LockedPackage
	// game is the game installed through the host before the transaction
	// (game.go); nil for none.
	game *gameChange
}

// changes is Changes: from the installed packages to the planned package
// set, uninstalling what leaves or changes (in reverse installation order),
// then installing what enters (in installation order).
func (e *Engine) changes(ws *workspace, op operation, p *plan) changeSet {
	members := map[string]*candidate{}
	for _, c := range p.members {
		members[ref.Fold(c.Identity())] = c
	}

	// The identities of the packages that stay exactly as installed.
	kept := map[string]bool{}
	for i := range ws.lock.Packages {
		pkg := &ws.lock.Packages[i]
		key := ref.Fold(install.LockedIdentity(pkg))
		if m, ok := members[key]; ok && isSamePackage(pkg, m) {
			kept[key] = true
		}
	}
	// A kept package that overrides files of a package the operation
	// replaces or uninstalls is uninstalled before it and installed again
	// after it, so that it overrides the files of the new one
	// (prot/lip-workspace.7.scd, "Installing and uninstalling").
	for changed := true; changed; {
		changed = false
		for i := range ws.lock.Packages {
			pkg := &ws.lock.Packages[i]
			key := ref.Fold(install.LockedIdentity(pkg))
			if !kept[key] {
				continue
			}
			for _, o := range pkg.Overrides {
				if !kept[ref.Fold(o.Owner)] {
					delete(kept, key)
					changed = true
					break
				}
			}
		}
	}

	var changes []change
	for i := len(ws.lock.Packages) - 1; i >= 0; i-- {
		if !kept[ref.Fold(install.LockedIdentity(&ws.lock.Packages[i]))] {
			changes = append(changes, change{kind: uninstallChange, origin: i})
		}
	}
	for _, c := range p.members {
		key := ref.Fold(c.Identity())
		if !kept[key] {
			changes = append(changes, change{kind: installChange, candidate: c, explicit: p.explicit[key],
				overridable: p.overridable[key]})
		}
	}

	finish := func(remaining []pkgmodel.LockedPackage) []pkgmodel.LockedPackage {
		// The state file lists the members of the new set in installation
		// order.
		var final []pkgmodel.LockedPackage
		for _, c := range p.members {
			var pkg pkgmodel.LockedPackage
			for _, r := range remaining {
				if ref.NamesEqual(install.LockedIdentity(&r), c.Identity()) {
					pkg = r
					break
				}
			}
			key := ref.Fold(install.LockedIdentity(&pkg))
			isExplicit := p.explicit[key]
			if isExplicit != pkg.Explicit && kept[key] {
				verb := "Marking"
				if op.dryRun {
					verb = "Dry run: would mark"
				}
				state := "not explicitly installed."
				if isExplicit {
					state = "explicitly installed."
				}
				e.info(fmt.Sprintf("%s package '%s' version %s as %s", verb, install.LockedIdentity(&pkg),
					install.LockedVersion(&pkg), state))
			}
			entry := pkg
			entry.Explicit = isExplicit
			// A kept package requested by another source, e.g.
			// "<repo>@<version>" for a package installed from "<repo>",
			// records the source it is requested by now.
			if m, ok := members[key]; ok && isExplicit && kept[key] && m.source.String() != pkg.Ref && m.recordRef == "" {
				entry.Ref = m.source.String()
			}
			final = append(final, entry)
		}
		return final
	}
	return changeSet{changes: changes, finish: finish}
}

// installWithoutDependencies is InstallWithoutDependencies
// (prot/lip-install.1.scd with --no-dependencies).
func (e *Engine) installWithoutDependencies(ctx context.Context, ws *workspace, requests []request, op operation) error {
	e.warning("--no-dependencies is enabled. This operation may result in a broken workspace.")
	requested, err := e.requestedCandidates(ctx, ws, requests, false)
	if err != nil {
		return err
	}
	// In installation order (prot/lip-workspace.7.scd, "Operations"), as the
	// state file afterwards records it: the order of the requested packages
	// among every package installed then, so that a cycle through an installed
	// package counts too.
	replacedRoles := ws.roleRecordsReplacedBy(requested) // compat_legacy_variants.go
	var nodes []orderNode
	for i := range ws.lock.Packages {
		p := &ws.lock.Packages[i]
		if !slices.ContainsFunc(requested, func(c *candidate) bool {
			return ref.NamesEqual(c.Identity(), install.LockedIdentity(p))
		}) && !containsIdentity(replacedRoles, install.LockedIdentity(p)) { // compat_legacy_variants.go: the second test
			nodes = append(nodes, ws.lockedOrderNode(p))
		}
	}
	for _, c := range requested {
		nodes = append(nodes, orderNode{identity: c.Identity(), version: &c.version,
			dependencies: c.entry.Deps, candidate: c, fromTooth: c.fromTooth})
	}
	var candidates []*candidate
	for _, n := range installationOrder(nodes) {
		if n.candidate != nil {
			candidates = append(candidates, n.candidate)
		}
	}
	var changes []change
	// compat_legacy_variants.go: uninstall the records replacedRoles names.
	for i := len(ws.lock.Packages) - 1; i >= 0; i-- {
		if containsIdentity(replacedRoles, install.LockedIdentity(&ws.lock.Packages[i])) {
			changes = append(changes, change{kind: uninstallChange, origin: i})
		}
	}
	for _, c := range candidates {
		existing := -1
		for i := range ws.lock.Packages {
			if ref.NamesEqual(install.LockedIdentity(&ws.lock.Packages[i]), c.Identity()) {
				existing = i
				break
			}
		}
		if existing >= 0 && isSamePackage(&ws.lock.Packages[existing], c) {
			changes = append(changes, change{kind: markExplicitChange, origin: existing})
			continue
		}
		if existing >= 0 {
			changes = append(changes, change{kind: uninstallChange, origin: existing})
		}
		changes = append(changes, change{kind: installChange, candidate: c, explicit: true})
	}
	return e.execute(ctx, ws, op, changeSet{changes: changes,
		finish: func(remaining []pkgmodel.LockedPackage) []pkgmodel.LockedPackage {
			return ws.inInstallationOrder(remaining)
		}})
}

// inInstallationOrder is InInstallationOrder: the installed packages in
// installation order (prot/lip-workspace.7.scd, "Operations";
// prot/state.json.5.scd): a package after the packages that satisfy its
// dependencies, and a cycle in ascending order of identities with A-Z replaced
// by a-z. A package without an entry for the environment has no dependencies
// here.
//
// (ws, not env, as the receiver: compat_legacy_variants.go.)
func (ws *workspace) inInstallationOrder(packages []pkgmodel.LockedPackage) []pkgmodel.LockedPackage {
	nodes := make([]orderNode, len(packages))
	for i := range packages {
		nodes[i] = ws.lockedOrderNode(&packages[i])
	}
	out := make([]pkgmodel.LockedPackage, 0, len(packages))
	for _, n := range installationOrder(nodes) {
		out = append(out, *n.locked)
	}
	return out
}

// orderNode is OrderNode: a package to put in installation order: installed
// (locked) or to install (candidate).
type orderNode struct {
	identity     string
	version      *semver.Version
	dependencies []pkgmodel.Dep
	candidate    *candidate
	locked       *pkgmodel.LockedPackage
	// fromTooth: compat_legacy_variants.go.
	fromTooth bool
}

// lockedOrderNode is OrderNode.Of: an installed package; one without an
// entry for the environment has no dependencies here.
//
// (ws, not env, as the receiver, and fromTooth: compat_legacy_variants.go.)
func (ws *workspace) lockedOrderNode(p *pkgmodel.LockedPackage) orderNode {
	n := orderNode{identity: install.LockedIdentity(p), locked: p, fromTooth: ws.orderFromTooth(p)}
	if entry, err := lockedEntry(p, ws.env); err == nil {
		n.dependencies = entry.Deps
	}
	if v, err := semver.ParseStrict(install.LockedVersion(p)); err == nil {
		n.version = &v
	}
	return n
}

// installationOrder is InstallationOrder: nodes in installation order
// (prot/lip-workspace.7.scd, "Operations"): a package after the packages that
// satisfy its dependencies, and a cycle in ascending order of identities with
// A-Z replaced by a-z.
func installationOrder(nodes []orderNode) []orderNode {
	sorted := slices.Clone(nodes)
	slices.SortStableFunc(sorted, func(a, b orderNode) int {
		return compareOrdinal(ref.Fold(a.identity), ref.Fold(b.identity))
	})
	order := graph.InstallOrderIndices(len(sorted), func(i int) []int {
		var deps []int
		for _, d := range sorted[i].dependencies {
			source, err := ref.Parse(d.Key, false)
			if err != nil {
				continue
			}
			rng, err := semver.ParseVersionRange(d.Range)
			if err != nil {
				continue
			}
			identity := ref.Identity(source.Target, source.Variant)
			stripped := sorted[i].strippedIdentity(source) // compat_legacy_variants.go
			for j := range sorted {
				if (ref.NamesEqual(sorted[j].identity, identity) || sorted[j].isStripped(stripped)) &&
					sorted[j].version != nil && rng.Contains(*sorted[j].version) {
					deps = append(deps, j)
				}
			}
		}
		return deps
	})
	out := make([]orderNode, len(order))
	for k, i := range order {
		out[k] = sorted[i]
	}
	return out
}

// remainingPackage is an entry of the state file as the planned changes
// leave it: origin is its index in the state file, or -1 for a package
// the operation installs.
type remainingPackage struct {
	pkg    pkgmodel.LockedPackage
	origin int
}

// plannedChange is a planned uninstall or install and its message.
type plannedChange struct {
	message string
	pkg     string // "<identity>@<version>", for progress
	plan    *install.Plan
}

// execute is Execute: plans every change against a view of the workspace as
// the earlier changes leave it, so that every check and every fetch happens
// before anything changes; then applies the plans in one transaction and
// writes the state file last. A failure while applying (or
// cancellation) undoes every change and leaves the state file as it was
// (prot/lip-workspace.7.scd, "Atomicity"). In a dry run, reports the plans
// instead.
func (e *Engine) execute(ctx context.Context, ws *workspace, op operation, cs changeSet) error {
	// The changes are planned against the layout an operation that changes
	// the workspace makes first; it is checked and made only when the
	// operation may change the workspace (prot/lip-workspace.7.scd,
	// "Environment and layout").
	layout, err := install.PlanLayout(ws.root)
	if err != nil {
		return err
	}
	view := install.NewView(layout)
	remaining := make([]remainingPackage, len(ws.lock.Packages))
	for i, p := range ws.lock.Packages {
		remaining[i] = remainingPackage{pkg: p, origin: i}
	}
	installed := func() []pkgmodel.LockedPackage {
		out := make([]pkgmodel.LockedPackage, len(remaining))
		for i, r := range remaining {
			out[i] = r.pkg
		}
		return out
	}
	options := func(overridable map[string]bool) install.Options {
		return install.Options{Root: ws.root, Installed: installed(), DryRun: op.dryRun,
			IgnoreScripts: op.ignoreScripts, OverridableOwners: overridable}
	}

	// The game the packages planned need (game.go), confirmed before the
	// hook commands are asked about.
	if cs.game == nil {
		if cs.game, err = e.planGame(ctx, ws, op, e.plannedEntries(ws, cs)); err != nil {
			return err
		}
	}
	if cs.game != nil && !op.dryRun {
		if err := e.confirmGame(ctx, ws, cs.game); err != nil {
			return err
		}
	}

	hooks, err := e.confirmHooks(ctx, ws, op, cs)
	if err != nil {
		return err
	}

	var plans []plannedChange
	installs := map[*install.Plan]bool{}
	for ci, c := range cs.changes {
		if err := ctx.Err(); err != nil {
			return err
		}
		switch c.kind {
		case uninstallChange:
			pkg := ws.lock.Packages[c.origin]
			what := fmt.Sprintf(" package '%s' version %s", install.LockedIdentity(&pkg), install.LockedVersion(&pkg))
			if op.dryRun {
				e.info("Dry run: would uninstall" + what)
			}
			entry, err := lockedEntry(&pkg, ws.env)
			if err != nil {
				return err
			}
			opts := options(nil)
			opts.SkipHooks = hooks.skip[ci]
			pl, err := e.inst.PlanUninstall(ctx, view, opts, &pkg, entry)
			if err != nil {
				return err
			}
			plans = append(plans, plannedChange{message: "Uninstalling" + what,
				pkg: install.LockedIdentity(&pkg) + "@" + install.LockedVersion(&pkg), plan: pl})
			for i, r := range remaining {
				if r.origin == c.origin {
					remaining = append(remaining[:i:i], remaining[i+1:]...)
					break
				}
			}
		case installChange:
			cand := c.candidate
			what := fmt.Sprintf(" package '%s' version %s from %s", cand.Identity(), cand.version, cand.archive.Key)
			if op.dryRun {
				e.info("Dry run: would install" + what)
			}
			opts := options(c.overridable)
			opts.SkipHooks = hooks.skip[ci]
			pl, err := e.inst.PlanInstall(ctx, view, opts, cand.installPackage())
			if err != nil {
				return err
			}
			plans = append(plans, plannedChange{message: "Installing" + what,
				pkg: cand.Identity() + "@" + cand.version.String(), plan: pl})
			installs[pl] = true
			pkg := locked(cand, c.explicit, pl.OwnedFiles)
			pkg.Worlds = slices.Clone(pl.Worlds)
			pkg.HooksConfirmed = hooks.confirmed[ci]
			remaining = append(remaining, remainingPackage{pkg: pkg, origin: -1})
		case markExplicitChange:
			pkg := ws.lock.Packages[c.origin]
			if !pkg.Explicit {
				verb := "Marking"
				if op.dryRun {
					verb = "Dry run: would mark"
				}
				e.info(fmt.Sprintf("%s package '%s' version %s as explicitly installed.", verb,
					install.LockedIdentity(&pkg), install.LockedVersion(&pkg)))
			}
			for i := range remaining {
				if remaining[i].origin == c.origin {
					remaining[i].pkg.Explicit = true
					break
				}
			}
		}
	}

	hooksRun := slices.ContainsFunc(plans, func(p plannedChange) bool { return p.plan.RunsHooks() })
	changesWorkspace := slices.ContainsFunc(plans, func(p plannedChange) bool { return p.plan.MayChange(hooksRun) })
	if changesWorkspace {
		if err := install.CheckLayout(layout); err != nil {
			return err
		}
		if op.dryRun {
			for _, m := range layout.DryRunMessages() {
				e.info(m)
			}
		}
	}

	finalPackages := installed()
	if cs.finish != nil {
		finalPackages = cs.finish(finalPackages)
	}
	final := lockWith(ws, finalPackages)
	if cs.game != nil && op.dryRun {
		e.info("Dry run: would install " + cs.game.describe())
	}
	if op.dryRun {
		if op.onPlan != nil { // plan.go
			op.onPlan(ws, cs, final)
		}
		return nil
	}

	if err := ctx.Err(); err != nil {
		return err
	}
	// The game is installed before the transaction: a failed transaction
	// after a successful install leaves the new game in place.
	if cs.game != nil {
		if err := e.applyGame(ctx, ws, cs.game); err != nil {
			return err
		}
		final.Game = ws.lock.Game
	}
	if len(plans) == 0 {
		return pkgfile.SaveWorkspace(ws.root, final)
	}

	var reserved []string
	for _, p := range plans {
		reserved = append(reserved, p.plan.WrittenPaths()...)
	}
	commitStaged, discardStaged := pkgfile.WorkspaceStore{}.StagedHooks(ws.root)
	tx, err := txn.Begin(ws.root, txn.Options{Reserved: reserved, Context: ctx,
		CommitStaged: commitStaged, DiscardStaged: discardStaged})
	if err != nil {
		return err
	}
	defer tx.Close()

	bar := e.newBar(report.StageTask, report.UnitPackages, "Applying package changes", int64(len(plans)))
	applied := int64(0)
	defer func() { bar.doneAt(applied) }()
	err = func() error {
		if changesWorkspace {
			if err := install.ApplyLayout(tx, layout); err != nil {
				return err
			}
		}
		// The files each package installed owns as its writes happened: hook
		// commands may have changed which files matching preserve were kept
		// (prot/lip-workspace.7.scd, "Installing and uninstalling"). Each
		// write is checked against the owners as they are then.
		owners := e.inst.Owners(ws.root, ws.lock.Packages)
		owned := map[string]*install.ApplyResult{}
		for _, p := range plans {
			e.info(p.message)
			bar.step(applied, p.pkg, p.message)
			result, err := e.inst.Apply(ctx, tx, p.plan, owners)
			if err != nil {
				return err
			}
			if installs[p.plan] {
				owned[ref.Fold(p.plan.Name)] = result
			} else {
				owners.Release(p.plan.Name)
			}
			applied++
			bar.update(applied, "")
		}
		// Activating packs, after every package of the operation
		// (prot/lip-workspace.7.scd, "Bedrock content").
		var installPlans, uninstallPlans []*install.Plan
		for _, p := range plans {
			if installs[p.plan] {
				installPlans = append(installPlans, p.plan)
			} else {
				uninstallPlans = append(uninstallPlans, p.plan)
			}
		}
		if err := e.inst.ActivatePacks(tx, ws.root, installPlans, uninstallPlans); err != nil {
			return err
		}
		packages := make([]pkgmodel.LockedPackage, len(final.Packages))
		for i, p := range final.Packages {
			if result, ok := owned[ref.Fold(install.LockedIdentity(&p))]; ok {
				p.Files = append([]string{}, result.OwnedFiles...)
				p.Overrides = nil
				if len(result.Overrides) > 0 {
					p.Overrides = append([]pkgmodel.FileOverride{}, result.Overrides...)
				}
			}
			packages[i] = p
		}
		final.Packages = packages
		if err := ctx.Err(); err != nil {
			return err
		}
		// The commit point: the journal records the commit, then the
		// state file moves into place.
		if err := pkgfile.StageWorkspace(ws.root, final); err != nil {
			return err
		}
		if err := tx.MarkCommitted(); err != nil {
			return err
		}
		return pkgfile.CommitStaged(ws.root)
	}()
	if err != nil {
		if isContextError(err) {
			e.warning("Cancelled; undoing its changes to the workspace.")
		} else {
			e.warning("The operation failed; undoing its changes to the workspace.")
		}
		errs := tx.Rollback(func() error {
			// A staged state file is never read, and the next save
			// replaces it.
			_ = pkgfile.DiscardStaged(ws.root)
			return nil
		})
		for _, u := range errs {
			e.warning(u.Error())
		}
		if len(errs) > 0 {
			e.warning("Some changes could not be undone. Stop the server and other programs using the" +
				" workspace; the next install, uninstall or update of this workspace tries again.")
		} else {
			// The copies of overridden files saved by the undone writes.
			e.pruneMeta(ws.lock)
		}
		return err
	}

	for _, w := range tx.Complete() {
		e.warning(w.Error())
	}
	e.pruneMeta(final)
	return nil
}

// pruneMeta is what an operation does when it completes: it deletes the
// copies of overridden files and the archives of content packages in .lip
// that the state file lf no longer refers to.
func (e *Engine) pruneMeta(lf *pkgmodel.LockFile) {
	for _, w := range pkgfile.PruneOverrides(e.Dir, lf) {
		e.warning(w.Error())
	}
	e.pruneLocal(lf)
}

// pruneLocal deletes the files of .lip/local that lf does not record as a
// source (prot/lip-workspace.7.scd, "Content packages").
func (e *Engine) pruneLocal(lf *pkgmodel.LockFile) {
	for _, w := range pkgfile.PruneLocal(e.Dir, lf) {
		e.warning(w.Error())
	}
}

// locked is the state file entry of an installed candidate.
func locked(c *candidate, explicit bool, files []string) pkgmodel.LockedPackage {
	source := c.source.String()
	if c.recordRef != "" {
		source = c.recordRef // a content package of levimc.internal (internal.go)
	}
	return pkgmodel.LockedPackage{
		Manifest: c.manifest,
		Variant:  c.variant,
		Explicit: explicit,
		Ref:      source,
		Commit:   commitOf(c),
		Files:    append([]string{}, files...),
	}
}

// lockWith is LockWith: the state file with the given packages and the
// environment.
func lockWith(ws *workspace, packages []pkgmodel.LockedPackage) *pkgmodel.LockFile {
	if packages == nil {
		packages = []pkgmodel.LockedPackage{}
	}
	return &pkgmodel.LockFile{
		Format:   ws.lock.Format,
		Side:     ws.env.Side,
		Platform: ws.env.Platform,
		Game:     ws.lock.Game,
		Packages: packages,
	}
}

// #endregion

// #region Installed packages

// pinnedCandidate is PinnedCandidate: rebuilds an installed package from the
// state file (prot/lip-workspace.7.scd, "Operations"), with
// the package file it records, and the archive of the commit it records for a
// remote repository, otherwise the archive its source names now, opened when
// first needed.
func (e *Engine) pinnedCandidate(ctx context.Context, ws *workspace, p *pkgmodel.LockedPackage) (*candidate, error) {
	c, err := func() (*candidate, error) {
		version, err := semver.ParseStrict(install.LockedVersion(p))
		if err != nil {
			return nil, err
		}
		entry, err := lockedEntry(p, ws.env)
		if err != nil {
			return nil, err
		}
		source, err := parseRecordedSource(p)
		if err != nil {
			return nil, err
		}
		// The packages of CurseForge are in no repository and have no commit,
		// nor have the content packages of levimc.internal (internal.go).
		cf := source.Kind == ref.KindSpec && isCurseForge(source.Target)
		internal := source.Kind == ref.KindSpec && pkgmodel.IsInternalID(source.Target)
		spec := source.Kind == ref.KindSpec && !cf && !internal
		if spec && p.Commit == "" {
			return nil, &pkgfile.LockFormatError{Message: fmt.Sprintf("The entry of '%s' has no \"commit\""+
				" field, which every package from a remote repository (%s) must have.",
				install.LockedIdentity(p), source)}
		}
		commit := ""
		if spec {
			commit = p.Commit
		}
		provider := ws.provider
		src := archive.Defer(func() (archive.Source, error) {
			var h *archiveHandle
			var err error
			if internal {
				locals := installedLocalSources(ws.lock.Packages, source.Target)
				if len(locals) == 0 {
					return nil, unavailablef(nil, "%s is a content package of %s, which comes only from a file"+
						" imported into this instance; import the file again.", source.Target, pkgmodel.InternalDomain)
				}
				plain, perr := locals[0].WithVariant("")
				if perr != nil {
					return nil, perr
				}
				h, err = provider.Open(ctx, plain)
			} else if cf {
				h, err = provider.OpenVersion(ctx, source.Target, specVersion{Version: version, Tag: version.String()})
			} else if spec {
				h, err = provider.OpenCommit(ctx, source.Target, commit)
			} else {
				plain, perr := source.WithVariant("")
				if perr != nil {
					return nil, perr
				}
				h, err = provider.Open(ctx, plain)
			}
			if err != nil {
				return nil, err
			}
			return h.Source, nil
		})
		a := &archiveHandle{Key: p.Ref + " (installed)", Source: src, Commit: commit}
		// fromTooth and pinnedOrigin: compat_legacy_variants.go (false and
		// nothing without it); it may mark p.Manifest, so it comes first.
		fromTooth, origin := ws.pinnedOrigin(p)
		c := ws.resolver.newCandidate(stringMember(p.Manifest, "id"), p.Variant, version, entry, p.Manifest, a,
			source, fromTooth)
		c.installed, c.origin = true, origin // compat_legacy_variants.go
		return c, nil
	}()
	if err == nil {
		return c, nil
	}
	var ie *install.Error
	var lfe *pkgfile.LockFormatError
	extra := " If the file was edited by hand, undo the edit."
	switch {
	case errors.As(err, &ie) && err == error(ie) && ws.env.Platform != ws.lock.Platform:
		extra = fmt.Sprintf(" The workspace was installed for the platform %s; run the package manager without"+
			" --platform, or with that platform.", ws.lock.Platform)
	case errors.As(err, &lfe) && err == error(lfe):
		extra = ""
	}
	return nil, &Error{Msg: fmt.Sprintf("Cannot use the installed package '%s' as the state file %s"+
		" records it, in the environment (%s, %s).%s", install.LockedIdentity(p), pkgmodel.WorkspaceFile,
		ws.env.Side, ws.env.Platform, extra), Err: err, Code: lip.CodeInvalidState}
}

// lockedEntry is McmodInstaller.LockedEntry: the entry of the variant of an
// installed package in its recorded package file for the environment.
func lockedEntry(p *pkgmodel.LockedPackage, env environment) (*pkgmodel.Entry, error) {
	identity, version := install.LockedIdentity(p), install.LockedVersion(p)
	doc, err := pkgfile.Parse(p.Manifest)
	if err != nil {
		return nil, &install.Error{Msg: fmt.Sprintf("The package file that the state file (%s) records"+
			" for %s %s is invalid. If you edited the state file by hand, undo the change.",
			pkgmodel.WorkspaceFile, identity, version), Err: err}
	}
	variant := "the default variant"
	if p.Variant != "" {
		variant = fmt.Sprintf("the variant \"%s\"", p.Variant)
	}
	entry := doc.SelectEntry(p.Variant, env.Side, env.Platform)
	if entry == nil {
		return nil, &install.Error{Msg: fmt.Sprintf("The package file that the state file (%s) records"+
			" for %s %s has no entry of %s for the side %s and the platform %s. If you passed"+
			" --platform, pass the platform the workspace was installed for instead.",
			pkgmodel.WorkspaceFile, identity, version, variant, env.Side, env.Platform)}
	}
	return entry, nil
}

// parseRecordedSource is ParseRecordedSource: the source an entry of the
// state file records.
func parseRecordedSource(p *pkgmodel.LockedPackage) (ref.Ref, error) {
	source, err := ref.Parse(p.Ref, true)
	if err != nil {
		return ref.Ref{}, &pkgfile.LockFormatError{Message: fmt.Sprintf("The state file %s records \"%s\""+
			" in the \"ref\" field of package '%s', which is not a valid package source. If the file was"+
			" edited by hand, undo the edit.", pkgmodel.WorkspaceFile, p.Ref, install.LockedIdentity(p)), Err: err}
	}
	return source, nil
}

// matchInstalled is MatchInstalled (prot/lip-uninstall.1.scd): the indexes of
// the installed packages an uninstall argument names: by identity (ignoring
// ASCII case), or else by source, with the locations compared ignoring ASCII
// case; an argument without a variant matches every variant, and one without
// a ref every ref.
func (e *Engine) matchInstalled(ws *workspace, arg string) ([]int, error) {
	var byIdentity []int
	for i := range ws.lock.Packages {
		if ref.NamesEqual(install.LockedIdentity(&ws.lock.Packages[i]), arg) {
			byIdentity = append(byIdentity, i)
		}
	}
	if len(byIdentity) > 0 {
		return byIdentity, nil
	}

	wanted, err := ref.ParsePackageArgument(arg, ws.root)
	if err != nil {
		return nil, err
	}
	var out []int
	for i := range ws.lock.Packages {
		source, _, ok := ref.TryParse(ws.lock.Packages[i].Ref, true)
		if !ok || source.Kind != wanted.Kind || !ref.NamesEqual(source.Target, wanted.Target) {
			continue
		}
		if wanted.Variant != "" && source.Variant != wanted.Variant {
			continue
		}
		if wanted.GitRef != nil && (source.GitRef == nil || *source.GitRef != *wanted.GitRef) {
			continue
		}
		out = append(out, i)
	}
	return out, nil
}

// #endregion

func explicitIdentities(lf *pkgmodel.LockFile) []string {
	var out []string
	for i := range lf.Packages {
		if lf.Packages[i].Explicit {
			out = append(out, install.LockedIdentity(&lf.Packages[i]))
		}
	}
	return out
}

// isSamePackage reports whether a candidate is the installed package
// (prot/lip-workspace.7.scd, "Operations"): same identity, version and commit.
func isSamePackage(p *pkgmodel.LockedPackage, c *candidate) bool {
	return ref.NamesEqual(install.LockedIdentity(p), c.Identity()) &&
		install.LockedVersion(p) == c.version.String() &&
		strings.EqualFold(p.Commit, commitOf(c))
}

// isSameCandidate is IsSameCandidate: whether two candidates are the same
// package: same identity, version and commit.
func isSameCandidate(a, b *candidate) bool {
	return ref.NamesEqual(a.Identity(), b.Identity()) && a.version.String() == b.version.String() &&
		strings.EqualFold(commitOf(a), commitOf(b))
}

// installedPackage is the first installed package of the identity, or nil.
func installedPackage(lf *pkgmodel.LockFile, identity string) *pkgmodel.LockedPackage {
	for i := range lf.Packages {
		if ref.NamesEqual(install.LockedIdentity(&lf.Packages[i]), identity) {
			return &lf.Packages[i]
		}
	}
	return nil
}

// compareOrdinal compares strings by UTF-16 code units
// (StringComparer.Ordinal).
func compareOrdinal(a, b string) int {
	ua, ub := utf16.Encode([]rune(a)), utf16.Encode([]rune(b))
	return slices.Compare(ua, ub)
}

// commitOf is the commit of a candidate from a remote repository (lowercase
// hex), or "".
func commitOf(c *candidate) string {
	if c.source.Kind != ref.KindSpec {
		return ""
	}
	return strings.ToLower(c.archive.Commit)
}

func stringMember(manifest any, name string) string {
	type getter interface{ Get(string) (any, bool) }
	if o, ok := manifest.(getter); ok {
		if v, ok := o.Get(name); ok {
			if s, ok := v.(string); ok {
				return s
			}
		}
	}
	return ""
}

// stringsMember is the strings of the array member name of a manifest
// object (other items left out), or nil.
func stringsMember(manifest any, name string) []string {
	items, _ := objectMember(manifest, name).([]any)
	var out []string
	for _, item := range items {
		if s, ok := item.(string); ok {
			out = append(out, s)
		}
	}
	return out
}

// objectMember is the member name of a manifest object, or nil.
func objectMember(manifest any, name string) any {
	type getter interface{ Get(string) (any, bool) }
	if o, ok := manifest.(getter); ok {
		if v, ok := o.Get(name); ok {
			return v
		}
	}
	return nil
}

func foldSet(names []string) map[string]bool {
	m := map[string]bool{}
	for _, n := range names {
		m[ref.Fold(n)] = true
	}
	return m
}

func containsIdentity(list []string, identity string) bool {
	for _, v := range list {
		if ref.NamesEqual(v, identity) {
			return true
		}
	}
	return false
}

// hookDecisions are the answers of confirmHooks, by index of the change.
type hookDecisions struct {
	// skip marks the changes whose hook commands do not run.
	skip map[int]bool
	// confirmed is the hooks hash that an install change records as
	// confirmed ("" for none).
	confirmed map[int]string
}

// confirmHooks decides which hook commands of the changes run (lip's
// prot/lip-workspace.7.scd, "Confirming hook commands"): a package that is
// installed with hook commands, or uninstalled with uninstall hook commands,
// needs a confirmation unless the state file records its hooks hash as
// confirmed for the installed package of the same identity. Those are asked
// about once (Options.ConfirmHooks); a dry run names their commands instead.
func (e *Engine) confirmHooks(ctx context.Context, ws *workspace, op operation, cs changeSet) (hookDecisions, error) {
	d := hookDecisions{skip: map[int]bool{}, confirmed: map[int]string{}}
	before := map[string]string{}
	for i := range ws.lock.Packages {
		p := &ws.lock.Packages[i]
		if p.HooksConfirmed != "" {
			before[ref.Fold(install.LockedIdentity(p))] = p.HooksConfirmed
		}
	}
	type pending struct {
		index int
		hash  string
	}
	var need []pending
	var ask []HookConfirmation
	for ci, c := range cs.changes {
		var identity, version string
		var hooks pkgmodel.Hooks
		uninstall := false
		switch c.kind {
		case installChange:
			if c.candidate.entry == nil {
				continue
			}
			identity, version = c.candidate.Identity(), c.candidate.version.String()
			hooks = c.candidate.entry.Hooks
			if !hooks.HasCommands() {
				continue
			}
		case uninstallChange:
			pkg := ws.lock.Packages[c.origin]
			entry, err := lockedEntry(&pkg, ws.env)
			if err != nil {
				return d, err
			}
			identity, version = install.LockedIdentity(&pkg), install.LockedVersion(&pkg)
			hooks, uninstall = entry.Hooks, true
			if !hooks.HasUninstallCommands() {
				continue
			}
		default:
			continue
		}
		hash := pkgmodel.HooksHash(hooks)
		known := before[ref.Fold(identity)] == hash
		if c.kind == installChange && known {
			d.confirmed[ci] = hash
		}
		if op.ignoreScripts || known {
			continue
		}
		need = append(need, pending{ci, hash})
		var commands []string
		add := func(stage string, list []string) {
			for _, cmd := range list {
				commands = append(commands, stage+": "+cmd)
			}
		}
		if uninstall {
			add("pre_uninstall", hooks.PreUninstall)
			add("post_uninstall", hooks.PostUninstall)
		} else {
			add("pre_install", hooks.PreInstall)
			add("post_install", hooks.PostInstall)
			add("pre_uninstall", hooks.PreUninstall)
			add("post_uninstall", hooks.PostUninstall)
		}
		ask = append(ask, HookConfirmation{Identity: identity, Version: version, Uninstall: uninstall, Commands: commands})
	}
	if len(need) == 0 {
		return d, nil
	}
	if op.dryRun {
		for _, a := range ask {
			e.info(fmt.Sprintf("Dry run: would ask whether to run the hook commands of package '%s' version %s: %s",
				a.Identity, a.Version, strings.Join(a.Commands, "; ")))
		}
		return d, nil
	}
	yes := true
	if e.opts.Confirmer != nil {
		var err error
		if yes, err = e.opts.Confirmer.ConfirmHooks(ctx, ask); err != nil {
			return d, err
		}
	}
	for _, n := range need {
		if yes {
			if cs.changes[n.index].kind == installChange {
				d.confirmed[n.index] = n.hash
			}
		} else {
			d.skip[n.index] = true
		}
	}
	if !yes {
		e.warning("The hook commands that were not confirmed are skipped.")
	}
	return d, nil
}
