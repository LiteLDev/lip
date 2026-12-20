package compat

import (
	"regexp"
	"sort"
	"strings"
	"unicode"
	"unicode/utf8"

	"github.com/LiteLDev/lip/sdk/go/internal/doc"
	"github.com/LiteLDev/lip/sdk/go/internal/migrate"
)

// This file ports ToothTemplates: it puts the templates of a tooth.json back
// into the package file migrated from it (protocol/lip-compatibility.7.scd,
// "lip pkg migrate"). The migration converts the values of the tooth.json
// as rendered; this finds, in each string of the result, the rendered
// values of the templates of the tooth.json, also after the conversions of
// paths, and writes the templates there instead, with the variable of the
// package id (tooth, or path for formats 1 and 2) renamed to id.
//
// A string is written as a template only when it renders, with the
// top-level members of the result as written as its variables, to the
// string the migration converted; any other string is written as text, in
// an escape block when it holds "{{" or "{%". So the package file read from
// the result is the one migrated.

// templateSource is a template of the tooth.json: its rendered value, and
// its text as a template of lip.toml.
type templateSource struct{ value, template string }

// slot is a string of the result: where it is, and the value the migration
// converted.
type slot struct {
	object *doc.Object
	key    string
	array  []any
	index  int
	value  string
}

func (s slot) write(text string) {
	if s.object != nil {
		s.object.Set(s.key, text)
	} else {
		s.array[s.index] = text
	}
}

// RestoreTemplates is ToothTemplates.Restore: a copy of the migrated package
// file with its strings written as templates where they can be. tooth is
// the tooth.json as read (a doc value).
func RestoreTemplates(migrated *doc.Object, tooth any) *doc.Object {
	sources := templateSources(tooth)
	result := migrated.Clone()
	var slots []slot
	collectSlots(result, &slots)

	written := make([]string, len(slots))
	for i, s := range slots {
		if c, ok := candidate(s.value, sources); ok {
			written[i] = c
		} else {
			written[i] = templateText(s.value)
		}
		s.write(written[i])
	}

	// A template may use a top-level member that is itself written as a
	// template, so they are checked until none changes. Each change writes
	// a template as text, so this ends.
	for changed := true; changed; {
		changed = false
		for i, s := range slots {
			if written[i] == templateText(s.value) {
				continue
			}
			if r, err := migrate.RenderTemplate(written[i], result); err != nil || r != s.value {
				written[i] = templateText(s.value)
				s.write(written[i])
				changed = true
			}
		}
	}

	// The whole file read back is the one migrated; were it not, the
	// strings are written as text.
	if read, err := migrate.RenderDocument(result); err != nil || !doc.Equal(read, migrated) {
		for _, s := range slots {
			s.write(templateText(s.value))
		}
	}
	return result
}

var dollarVariable = regexp.MustCompile(`\$\(([^)]+?)\)`)

// templateSources are the templates of the tooth.json, each with its value
// rendered as lip v0.37.0 rendered it: for format 3, with the members of the
// root as variables; for formats 1 and 2, with $(variable) read as
// {{variable}}, and the variables version and path. Longer values first.
func templateSources(tooth any) []templateSource {
	fv, _ := FormatVersion(tooth)
	v3 := fv == 3
	model := tooth
	if !v3 {
		o, _ := tooth.(*doc.Object)
		m := doc.NewObject()
		version, _ := stringMember(o, "version")
		path, _ := stringMember(o, "tooth")
		m.Set("version", version)
		m.Set("path", path)
		model = m
	}
	var texts []string
	collectStrings(tooth, &texts)
	seen := map[string]bool{}
	var sources []templateSource
	for _, text := range texts {
		if seen[text] {
			continue
		}
		seen[text] = true
		template := text
		if !v3 {
			template = dollarVariable.ReplaceAllString(text, "{{$1}}")
		}
		if !strings.Contains(template, "{{") {
			continue
		}
		value, err := migrate.RenderTemplate(template, model)
		if err != nil {
			continue
		}
		if value != "" && value != template {
			name := "tooth"
			if !v3 {
				name = "path"
			}
			sources = append(sources, templateSource{value: value, template: renameVariable(template, name)})
		}
	}
	sort.SliceStable(sources, func(i, j int) bool {
		return utf16Len(sources[i].value) > utf16Len(sources[j].value)
	})
	return sources
}

