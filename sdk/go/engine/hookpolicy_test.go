package engine

import (
	"context"
	"testing"
)

func TestHookPolicyAndRunHooks(t *testing.T) {
	ctx := context.Background()
	if SkipHooks(ctx, true) || ConfirmHooksFor(ctx, nil) != nil {
		t.Fatal("default: hooks run, no question (yes)")
	}
	if !SkipHooks(WithHookPolicy(ctx, HookPolicy{NoHooks: true}), true) {
		t.Fatal("--no-hooks")
	}
	if !SkipHooks(ctx, false) {
		t.Fatal("run_hooks off")
	}
	if !SkipHooks(WithHookPolicy(ctx, HookPolicy{NoHooks: false}), false) {
		t.Fatal("run_hooks off is not overridden by a policy without --no-hooks")
	}
	asked := 0
	window := ConfirmHooksFunc(func(context.Context, []HookConfirmation) (bool, error) { asked++; return false, nil })
	if yes, _ := ConfirmHooksFor(ctx, window).ConfirmHooks(ctx, nil); yes || asked != 1 {
		t.Fatal("fallback confirmation not used")
	}
	cli := WithHookPolicy(ctx, HookPolicy{Confirm: ConfirmHooksFunc(func(context.Context, []HookConfirmation) (bool, error) { return true, nil })})
	if yes, _ := ConfirmHooksFor(cli, window).ConfirmHooks(cli, nil); !yes || asked != 1 {
		t.Fatal("the caller's confirmation wins")
	}
	var none context.Context
	if HookPolicyOf(none).NoHooks {
		t.Fatal("nil context")
	}
	// The result fits Options.Confirmer.
	_ = Options{Confirmer: ConfirmHooksFor(cli, nil)}
}
