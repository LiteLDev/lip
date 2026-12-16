package engine

import (
	"context"

	"github.com/LiteLDev/lip/sdk/go/compat"
	"github.com/LiteLDev/lip/sdk/go/doc"
	"github.com/LiteLDev/lip/sdk/go/host"
	"github.com/LiteLDev/lip/sdk/go/install"
	"github.com/LiteLDev/lip/sdk/go/pkgfile"
	"github.com/LiteLDev/lip/sdk/go/pkgmodel"
	"github.com/LiteLDev/lip/sdk/go/ref"
)

// PlannedAction is what an operation does to one package (PlannedPackage).
type PlannedAction string

const (
	// ActionInstall: the package is installed; it was not before.
	ActionInstall PlannedAction = "install"
	// ActionUninstall: the package is uninstalled.
	ActionUninstall PlannedAction = "uninstall"
	// ActionReplace: the installed package is installed again: another
	// version, commit or source of the same identity, or its content
	// restored.
	ActionReplace PlannedAction = "replace"
	// ActionMark: only whether the package is explicitly installed changes.
	ActionMark PlannedAction = "mark"
)

// GameVersion is a game (prot/lip-sdk.3.scd, "versions", GameVersion): its
// build as listed, its release and its patch ("" for none), its build hint
// ("", "windows" or "linux") and whether its list names it a preview; the
// lists that an operation reads offer releases only.
type GameVersion struct {
	Build     string `json:"build"`
	Release   string `json:"release"`
	Patch     string `json:"patch,omitempty"`
	BuildHint string `json:"buildHint"`
	Preview   bool   `json:"preview"`
}

// PlannedPackage is one change of an operation (prot/lip-sdk.3.scd,
// "engine", Engine.plan): the identity of the package, or of the game
// (pkgmodel.MinecraftID); the version it is installed at, or that is
// uninstalled; what is done to it; whether its package file is read from a
// tooth.json (prot/lip-compatibility.7.scd, "tooth.json"); and, for the game,
// the game installed or upgraded to.
type PlannedPackage struct {
	Identity      string        `json:"identity"`
	Version       string        `json:"version"`
	Action        PlannedAction `json:"action"`
	FromToothJSON bool          `json:"fromToothJson"`
	Game          *GameVersion  `json:"game,omitempty"`
}

// Plan runs Install (or, with update, Update) of requests as a dry run and
// returns what it would do (step 3 of prot/lip-workspace.7.scd, "Carrying
// out an operation"), so that an application can check it before it runs
// it: the game it installs, first, then the packages it uninstalls, those it
// installs or replaces in installation order, and those of which only
// whether they are explicitly installed changes. It fails as the operation
// would, except that, as a dry run asks the host nothing about the game
// (prot/lip-workspace.7.scd, "The game"), the operation still fails when
// Options.Confirmer declines the game it plans.
func (e *Engine) Plan(ctx context.Context, requests []string, update bool) ([]PlannedPackage, error) {
	var out []PlannedPackage
	planned := false
	options := OperationOptions{DryRun: true, onPlan: func(ws *workspace, cs changeSet, final *pkgmodel.LockFile) {
		planned = true
		out = plannedPackages(ws, cs, final)
	}}
	var err error
	if update {
		err = e.Update(ctx, requests, options)
	} else {
		err = e.Install(ctx, requests, options)
	}
	if err == nil && !planned {
		err = &Error{Msg: "internal error: the dry run planned nothing"}
	}
	if err != nil {
		return nil, err
	}
	if out == nil {
		out = []PlannedPackage{}
	}
	return out, nil
}

