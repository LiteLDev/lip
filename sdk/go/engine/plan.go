package engine

import (
	"context"

	lip "github.com/LiteLDev/lip/sdk/go"
	"github.com/LiteLDev/lip/sdk/go/internal/compat"
	"github.com/LiteLDev/lip/sdk/go/internal/doc"
	"github.com/LiteLDev/lip/sdk/go/internal/install"
	"github.com/LiteLDev/lip/sdk/go/internal/pkgfile"
	"github.com/LiteLDev/lip/sdk/go/internal/pkgmodel"
	"github.com/LiteLDev/lip/sdk/go/internal/ref"
	"github.com/LiteLDev/lip/sdk/go/versions"
)

const (
	actionInstall   = "install"
	actionUninstall = "uninstall"
	actionReplace   = "replace"
	actionMark      = "mark"
)

// PlannedPackage is one planned package or game change (protocol/lip-sdk.3.scd,
// "engine", PlannedPackage): Action is "install", "uninstall", "replace" or
// "mark".
type PlannedPackage struct {
	Identity      string                `json:"identity"`
	Version       string                `json:"version"`
	Action        string                `json:"action"`
	FromToothJSON bool                  `json:"fromToothJson"`
	Game          *versions.GameVersion `json:"game,omitempty"`
}

// Plan computes what Install (or Update when update is true) of requests would
// do without modifying the workspace.
func (e *Engine) Plan(ctx context.Context, requests []string, update bool) ([]PlannedPackage, error) {
	var out []PlannedPackage
	planned := false
	op := operation{
		dryRun: true,
		onPlan: func(ws *workspace, cs changeSet, final *pkgmodel.LockFile) {
			planned = true
			out = plannedPackages(ws, cs, final)
		},
	}
	err := e.configured(ctx, op, func(e *Engine, op operation) error {
		if update {
			return e.updateOp(ctx, requests, op)
		}
		return e.installOp(ctx, requests, op)
	})
	if err == nil && !planned {
		err = &lip.Error{Code: lip.CodeOperationFailed, Message: "internal error: the dry run planned nothing"}
	}
	if err != nil {
		return nil, toLipError(err)
	}
	if out == nil {
		out = []PlannedPackage{}
	}
	return out, nil
}

func plannedPackages(ws *workspace, cs changeSet, final *pkgmodel.LockFile) []PlannedPackage {
	out := []PlannedPackage{}
	if g := cs.game; g != nil {
		action := actionInstall
		if ws.installedGame != "" {
			action = actionReplace
		}
		game := gameOfBuild(g.Version, g.BuildHint)
		ver := game.Release
		if game.Patch != nil && *game.Patch != "" {
			ver = *game.Patch
		}
		out = append(out, PlannedPackage{
			Identity: pkgmodel.MinecraftID,
			Version:  ver,
			Action:   action,
			Game:     &game,
		})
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
		out = append(out, PlannedPackage{
			Identity:      install.LockedIdentity(p),
			Version:       install.LockedVersion(p),
			Action:        actionUninstall,
			FromToothJSON: recordedFromTooth(p),
		})
	}
	for _, c := range cs.changes {
		if c.kind != installChange {
			continue
		}
		key := ref.Fold(c.candidate.Identity())
		action := actionInstall
		if before[key] != nil {
			action = actionReplace
		}
		fromTooth := false
		if p := after[key]; p != nil {
			fromTooth = recordedFromTooth(p)
		}
		out = append(out, PlannedPackage{
			Identity:      c.candidate.Identity(),
			Version:       c.candidate.Version().String(),
			Action:        action,
			FromToothJSON: fromTooth,
		})
	}
	for i := range final.Packages {
		p := &final.Packages[i]
		key := ref.Fold(install.LockedIdentity(p))
		if b := before[key]; b != nil && !reinstalled[key] && b.Explicit != p.Explicit {
			out = append(out, PlannedPackage{
				Identity:      install.LockedIdentity(p),
				Version:       install.LockedVersion(p),
				Action:        actionMark,
				FromToothJSON: recordedFromTooth(b),
			})
		}
	}
	return out
}

func recordedFromTooth(p *pkgmodel.LockedPackage) bool {
	if o, ok := p.Manifest.(*doc.Object); ok {
		if v, ok := o.Get(markerKey); ok {
			return v == compat.ToothFileName
		}
	}
	return false
}

func gameOfBuild(build, hint string) versions.GameVersion {
	g, ok := versions.ParseGame(build)
	if !ok {
		g = versions.GameVersion{Build: build}
	}
	g.BuildHint = hint
	return g
}

// Game returns the game of the workspace, or nil when none is installed
// (protocol/lip-workspace.7.scd, "The game").
func (e *Engine) Game(ctx context.Context) (*versions.GameVersion, error) {
	if ctx != nil {
		if err := ctx.Err(); err != nil {
			return nil, &lip.Error{Code: lip.CodeTaskCancelled, Message: err.Error(), Err: err}
		}
	}
	if e.opts.Game != nil {
		g, err := e.opts.Game.Installed(ctx, e.dir)
		if err != nil {
			if ctx != nil && ctx.Err() != nil {
				return nil, &lip.Error{Code: lip.CodeTaskCancelled, Message: ctx.Err().Error(), Err: ctx.Err()}
			}
			return nil, &hostErr{err: err}
		}
		if g == nil {
			return nil, nil
		}
		out := gameOfBuild(gameString(g), g.BuildHint)
		out.Preview = g.Preview
		return &out, nil
	}
	lf, exists, err := pkgfile.LoadWorkspace(e.dir)
	if err != nil || !exists || lf.Game == nil {
		return nil, toLipError(err)
	}
	out := gameOfBuild(lf.Game.Build, lf.Game.BuildHint)
	return &out, nil
}
