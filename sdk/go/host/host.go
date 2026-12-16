// Package host holds what the application that embeds the SDK (the host:
// lip, a launcher) gives the SDK, the host interfaces of lip-sdk(3): the
// Environment the SDK runs in, and the Reporter, Confirmer, CommandRunner and
// GameProvider it calls. The SDK has no platform code of its own: the
// directories, the time zone, the locales, the proxy and the HTTP transport
// are inputs from the Environment.
//
// The name of the host appears in the user-facing messages of the other
// packages ("This is a bug in lip.", "Wait for the other lip command to
// finish").
package host

import (
	"context"
	"io"
	"net/http"
	"net/url"
	"os"
	"strings"
	"sync"

	"github.com/LiteLDev/lip/sdk/go/internal/envproxy"
	"github.com/LiteLDev/lip/sdk/go/report"
)

// DefaultAppName is the application name of the messages when SetAppName was
// not called and the Environment names none.
const DefaultAppName = "lip"

// DefaultUserAgent is the User-Agent of the requests of the SDK when the
// Environment names none.
const DefaultUserAgent = "lip"

// DefaultPlatform is the platform (a .NET runtime identifier) of the
// environment of a workspace when the Environment names none
// (prot/lip-package.7.scd).
const DefaultPlatform = "win-x64"

// Environment is what the host says about the system the SDK runs on. Each
// member is read when the SDK needs it, so the values may change.
type Environment interface {
	// AppName is the name of the host in the messages of the SDK; "" is
	// DefaultAppName.
	AppName() string
	// UserAgent is the User-Agent of the HTTP requests of the SDK; "" is
	// DefaultUserAgent.
	UserAgent() string
	// Platform is the platform of the environment of a workspace, a .NET
	// runtime identifier such as "win-x64"; "" is DefaultPlatform.
	Platform() string
	// ConfigDir, CacheDir, DataDir and StateDir are the directories of the
	// host (prot/lip-userspace.7.scd, "Directories"), absolute; "" when not
	// known, and what needs one then fails.
	ConfigDir() string
	CacheDir() string
	DataDir() string
	StateDir() string
	// TimeZone is the id of the time zone of the user, IANA ("Asia/Shanghai")
	// or Windows ("China Standard Time"), trimmed; "" when not known
	// (prot/config.toml.5.scd, "Region").
	TimeZone() string
	// Locales are the locales of the user, trimmed, in the order of
	// prot/config.toml.5.scd, "Region".
	Locales() []string
	// ProxyFor is the proxy of a request to u; nil means direct.
	ProxyFor(u *url.URL) (*url.URL, error)
	// Getenv is the value of an environment variable of the user; ok is false
	// when it is not set.
	Getenv(name string) (value string, ok bool)
	// Transport sends the HTTP requests of the SDK; nil is Go's default
	// transport with ProxyFor as its proxy.
	Transport() http.RoundTripper
}

// Reporter receives the user-facing messages and the progress of the SDK. It
// must be safe for concurrent use.
type Reporter interface {
	Info(message string)
	Success(message string)
	Warning(message string)
	Error(message string)
	// Progress is one update of a progress bar (report.Progress).
	Progress(p report.Progress)
}

// HookConfirmation is a package whose hook commands need a confirmation:
// installed with hook commands not confirmed before, or uninstalled with
// uninstall hook commands not confirmed before (prot/lip-workspace.7.scd,
// "Confirming hook commands").
type HookConfirmation struct {
	// Identity is the package id, then '#' and the variant when not "".
	Identity string `json:"identity"`
	Version  string `json:"version"`
	// Uninstall is true for a package that the operation uninstalls.
	Uninstall bool `json:"uninstall"`
	// Commands are the hook commands that would run, as "<stage>: <command>".
	Commands []string `json:"commands"`
}

// Confirmer asks the user before the SDK runs hook commands or installs the
// game.
type Confirmer interface {
	// ConfirmHooks asks once for all the packages; false skips their hook
	// commands and the operation goes on.
	ConfirmHooks(ctx context.Context, packages []HookConfirmation) (bool, error)
	// ConfirmGame asks whether to install the game wanted, or to upgrade the
	// game current (nil when the workspace has none) to it, before an
	// install or update that needs it. false fails the operation with
	// ERR_PKG_GAME_VERSION_UNSUPPORTED, changing nothing.
	ConfirmGame(ctx context.Context, current *GameVersion, wanted GameVersion) (bool, error)
}

