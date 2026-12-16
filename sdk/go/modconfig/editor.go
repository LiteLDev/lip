package modconfig

import (
	"slices"
	"strconv"
)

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
	src          SchemaSource
	rel          string
	format       string
	schemaMember bool
	root         *Node
	report       *Report
	dirty        bool
}

// NewEditor edits the file rel of src as Read read it.
func NewEditor(src SchemaSource, rel string, read *ReadResult) *Editor {
	report := read.Report
	if report == nil {
		report = EmptyReport()
	}
	return &Editor{src: src, rel: rel, format: read.Format, schemaMember: read.SchemaMember,
		root: read.Value.Clone(), report: report}
}

// Root is the value of the file.
func (e *Editor) Root() *Node { return e.root }

// Report is the report of the validation of the value.
func (e *Editor) Report() *Report { return e.report }

// IsDirty reports whether an edit was taken since the file was read or saved.
func (e *Editor) IsDirty() bool { return e.dirty }

// IsTOML reports whether the file is a TOML file.
func (e *Editor) IsTOML() bool { return e.format == FormatTOML }

// Get is the value at a place, nil when there is none.
func (e *Editor) Get(path []string) *Node { return at(e.root, path) }

// IsReadOnly reports whether the value at a place is not to be edited: the
// member $schema of the file, which says where its schema is.
func (e *Editor) IsReadOnly(path []string) bool {
	return e.schemaMember && len(path) == 1 && path[0] == "$schema"
}

// Set changes the value at a place to value. A new root keeps the member
// $schema of a file whose schema it names, unchanged.
func (e *Editor) Set(path []string, value *Node) Outcome {
	if e.IsReadOnly(path) || len(path) == 0 && e.schemaMember && !sameSchema(e.root, value) {
		return problem(ProblemReadOnly)
	}
	if value == nil {
		return problem(ProblemFailed)
	}
	after := e.root.Clone()
	if len(path) == 0 {
		after = value.Clone()
	} else {
		parent := at(after, path[:len(path)-1])
		i := index(parent, path[len(path)-1])
		if i < 0 {
			return problem(ProblemFailed)
		}
		parent.Children[i] = value.Clone()
	}
	return e.apply(after, Pointer(path))
}

// AddMember adds the member name with value to the object at a place.
func (e *Editor) AddMember(objectPath []string, name string, value *Node) Outcome {
	after := e.root.Clone()
	target := at(after, objectPath)
	if target == nil || target.Type != TypeObject || value == nil {
		return problem(ProblemFailed)
	}
	if name == "" {
		return problem(ProblemEmptyName)
	}
	if slices.Contains(target.Keys, name) {
		return Outcome{Problem: ProblemExists, Name: name}
	}
	if e.IsReadOnly(append(slices.Clone(objectPath), name)) {
		return problem(ProblemReadOnly)
	}
	target.Keys = append(target.Keys, name)
	target.Children = append(target.Children, value.Clone())
	return e.apply(after, Pointer(objectPath))
}

// AddElement adds value at the end of the array at a place.
func (e *Editor) AddElement(arrayPath []string, value *Node) Outcome {
	after := e.root.Clone()
	target := at(after, arrayPath)
	if target == nil || target.Type != TypeArray || value == nil {
		return problem(ProblemFailed)
	}
	target.Children = append(target.Children, value.Clone())
	return e.apply(after, Pointer(arrayPath))
}

// Remove removes the member or the element at a place.
func (e *Editor) Remove(path []string) Outcome {
	if len(path) == 0 {
		return problem(ProblemFailed)
	}
	if e.IsReadOnly(path) {
		return problem(ProblemReadOnly)
	}
	after := e.root.Clone()
	parentPath := path[:len(path)-1]
	parent := at(after, parentPath)
	i := index(parent, path[len(path)-1])
	if i < 0 {
		return problem(ProblemFailed)
	}
	if parent.Type == TypeObject {
		parent.Keys = slices.Delete(parent.Keys, i, i+1)
	}
	parent.Children = slices.Delete(parent.Children, i, i+1)
	return e.apply(after, Pointer(parentPath))
}

// Save writes the file (Save) and makes the editor not dirty.
func (e *Editor) Save() error {
	if err := Save(e.src, e.rel, e.root); err != nil {
		return err
	}
	e.dirty = false
	return nil
}

func (e *Editor) apply(after *Node, location string) Outcome {
	check, err := Check(e.src, e.rel, e.root, after, location)
	if err != nil {
		return problem(ProblemFailed)
	}
	if check.Null {
		return problem(ProblemTOMLNull)
	}
	if check.Reason != "" {
		return Outcome{Reason: check.Reason, Problem: ProblemSchema}
	}
	e.root, e.report, e.dirty = after, check.Report, true
	return Outcome{Taken: true}
}

func problem(p Problem) Outcome { return Outcome{Problem: p} }

// sameSchema reports whether b has the member $schema of a, the same.
func sameSchema(a, b *Node) bool {
	x, y := at(a, []string{"$schema"}), at(b, []string{"$schema"})
	return x != nil && y != nil && x.Type == y.Type && x.Text == y.Text
}

// NewValue is a new value of a type (TypeObject, ...), with text for the
// scalars: a boolean is true for "true"; nil when the type is TypeNumber and
// text is not a JSON number. Any other type is a string.
func NewValue(typ, text string) *Node {
	switch typ {
	case TypeObject, TypeArray, TypeNull:
		return &Node{Type: typ}
	case TypeBoolean:
		return &Node{Type: TypeBoolean, Bool: text == "true"}
	case TypeNumber:
		if !validNumber(text) {
			return nil
		}
		return &Node{Type: TypeNumber, Text: text}
	}
	return &Node{Type: TypeString, Text: text}
}

// Clone is a deep copy of the node; nil for nil.
func (n *Node) Clone() *Node {
	if n == nil {
		return nil
	}
	c := *n
	c.Keys = slices.Clone(n.Keys)
	if n.Children != nil {
		c.Children = make([]*Node, len(n.Children))
		for i, ch := range n.Children {
			c.Children[i] = ch.Clone()
		}
	}
	return &c
}

// at is the value at a place below n, nil when there is none.
func at(n *Node, path []string) *Node {
	for _, t := range path {
		i := index(n, t)
		if i < 0 {
			return nil
		}
		n = n.Children[i]
	}
	return n
}

// index is the index in n.Children of the member or element token, -1 when
// there is none.
func index(n *Node, token string) int {
	if n == nil {
		return -1
	}
	switch n.Type {
	case TypeObject:
		// The last member of a name is the one a JSON reader keeps.
		for i := len(n.Keys) - 1; i >= 0; i-- {
			if n.Keys[i] == token && i < len(n.Children) {
				return i
			}
		}
	case TypeArray:
		if i, err := strconv.Atoi(token); err == nil && i >= 0 && i < len(n.Children) &&
			strconv.Itoa(i) == token {
			return i
		}
	}
	return -1
}
