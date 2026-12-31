package config

import (
	"context"
	"errors"
	"fmt"
	"path/filepath"
	"slices"
	"strings"

	lip "github.com/LiteLDev/lip/sdk/go"
	"github.com/LiteLDev/lip/sdk/go/host"
)

// Scope selects user or workspace configuration (protocol/config.toml.5.scd).
type Scope string

const (
	ScopeUser      Scope = "user"
	ScopeWorkspace Scope = "workspace"
)

// Setting is a configuration key and its effective value (nil when unset
// without a default).
type Setting struct {
	Key   string  `json:"key"`
	Value *string `json:"value,omitempty"`
}

var languages = []string{"en", "zh-Hans", "zh-Hant"}

type keyDef struct {
	name       string
	def        string
	hasDefault bool
	valid      func(string) bool
	expected   string
}

var (
	githubProxyDef = keyDef{
		name:     GithubProxy,
		valid:    IsValidGithubProxy,
		expected: "a URL prefix like https://example.com/, or empty to reach GitHub directly",
	}
	languageDef = keyDef{
		name:     Language,
		valid:    func(v string) bool { return slices.Contains(languages, v) },
		expected: "en, zh-Hans or zh-Hant",
	}
	runHooksDef = keyDef{
		name:       RunHooks,
		def:        "true",
		hasDefault: true,
		valid:      func(v string) bool { return v == "true" || v == "false" },
		expected:   "true or false",
	}
	restartDef = keyDef{
		name:       Restart,
		def:        restartNever,
		hasDefault: true,
		valid:      func(v string) bool { return v == restartNever || v == restartOnFail },
		expected:   restartNever + " or " + restartOnFail,
	}
)

func keysOf(scope Scope) ([]keyDef, error) {
	switch scope {
	case ScopeUser:
		return []keyDef{githubProxyDef, languageDef, runHooksDef}, nil
	case ScopeWorkspace:
		return []keyDef{restartDef}, nil
	default:
		return nil, &lip.Error{Code: lip.CodeInvalidArgument, Message: fmt.Sprintf("unknown scope %q", scope)}
	}
}

func keyOf(scope Scope, name string) (keyDef, error) {
	defs, err := keysOf(scope)
	if err != nil {
		return keyDef{}, err
	}
	for _, k := range defs {
		if k.name == name {
			return k, nil
		}
	}
	return keyDef{}, &lip.Error{
		Code:    lip.CodeInvalidArgument,
		Message: fmt.Sprintf("'%s' is not a key of scope %q", name, scope),
	}
}

// ConfigStore reads and changes the configuration of the two scopes, which the
// host stores (protocol/lip-config.1.scd; protocol/config.toml.5.scd;
// protocol/lip-sdk.3.scd, "Host interfaces", ConfigProvider).
type ConfigStore struct {
	host      host.Host
	workspace *string
}

// Open opens the configuration that h.ConfigProvider stores, with an optional
// workspace path (nil when workspace scope is not used).
func Open(h host.Host, workspace *string) *ConfigStore {
	var ws *string
	if workspace != nil {
		v := *workspace
		ws = &v
	}
	return &ConfigStore{host: h, workspace: ws}
}

func checkCtx(ctx context.Context) error {
	if ctx != nil {
		if err := ctx.Err(); err != nil {
			return &lip.Error{Code: lip.CodeTaskCancelled, Message: err.Error(), Err: err}
		}
	}
	return nil
}

// hostError gives a failure of the provider as the host gave it, a cancellation
// excepted (protocol/lip-sdk.3.scd, "Errors").
func hostError(err error) error {
	if errors.Is(err, context.Canceled) || errors.Is(err, context.DeadlineExceeded) {
		return &lip.Error{Code: lip.CodeTaskCancelled, Message: err.Error(), Err: err}
	}
	return err
}

