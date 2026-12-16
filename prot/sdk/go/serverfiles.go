// The public API of the Go SDK of lip: this file is normative. It declares
// every exported identifier of this package that the SDK promises, with its
// exact signature; an identifier of the package that is not declared here is
// not part of the API. What the declarations do is defined by the other pages
// of prot/, which the doc comments name.
//
// This is an interface stub, not code: every function and method body is
// { panic("stub") }, struct types list only their exported fields, and this
// file is not part of any Go build (prot/ has no go.mod).

// Package serverfiles reads and edits the files of the server of a workspace
// that the interface of lip edits (prot/lip-tui.1.scd, "Configuration"):
// server.properties, whose values are replaced in its text and nothing else,
// and the player lists allowlist.json and permissions.json. It works on text:
// reading and writing the files is the caller's.
package serverfiles // import "github.com/LiteLDev/lip/sdk/go/serverfiles"

import (
	"github.com/LiteLDev/lip/sdk/go/modconfig"
)

// FileName is the file of the server's properties, at the workspace root.
const FileName = "server.properties"

// PropertyKind is what a value of server.properties may be, as the comment of
// its property says.
type PropertyKind string

const (
	// KindBoolean is "true" or "false".
	KindBoolean PropertyKind = "boolean"
	// KindChoice is one of the choices.
	KindChoice PropertyKind = "choice"
	// KindInteger is an integer, between Min and Max when they are given.
	KindInteger PropertyKind = "integer"
	// KindText is any text of one line.
	KindText PropertyKind = "text"
)

// PropertyType is the type of a property: its kind, its choices and its
// bounds.
type PropertyType struct {
	Kind    PropertyKind `json:"kind"`
	Choices []string     `json:"choices"`
	// Min and Max bound an integer; nil for no bound.
	Min *int64 `json:"min"`
	Max *int64 `json:"max"`
}

// TextType is the type of a property whose comment gives none.
var TextType = PropertyType{Kind: KindText, Choices: []string{}}

// Check says why value is not a value of the type; nil when it is one.
func (t PropertyType) Check(value string) error { panic("stub") }

// ServerProperty is a property of server.properties: a line that does not
// start with '#' and contains '='.
type ServerProperty struct {
	Key string `json:"key"`
	// Value is the value, as the user changed it.
	Value string `json:"value"`
	// Original is the value read.
	Original string `json:"original"`
	// Comment holds the lines of the comment that follows the property in
	// the file, without their '#', trimmed.
	Comment []string `json:"comment"`
	// Type is the type that the "Allowed values:" line of the comment gives,
	// TextType without one.
	Type PropertyType `json:"type"`
}

// Changed reports whether the value differs from the one read.
func (p *ServerProperty) Changed() bool { panic("stub") }

// Reset gives the property back the value read, whatever its type.
func (p *ServerProperty) Reset() { panic("stub") }

// ServerProperties is server.properties, edited by replacing the values of
// the properties the user changed and nothing else.
type ServerProperties struct {
}

// ParseServerProperties reads the text of server.properties.
func ParseServerProperties(text string) *ServerProperties { panic("stub") }

// Properties are the properties, in the order of the file.
func (s *ServerProperties) Properties() []*ServerProperty { panic("stub") }

// Changed reports whether a property was changed.
func (s *ServerProperties) Changed() bool { panic("stub") }

// Find is the first property of a key; nil when there is none.
func (s *ServerProperties) Find(key string) *ServerProperty { panic("stub") }

// Set sets the value of the first property of the key. It fails, changing
// nothing, when there is none or the value is not of its type.
func (s *ServerProperties) Set(key, value string) error { panic("stub") }

// SetProperty sets the value of a property of this file. It fails, changing
// nothing, when the value is not of its type.
func (s *ServerProperties) SetProperty(p *ServerProperty, value string) error { panic("stub") }

// Serialize is the file with the values of the changed properties replaced,
// every other character kept.
func (s *ServerProperties) Serialize() string { panic("stub") }

// The player lists of the server, at the workspace root: arrays of objects,
// read as [] when the file does not exist (prot/lip-tui.1.scd,
// "Configuration").
const (
	AllowlistFileName   = "allowlist.json"
	PermissionsFileName = "permissions.json"
)

// Permissions are the permissions a player of permissions.json may have.
var Permissions = []string{"operator", "member", "visitor"}

// ParsePlayerList reads one of the player lists: a JSON text that may hold
// comments and trailing commas, which must be an array. nil data is a file
// that does not exist, the empty array.
func ParsePlayerList(data []byte) (*modconfig.Node, error) { panic("stub") }

// SerializePlayerList is the text of the file that holds a player list: a
// JSON file without comments, the members of each object in their order.
func SerializePlayerList(list *modconfig.Node) ([]byte, error) { panic("stub") }

// Allow adds a player to the allowlist, as the server writes one: with
// ignoresPlayerLimit false, the name, and the xuid when it is not "".
func Allow(allowlist *modconfig.Node, name, xuid string) { panic("stub") }

// SetPermission gives a player a permission (one of Permissions): it changes
// the first entry whose xuid is the string xuid, or adds one. Another
// permission fails, changing nothing.
func SetPermission(permissions *modconfig.Node, xuid, permission string) error { panic("stub") }

// PlayerText is the string member of an entry of a player list; "" when it
// has none.
func PlayerText(entry *modconfig.Node, name string) string { panic("stub") }
