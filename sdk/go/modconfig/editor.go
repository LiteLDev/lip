package modconfig

import (
	"context"
	"fmt"
	"slices"
	"strconv"

	lip "github.com/LiteLDev/lip/sdk/go"
)

// ConfigEditor applies validated interactive edits to a configuration value
// (prot/lip-sdk.3.scd, "modconfig"). Invalid edits fail with ERR_MODCFG_VALUE.
type ConfigEditor struct {
	Value  Node    `json:"value"`
	Report *Report `json:"report,omitempty"`

	src          SchemaSource
	rel          string
	format       string
	schemaMember bool
}

// Edit opens a ConfigEditor over a previously read configuration file.
func Edit(source SchemaSource, file string, read ReadResult) *ConfigEditor {
	rep := read.Report
	if rep == nil {
		rep = emptyReport()
	}
	hasSchemaMember := false
	if read.Value.Type == typeObject {
		if i := index(&read.Value, "$schema"); i >= 0 && read.Value.Children[i].Type == typeString {
			hasSchemaMember = true
		}
	}
	return &ConfigEditor{
		Value:        cloneNode(read.Value),
		Report:       rep,
		src:          source,
		rel:          file,
		format:       read.Format,
		schemaMember: hasSchemaMember,
	}
}

// IsReadOnly reports whether the JSON Pointer location is read-only ($schema).
func (e *ConfigEditor) IsReadOnly(location string) bool {
	path, ok := parsePointer(location)
	if !ok {
		return false
	}
	return e.schemaMember && len(path) == 1 && path[0] == "$schema"
}

// Set changes the value at JSON Pointer location to value.
func (e *ConfigEditor) Set(location string, value Node) error {
	path, ok := parsePointer(location)
	if !ok {
		return &lip.Error{Code: lip.CodeModcfgValue, Message: fmt.Sprintf("invalid location %q", location)}
	}
	if e.IsReadOnly(location) || (len(path) == 0 && e.schemaMember && !sameSchema(&e.Value, &value)) {
		return &lip.Error{Code: lip.CodeModcfgValue, Message: "location is read-only"}
	}
	after := cloneNode(e.Value)
	if len(path) == 0 {
		after = cloneNode(value)
	} else {
		parent := at(&after, path[:len(path)-1])
		i := index(parent, path[len(path)-1])
		if i < 0 {
			return &lip.Error{Code: lip.CodeModcfgValue, Message: fmt.Sprintf("location %q does not exist", location)}
		}
		parent.Children[i] = cloneNode(value)
	}
	return e.apply(after, location)
}

// AddMember adds key with an empty string value to the object at location.
func (e *ConfigEditor) AddMember(location, key string) error {
	path, ok := parsePointer(location)
	if !ok {
		return &lip.Error{Code: lip.CodeModcfgValue, Message: fmt.Sprintf("invalid location %q", location)}
	}
	if key == "" {
		return &lip.Error{Code: lip.CodeModcfgValue, Message: "member key must not be empty"}
	}
	after := cloneNode(e.Value)
	target := at(&after, path)
	if target == nil || target.Type != typeObject {
		return &lip.Error{Code: lip.CodeModcfgValue, Message: fmt.Sprintf("location %q is not an object", location)}
	}
	if slices.Contains(target.Keys, key) {
		return &lip.Error{Code: lip.CodeModcfgValue, Message: fmt.Sprintf("member %q already exists", key)}
	}
	childLoc := childPointer(location, key)
	if e.IsReadOnly(childLoc) {
		return &lip.Error{Code: lip.CodeModcfgValue, Message: "location is read-only"}
	}
	target.Keys = append(target.Keys, key)
	target.Children = append(target.Children, Node{Type: typeString})
	return e.apply(after, location)
}

// AddElement appends an empty string element to the array at location.
func (e *ConfigEditor) AddElement(location string) error {
	path, ok := parsePointer(location)
	if !ok {
		return &lip.Error{Code: lip.CodeModcfgValue, Message: fmt.Sprintf("invalid location %q", location)}
	}
	after := cloneNode(e.Value)
	target := at(&after, path)
	if target == nil || target.Type != typeArray {
		return &lip.Error{Code: lip.CodeModcfgValue, Message: fmt.Sprintf("location %q is not an array", location)}
	}
	target.Children = append(target.Children, Node{Type: typeString})
	return e.apply(after, location)
}

// Remove deletes the member or element at JSON Pointer location.
func (e *ConfigEditor) Remove(location string) error {
	path, ok := parsePointer(location)
	if !ok || len(path) == 0 {
		return &lip.Error{Code: lip.CodeModcfgValue, Message: fmt.Sprintf("cannot remove location %q", location)}
	}
	if e.IsReadOnly(location) {
		return &lip.Error{Code: lip.CodeModcfgValue, Message: "location is read-only"}
	}
	after := cloneNode(e.Value)
	parentPath := path[:len(path)-1]
	parent := at(&after, parentPath)
	i := index(parent, path[len(path)-1])
	if i < 0 {
		return &lip.Error{Code: lip.CodeModcfgValue, Message: fmt.Sprintf("location %q does not exist", location)}
	}
	if parent.Type == typeObject {
		parent.Keys = slices.Delete(parent.Keys, i, i+1)
	}
	parent.Children = slices.Delete(parent.Children, i, i+1)
	return e.apply(after, jsonPointer(parentPath))
}

func (e *ConfigEditor) apply(after Node, location string) error {
	check, err := Check(context.Background(), e.src, e.rel, e.Value, after, location)
	if err != nil {
		return &lip.Error{Code: lip.CodeModcfgValue, Message: err.Error(), Err: err}
	}
	if check.Reason != nil && *check.Reason != "" {
		return &lip.Error{Code: lip.CodeModcfgValue, Message: *check.Reason}
	}
	e.Value = after
	e.Report = check.Report
	return nil
}

func sameSchema(a, b *Node) bool {
	x, y := at(a, []string{"$schema"}), at(b, []string{"$schema"})
	return x != nil && y != nil && x.Type == y.Type && x.Text == y.Text
}

func at(n *Node, path []string) *Node {
	for _, t := range path {
		i := index(n, t)
		if i < 0 {
			return nil
		}
		n = &n.Children[i]
	}
	return n
}

func index(n *Node, token string) int {
	if n == nil {
		return -1
	}
	switch n.Type {
	case typeObject:
		for i := len(n.Keys) - 1; i >= 0; i-- {
			if n.Keys[i] == token && i < len(n.Children) {
				return i
			}
		}
	case typeArray:
		if i, err := strconv.Atoi(token); err == nil && i >= 0 && i < len(n.Children) &&
			strconv.Itoa(i) == token {
			return i
		}
	}
	return -1
}
