package engine

import (
	"fmt"
	"path/filepath"

	lip "github.com/LiteLDev/lip/sdk/go"
	"github.com/LiteLDev/lip/sdk/go/host"
	"github.com/LiteLDev/lip/sdk/go/internal/install"
	"github.com/LiteLDev/lip/sdk/go/internal/pkgmodel"
)

// EngineOptions configures the environment of an Engine (prot/lip-sdk.3.scd,
// "engine"): Side is "server" or "client".
type EngineOptions struct {
	Side               string         `json:"side"`
	Platform           string         `json:"platform"`
	GithubProxy        *string        `json:"githubProxy,omitempty"`
	LegacyRoleVariants bool           `json:"legacyRoleVariants"`
	BedrockLayout      *BedrockLayout `json:"bedrockLayout,omitempty"`
	CurseForgeAPIKey   *string        `json:"curseForgeApiKey,omitempty"`
}

// BedrockLayout specifies the directories of Bedrock content in a workspace
// (prot/lip-workspace.7.scd, "Bedrock content").
type BedrockLayout struct {
	BehaviorPacks           string   `json:"behaviorPacks"`
	ResourcePacks           string   `json:"resourcePacks"`
	SkinPacks               string   `json:"skinPacks"`
	Worlds                  string   `json:"worlds"`
	WorldsUnavailableReason *string  `json:"worldsUnavailableReason,omitempty"`
	TargetWorlds            []string `json:"targetWorlds,omitempty"`
	ActivatesLevel          bool     `json:"activatesLevel"`
	UnavailableReason       *string  `json:"unavailableReason,omitempty"`
}

func toInstallLayout(b *BedrockLayout) *install.BedrockLayout {
	if b == nil {
		return nil
	}
	reason := ""
	if b.UnavailableReason != nil {
		reason = *b.UnavailableReason
	}
	worldsUnavailable := ""
	if b.WorldsUnavailableReason != nil {
		worldsUnavailable = *b.WorldsUnavailableReason
	}
	out := &install.BedrockLayout{
		BehaviorPacks:     b.BehaviorPacks,
		ResourcePacks:     b.ResourcePacks,
		SkinPacks:         b.SkinPacks,
		Worlds:            b.Worlds,
		WorldsUnavailable: worldsUnavailable,
		Unavailable:       reason,
	}
	if len(b.TargetWorlds) > 0 {
		targets := append([]string(nil), b.TargetWorlds...)
		out.TargetWorlds = func(string) ([]string, error) {
			return targets, nil
		}
	} else if b.ActivatesLevel {
		worlds := b.Worlds
		if worlds == "" {
			worlds = "worlds"
		}
		out.TargetWorlds = func(root string) ([]string, error) {
			return []string{worlds + "/" + install.LevelName(root)}, nil
		}
	}
	return out
}

// Open opens an Engine for workspace in the environment of options with host
// interfaces h (prot/lip-sdk.3.scd, "engine").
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
	cfKey := ""
	if opts.CurseForgeAPIKey != nil {
		cfKey = *opts.CurseForgeAPIKey
	}
	return newEngine(abs, engineOpts{
		GithubProxy:        proxy,
		Side:               opts.Side,
		Platform:           opts.Platform,
		LegacyRoleVariants: opts.LegacyRoleVariants,
		BedrockLayout:      toInstallLayout(opts.BedrockLayout),
		CurseForgeAPIKey:   cfKey,
		Game:               h.GameProvider,
		Runner:             h.CommandRunner,
		Confirmer:          h.Confirmer,
		Env:                h.Environment,
	}, h.Reporter), nil
}
