package config

import (
	"context"
	"encoding/json"
	"errors"
	"fmt"
	"io/fs"
	"os"
	"path/filepath"
	"slices"
	"strings"
	"sync"

	lip "github.com/LiteLDev/lip/sdk/go"
	"github.com/LiteLDev/lip/sdk/go/host"
	"github.com/LiteLDev/lip/sdk/go/internal/doc"
	"github.com/LiteLDev/lip/sdk/go/internal/fsutil"
	"github.com/LiteLDev/lip/sdk/go/internal/hostenv"
	"github.com/LiteLDev/lip/sdk/go/internal/pkgmodel"
	"github.com/LiteLDev/lip/sdk/go/internal/txn"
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
	boolean    bool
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
		boolean:    true,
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

// ConfigStore reads and writes configuration files of the two scopes
// (protocol/lip-config.1.scd; protocol/config.toml.5.scd).
type ConfigStore struct {
	host      host.Host
	workspace *string
}

var changes sync.Mutex

// Open opens the configuration store using host's config directory and an
// optional workspace path (nil when workspace scope is not used).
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

func (s *ConfigStore) path(scope Scope) (string, error) {
	switch scope {
	case ScopeWorkspace:
		if s.workspace == nil || strings.TrimSpace(*s.workspace) == "" {
			return "", &lip.Error{Code: lip.CodeInvalidArgument, Message: "workspace path is required for workspace scope"}
		}
		abs, err := filepath.Abs(*s.workspace)
		if err != nil {
			return "", &lip.Error{Code: lip.CodeOperationFailed, Message: err.Error(), Err: err}
		}
		return filepath.Join(abs, pkgmodel.MetaDir, fileName), nil
	case ScopeUser:
		dir := hostenv.ConfigDir(s.host.Environment)
		if dir == "" {
			return "", &lip.Error{Code: lip.CodeOperationFailed, Message: "the config directory is not known: the host gives none"}
		}
		return filepath.Join(dir, fileName), nil
	default:
		return "", &lip.Error{Code: lip.CodeInvalidArgument, Message: fmt.Sprintf("unknown scope %q", scope)}
	}
}

func (s *ConfigStore) warnIgnored(path string, err error) {
	if s.host.Reporter != nil {
		s.host.Reporter.Warning("Cannot read the configuration file " + path + ": " + err.Error())
	}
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
	p, err := s.path(scope)
	if err != nil {
		return nil, err
	}
	values, err := s.load(scope, p)
	if err != nil {
		return nil, err
	}
	return valueOf(k, values), nil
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
	p, err := s.path(scope)
	if err != nil {
		return nil, err
	}
	values, err := s.load(scope, p)
	if err != nil {
		return nil, err
	}
	out := make([]Setting, 0, len(defs))
	for _, k := range defs {
		out = append(out, Setting{Key: k.name, Value: valueOf(k, values)})
	}
	return out, nil
}

// Set writes key = value in scope atomically.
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
	return s.change(scope, func(values map[string]string) { values[key] = value })
}

// Delete removes key from scope atomically.
func (s *ConfigStore) Delete(ctx context.Context, scope Scope, key string) error {
	if err := checkCtx(ctx); err != nil {
		return err
	}
	if _, err := keyOf(scope, key); err != nil {
		return err
	}
	return s.change(scope, func(values map[string]string) { delete(values, key) })
}

func (s *ConfigStore) change(scope Scope, edit func(map[string]string)) error {
	p, err := s.path(scope)
	if err != nil {
		return err
	}
	changes.Lock()
	defer changes.Unlock()
	values, err := s.load(scope, p)
	if err != nil {
		return err
	}
	edit(values)
	return s.save(scope, p, values)
}

func valueOf(k keyDef, values map[string]string) *string {
	if v, ok := values[k.name]; ok {
		cp := v
		return &cp
	}
	if k.hasDefault {
		cp := k.def
		return &cp
	}
	return nil
}

func (s *ConfigStore) load(scope Scope, path string) (map[string]string, error) {
	data, err := os.ReadFile(path)
	if errors.Is(err, fs.ErrNotExist) {
		if scope == ScopeWorkspace {
			return map[string]string{}, nil
		}
		return s.migrateLiprc(path)
	}
	if err != nil {
		s.warnIgnored(path, err)
		return map[string]string{}, nil
	}
	values, err := parseFile(scope, data)
	if err != nil {
		s.warnIgnored(path, err)
		return map[string]string{}, nil
	}
	return values, nil
}

