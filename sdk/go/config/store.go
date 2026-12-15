package config

import (
	"encoding/json"
	"errors"
	"fmt"
	"io/fs"
	"os"
	"path/filepath"
	"slices"
	"strings"
	"sync"

	"github.com/LiteLDev/lip/sdk/go/doc"
	"github.com/LiteLDev/lip/sdk/go/internal/fsutil"
	"github.com/LiteLDev/lip/sdk/go/pkgmodel"
	"github.com/LiteLDev/lip/sdk/go/txn"
)

// The configuration keys (protocol/config.toml.md).
const (
	// GithubProxyKey is the user key github_proxy: a URI, or "" to reach
	// GitHub directly; without a default.
	GithubProxyKey = "github_proxy"
	// LanguageKey is the user key language: one of Languages; without a
	// default.
	LanguageKey = "language"
	// RunHooksKey is the user key run_hooks: a boolean, default true.
	RunHooksKey = "run_hooks"
	// RestartKey is the workspace key restart: RestartNever (the default) or
	// RestartOnFailure.
	RestartKey = "restart"
)

// The values of restart.
const (
	RestartNever     = "never"
	RestartOnFailure = "on-failure"
)

// Format is the value of the key format of a configuration file.
const Format = 4

// formatKey is the key that holds Format.
const formatKey = "format"

// LiprcFileName is the configuration file of lip v0.x in the config
// directory (protocol/lip-compatibility.md, "liprc.json").
const LiprcFileName = "liprc.json"

// Languages are the values of language: English, Simplified Chinese and
// Traditional Chinese.
var Languages = []string{"en", "zh-Hans", "zh-Hant"}

// Scope is the scope of a configuration key.
type Scope int

const (
	// ScopeUser is the user configuration, config.toml in the config
	// directory.
	ScopeUser Scope = iota
	// ScopeWorkspace is the workspace configuration, .lip/config.toml in a
	// workspace.
	ScopeWorkspace
)

func (s Scope) String() string {
	if s == ScopeWorkspace {
		return "the workspace configuration"
	}
	return "the user configuration"
}

// key is a configuration key: its default, whether a string is one of its
// values, and how to describe its values. A boolean key holds a TOML boolean,
// read and written here as "true" or "false".
type key struct {
	name       string
	def        string
	hasDefault bool
	boolean    bool
	valid      func(string) bool
	expected   string
}

var (
	githubProxyKey = key{name: GithubProxyKey, valid: IsValidGithubProxy,
		expected: "a URL prefix like https://example.com/, or empty to reach GitHub directly"}
	languageKey = key{name: LanguageKey, valid: func(v string) bool { return slices.Contains(Languages, v) },
		expected: "en, zh-Hans or zh-Hant"}
	runHooksKey = key{name: RunHooksKey, def: "true", hasDefault: true, boolean: true,
		valid: func(v string) bool { return v == "true" || v == "false" }, expected: "true or false"}
	restartKey = key{name: RestartKey, def: RestartNever, hasDefault: true,
		valid:    func(v string) bool { return v == RestartNever || v == RestartOnFailure },
		expected: RestartNever + " or " + RestartOnFailure}
)

func keysOf(scope Scope) []key {
	if scope == ScopeWorkspace {
		return []key{restartKey}
	}
	return []key{githubProxyKey, languageKey, runHooksKey}
}

// Keys returns the configuration keys of a scope, in the order of
// protocol/config.toml.md.
func Keys(scope Scope) []string {
	var out []string
	for _, k := range keysOf(scope) {
		out = append(out, k.name)
	}
	return out
}

// Default returns the default of a key of a scope; ok is false for a key
// without one, or that is not a key of the scope.
func Default(scope Scope, name string) (value string, ok bool) {
	k, err := keyOf(scope, name)
	if err != nil || !k.hasDefault {
		return "", false
	}
	return k.def, true
}

// IsBoolean reports whether a key of a scope holds a boolean, written as
// "true" or "false" by this package.
func IsBoolean(scope Scope, name string) bool {
	k, err := keyOf(scope, name)
	return err == nil && k.boolean
}

