package engine

import (
	"fmt"
	"path/filepath"

	lip "github.com/LiteLDev/lip/sdk/go"
	"github.com/LiteLDev/lip/sdk/go/host"
	"github.com/LiteLDev/lip/sdk/go/install"
	"github.com/LiteLDev/lip/sdk/go/pkgmodel"
)

// EngineOptions are the environment of the operations of an engine
// (prot/lip-sdk.3.scd, "engine"; prot/lip-workspace.7.scd, "Environment and
// layout"): its side, "server" or "client" ("" is "client"); its platform, a
// .NET runtime identifier ("" is the platform the state file records, else
// host.Platform()); the GitHub proxy ("" for none); whether role variants
// are read as an instance reads them (prot/lip-workspace.7.scd, "Role
// variants"); and the directories of the Bedrock content of an instance
// (nil is the layout of a server).
type EngineOptions struct {
	Side               string                 `json:"side"`
	Platform           string                 `json:"platform"`
	GithubProxy        string                 `json:"githubProxy,omitempty"`
	LegacyRoleVariants bool                   `json:"legacyRoleVariants"`
	BedrockLayout      *install.BedrockLayout `json:"bedrockLayout,omitempty"`
}

// Open returns the engine of the workspace at the path workspace for the
// environment of options, which calls the interfaces of h
// (prot/lip-sdk.3.scd, "engine.open"). h.Environment, when not nil, becomes
// the Environment of the SDK (host.SetEnvironment), which is one for the
// process. A side other than "server", "client" and "" fails.
func Open(workspace string, options EngineOptions, h host.Host) (*Engine, error) {
	switch options.Side {
	case "", pkgmodel.SideServer, pkgmodel.SideClient:
	default:
		return nil, &Error{Msg: fmt.Sprintf("The side \"%s\" is neither \"server\" nor \"client\".", options.Side),
			Code: lip.CodeInvalidArgument}
	}
	abs, err := filepath.Abs(workspace)
	if err != nil {
		return nil, &Error{Msg: fmt.Sprintf("Cannot read the path '%s' of the workspace.", workspace), Err: err}
	}
	if h.Environment != nil {
		host.SetEnvironment(h.Environment)
	}
	return New(abs, Options{
		GithubProxy:        options.GithubProxy,
		Side:               options.Side,
		Platform:           options.Platform,
		LegacyRoleVariants: options.LegacyRoleVariants,
		BedrockLayout:      options.BedrockLayout,
		Game:               h.GameProvider,
		Runner:             h.CommandRunner,
		Confirmer:          h.Confirmer,
	}, h.Reporter), nil
}