func parseFile(scope Scope, data []byte) (map[string]string, error) {
	root, err := doc.ParseTOML(data)
	if err != nil {
		return nil, err
	}
	obj, ok := root.(*doc.Object)
	if !ok {
		return nil, errors.New("it is not a TOML table of configuration keys to their values")
	}
	format, _ := obj.Get(formatKey)
	if n, ok := doc.IntegerMember(format); !ok || n != configFormat {
		return nil, fmt.Errorf("its key %s is missing or not %d; it must be '%s = %d'", formatKey, configFormat, formatKey, configFormat)
	}
	defs, err := keysOf(scope)
	if err != nil {
		return nil, err
	}
	values := map[string]string{}
	for _, k := range defs {
		v, has := obj.Get(k.name)
		if !has {
			continue
		}
		if k.boolean {
			b, isBool := v.(bool)
			if !isBool {
				return nil, fmt.Errorf("its key %s is not valid; it must be %s", k.name, k.expected)
			}
			values[k.name] = fmt.Sprint(b)
			continue
		}
		str, isString := v.(string)
		if !isString || !k.valid(str) {
			return nil, fmt.Errorf("its key %s is not valid; it must be %s", k.name, k.expected)
		}
		values[k.name] = str
	}
	return values, nil
}

func (s *ConfigStore) migrateLiprc(configPath string) (map[string]string, error) {
	liprc := filepath.Join(filepath.Dir(configPath), liprcFileName)
	data, err := os.ReadFile(liprc)
	if errors.Is(err, fs.ErrNotExist) {
		return map[string]string{}, nil
	}
	if err != nil {
		s.warnIgnored(liprc, err)
		return map[string]string{}, nil
	}
	values := map[string]string{}
	root, err := doc.ParseJSON(data, liprcFileName)
	if err == nil {
		obj, isObject := root.(*doc.Object)
		version, hasVersion := any(nil), false
		if isObject {
			version, hasVersion = obj.Get("format_version")
		}
		n, isInt := doc.IntegerMember(version)
		switch {
		case !isObject || (hasVersion && (!isInt || n != 3)):
			err = errors.New("it is not a JSON object whose format_version, when present, is 3, the only lip v0.x" +
				" configuration that can be converted")
		default:
			if v, ok := obj.Get(GithubProxy); ok {
				if str, isString := v.(string); isString {
					values[GithubProxy] = str
				}
			}
		}
	}
	if err != nil {
		s.warnIgnored(liprc, err)
		return map[string]string{}, nil
	}
	if err := s.save(ScopeUser, configPath, values); err != nil {
		return nil, err
	}
	if err := os.Remove(liprc); err != nil && !errors.Is(err, fs.ErrNotExist) {
		return nil, &lip.Error{
			Code:    lip.CodeOperationFailed,
			Message: fmt.Sprintf("converted %s to %s but cannot delete it: %v", liprc, configPath, err),
			Err:     err,
		}
	}
	return values, nil
}

func (s *ConfigStore) save(scope Scope, path string, values map[string]string) error {
	defs, err := keysOf(scope)
	if err != nil {
		return err
	}
	obj := doc.NewObject()
	obj.Set(formatKey, json.Number(fmt.Sprint(configFormat)))
	for _, k := range defs {
		v, ok := values[k.name]
		if !ok || (k.hasDefault && v == k.def) {
			continue
		}
		if k.boolean {
			obj.Set(k.name, v == "true")
		} else {
			obj.Set(k.name, v)
		}
	}
	data, err := doc.MarshalTOML(obj)
	if err != nil {
		return &lip.Error{Code: lip.CodeOperationFailed, Message: err.Error(), Err: err}
	}
	if scope == ScopeWorkspace {
		if err := txn.EnsureMetaDir(filepath.Dir(filepath.Dir(path))); err != nil {
			return &lip.Error{Code: lip.CodeOperationFailed, Message: err.Error(), Err: err}
		}
	}
	if err := fsutil.WriteFileAtomic(path, data, 0o644); err != nil {
		return &lip.Error{
			Code:    lip.CodeOperationFailed,
			Message: fmt.Sprintf("cannot write the configuration file %s; it was not changed: %v", path, err),
			Err:     err,
		}
	}
	return nil
}
