// The public API of the Go SDK of lip: this file is normative. It declares
// every exported identifier of this package that the SDK promises, with its
// exact signature; an identifier of the package that is not declared here is
// not part of the API. What the declarations do is defined by the other pages
// of prot/, which the doc comments name.
//
// This is an interface stub, not code: every function and method body is
// { panic("stub") }, struct types list only their exported fields, and this
// file is not part of any Go build (prot/ has no go.mod).

// Package host holds what the application that embeds the SDK says about
// itself, and the host interfaces: what the SDK asks of that application for
// everything that depends on the platform (setting up the game, running
// hook commands, reporting, confirming hook commands). Its name appears in
// the user-facing messages of the other packages ("This is a bug in lip.",
// "Wait for the other lip command to finish").
package host // import "github.com/LiteLDev/lip/sdk/go/host"

import (
	"context"
	"io"

	"github.com/LiteLDev/lip/sdk/go/report"
)

// SetAppName sets the application name the messages of the SDK use, e.g.
// "LeviLauncher"; "" restores DefaultAppName. Call it once at start-up,
// before the SDK reports anything.
func SetAppName(name string) { panic("stub") }

// Reporter receives the messages and the progress of the SDK.
type Reporter = report.Reporter

// GameProvider sets up the game of a workspace: the Bedrock Dedicated Server
// of a server workspace (lip), the client of a client workspace (a
// launcher). It satisfies the virtual dependencies on
// github.com/LiteLDev/minecraft and its legacy alias github.com/LiteLDev/bds,
// which the SDK never resolves from a repository (prot/lip-package.7.scd,
// "Dependency kinds").
type GameProvider interface {
	// Installed is the build of the game installed in the workspace (e.g.
	// "1.21.130.3"), "" when it has none.
	Installed(ctx context.Context, workspace string) (string, error)
	// Install installs the build version of the game in the workspace,
	// replacing the one installed. buildHint is the variant of a dependency
	// on github.com/LiteLDev/bds ("windows", "linux"), "" for none.
	Install(ctx context.Context, workspace, version, buildHint string, progress Reporter) error
	// Uninstall removes the game from the workspace.
	Uninstall(ctx context.Context, workspace string, progress Reporter) error
}

// CommandRunner runs a hook command: command with the shell of the host in
// the working directory dir, the environment of the host with env
// ("NAME=value") added, its standard output and standard error both written
// to output. It returns the exit code of the command; an error means it could
// not be run, and ctx.Err() when ctx was cancelled.
type CommandRunner interface {
	Run(ctx context.Context, dir, command string, env []string, output io.Writer) (exitCode int, err error)
}

// HookConfirmation is a package whose hook commands need a confirmation:
// installed with hook commands not confirmed before, or uninstalled with
// uninstall hook commands not confirmed before.
type HookConfirmation struct {
	// Identity is the package id, then '#' and the variant when not "".
	Identity string `json:"identity"`
	Version  string `json:"version"`
	// Uninstall is true for a package that the operation uninstalls.
	Uninstall bool `json:"uninstall"`
	// Commands are the hook commands that would run, as "<stage>: <command>".
	Commands []string `json:"commands"`
}

// Confirmer asks the user, once for all the packages, whether to run their
// hook commands; false skips them and the operation goes on.
type Confirmer interface {
	ConfirmHooks(ctx context.Context, packages []HookConfirmation) (bool, error)
}