// CommandRunner runs a hook command (prot/lip-workspace.7.scd, "Running
// programs"): through sh, Wine or cmd, as the host decides.
type CommandRunner interface {
	// Run runs command in dir with the environment variables env
	// ("NAME=value"), added to those of the host, writing its output to
	// output, and returns its exit code. Cancelling ctx stops the command.
	Run(ctx context.Context, dir, command string, env []string, output io.Writer) (exitCode int, err error)
}

// GameVersion is the game of a workspace, the server or the client
// (prot/lip-package.7.scd, "Dependency kinds"), as the state file records it
// (prot/state.json.5.scd, game).
type GameVersion struct {
	// Version is the version the game satisfies dependencies with, such as
	// "1.21.130" or "1.21.130-patch.3".
	Version string `json:"version"`
	// Build is the build of the game, such as "1.21.130.3"; "" when not
	// known.
	Build string `json:"build"`
	// BuildHint is the variant of the game dependency: "" (the host's
	// choice), "windows" or "linux" (the build of the server).
	BuildHint string `json:"build_hint"`
}

// GameProvider installs the game of a workspace: the host's own work, done
// before the transaction of the SDK, after the user agreed
// (Confirmer.ConfirmGame). The SDK never removes the game: uninstalling
// packages leaves it as it is.
type GameProvider interface {
	// Installed is the game installed in the workspace; nil when none is.
	Installed(ctx context.Context, workspace string) (*GameVersion, error)
	// Install installs version of the game in the workspace, replacing the
	// game there. build is the variant of the game dependency, the build to
	// install ("windows", "linux"), or "" for the host's choice.
	Install(ctx context.Context, workspace, version, build string, progress func(report.Progress)) error
}

var (
	mu      sync.RWMutex
	appName string
	env     Environment
)

// SetAppName sets the application name the messages of the SDK use, e.g.
// "LeviLauncher"; "" restores the name of the Environment, else
// DefaultAppName. Call it once at start-up, before the SDK reports anything.
func SetAppName(name string) {
	mu.Lock()
	appName = strings.TrimSpace(name)
	mu.Unlock()
}

// AppName is the application name the messages of the SDK use: the one of
// SetAppName, else the one of the Environment, else DefaultAppName.
func AppName() string {
	mu.RLock()
	name, e := appName, env
	mu.RUnlock()
	if name == "" && e != nil {
		name = strings.TrimSpace(e.AppName())
	}
	if name == "" {
		return DefaultAppName
	}
	return name
}

// SetEnvironment sets the Environment of the SDK; nil restores the default.
// The default Environment reads the environment variables of this process
// (Getenv) and takes the proxy that they name (ProxyFor, the rule of lip(1),
// ENVIRONMENT, without a proxy of the system), and knows nothing else: no
// directory, time zone or locale, which only a host knows. Call it once at
// start-up, before the SDK runs anything.
func SetEnvironment(e Environment) {
	mu.Lock()
	env = e
	mu.Unlock()
}

// Env is the Environment of the SDK (SetEnvironment).
func Env() Environment {
	mu.RLock()
	e := env
	mu.RUnlock()
	if e == nil {
		return none{}
	}
	return e
}

// UserAgent is the User-Agent of the requests of the SDK: the one of the
// Environment, else DefaultUserAgent.
func UserAgent() string {
	if ua := strings.TrimSpace(Env().UserAgent()); ua != "" {
		return ua
	}
	return DefaultUserAgent
}

// Platform is the platform of the environment of a workspace: the one of the
// Environment, else DefaultPlatform.
func Platform() string {
	if p := strings.TrimSpace(Env().Platform()); p != "" {
		return p
	}
	return DefaultPlatform
}

// none is the default Environment.
type none struct{}

func (none) ProxyFor(u *url.URL) (*url.URL, error) { return envproxy.For(u, os.LookupEnv, nil) }
func (none) Getenv(name string) (string, bool)     { return os.LookupEnv(name) }

func (none) AppName() string              { return "" }
func (none) UserAgent() string            { return "" }
func (none) Platform() string             { return "" }
func (none) ConfigDir() string            { return "" }
func (none) CacheDir() string             { return "" }
func (none) DataDir() string              { return "" }
func (none) StateDir() string             { return "" }
func (none) TimeZone() string             { return "" }
func (none) Locales() []string            { return nil }
func (none) Transport() http.RoundTripper { return nil }