// plannedPackages are the changes of an operation (Plan).
func plannedPackages(ws *workspace, cs changeSet, final *pkgmodel.LockFile) []PlannedPackage {
	out := []PlannedPackage{}
	if g := cs.game; g != nil {
		action := ActionInstall
		if ws.installedGame != "" {
			action = ActionReplace
		}
		game := gameOfBuild(g.Version, g.BuildHint)
		out = append(out, PlannedPackage{Identity: pkgmodel.MinecraftID, Version: gameVersionOf(g.Version).Version,
			Action: action, Game: &game})
	}

	before := map[string]*pkgmodel.LockedPackage{}
	for i := range ws.lock.Packages {
		p := &ws.lock.Packages[i]
		before[ref.Fold(install.LockedIdentity(p))] = p
	}
	after := map[string]*pkgmodel.LockedPackage{}
	for i := range final.Packages {
		p := &final.Packages[i]
		after[ref.Fold(install.LockedIdentity(p))] = p
	}
	reinstalled := map[string]bool{}
	for _, c := range cs.changes {
		if c.kind == installChange {
			reinstalled[ref.Fold(c.candidate.Identity())] = true
		}
	}

	for _, c := range cs.changes {
		if c.kind != uninstallChange {
			continue
		}
		p := &ws.lock.Packages[c.origin]
		if reinstalled[ref.Fold(install.LockedIdentity(p))] {
			continue
		}
		out = append(out, PlannedPackage{Identity: install.LockedIdentity(p), Version: install.LockedVersion(p),
			Action: ActionUninstall, FromToothJSON: recordedFromTooth(p)})
	}
	for _, c := range cs.changes {
		if c.kind != installChange {
			continue
		}
		key := ref.Fold(c.candidate.Identity())
		action := ActionInstall
		if before[key] != nil {
			action = ActionReplace
		}
		fromTooth := false
		if p := after[key]; p != nil {
			fromTooth = recordedFromTooth(p)
		}
		out = append(out, PlannedPackage{Identity: c.candidate.Identity(), Version: c.candidate.Version().String(),
			Action: action, FromToothJSON: fromTooth})
	}
	// A package installed again already shows its new explicit installation.
	for i := range final.Packages {
		p := &final.Packages[i]
		key := ref.Fold(install.LockedIdentity(p))
		if b := before[key]; b != nil && !reinstalled[key] && b.Explicit != p.Explicit {
			out = append(out, PlannedPackage{Identity: install.LockedIdentity(p), Version: install.LockedVersion(p),
				Action: ActionMark, FromToothJSON: recordedFromTooth(b)})
		}
	}
	return out
}

// recordedFromTooth reports whether a recorded package file was read from a
// tooth.json, as its marker records it (prot/state.json.5.scd, "The origin
// of a package file"); false when it records nothing.
func recordedFromTooth(p *pkgmodel.LockedPackage) bool {
	if o, ok := p.Manifest.(*doc.Object); ok {
		if v, ok := o.Get(markerKey); ok {
			return v == compat.ToothFileName
		}
	}
	return false
}

// gameOfBuild is the GameVersion of a build of the game with a build hint.
func gameOfBuild(build, hint string) GameVersion {
	release, patch, _ := pkgmodel.ClientGameVersions(build)
	return GameVersion{Build: build, Release: release, Patch: patch, BuildHint: hint}
}

// Game is the game of the workspace (prot/lip-workspace.7.scd, "The game"):
// the one that the host's GameProvider reports, else the one that the state
// file records; nil when there is none.
func (e *Engine) Game(ctx context.Context) (*GameVersion, error) {
	if e.opts.Game != nil {
		g, err := e.opts.Game.Installed(ctx, e.Dir)
		if err != nil {
			return nil, &Error{Msg: host.AppName() + " could not tell which " + gameName +
				" is installed in the workspace.", Err: err}
		}
		if g == nil {
			return nil, nil
		}
		out := gameOfBuild(gameString(g), g.BuildHint)
		return &out, nil
	}
	lf, exists, err := pkgfile.LoadWorkspace(e.Dir)
	if err != nil || !exists || lf.Game == nil {
		return nil, err
	}
	out := gameOfBuild(lf.Game.Build, lf.Game.BuildHint)
	return &out, nil
}
