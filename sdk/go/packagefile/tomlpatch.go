package packagefile

import (
	"fmt"
	"slices"
	"sort"
	"strings"

	"github.com/LiteLDev/lip/sdk/go/internal/doc"
)

// This file ports TomlPatcher: it changes the text of a TOML file so that it
// represents another value, keeping what it can of the text as it is: the
// comments, the order of the keys and the layout of what did not change. A
// key whose value changed gets the new value in place of the old one; a key
// or a table that is gone is removed with its lines; a new key goes after
// the last key of its table, and a new table after the tables it belongs
// with. What it cannot do makes patchTOML return ok false: the caller writes
// the value whole instead. What it returns always reads back as the new
// value.

// step is a step of a path to a value: the name of a member of an object,
// or the index of an element of an array (name "" and isIndex).
type step struct {
	name    string
	index   int
	isIndex bool
}

func member(name string) step { return step{name: name} }
func element(i int) step      { return step{index: i, isIndex: true} }

func (s step) String() string {
	if s.isIndex {
		return fmt.Sprintf("[%d]", s.index)
	}
	return "." + s.name
}

func pathText(path []step) string {
	var b strings.Builder
	for _, s := range path {
		b.WriteString(s.String())
	}
	return b.String()
}

// tomlContext is a table of the text: the root, a [table], or an element of
// an [[array of tables]], with the path of its value and its keys.
type tomlContext struct {
	path    []step
	table   *doc.TOMLTableSyntax // nil for the root
	items   []doc.TOMLKeyValueSyntax
	removed bool
}

// edit is a change of the text: what replaces the characters from start to
// end. order keeps the insertions at one place in the order they were made.
type edit struct {
	start, end int
	text       string
	order      int
}

type keyRef struct {
	context *tomlContext
	item    doc.TOMLKeyValueSyntax
}

// patchTOML is the text of a TOML file whose value is old, changed to
// represent updated; ok is false when that cannot be done while keeping the
// rest of the text.
func patchTOML(text string, old, updated *doc.Object) (patched string, ok bool) {
	defer func() {
		if recover() != nil {
			patched, ok = "", false
		}
	}()
	p, ok := tryPatch(text, old, updated)
	if !ok {
		return "", false
	}
	read, _, err := doc.ParseTOMLSyntax(p)
	if err != nil || !doc.Equal(read, updated) {
		return "", false
	}
	return p, true
}

func tryPatch(text string, old, updated *doc.Object) (string, bool) {
	_, syntax, err := doc.ParseTOMLSyntax(text)
	if err != nil {
		return "", false
	}
	runes := syntax.Text
	contexts := buildContexts(syntax, old)

	keys := map[string]keyRef{}
	var keyOrder []string
	defined := map[string]bool{}
	for _, c := range contexts {
		define(defined, c.path)
		for _, item := range c.items {
			path := append(slices.Clone(c.path), members(item.Keys)...)
			k := pathText(path)
			if _, seen := keys[k]; !seen {
				keyOrder = append(keyOrder, k)
			}
			keys[k] = keyRef{c, item}
			define(defined, path)
		}
	}

	var edits []edit
	order := 0

	// Tables that are gone.
	for _, c := range contexts {
		if c.table == nil {
			continue
		}
		now, found := get(updated, c.path)
		if !found {
			c.removed = true
			edits = append(edits, edit{lineStart(runes, c.table.Start), c.table.End, "", order})
			order++
		} else if _, ok := now.(*doc.Object); !ok {
			return "", false
		}
	}

	// Keys that are gone or hold another value.
	for _, k := range keyOrder {
		ref := keys[k]
		if ref.context.removed {
			continue
		}
		steps := append(slices.Clone(ref.context.path), members(ref.item.Keys)...)
		before, _ := get(old, steps)
		now, found := get(updated, steps)
		if !found {
			edits = append(edits, edit{lineStart(runes, ref.item.Start), ref.item.End, "", order})
			order++
		} else if !doc.Equal(before, now) {
			inline, err := doc.MarshalTOMLInline(now)
			if err != nil {
				return "", false
			}
			edits = append(edits, edit{ref.item.ValueStart, ref.item.ValueEnd, inline, order})
			order++
		}
	}

	a := &adder{runes: runes, contexts: contexts, keys: keys, defined: defined, updated: updated}
	if !a.add(nil) {
		return "", false
	}
	for _, e := range a.edits {
		e.order += order
		edits = append(edits, e)
	}

	// From the end of the text, so that each edit leaves the places of the
	// others as they are; at one place, what is removed first, then what is
	// inserted, the last insertion first.
	sort.SliceStable(edits, func(i, j int) bool {
		x, y := edits[i], edits[j]
		if x.start != y.start {
			return x.start > y.start
		}
		xr, yr := x.end > x.start, y.end > y.start
		if xr != yr {
			return xr
		}
		return x.order > y.order
	})
	result := slices.Clone(runes)
	for _, e := range edits {
		result = slices.Concat(result[:e.start:e.start], []rune(e.text), result[e.end:])
	}
	return string(result), true
}

