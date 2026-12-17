// Package modconfig reads, validates, edits and saves mod configuration files
// (prot/lip-sdk.3.scd, "modconfig"; prot/lip-tui.1.scd, "Configuration",
// "Schemas").
package modconfig

import (
	"encoding/json"
	"fmt"
	"slices"
	"strings"

	"github.com/LiteLDev/lip/sdk/go/internal/doc"
)

const (
	typeObject  = "object"
	typeArray   = "array"
	typeString  = "string"
	typeNumber  = "number"
	typeBoolean = "boolean"
	typeNull    = "null"
)

// Node is an order-preserving JSON/TOML value tree node: Type is "object",
// "array", "string", "number", "boolean" or "null".
type Node struct {
	Type     string   `json:"type"`
	Text     string   `json:"text"`
	Bool     bool     `json:"bool"`
	Keys     []string `json:"keys"`
	Children []Node   `json:"children"`
}

func fromDocValue(v any) Node {
	switch t := v.(type) {
	case nil:
		return Node{Type: typeNull}
	case bool:
		return Node{Type: typeBoolean, Bool: t}
	case json.Number:
		return Node{Type: typeNumber, Text: string(t)}
	case string:
		return Node{Type: typeString, Text: t}
	case []any:
		n := Node{Type: typeArray, Children: make([]Node, len(t))}
		for i, e := range t {
			n.Children[i] = fromDocValue(e)
		}
		return n
	case *doc.Object:
		keys := t.Keys()
		n := Node{Type: typeObject, Keys: make([]string, 0, len(keys)), Children: make([]Node, 0, len(keys))}
		for _, k := range keys {
			m, _ := t.Get(k)
			n.Keys = append(n.Keys, k)
			n.Children = append(n.Children, fromDocValue(m))
		}
		return n
	}
	panic(fmt.Sprintf("modconfig: %T is not a JSON value", v))
}

func nodeToDoc(n Node) (any, error) {
	switch n.Type {
	case typeNull:
		return nil, nil
	case typeBoolean:
		return n.Bool, nil
	case typeString:
		return n.Text, nil
	case typeNumber:
		if !validNumber(n.Text) {
			return nil, fmt.Errorf("%q is not a number", n.Text)
		}
		return json.Number(n.Text), nil
	case typeArray:
		out := make([]any, len(n.Children))
		for i, c := range n.Children {
			v, err := nodeToDoc(c)
			if err != nil {
				return nil, err
			}
			out[i] = v
		}
		return out, nil
	case typeObject:
		if len(n.Keys) != len(n.Children) {
			return nil, fmt.Errorf("object keys and members differ")
		}
		o := doc.NewObject()
		for i, k := range n.Keys {
			if o.Has(k) {
				return nil, fmt.Errorf("duplicate key %q", k)
			}
			v, err := nodeToDoc(n.Children[i])
			if err != nil {
				return nil, err
			}
			o.Set(k, v)
		}
		return o, nil
	}
	return nil, fmt.Errorf("unknown node type %q", n.Type)
}

func cloneNode(n Node) Node {
	c := n
	c.Keys = slices.Clone(n.Keys)
	if n.Children != nil {
		c.Children = make([]Node, len(n.Children))
		for i, ch := range n.Children {
			c.Children[i] = cloneNode(ch)
		}
	}
	return c
}

func validNumber(text string) bool {
	d := json.NewDecoder(strings.NewReader(text))
	d.UseNumber()
	var v any
	if err := d.Decode(&v); err != nil {
		return false
	}
	_, ok := v.(json.Number)
	return ok && int(d.InputOffset()) == len(text)
}
