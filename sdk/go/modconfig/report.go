package modconfig

import (
	"strconv"
	"strings"

	"github.com/LiteLDev/lip/sdk/go/internal/doc"
	"github.com/santhosh-tekuri/jsonschema/v6"
	"golang.org/x/text/language"
	"golang.org/x/text/message"
)

// Issue is one schema validation error at a location.
type Issue struct {
	Key     string `json:"key"`
	Message string `json:"message"`
}

// Report holds schema titles, descriptions and errors keyed by JSON Pointer.
type Report struct {
	Titles       map[string]string  `json:"titles"`
	Descriptions map[string]string  `json:"descriptions"`
	Errors       map[string][]Issue `json:"errors"`
}

func emptyReport() *Report {
	return &Report{
		Titles:       map[string]string{},
		Descriptions: map[string]string{},
		Errors:       map[string][]Issue{},
	}
}

func (s *compiledSchema) evaluate(value any) *Report {
	r := emptyReport()
	plain := toPlain(value)
	if err := s.schema.Validate(plain); err != nil {
		if ve, ok := err.(*jsonschema.ValidationError); ok {
			p := message.NewPrinter(language.English)
			r.collect(ve, p)
		} else {
			r.add("", Issue{Key: "validate", Message: err.Error()})
		}
	}
	r.annotate(s.schema, plain, "", 0, map[annotated]bool{})
	return r
}

func toPlain(v any) any {
	switch t := v.(type) {
	case *doc.Object:
		m := make(map[string]any, t.Len())
		for _, k := range t.Keys() {
			x, _ := t.Get(k)
			m[k] = toPlain(x)
		}
		return m
	case []any:
		out := make([]any, len(t))
		for i, e := range t {
			out[i] = toPlain(e)
		}
		return out
	}
	return v
}

func (r *Report) add(at string, issue Issue) {
	r.Errors[at] = append(r.Errors[at], issue)
}

func (r *Report) collect(e *jsonschema.ValidationError, p *message.Printer) {
	if len(e.Causes) > 0 {
		for _, c := range e.Causes {
			r.collect(c, p)
		}
		return
	}
	if e.ErrorKind == nil {
		return
	}
	r.add(jsonPointer(e.InstanceLocation), Issue{
		Key:     e.SchemaURL + "#/" + strings.Join(e.ErrorKind.KeywordPath(), "/"),
		Message: e.ErrorKind.LocalizedString(p),
	})
}

func jsonPointer(tokens []string) string {
	var b strings.Builder
	for _, t := range tokens {
		b.WriteByte('/')
		b.WriteString(escapeToken(t))
	}
	return b.String()
}

func parsePointer(loc string) ([]string, bool) {
	if loc == "" {
		return nil, true
	}
	if !strings.HasPrefix(loc, "/") {
		return nil, false
	}
	raw := strings.Split(loc[1:], "/")
	out := make([]string, len(raw))
	for i, part := range raw {
		out[i] = strings.ReplaceAll(strings.ReplaceAll(part, "~1", "/"), "~0", "~")
	}
	return out, true
}

func escapeToken(t string) string {
	return strings.ReplaceAll(strings.ReplaceAll(t, "~", "~0"), "/", "~1")
}

func childPointer(location, member string) string { return location + "/" + escapeToken(member) }

func (r *Report) newErrorBelow(before *Report, location string) (string, bool) {
	for at, issues := range r.Errors {
		if location != "" && at != location && !strings.HasPrefix(at, location+"/") {
			continue
		}
		for _, issue := range issues {
			found := false
			if before != nil {
				for _, old := range before.Errors[at] {
					if old.Key == issue.Key {
						found = true
						break
					}
				}
			}
			if !found {
				return issue.Message, true
			}
		}
	}
	return "", false
}

type annotated struct {
	schema *jsonschema.Schema
	at     string
}

const maxAnnotateDepth = 64

func (r *Report) annotate(s *jsonschema.Schema, v any, at string, depth int, seen map[annotated]bool) {
	if s == nil || depth > maxAnnotateDepth || seen[annotated{s, at}] {
		return
	}
	seen[annotated{s, at}] = true
	if s.Title != "" {
		if _, ok := r.Titles[at]; !ok {
			r.Titles[at] = s.Title
		}
	}
	if s.Description != "" {
		if _, ok := r.Descriptions[at]; !ok {
			r.Descriptions[at] = s.Description
		}
	}
	same := func(sub *jsonschema.Schema) { r.annotate(sub, v, at, depth+1, seen) }
	same(s.Ref)
	if s.DynamicRef != nil {
		same(s.DynamicRef.Ref)
	}
	same(s.RecursiveRef)
	for _, sub := range s.AllOf {
		same(sub)
	}
	for _, group := range [][]*jsonschema.Schema{s.AnyOf, s.OneOf} {
		for _, sub := range group {
			if sub != nil && sub.Validate(v) == nil {
				same(sub)
			}
		}
	}
	if s.If != nil {
		if s.If.Validate(v) == nil {
			same(s.Then)
		} else {
			same(s.Else)
		}
	}
	switch t := v.(type) {
	case map[string]any:
		for key, member := range t {
			child := childPointer(at, key)
			matched := false
			if sub, ok := s.Properties[key]; ok {
				matched = true
				r.annotate(sub, member, child, depth+1, seen)
			}
			for re, sub := range s.PatternProperties {
				if re.MatchString(key) {
					matched = true
					r.annotate(sub, member, child, depth+1, seen)
				}
			}
			if !matched {
				if sub, ok := s.AdditionalProperties.(*jsonschema.Schema); ok {
					r.annotate(sub, member, child, depth+1, seen)
				}
			}
		}
	case []any:
		for i, element := range t {
			child := at + "/" + strconv.Itoa(i)
			switch {
			case len(s.PrefixItems) > 0 || s.Items2020 != nil:
				if i < len(s.PrefixItems) {
					r.annotate(s.PrefixItems[i], element, child, depth+1, seen)
				} else {
					r.annotate(s.Items2020, element, child, depth+1, seen)
				}
			default:
				switch items := s.Items.(type) {
				case *jsonschema.Schema:
					r.annotate(items, element, child, depth+1, seen)
				case []*jsonschema.Schema:
					if i < len(items) {
						r.annotate(items[i], element, child, depth+1, seen)
					} else if extra, ok := s.AdditionalItems.(*jsonschema.Schema); ok {
						r.annotate(extra, element, child, depth+1, seen)
					}
				}
			}
		}
	}
}
