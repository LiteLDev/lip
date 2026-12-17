// The public API of the Go SDK of lip: this file is normative. It declares
// every exported identifier of this package that the SDK promises, with its
// exact signature; an identifier of the package that is not declared here is
// not part of the API. What the declarations do is defined by the other pages
// of prot/, which the doc comments name.
//
// This is an interface stub, not code: every function and method body is
// { panic("stub") }, struct types list only their exported fields, and this
// file is not part of any Go build (prot/ has no go.mod).

// Package modconfig reads, checks and writes the configuration files of an
// installed mod, as the interface of lip does (prot/lip-tui.1.scd,
// "Configuration" and "Schemas"): the .json and .toml files below the mod's
// config/ directory and its config.json and config.toml, with an optional
// JSON Schema that describes and checks them. A JSON file may hold comments
// and trailing commas and is written back without them; a TOML file is
// changed only where its value changed, keeping its comments (RenderTOML).
package modconfig // import "github.com/LiteLDev/lip/sdk/go/modconfig"

import (
	"io"
)

// Error codes: stable codes that an application maps to its own texts.
const (
	CodePath  = "ERR_MODCFG_PATH"
	CodeRead  = "ERR_MODCFG_READ"
	CodeParse = "ERR_MODCFG_PARSE"
	CodeValue = "ERR_MODCFG_VALUE"
	CodeWrite = "ERR_MODCFG_WRITE"
)

// Files lists the configuration files of a mod directory, as paths relative
// to it, separated by '/': the .json and .toml files below config/ at any
// depth, and config.json and config.toml directly in it. Entries that are
// links are left out.
func Files(modDir string) []string { panic("stub") }

// Save writes the value of a configuration file, atomically. A JSON file is
// written as a JSON file, which holds no comments. A TOML file keeps its
// comments, and changes only where the value differs (RenderTOML).
func Save(src SchemaSource, rel string, value *Node) error { panic("stub") }

// Node is a JSON value as an editor (such as a web frontend) edits it. It
// keeps the order of the members and the text of numbers, which a
// JavaScript value would not.
//
//	object   Keys[i] names Children[i]
//	array    Children
//	string   Text
//	number   Text, the JSON text of the number
//	boolean  Bool
type Node struct {
	Type     string   `json:"type"`
	Text     string   `json:"text,omitempty"`
	Bool     bool     `json:"bool,omitempty"`
	Keys     []string `json:"keys,omitempty"`
	Children []*Node  `json:"children,omitempty"`
}

// Issue is one error of the validation of a value.
type Issue struct {
	// Key is the keyword and the place in the schema that gave the error.
	Key     string `json:"key"`
	Message string `json:"message"`
}

// Report is what the validation of a value against a schema gives at each
// location, a JSON Pointer ("" is the whole value).
type Report struct {
	Titles       map[string]string  `json:"titles"`
	Descriptions map[string]string  `json:"descriptions"`
	Errors       map[string][]Issue `json:"errors"`
}

// Fetch gets the body of an https URL.
type Fetch func(url string) ([]byte, error)

// FetchHTTPS returns a Fetch that gets an https URL with get, following
// redirects, and reads at most maxSchemaSize bytes.
func FetchHTTPS(get func(url string) (io.ReadCloser, int, error)) Fetch { panic("stub") }

// SchemaSource loads the schemas of a mod.
type SchemaSource struct {
	// ModDir is the mod directory. The schemas that are files are inside it.
	ModDir string
	// Fetch gets an https URL; nil forbids them.
	Fetch Fetch
	// CacheDir keeps what Fetch got (the http-<H> entries of
	// prot/lip-userspace.7.scd, "Cache"), and is used when a request fails.
	// Empty means no cache; an application passes dirs.CacheDir() or the
	// cache directory of lip.
	CacheDir string
}

// Error is an error with a code.
type Error struct {
	Code string
	Err  error
}

func (e *Error) Error() string { panic("stub") }

func (e *Error) Unwrap() error { panic("stub") }

// ReadResult is a configuration file as the editor shows it.
type ReadResult struct {
	Format string `json:"format"`
	Value  *Node  `json:"value"`
	// SchemaRef is the schema reference of the file, empty without a schema.
	SchemaRef string `json:"schemaRef"`
	// SchemaMember says that SchemaRef is the member or the key $schema.
	SchemaMember bool `json:"schemaMember"`
	// SchemaError says why the schema is not used.
	SchemaError string  `json:"schemaError"`
	Report      *Report `json:"report"`
}

// Read reads a configuration file of a mod and loads its schema. A schema
// that cannot be used does not fail it: the file is edited as without one,
// and SchemaError says why.
func Read(src SchemaSource, rel string) (*ReadResult, error) { panic("stub") }

// CheckResult is the result of a change.
type CheckResult struct {
	// Reason says why the change is not taken, in English; empty when it is.
	Reason string `json:"reason"`
	// Null says that the change is not taken because TOML holds no null.
	Null   bool    `json:"null"`
	Report *Report `json:"report"`
}

