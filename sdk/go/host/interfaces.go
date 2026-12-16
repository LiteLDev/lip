package host

import (
	"context"
	"io"

	"github.com/LiteLDev/lip/sdk/go/report"
)

// The host interfaces: what the SDK asks of the application that embeds it
// (lip, a launcher) for everything that depends on the platform. The SDK has
// no implementation of its own of any of them.

// Reporter receives the messages and the progress of the SDK.
type Reporter = report.Reporter

// GameProvider sets up the game of a workspace: the Bedrock Dedicated Server
// of a server workspace (lip), the client of a client workspace (a
// launcher). It satisfies the virtual dependencies on
// github.com/LiteLDev/minecraft and its legacy alias github.com/LiteLDev/bds,
// which the SDK never resolves from a repository.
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
