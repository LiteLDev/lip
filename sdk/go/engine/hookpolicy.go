package engine

import "context"

// ConfirmHooksFunc asks the user, once for all the packages, whether to run
// their hook commands (Options.ConfirmHooks).
type ConfirmHooksFunc func(ctx context.Context, packages []HookConfirmation) (bool, error)

// HookPolicy is how one package operation treats hook commands, as the
// options --no-hooks and --yes of lip do (protocol/lip-install.md and
// protocol/lip-workspace.md, "Confirming hook commands").
type HookPolicy struct {
	// NoHooks runs no hook command (--no-hooks), whatever run_hooks says.
	NoHooks bool
	// Confirm asks about the hook commands that need a confirmation; nil
	// leaves it to the application's default (ConfirmHooksFor). A command
	// given --yes passes one that answers yes.
	Confirm ConfirmHooksFunc
}

type hookPolicyKey struct{}

// WithHookPolicy returns ctx carrying p for the package operations run with
// it.
func WithHookPolicy(ctx context.Context, p HookPolicy) context.Context {
	return context.WithValue(ctx, hookPolicyKey{}, p)
}

// HookPolicyOf returns the HookPolicy that ctx carries; the zero policy (run
// hooks, the default confirmation) when it carries none.
func HookPolicyOf(ctx context.Context) HookPolicy {
	if ctx == nil {
		return HookPolicy{}
	}
	p, _ := ctx.Value(hookPolicyKey{}).(HookPolicy)
	return p
}

// SkipHooks reports whether an operation run with ctx runs no hook command
// (the ignoreScripts argument of Install, Update and Uninstall): run_hooks
// (protocol/config.toml.md) is false, or the policy of ctx says NoHooks.
// runHooks is the value of run_hooks, true by default.
func SkipHooks(ctx context.Context, runHooks bool) bool {
	return HookPolicyOf(ctx).NoHooks || !runHooks
}

// ConfirmHooksFor returns the Options.ConfirmHooks of an operation run with
// ctx: the Confirm of its policy, else fallback (such as the application's
// window asking its user). With neither it returns nil, which answers yes, as
// lip does without a terminal.
func ConfirmHooksFor(ctx context.Context, fallback ConfirmHooksFunc) func(context.Context, []HookConfirmation) (bool, error) {
	confirm := HookPolicyOf(ctx).Confirm
	if confirm == nil {
		confirm = fallback
	}
	if confirm == nil {
		return nil
	}
	return confirm
}
