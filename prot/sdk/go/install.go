// The public API of the Go SDK of lip: this file is normative. It declares
// every exported identifier of this package that the SDK promises, with its
// exact signature; an identifier of the package that is not declared here is
// not part of the API. What the declarations do is defined by the other pages
// of prot/, which the doc comments name.
//
// This is an interface stub, not code: every function and method body is
// { panic("stub") }, struct types list only their exported fields, and this
// file is not part of any Go build (prot/ has no go.mod).

// Package install is the package installer: planning and applying the files
// of packages, file ownership, the view of the workspace, the workspace layout
// and the hook command runner (prot/lip-workspace.7.scd, "Environment and
// layout", "Installing and uninstalling", "Atomicity" and "The .lip
// directory").
//
// An operation first plans every change against one View of the workspace,
// so that every check and every fetch happens before anything changes:
//
//	layout, err := install.PlanLayout(root)        // "Environment and layout": mods/ is created when missing
//	view := install.NewView(layout)
//	plan, err := inst.PlanUninstall(ctx, view, opts, locked, entry)
//	plan, err := inst.PlanInstall(ctx, view, opts, pkg)
//
// checks the layout when a plan may change the workspace
// (Plan.MayChange; a mods that is a link fails), then applies the plans
// through one txn.Transaction (whose Options.Reserved holds the WrittenPaths
// of every plan) and commits it, or rolls it back on the first error:
//
//	install.CheckLayout(layout)                    // "Environment and layout": mods/ is a real directory
//	install.ApplyLayout(tx, layout)
//	owners := inst.Owners(root, installed)
//	result, err := inst.Apply(ctx, tx, plan, owners) // for each plan, in order
//
// Whether a file matching preserve is kept, and what uninstalling deletes,
// are decided when each step runs, after the hook commands before it; each
// write is checked against the write rules and the owners as they are then
// (FileOwners). On Windows paths are checked by their long names, so that an
// 8.3 short name cannot reach .lip or a file of another package.
//
// Planning fails with *Error and changes nothing; Apply fails with *Error too,
// or with the context's error when cancelled. The layout fails with
// *LayoutError. Messages keep the package manager's established wording.
//
// A dry run reports what it would write, keep and delete through
// Installer.Reporter (Info) while planning; the operation-level messages
// ("Dry run: would install …") are the service's.
//
// Measured progress: Apply reports a report.StagePlace bar over the bytes of
// the files it writes (or the files, when a size is unknown), a
// report.StageRemove bar over the files and directories it deletes, and a
// report.StageScripts bar per hook, as the 0.37 engine/workspace did.
//
// Paths are compared ignoring case on Windows and ordinally elsewhere
// (WorkspaceLayout.PathComparer). On Windows, a purge pattern or recorded
// path with a name that ends with '.' or a space, or contains ':', matches
// nothing: Windows cannot hold such a name, and Path.GetFullPath would turn
// it into another path (e.g. "mods./" into mods).
//
// The process handling of DefaultCommandRunner (process tree, job object,
// output pipes, CliWrap's argument escaping) is carried over from the 0.37
// engine/workspace, which this package replaces.
package install // import "github.com/LiteLDev/lip/sdk/go/install"

import (
	"context"
	"io"

	"github.com/LiteLDev/lip/sdk/go/archive"
	"github.com/LiteLDev/lip/sdk/go/packagefile"
)

// WorldName is the world name: the first line of levelname.txt cleaned, or
// else the last segment of the path of the URL without its extension, or
// else "world".
func WorldName(levelName, rawURL string) string { panic("stub") }

// FindWorld is the world of an "mcworld" archive (or a world directory): the
// directory of its level.dat with the fewest segments ("" for the root) and
// the first line of its levelname.txt ("" when it has none); false when it
// has no level.dat.
func FindWorld(src archive.Source) (dir, levelName string, ok bool, err error) { panic("stub") }

// LockedIdentity is LockedPackage.Identity: the "id" of the recorded
// package file, then '#' and the variant when that is not "".
func LockedIdentity(p *packagefile.LockedPackage) string { panic("stub") }

// BedrockLayout is where Bedrock content goes in a workspace: directories
// relative to the workspace root, '/'-separated, without a trailing '/'. A
// launcher whose game keeps its data outside the instance (a shared
// games/com.mojang) gives absolute '/'-separated directories instead: the
// files written below them are recorded by their absolute paths. The zero
// value is not usable; ServerLayout is the layout of a server workspace.
type BedrockLayout struct {
	BehaviorPacks string
	ResourcePacks string
	// SkinPacks is where packs with a "skin_pack" module go; "" writes no
	// skin pack, as on a server.
	SkinPacks string
	// Worlds is where the world of an "mcworld" asset goes; when "",
	// WorldsUnavailable says why an "mcworld" asset cannot be installed.
	Worlds            string
	WorldsUnavailable string
	// TargetWorlds are the world directories (workspace-relative, or
	// absolute below an absolute Worlds) whose pack
	// lists activating packs changes, besides the worlds of the "mcworld"
	// assets of the operation. root is the absolute workspace root.
	TargetWorlds func(root string) ([]string, error)
	// Unavailable, when not "", makes every Bedrock content asset fail with
	// this reason (e.g. a workspace whose game keeps its data elsewhere).
	Unavailable string
}

// CommandRunner runs a hook command (ICommandRunner.Run): command with the
// shell of the OS in the working directory dir, its standard output and
// standard error both written to output. A command that cannot be started
// or exits with a non-zero code is a *CommandFailedError; when ctx is
// cancelled the runner returns ctx.Err().
type CommandRunner func(ctx context.Context, dir, command string, output io.Writer) error
