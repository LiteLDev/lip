package engine

import (
	"context"

	"github.com/LiteLDev/lip/sdk/go/config"
	"github.com/LiteLDev/lip/sdk/go/host"
)

// configured carries out run as the user configuration says at the start of the
// operation (protocol/lip-sdk.3.scd, "Configuration of an operation"). run gets a
// copy of the engine with the GitHub proxy of the operation, so that operations
// of one engine do not change each other's.
func (e *Engine) configured(ctx context.Context, op operation, run func(*Engine, operation) error) error {
	if e.opts.Config == nil {
		return run(e, op)
	}
	settings, err := config.Open(host.Host{ConfigProvider: e.opts.Config, Reporter: e.rep}, nil).
		List(ctx, config.ScopeUser)
	if err != nil {
		return &hostErr{err: err}
	}
	proxy := e.opts.GithubProxy
	for _, s := range settings {
		switch s.Key {
		case config.RunHooks:
			if s.Value != nil && *s.Value == "false" {
				op.ignoreScripts = true
			}
		case config.GithubProxy:
			if !e.opts.GithubProxyGiven {
				proxy = config.EffectiveGithubProxy(s.Value, s.Value != nil, s.Value == nil && e.inMainlandChina())
			}
		}
	}
	if proxy == e.opts.GithubProxy {
		return run(e, op)
	}
	c := *e
	c.opts.GithubProxy = proxy
	c.git = c.newRemoteGit()
	return run(&c, op)
}

func (e *Engine) inMainlandChina() bool {
	return e.env != nil && config.IsMainlandChina(e.env.TimeZone(), e.env.Locales())
}