// target is the workspace argument of the provider for scope.
func (s *ConfigStore) target(scope Scope) (*string, error) {
	if scope != ScopeWorkspace {
		return nil, nil
	}
	if s.workspace == nil || strings.TrimSpace(*s.workspace) == "" {
		return nil, &lip.Error{Code: lip.CodeInvalidArgument, Message: "workspace path is required for workspace scope"}
	}
	abs, err := filepath.Abs(*s.workspace)
	if err != nil {
		return nil, &lip.Error{Code: lip.CodeOperationFailed, Message: err.Error(), Err: err}
	}
	return &abs, nil
}

// valueOf is the value of k when the provider gives stored: its default when
// stored is absent or not valid, which is reported without the value, as it may
// hold credentials.
func (s *ConfigStore) valueOf(k keyDef, stored *string) *string {
	if stored != nil {
		if k.valid(*stored) {
			v := *stored
			return &v
		}
		if s.host.Reporter != nil {
			s.host.Reporter.Warning(fmt.Sprintf(
				"The configured value of %s is not valid and is ignored; it must be %s.", k.name, k.expected))
		}
	}
	if k.hasDefault {
		v := k.def
		return &v
	}
	return nil
}

// Get returns the value of key in scope, or nil when unset without a default.
func (s *ConfigStore) Get(ctx context.Context, scope Scope, key string) (*string, error) {
	if err := checkCtx(ctx); err != nil {
		return nil, err
	}
	k, err := keyOf(scope, key)
	if err != nil {
		return nil, err
	}
	workspace, err := s.target(scope)
	if err != nil {
		return nil, err
	}
	if s.host.ConfigProvider == nil {
		return s.valueOf(k, nil), nil
	}
	stored, err := s.host.ConfigProvider.Get(ctx, workspace, key)
	if err != nil {
		return nil, hostError(err)
	}
	return s.valueOf(k, stored), nil
}

// List returns all keys and values of scope.
func (s *ConfigStore) List(ctx context.Context, scope Scope) ([]Setting, error) {
	if err := checkCtx(ctx); err != nil {
		return nil, err
	}
	defs, err := keysOf(scope)
	if err != nil {
		return nil, err
	}
	workspace, err := s.target(scope)
	if err != nil {
		return nil, err
	}
	var stored map[string]string
	if s.host.ConfigProvider != nil {
		if stored, err = s.host.ConfigProvider.List(ctx, workspace); err != nil {
			return nil, hostError(err)
		}
	}
	out := make([]Setting, 0, len(defs))
	for _, k := range defs {
		var value *string
		if v, ok := stored[k.name]; ok {
			value = &v
		}
		out = append(out, Setting{Key: k.name, Value: s.valueOf(k, value)})
	}
	return out, nil
}

// Set gives key a value in scope.
func (s *ConfigStore) Set(ctx context.Context, scope Scope, key, value string) error {
	if err := checkCtx(ctx); err != nil {
		return err
	}
	k, err := keyOf(scope, key)
	if err != nil {
		return err
	}
	if !k.valid(value) {
		code := lip.CodeInvalidArgument
		if k.name == GithubProxy {
			code = lip.CodeInvalidGithubProxy
		}
		return &lip.Error{
			Code:    code,
			Message: fmt.Sprintf("'%s' is not a valid value of %s: set %s, or delete the key.", value, k.name, k.expected),
		}
	}
	workspace, provider, err := s.changeable(scope)
	if err != nil {
		return err
	}
	return hostError(provider.Set(ctx, workspace, key, value))
}

// Delete removes key from scope.
func (s *ConfigStore) Delete(ctx context.Context, scope Scope, key string) error {
	if err := checkCtx(ctx); err != nil {
		return err
	}
	if _, err := keyOf(scope, key); err != nil {
		return err
	}
	workspace, provider, err := s.changeable(scope)
	if err != nil {
		return err
	}
	return hostError(provider.Delete(ctx, workspace, key))
}

func (s *ConfigStore) changeable(scope Scope) (*string, host.ConfigProvider, error) {
	workspace, err := s.target(scope)
	if err != nil {
		return nil, nil, err
	}
	if s.host.ConfigProvider == nil {
		return nil, nil, &lip.Error{Code: lip.CodeOperationFailed, Message: "the host stores no configuration"}
	}
	return workspace, s.host.ConfigProvider, nil
}
