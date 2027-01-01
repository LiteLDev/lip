package engine

import (
	"fmt"
	"path/filepath"
	"slices"

	"github.com/LiteLDev/lip/sdk/go/internal/config"
	"github.com/LiteLDev/lip/sdk/go/internal/dirs"
	"github.com/LiteLDev/lip/sdk/go/internal/fetch"
	"github.com/LiteLDev/lip/sdk/go/internal/gitproto"
	"github.com/LiteLDev/lip/sdk/go/internal/host"
	"github.com/LiteLDev/lip/sdk/go/internal/hostenv"
	"github.com/LiteLDev/lip/sdk/go/internal/httpclient"
	"github.com/LiteLDev/lip/sdk/go/internal/install"
	"github.com/LiteLDev/lip/sdk/go/internal/liperr"
	"github.com/LiteLDev/lip/sdk/go/internal/pkgmodel"
)

// New returns an engine of h without a workspace, which carries out what needs
// none and gives the engines of workspaces (At). It fails when h is not valid
// (protocol/lip-sdk.3.scd, "Host").
func New(h host.Host) (*Engine, error) {
	invalid := func(message string) (*Engine, error) {
		return nil, &liperr.Error{Code: liperr.CodeInvalidArgument, Message: message}
	}
	if hostenv.CacheDir(h.Environment) == "" {
		return invalid("The host gives no cache directory.")
	}
	if h.Environment.Transport == nil {
		return invalid("The host gives no HTTP transport.")
	}
	if side := h.Profile.Side; side != pkgmodel.SideServer && side != pkgmodel.SideClient {
		return invalid(fmt.Sprintf("The side \"%s\" is neither \"server\" nor \"client\".", side))
	}
	if h.Profile.Platform == "" {
		return invalid("The host gives no platform.")
	}
	if !config.IsValidGithubProxy(h.Config.GithubProxy) {
		// The value is not shown: it may hold credentials.
		return nil, &liperr.Error{
			Code: liperr.CodeInvalidGithubProxy,
			Message: "The GitHub proxy of the host is not valid; it must be a URL prefix like" +
				" https://example.com/, or empty to reach GitHub directly.",
		}
	}
	return newEngine(h), nil
}

func newEngine(h host.Host) *Engine {
	h.Profile.ProtectedDirs = slices.Clone(h.Profile.ProtectedDirs)
	rep := orNop(h.Reporter)
	client := httpclient.ForEnv(h.Environment)
	cacheDir, appName := dirs.CacheDir(h.Environment), hostenv.AppName(h.Environment)
	cache := fetch.NewHTTPCache(cacheDir, rep)
	cache.AppName = appName
	cache.Shared = true
	e := &Engine{
		host:   h,
		rep:    rep,
		client: client,
		cache:  cache,
		inst: &install.Installer{
			Reporter:      rep,
			Runner:        h.CommandRunner,
			AssetHandler:  h.AssetHandler,
			ProtectedDirs: h.Profile.ProtectedDirs,
			AppName:       appName,
		},
		newID:  newGUID,
		levimc: &levimcClient{client: client},
		state:  &engineState{},
	}
	e.git = &remoteGit{
		client: &gitproto.RemoteClient{
			HTTP:        client,
			GithubProxy: h.Config.GithubProxy,
			TempDir:     cacheDir,
			Objects:     gitproto.SharedObjects,
			Shared:      true,
			UserAgent:   "git/2.0 (" + appName + ")",
			AppName:     appName,
		},
		rep: rep,
		ids: e.barID,
	}
	return e
}

// At returns the engine of a workspace, which shares the clients, the cache and
// what the last plan read with e.
func (e *Engine) At(workspace string) (*Engine, error) {
	abs, err := filepath.Abs(workspace)
	if err != nil {
		return nil, &liperr.Error{
			Code:    liperr.CodeOperationFailed,
			Message: fmt.Sprintf("Cannot read the path '%s' of the workspace.", workspace),
			Err:     err,
		}
	}
	c := *e
	c.dir = abs
	return &c, nil
}
