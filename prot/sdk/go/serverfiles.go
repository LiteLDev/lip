// The public API of the Go SDK of lip: this file is normative. It declares
// every exported identifier of this package that the SDK promises, with its
// exact signature; an identifier of the package that is not declared here is
// not part of the API (prot/lip-protocol.7.scd). What the declarations do is
// defined by prot/lip-sdk.3.scd and the other pages of prot/.
//
// This is an interface stub, not code: every function and method body is
// { panic("stub") }, struct types list only their exported fields, and this
// file is not part of any Go build (prot/ has no go.mod).

// Package serverfiles provides pure-text operations on server.properties,
// allowlist.json and permissions.json (prot/lip-sdk.3.scd, "serverfiles";
// prot/lip-tui.1.scd, "Configuration").
package serverfiles // import "github.com/LiteLDev/lip/sdk/go/serverfiles"

// PropertyType describes one typed server.properties key: Type is "string",
// "bool", "int" or "enum".
type PropertyType struct {
	Key    string   `json:"key"`
	Type   string   `json:"type"`
	Values []string `json:"values"`
}

// Properties lists the typed server.properties keys edited by the interface.
var Properties []PropertyType

// ServerProperties represents parsed server.properties text.
type ServerProperties struct {
	// contains filtered or unexported fields
}

// ParseProperties parses server.properties; Serialize preserves every
// character outside changed property values.
func ParseProperties(text string) *ServerProperties { panic("stub") }

func (p *ServerProperties) Get(key string) (string, bool) { panic("stub") }

func (p *ServerProperties) Set(key, value string) error { panic("stub") }

func (p *ServerProperties) Serialize() string { panic("stub") }

// Player represents an entry in allowlist.json or permissions.json.
type Player struct {
	Name       string  `json:"name"`
	Xuid       *string `json:"xuid,omitempty"`
	Permission *string `json:"permission,omitempty"`
}

// AddPlayer adds player to list ("allowlist" or "permissions") in JSON text
// and returns the updated JSON text.
func AddPlayer(text, list string, player Player) (string, error) { panic("stub") }

// RemovePlayer removes the player named name from list ("allowlist" or
// "permissions") in JSON text and returns the updated JSON text.
func RemovePlayer(text, list, name string) (string, error) { panic("stub") }
