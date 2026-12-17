// The public API of the Go SDK of lip: this file is normative. It declares
// every exported identifier of this package that the SDK promises, with its
// exact signature; an identifier of the package that is not declared here is
// not part of the API (prot/lip-protocol.7.scd). What the declarations do is
// defined by prot/lip-sdk.3.scd and the other pages of prot/.
//
// This is an interface stub, not code: every function and method body is
// { panic("stub") }, struct types list only their exported fields, and this
// file is not part of any Go build (prot/ has no go.mod).

// Package modconfig reads, validates, edits and saves mod configuration files
// (prot/lip-sdk.3.scd, "modconfig"; prot/lip-tui.1.scd, "Configuration",
// "Schemas").
package modconfig // import "github.com/LiteLDev/lip/sdk/go/modconfig"

import (
	"context"

	"github.com/LiteLDev/lip/sdk/go/host"
)

// SchemaSource identifies a mod directory and host interfaces for loading and
// caching schemas.
type SchemaSource struct {
	ModDirectory string    `json:"modDirectory"`
	Host         host.Host `json:"-"`
}

// Node is an order-preserving JSON/TOML value tree node: Type is "object",
// "array", "string", "number", "boolean" or "null".
type Node struct {
	Type     string   `json:"type"`
	Text     string   `json:"text"`
	Bool     bool     `json:"bool"`
	Keys     []string `json:"keys"`
	Children []Node   `json:"children"`
}

// ReadResult is returned by Read: Format is "json" or "toml".
type ReadResult struct {
	Format      string  `json:"format"`
	Value       Node    `json:"value"`
	SchemaRef   *string `json:"schemaRef,omitempty"`
	SchemaError *string `json:"schemaError,omitempty"`
	Report      *Report `json:"report,omitempty"`
}

// CheckResult is returned by Check: Reason is nil when the change is accepted.
type CheckResult struct {
	Reason *string `json:"reason,omitempty"`
	Report *Report `json:"report,omitempty"`
}

// Report holds schema titles, descriptions and errors keyed by JSON Pointer.
type Report struct {
	Titles       map[string]string  `json:"titles"`
	Descriptions map[string]string  `json:"descriptions"`
	Errors       map[string][]Issue `json:"errors"`
}

// Issue is one schema validation error at a location.
type Issue struct {
	Key     string `json:"key"`
	Message string `json:"message"`
}

// ConfigEditor applies validated interactive edits to a configuration value
// (prot/lip-sdk.3.scd, "modconfig"). Invalid edits fail with ERR_MODCFG_VALUE.
type ConfigEditor struct {
	Value  Node    `json:"value"`
	Report *Report `json:"report,omitempty"`
	// contains filtered or unexported fields
}

func (e *ConfigEditor) Set(location string, value Node) error { panic("stub") }

func (e *ConfigEditor) AddMember(location, key string) error { panic("stub") }

func (e *ConfigEditor) AddElement(location string) error { panic("stub") }

func (e *ConfigEditor) Remove(location string) error { panic("stub") }

func (e *ConfigEditor) IsReadOnly(location string) bool { panic("stub") }

// Files lists the configuration files of modDirectory as '/'-separated
// relative paths.
func Files(modDirectory string) []string { panic("stub") }

// Read reads a mod configuration file and loads its schema.
func Read(ctx context.Context, source SchemaSource, file string) (*ReadResult, error) {
	panic("stub")
}

// Check validates a change from before to after at JSON Pointer location.
func Check(ctx context.Context, source SchemaSource, file string, before, after Node, location string) (*CheckResult, error) {
	panic("stub")
}

// Save writes value to file atomically, preserving TOML comments where
// unchanged.
func Save(ctx context.Context, source SchemaSource, file string, value Node) error {
	panic("stub")
}

// Edit opens a ConfigEditor over a previously read configuration file.
func Edit(source SchemaSource, file string, read ReadResult) *ConfigEditor { panic("stub") }
