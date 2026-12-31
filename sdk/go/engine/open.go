package engine

import (
	"fmt"
	"path/filepath"
	"slices"

	lip "github.com/LiteLDev/lip/sdk/go"
	"github.com/LiteLDev/lip/sdk/go/host"
	"github.com/LiteLDev/lip/sdk/go/internal/pkgmodel"
)

// EngineOptions configures the environment of an Engine (protocol/lip-sdk.3.scd,
// "engine"): Side is "server" or "client". Concurrent lets operations on one
// workspace overlap (protocol/lip-sdk.3.scd, "Concurrent operations").
type EngineOptions struct {
	Side               string   `json:"side"`
	Platform           string   `json:"platform"`
	GithubProxy        *string  `json:"githubProxy,omitempty"`
	LegacyRoleVariants bool     `json:"legacyRoleVariants"`
	ProtectedDirs      []string `json:"protectedDirs,omitempty"`
	Concurrent         bool     `json:"concurrent,omitempty"`
}

// Open opens an Engine for workspace in the environment of options with host
// interfaces h (protocol/lip-sdk.3.scd, "engine").
func Open(workspace string, opts EngineOptions, h host.Host) (*Engine, error) {
	switch opts.Side {
	case "", pkgmodel.SideServer, pkgmodel.SideClient:
	default:
		return nil, &lip.Error{
			Code:    lip.CodeInvalidArgument,
			Message: fmt.Sprintf("The side \"%s\" is neither \"server\" nor \"client\".", opts.Side),
		}
	}
	abs, err := filepath.Abs(workspace)
	if err != nil {
		return nil, &lip.Error{
			Code:    lip.CodeOperationFailed,
			Message: fmt.Sprintf("Cannot read the path '%s' of the workspace.", workspace),
			Err:     err,
		}
	}
	proxy := ""
	if opts.GithubProxy != nil {
		proxy = *opts.GithubProxy
	}
	return newEngine(abs, engineOpts{
		GithubProxy:        proxy,
		GithubProxyGiven:   opts.GithubProxy != nil,
		Side:               opts.Side,
		Platform:           opts.Platform,
		LegacyRoleVariants: opts.LegacyRoleVariants,
		ProtectedDirs:      slices.Clone(opts.ProtectedDirs),
		Concurrent:         opts.Concurrent,
		Game:               h.GameProvider,
		Runner:             h.CommandRunner,
		Confirmer:          h.Confirmer,
		AssetHandler:       h.AssetHandler,
		SourceProvider:     h.SourceProvider,
		Config:             h.ConfigProvider,
		Env:                h.Environment,
	}, h.Reporter), nil
}
