package hosttest

import (
	"context"
	"maps"
	"sync"

	"github.com/LiteLDev/lip/sdk/go/host"
)

// Config is a host.ConfigProvider in memory. When Err is set, every call fails
// with it.
type Config struct {
	Err error

	mu     sync.Mutex
	calls  int
	values map[string]map[string]string
}

var _ host.ConfigProvider = (*Config)(nil)

// NewConfig returns a provider that holds user for the user scope.
func NewConfig(user map[string]string) *Config {
	c := &Config{values: map[string]map[string]string{}}
	c.values[""] = clone(user)
	return c
}

func clone(values map[string]string) map[string]string {
	if values == nil {
		return map[string]string{}
	}
	return maps.Clone(values)
}

// SetWorkspace makes values those of the workspace at path.
func (c *Config) SetWorkspace(path string, values map[string]string) {
	c.mu.Lock()
	defer c.mu.Unlock()
	c.values[path] = clone(values)
}

// Calls is the number of calls by the SDK.
func (c *Config) Calls() int {
	c.mu.Lock()
	defer c.mu.Unlock()
	return c.calls
}

// Values returns what the provider holds for workspace, nil for the user scope.
func (c *Config) Values(workspace *string) map[string]string {
	c.mu.Lock()
	defer c.mu.Unlock()
	return clone(c.of(workspace))
}

func (c *Config) of(workspace *string) map[string]string {
	path := ""
	if workspace != nil {
		path = *workspace
	}
	if c.values[path] == nil {
		c.values[path] = map[string]string{}
	}
	return c.values[path]
}

func (c *Config) call(workspace *string, use func(map[string]string)) error {
	c.mu.Lock()
	defer c.mu.Unlock()
	c.calls++
	if c.Err != nil {
		return c.Err
	}
	use(c.of(workspace))
	return nil
}

func (c *Config) Get(_ context.Context, workspace *string, key string) (value *string, err error) {
	err = c.call(workspace, func(values map[string]string) {
		if v, ok := values[key]; ok {
			value = &v
		}
	})
	return value, err
}

func (c *Config) List(_ context.Context, workspace *string) (out map[string]string, err error) {
	err = c.call(workspace, func(values map[string]string) { out = maps.Clone(values) })
	return out, err
}

func (c *Config) Set(_ context.Context, workspace *string, key, value string) error {
	return c.call(workspace, func(values map[string]string) { values[key] = value })
}

func (c *Config) Delete(_ context.Context, workspace *string, key string) error {
	return c.call(workspace, func(values map[string]string) { delete(values, key) })
}

// Reporter is a host.Reporter that keeps the warnings.
type Reporter struct {
	mu       sync.Mutex
	warnings []string
}

var _ host.Reporter = (*Reporter)(nil)

func (r *Reporter) Info(string)            {}
func (r *Reporter) Success(string)         {}
func (r *Reporter) Error(string)           {}
func (r *Reporter) Progress(host.Progress) {}

func (r *Reporter) Warning(message string) {
	r.mu.Lock()
	defer r.mu.Unlock()
	r.warnings = append(r.warnings, message)
}

// Warnings returns the warnings so far, in order.
func (r *Reporter) Warnings() []string {
	r.mu.Lock()
	defer r.mu.Unlock()
	return append([]string(nil), r.warnings...)
}