// Check validates a change of the value of a file, from before to after,
// whose location is the JSON Pointer of the value that changed (of the array,
// for a value added to it or removed from it). The change is not taken when,
// with it, the validation gives an error at the location or below it that it
// does not give without it.
func Check(src SchemaSource, rel string, before, after *Node, location string) (*CheckResult, error) {
	panic("stub")
}

// The editor of a configuration file (lip-sdk(3), "modconfig": set, addMember, addElement, remove, isReadOnly).

// Problem says why an edit of an Editor is not taken.
type Problem string

const (
	// ProblemReadOnly: the place is read-only (Editor.IsReadOnly).
	ProblemReadOnly Problem = "read_only"
	// ProblemTOMLNull: the edit puts a null into a TOML file.
	ProblemTOMLNull Problem = "toml_null"
	// ProblemExists: the object already has the member (Outcome.Name).
	ProblemExists Problem = "exists"
	// ProblemEmptyName: the name of a new member is empty.
	ProblemEmptyName Problem = "empty_name"
	// ProblemSchema: the edit adds a validation error (Outcome.Reason).
	ProblemSchema Problem = "schema"
	// ProblemFailed: the place does not exist or has not the kind the edit
	// needs, or the check failed.
	ProblemFailed Problem = "failed"
)

// Outcome is what became of an edit.
type Outcome struct {
	Taken bool `json:"taken"`
	// Reason says why not, in English, from the schema; "" when taken or
	// when Problem says why.
	Reason string `json:"reason,omitempty"`
	// Problem is "" when taken.
	Problem Problem `json:"problem,omitempty"`
	// Name is the member that exists, for ProblemExists.
	Name string `json:"name,omitempty"`
}

// Editor is one configuration file being edited as a tree: the value, the
// report of its validation, and the edits (change a value, add or remove a
// member or an element). An edit is taken only when it adds no validation
// error at the place it changes or below it (errors the file already had do
// not stop an edit, Check), and a TOML file takes no null. A place is the
// list of member names and indexes from the root to a value; the root is the
// empty place.
type Editor struct {
}

// NewEditor edits the file rel of src as Read read it.
func NewEditor(src SchemaSource, rel string, read *ReadResult) *Editor { panic("stub") }

// Root is the value of the file.
func (e *Editor) Root() *Node { panic("stub") }

// Report is the report of the validation of the value.
func (e *Editor) Report() *Report { panic("stub") }

// IsDirty reports whether an edit was taken since the file was read or saved.
func (e *Editor) IsDirty() bool { panic("stub") }

// IsTOML reports whether the file is a TOML file.
func (e *Editor) IsTOML() bool { panic("stub") }

// Get is the value at a place, nil when there is none.
func (e *Editor) Get(path []string) *Node { panic("stub") }

// IsReadOnly reports whether the value at a place is not to be edited: the
// member $schema of the file, which says where its schema is.
func (e *Editor) IsReadOnly(path []string) bool { panic("stub") }

// Set changes the value at a place to value. A new root keeps the member
// $schema of a file whose schema it names, unchanged.
func (e *Editor) Set(path []string, value *Node) Outcome { panic("stub") }

// AddMember adds the member name with value to the object at a place.
func (e *Editor) AddMember(objectPath []string, name string, value *Node) Outcome { panic("stub") }

// AddElement adds value at the end of the array at a place.
func (e *Editor) AddElement(arrayPath []string, value *Node) Outcome { panic("stub") }

// Remove removes the member or the element at a place.
func (e *Editor) Remove(path []string) Outcome { panic("stub") }

// Save writes the file (Save) and makes the editor not dirty.
func (e *Editor) Save() error { panic("stub") }

// NewValue is a new value of a type (TypeObject, ...), with text for the
// scalars: a boolean is true for "true"; nil when the type is TypeNumber and
// text is not a JSON number. Any other type is a string.
func NewValue(typ, text string) *Node { panic("stub") }

// Clone is a deep copy of the node; nil for nil.
func (n *Node) Clone() *Node { panic("stub") }

// Node types.
const (
	TypeObject  = "object"
	TypeArray   = "array"
	TypeString  = "string"
	TypeNumber  = "number"
	TypeBoolean = "boolean"
	TypeNull    = "null"
)

// FromValue converts a doc value to a Node.
func FromValue(v any) *Node { panic("stub") }

// Value converts a Node to a doc value. It fails for a malformed node.
func (n *Node) Value() (any, error) { panic("stub") }

// EmptyReport is the report of a value that has no schema.
func EmptyReport() *Report { panic("stub") }

// Pointer is the JSON Pointer of a path of members and indexes.
func Pointer(tokens []string) string { panic("stub") }

// Below returns the errors at a location and below it.
func (r *Report) Below(location string) []Issue { panic("stub") }

// Format of a configuration file.
const (
	FormatJSON = "json"
	FormatTOML = "toml"
)

// FormatOf returns the format by the name of the file, or "" for a file that
// is neither JSON nor TOML.
func FormatOf(name string) string { panic("stub") }