func members(names []string) []step {
	out := make([]step, len(names))
	for i, n := range names {
		out[i] = member(n)
	}
	return out
}

// buildContexts is the tables of the text, the root first, each with the
// path of its value in old.
func buildContexts(syntax *doc.TOMLDocumentSyntax, old *doc.Object) []*tomlContext {
	contexts := []*tomlContext{{items: syntax.Items}}
	counts := map[string]int{}
	for i := range syntax.Tables {
		t := &syntax.Tables[i]
		var path []step
		for j, name := range t.Keys {
			path = append(path, member(name))
			last := j == len(t.Keys)-1
			if last && t.Array {
				k := pathText(path)
				index := counts[k]
				counts[k] = index + 1
				path = append(path, element(index))
			} else if !last {
				if v, _ := get(old, path); isArray(v) {
					// A table below an array of tables belongs to its last
					// element so far.
					path = append(path, element(counts[pathText(path)]-1))
				}
			}
		}
		contexts = append(contexts, &tomlContext{path: path, table: t, items: t.Items})
	}
	return contexts
}

func isArray(v any) bool {
	_, ok := v.([]any)
	return ok
}

type adder struct {
	runes    []rune
	contexts []*tomlContext
	keys     map[string]keyRef
	defined  map[string]bool
	updated  *doc.Object
	edits    []edit
	order    int
}

func (a *adder) push(start int, text string) {
	a.edits = append(a.edits, edit{start, start, text, a.order})
	a.order++
}

// add adds what the new value has at path and the text does not define.
func (a *adder) add(path []step) bool {
	v, _ := get(a.updated, path)
	value, ok := v.(*doc.Object)
	if !ok {
		return false
	}
	for _, name := range value.Keys() {
		m, _ := value.Get(name)
		if m == nil {
			return false
		}
		memberPath := append(slices.Clone(path), member(name))
		memberText := pathText(memberPath)
		if _, ok := a.keys[memberText]; ok {
			continue
		}
		if a.defined[memberText] {
			switch t := m.(type) {
			case *doc.Object:
				if !a.add(memberPath) {
					return false
				}
			case []any:
				// Where the new elements of an array of tables go: after the
				// last one of the text, each after the one before it.
				at := -1
				for i, item := range t {
					elementPath := append(slices.Clone(memberPath), element(i))
					if existing := a.find(elementPath); existing != nil {
						if !a.add(elementPath) {
							return false
						}
						at = a.regionEnd(existing)
					} else if o, ok := item.(*doc.Object); ok && at >= 0 {
						if !a.block(at, headers(memberPath), []any{o.Clone()}) {
							return false
						}
					} else {
						return false
					}
				}
			default:
				return false
			}
			continue
		}

		// A member that the text does not define: in the table of its
		// object, as a key or under a header of its own.
		owner := a.find(path)
		headed := doc.IsTOMLHeaded(m)
		switch {
		case owner != nil && !headed:
			end := a.keyEnd(owner)
			inline, err := doc.MarshalTOMLInline(m)
			if err != nil {
				return false
			}
			a.push(end, a.line(end, doc.TOMLKey(name)+" = "+inline+"\n"))
		case owner != nil || !slices.ContainsFunc(path, func(s step) bool { return s.isIndex }):
			at := len(a.runes)
			if owner != nil {
				at = a.regionEnd(owner)
			}
			if headed {
				if !a.block(at, headers(memberPath), doc.Clone(m)) {
					return false
				}
			} else {
				o := doc.NewObject()
				o.Set(name, doc.Clone(m))
				if !a.block(at, headers(path), o) {
					return false
				}
			}
		default:
			return false
		}
	}
	return true
}