// KeyError is the error of a name that is not a configuration key of the
// scope.
type KeyError struct {
	Key   string
	Scope Scope
}

func (e *KeyError) Error() string {
	known := Keys(e.Scope)
	keys := "whose keys are "
	if len(known) == 1 {
		keys = "whose only key is "
	}
	msg := fmt.Sprintf("'%s' is not a key of %s, %s%s.", e.Key, e.Scope, keys, strings.Join(known, " and "))
	other := ScopeUser
	if e.Scope == ScopeUser {
		other = ScopeWorkspace
	}
	if slices.Contains(Keys(other), e.Key) {
		msg += fmt.Sprintf(" %s is a key of %s.", e.Key, other)
	}
	return msg
}

// ValueError is the error of a value that is not valid for its key: a file
// with it would be invalid against the schema of the scope.
type ValueError struct {
	Key   string
	Value string
	// Expected describes the valid values, e.g. "true or false".
	Expected string
}

func (e *ValueError) Error() string {
	return fmt.Sprintf("'%s' is not a valid value of %s: set %s, or delete the key.", e.Value, e.Key, e.Expected)
}

// FileError says why a configuration file is not read: it is unreadable or
// invalid. Store reads such a file as if it gave no key a value
// (protocol/config.toml.md) and reports it to Store.OnIgnored.
type FileError struct {
	Path string
	Err  error
}

func (e *FileError) Error() string {
	return "Cannot read the configuration file " + e.Path + ": " + e.Err.Error()
}

func (e *FileError) Unwrap() error { return e.Err }

func keyOf(scope Scope, name string) (key, error) {
	for _, k := range keysOf(scope) {
		if k.name == name {
			return k, nil
		}
	}
	return key{}, &KeyError{Key: name, Scope: scope}
}

// Validate checks that value is a valid value of the key of the scope: a
// *KeyError for a name that is not a key of the scope, a *ValueError for a
// value that is not one of its values.
func Validate(scope Scope, name, value string) error {
	k, err := keyOf(scope, name)
	if err != nil {
		return err
	}
	if !k.valid(value) {
		return &ValueError{Key: name, Value: value, Expected: k.expected}
	}
	return nil
}

// Setting is a configuration key with its value.
type Setting struct {
	Key string
	// Value is the value of the key: what the file gives it, else its
	// default. It is "" when HasValue is false.
	Value string
	// HasValue is false for a key without a default that the file gives no
	// value.
	HasValue bool
}

// Store reads and writes the configuration files (protocol/config.toml.md).
// The zero value reads the config directory of Dir() and the workspace of
// the current directory.
//
// A configuration file that is missing gives no key a value, and so does one
// that is unreadable or invalid, which is also reported to OnIgnored. When
// config.toml is missing, the user configuration is read from a liprc.json
// of lip v0.x, which is then converted to config.toml
// (protocol/lip-compatibility.md, "liprc.json").
//
// The changes (Set, Delete) of the files by this process are made one at a
// time: each reads the file and writes it whole, atomically.
type Store struct {
	// Dir is the config directory; "" is Dir().
	Dir string
	// WorkspaceRoot is the root of the workspace of ScopeWorkspace; "" is the
	// current directory.
	WorkspaceRoot string
	// DryRun reads a liprc.json without converting it: it writes no
	// config.toml and keeps liprc.json (protocol/lip.md, "Dry run").
	DryRun bool
	// InMainlandChina decides whether the user is in mainland China, for
	// EffectiveGithubProxy; nil is InMainlandChina.
	InMainlandChina func() bool
	// OnIgnored, when not nil, is told about each configuration file (or
	// liprc.json) that cannot be read and is read as giving no key a value.
	// err is a *FileError.
	OnIgnored func(err error)
	// OnMigrated, when not nil, is told that liprc.json was converted to
	// config.toml.
	OnMigrated func(liprc, configToml string)
}

// changes serialises the changes of the configuration files by this process.
var changes sync.Mutex

func (s *Store) dir() string {
	if s.Dir != "" {
		return s.Dir
	}
	return Dir()
}