func utf16Len(s string) int {
	n := 0
	for _, r := range s {
		if r >= 0x10000 {
			n += 2
		} else {
			n++
		}
	}
	return n
}

// conversions are the conversions "tooth.json" applies to paths and globs,
// and the trailing '*' of a directory placement that formats 1 and 2 drop.
var conversions = []func(string) string{
	func(s string) string { return s },
	func(s string) string { return strings.ReplaceAll(s, `\`, "/") },
	NormalizePath,
	func(s string) string { return strings.TrimRight(s, "*") },
	func(s string) string { return NormalizePath(strings.TrimRight(s, "*")) },
}

// candidate is the string with the rendered values it contains replaced by
// their templates; ok is false when it contains none.
func candidate(value string, sources []templateSource) (string, bool) {
	c := value
	for _, s := range sources {
		for _, convert := range conversions {
			from := convert(s.value)
			if from != "" && strings.Contains(c, from) {
				c = strings.ReplaceAll(c, from, convert(s.template))
				break
			}
		}
	}
	return c, c != value
}

var codeBlock = regexp.MustCompile(`(?s)\{\{.*?\}\}`)

func isWordRune(r rune) bool {
	return r == '_' || unicode.IsLetter(r) || unicode.IsDigit(r) || unicode.Is(unicode.Mn, r) ||
		unicode.Is(unicode.Pc, r)
}

// renameVariable is the template with the variable name, where not a member
// of another value, renamed to id.
func renameVariable(template, name string) string {
	return codeBlock.ReplaceAllStringFunc(template, func(block string) string {
		var b strings.Builder
		for i := 0; i < len(block); {
			if strings.HasPrefix(block[i:], name) {
				prev, _ := utf8.DecodeLastRuneInString(block[:i])
				next, _ := utf8.DecodeRuneInString(block[i+len(name):])
				prevOK := i == 0 || (!isWordRune(prev) && prev != '.')
				nextOK := i+len(name) == len(block) || !isWordRune(next)
				if prevOK && nextOK {
					b.WriteString("id")
					i += len(name)
					continue
				}
			}
			_, size := utf8.DecodeRuneInString(block[i:])
			b.WriteString(block[i : i+size])
			i += size
		}
		return b.String()
	})
}

// templateText is the string as a template that renders to itself: itself,
// or, when it holds "{{" or "{%", in an escape block {%{ }%} with as many
// '%' as it takes for the block not to end inside it.
func templateText(value string) string {
	if !strings.Contains(value, "{{") && !strings.Contains(value, "{%") {
		return value
	}
	percent := "%"
	for strings.Contains(value, "}"+percent+"}") || strings.HasSuffix(value, "}"+percent) {
		percent += "%"
	}
	return "{" + percent + "{" + value + "}" + percent + "}"
}

func collectSlots(v any, slots *[]slot) {
	switch t := v.(type) {
	case *doc.Object:
		for _, k := range t.Keys() {
			m, _ := t.Get(k)
			if s, ok := m.(string); ok {
				*slots = append(*slots, slot{object: t, key: k, value: s})
			} else {
				collectSlots(m, slots)
			}
		}
	case []any:
		for i, m := range t {
			if s, ok := m.(string); ok {
				*slots = append(*slots, slot{array: t, index: i, value: s})
			} else {
				collectSlots(m, slots)
			}
		}
	}
}

func collectStrings(v any, out *[]string) {
	switch t := v.(type) {
	case *doc.Object:
		for _, k := range t.Keys() {
			m, _ := t.Get(k)
			collectStrings(m, out)
		}
	case []any:
		for _, m := range t {
			collectStrings(m, out)
		}
	case string:
		*out = append(*out, t)
	}
}
