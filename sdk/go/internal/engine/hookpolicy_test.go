package engine

import (
	"context"
	"testing"

	"github.com/LiteLDev/lip/sdk/go/internal/host"
)

func TestHookPolicyAndRunHooks(t *testing.T) {
	ctx := context.Background()
	if skipHooks(ctx, true) || confirmHooksFor(ctx, nil) != nil {
		t.Fatal("default: hooks run, no question (yes)")
	}
	if !skipHooks(withHookPolicy(ctx, hookPolicy{NoHooks: true}), true) {
		t.Fatal("--no-hooks")
	}
	if !skipHooks(ctx, false) {
		t.Fatal("run_hooks off")
	}
	if !skipHooks(withHookPolicy(ctx, hookPolicy{NoHooks: false}), false) {
		t.Fatal("run_hooks off is not overridden by a policy without --no-hooks")
	}
	asked := 0
	window := testConfirmer{hooks: func(context.Context, []host.HookConfirmation) (bool, error) { asked++; return false, nil }}
	if yes, _ := confirmHooksFor(ctx, window).ConfirmHooks(ctx, nil); yes || asked != 1 {
		t.Fatal("fallback confirmation not used")
	}
	cli := withHookPolicy(ctx, hookPolicy{Confirm: func(context.Context, []host.HookConfirmation) (bool, error) { return true, nil }})
	if yes, _ := confirmHooksFor(cli, window).ConfirmHooks(cli, nil); !yes || asked != 1 {
		t.Fatal("the caller's confirmation wins")
	}
	var none context.Context
	if hookPolicyOf(none).NoHooks {
		t.Fatal("nil context")
	}
	// The result fits Host.Confirmer.
	_ = host.Host{Confirmer: confirmHooksFor(cli, nil)}
}