func (s *Store) root() (string, error) {
	root := s.WorkspaceRoot
	if root == "" {
		var err error
		if root, err = os.Getwd(); err != nil {
			return "", err
		}
	}
	return filepath.Abs(root)
}

// Path returns the configuration file of a scope.
func (s *Store) Path(scope Scope) (string, error) {
	if scope == ScopeWorkspace {
		root, err := s.root()
		if err != nil {
			return "", err
		}
		return filepath.Join(root, pkgmodel.MetaDir, FileName), nil
	}
	dir := s.dir()
	if dir == "" {
		return "", errors.New("the config directory is unknown: neither APPDATA, XDG_CONFIG_HOME nor the home directory is set")
	}
	return filepath.Join(dir, FileName), nil
}

// Values returns the keys of the scope that its file gives a value, with
// their values ("true" or "false" for a boolean). The error is one of
// finding the file or of converting liprc.json, never one of reading a file.
func (s *Store) Values(scope Scope) (map[string]string, error) {
	path, err := s.Path(scope)
	if err != nil {
		return nil, err
	}
	return s.load(scope, path)
}

// Get returns the value of a key of the scope; ok is false when it has no
// value. A name that is not a key of the scope is a *KeyError.
func (s *Store) Get(scope Scope, name string) (value string, ok bool, err error) {
	k, err := keyOf(scope, name)
	if err != nil {
		return "", false, err
	}
	values, err := s.Values(scope)
	if err != nil {
		return "", false, err
	}
	value, ok = valueOf(k, values)
	return value, ok, nil
}

// List returns every key of the scope with its value, in the order of Keys.
func (s *Store) List(scope Scope) ([]Setting, error) {
	values, err := s.Values(scope)
	if err != nil {
		return nil, err
	}
	var out []Setting
	for _, k := range keysOf(scope) {
		v, ok := valueOf(k, values)
		out = append(out, Setting{Key: k.name, Value: v, HasValue: ok})
	}
	return out, nil
}

// Set sets a key of the scope, rewriting its file atomically, with format
// and without the keys at their default. value may be empty. An invalid key
// or value is a *KeyError or *ValueError, and changes nothing.
func (s *Store) Set(scope Scope, name, value string) error {
	if err := Validate(scope, name, value); err != nil {
		return err
	}
	return s.change(scope, func(values map[string]string) { values[name] = value })
}

// Delete removes a key from the file of the scope, so that it takes its
// default or has no value, rewriting the file atomically.
func (s *Store) Delete(scope Scope, name string) error {
	if _, err := keyOf(scope, name); err != nil {
		return err
	}
	return s.change(scope, func(values map[string]string) { delete(values, name) })
}

func (s *Store) change(scope Scope, edit func(map[string]string)) error {
	path, err := s.Path(scope)
	if err != nil {
		return err
	}
	changes.Lock()
	defer changes.Unlock()
	values, err := s.load(scope, path)
	if err != nil {
		return err
	}
	edit(values)
	return s.save(scope, path, values)
}

// GithubProxy returns the value of github_proxy: a URI, or "" to reach
// GitHub directly; configured is false when it has no value.
func (s *Store) GithubProxy() (value string, configured bool, err error) {
	return s.Get(ScopeUser, GithubProxyKey)
}

// EffectiveGithubProxy returns the proxy that the GitHub requests go through
// (EffectiveGithubProxy of github_proxy): "" for none.
func (s *Store) EffectiveGithubProxy() (string, error) {
	value, configured, err := s.GithubProxy()
	if err != nil {
		return "", err
	}
	return EffectiveGithubProxy(value, configured, s.InMainlandChina), nil
}

// Language returns the value of language; ok is false when it has none.
func (s *Store) Language() (value string, ok bool, err error) {
	return s.Get(ScopeUser, LanguageKey)
}

// RunHooks returns the value of run_hooks, true by default.
func (s *Store) RunHooks() (bool, error) {
	v, _, err := s.Get(ScopeUser, RunHooksKey)
	return v != "false", err
}

