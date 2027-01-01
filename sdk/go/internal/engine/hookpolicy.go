package engine

import (
	"context"

	"github.com/LiteLDev/lip/sdk/go/internal/host"
	"github.com/LiteLDev/lip/sdk/go/internal/versions"
)

type confirmHooksFunc func(ctx context.Context, packages []host.HookConfirmation) (bool, error)

type hookPolicy struct {
	NoHooks bool
	Confirm confirmHooksFunc
}

type hookPolicyKey struct{}

func withHookPolicy(ctx context.Context, p hookPolicy) context.Context {
	return context.WithValue(ctx, hookPolicyKey{}, p)
}

func hookPolicyOf(ctx context.Context) hookPolicy {
	if ctx == nil {
		return hookPolicy{}
	}
	p, _ := ctx.Value(hookPolicyKey{}).(hookPolicy)
	return p
}

func skipHooks(ctx context.Context, runHooks bool) bool {
	return hookPolicyOf(ctx).NoHooks || !runHooks
}

func confirmHooksFor(ctx context.Context, fallback host.Confirmer) host.Confirmer {
	confirm := hookPolicyOf(ctx).Confirm
	if confirm == nil {
		return fallback
	}
	return &policyConfirmer{hooks: confirm, base: fallback}
}

type policyConfirmer struct {
	hooks confirmHooksFunc
	base  host.Confirmer
}

func (c *policyConfirmer) ConfirmHooks(ctx context.Context, packages []host.HookConfirmation) (bool, error) {
	return c.hooks(ctx, packages)
}

func (c *policyConfirmer) ConfirmGame(ctx context.Context, current *versions.GameVersion, wanted versions.GameVersion) (bool, error) {
	if c.base == nil {
		return host.Unattended.ConfirmGame(ctx, current, wanted)
	}
	return c.base.ConfirmGame(ctx, current, wanted)
}