// block writes a value under its own header at a place of the text, after
// an empty line.
func (a *adder) block(at int, path []string, value any) bool {
	text, err := doc.MarshalTOMLAt(path, value)
	if err != nil {
		return false
	}
	before := "\n"
	switch {
	case at == 0:
		before = ""
	case a.runes[at-1] != '\n':
		before = "\n\n"
	}
	a.push(at, before+text)
	return true
}

// line is a line inserted at a place of the text, after a line break when
// the text before it does not end with one.
func (a *adder) line(at int, line string) string {
	if at > 0 && a.runes[at-1] != '\n' {
		return "\n" + line
	}
	return line
}

// keyEnd is where a new key of a table goes: after its last key, or after
// its header; for the root, before the first table and the comments above
// it.
func (a *adder) keyEnd(c *tomlContext) int {
	if len(c.items) > 0 {
		return c.items[len(c.items)-1].End
	}
	if c.table != nil {
		return c.table.HeaderEnd
	}
	if len(a.contexts) < 2 {
		return len(a.runes)
	}
	first := a.contexts[1].table
	return lineStart(a.runes, min(first.Start, first.TriviaStart))
}

// regionEnd is the end of what a table holds in the text: of the last table
// after it that is below it, before any table that is not.
func (a *adder) regionEnd(c *tomlContext) int {
	if c.table == nil {
		return len(a.runes)
	}
	index := slices.Index(a.contexts, c)
	last := c
	for i := index + 1; i < len(a.contexts); i++ {
		if !hasPrefix(a.contexts[i].path, c.path) {
			break
		}
		last = a.contexts[i]
	}
	return last.table.End
}

func hasPrefix(path, prefix []step) bool {
	return len(path) >= len(prefix) && slices.Equal(path[:len(prefix)], prefix)
}

func (a *adder) find(path []step) *tomlContext {
	for _, c := range a.contexts {
		if !c.removed && slices.Equal(c.path, path) {
			return c
		}
	}
	return nil
}

// headers is the names of a header: the members of the path, without the
// elements of arrays.
func headers(path []step) []string {
	var out []string
	for _, s := range path {
		if !s.isIndex {
			out = append(out, s.name)
		}
	}
	return out
}

// define marks the path and every path above it as defined by the text.
func define(defined map[string]bool, path []step) {
	for i := 1; i <= len(path); i++ {
		defined[pathText(path[:i])] = true
	}
}

// lineStart is the start of the line of a position when only spaces are
// before it on its line.
func lineStart(runes []rune, offset int) int {
	start := offset
	for start > 0 && (runes[start-1] == ' ' || runes[start-1] == '\t') {
		start--
	}
	if start == 0 || runes[start-1] == '\n' {
		return start
	}
	return offset
}

// get is the value at a path; found is false when there is none.
func get(root any, path []step) (any, bool) {
	node := root
	for _, s := range path {
		switch t := node.(type) {
		case *doc.Object:
			if s.isIndex {
				return nil, false
			}
			v, ok := t.Get(s.name)
			if !ok || v == nil {
				return nil, false
			}
			node = v
		case []any:
			if !s.isIndex || s.index < 0 || s.index >= len(t) {
				return nil, false
			}
			node = t[s.index]
			if node == nil {
				return nil, false
			}
		default:
			return nil, false
		}
	}
	return node, true
}