// Restart returns the value of restart of the workspace, RestartNever by
// default.
func (s *Store) Restart() (string, error) {
	v, _, err := s.Get(ScopeWorkspace, RestartKey)
	return v, err
}

func valueOf(k key, values map[string]string) (string, bool) {
	if v, ok := values[k.name]; ok {
		return v, true
	}
	return k.def, k.hasDefault
}

func (s *Store) ignored(path string, err error) {
	if s.OnIgnored != nil {
		s.OnIgnored(&FileError{Path: path, Err: err})
	}
}

// load returns the keys that the file of the scope gives a value; none when
// the file is missing, unreadable or invalid. A missing user configuration
// is read from liprc.json.
func (s *Store) load(scope Scope, path string) (map[string]string, error) {
	data, err := os.ReadFile(path)
	if errors.Is(err, fs.ErrNotExist) {
		if scope == ScopeWorkspace {
			return map[string]string{}, nil
		}
		return s.migrateLiprc(path)
	}
	if err != nil {
		s.ignored(path, err)
		return map[string]string{}, nil
	}
	values, err := parseFile(scope, data)
	if err != nil {
		s.ignored(path, err)
		return map[string]string{}, nil
	}
	return values, nil
}

// parseFile reads a configuration file of the scope: a TOML file whose
// format is 4, whose configuration keys have valid values. Keys that are not
// configuration keys of the scope are ignored, whatever their value.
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
	if n, ok := doc.IntegerMember(format); !ok || n != Format {
		return nil, fmt.Errorf("its key %s is missing or not %d; it must be '%s = %d'", formatKey, Format, formatKey, Format)
	}
	values := map[string]string{}
	for _, k := range keysOf(scope) {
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

// migrateLiprc reads the user configuration from liprc.json when config.toml
// (configPath) is missing (protocol/lip-compatibility.md, "liprc.json"): a
// JSON object whose format_version, when present, is 3, whose github_proxy,
// when a string, is the value of github_proxy. Unless DryRun, it then writes
// that configuration as config.toml and deletes liprc.json. Any other
// liprc.json is kept, and gives no key a value.
func (s *Store) migrateLiprc(configPath string) (map[string]string, error) {
	liprc := filepath.Join(filepath.Dir(configPath), LiprcFileName)
	data, err := os.ReadFile(liprc)
	if errors.Is(err, fs.ErrNotExist) {
		return map[string]string{}, nil
	}
	if err != nil {
		s.ignored(liprc, err)
		return map[string]string{}, nil
	}
	values := map[string]string{}
	root, err := doc.ParseJSON(data, LiprcFileName)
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
			if v, ok := obj.Get(GithubProxyKey); ok {
				if str, isString := v.(string); isString {
					values[GithubProxyKey] = str
				}
			}
		}
	}
	if err != nil {
		s.ignored(liprc, err)
		return map[string]string{}, nil
	}
	if s.DryRun {
		return values, nil
	}
	if err := s.save(ScopeUser, configPath, values); err != nil {
		return nil, err
	}
	if err := os.Remove(liprc); err != nil && !errors.Is(err, fs.ErrNotExist) {
		return nil, fmt.Errorf("converted %s to %s but cannot delete it: %w", liprc, configPath, err)
	}
	if s.OnMigrated != nil {
		s.OnMigrated(liprc, configPath)
	}
	return values, nil
}

// save writes the file of the scope atomically, with format, without the
// keys at their default. Writing the workspace configuration creates .lip,
// hidden on Windows, when it is missing (protocol/lip-workspace.md, "The
// .lip directory").
func (s *Store) save(scope Scope, path string, values map[string]string) error {
	obj := doc.NewObject()
	obj.Set(formatKey, json.Number(fmt.Sprint(Format)))
	for _, k := range keysOf(scope) {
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
		return err
	}
	if scope == ScopeWorkspace {
		if err := txn.EnsureMetaDir(filepath.Dir(filepath.Dir(path))); err != nil {
			return err
		}
	}
	if err := fsutil.WriteFileAtomic(path, data, 0o644); err != nil {
		return fmt.Errorf("cannot write the configuration file %s; it was not changed: %w", path, err)
	}
	return nil
}
