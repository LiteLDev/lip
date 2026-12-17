// Package serverfiles reads and edits the files of the server of a workspace
// that the interface of lip edits (prot/lip-tui.1.scd, "Configuration"):
// server.properties, whose values are replaced in its text and nothing else,
// and the player lists allowlist.json and permissions.json. It works on text:
// reading and writing the files is the caller's.
package serverfiles

import (
	"errors"
	"fmt"
	"regexp"
	"slices"
	"strconv"
	"strings"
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
func (t PropertyType) Check(value string) error {
	switch t.Kind {
	case KindBoolean:
		if value != "true" && value != "false" {
			return errors.New(`The value is "true" or "false".`)
		}
		return nil
	case KindChoice:
		if !slices.Contains(t.Choices, value) {
			return errors.New("The value is one of " + strings.Join(t.Choices, ", ") + ".")
		}
		return nil
	case KindInteger:
		n, err := strconv.ParseInt(value, 10, 64)
		if err != nil {
			return errors.New("The value is an integer.")
		}
		if (t.Min != nil && n < *t.Min) || (t.Max != nil && n > *t.Max) {
			switch {
			case t.Max == nil:
				return fmt.Errorf("The value is an integer, at least %d.", *t.Min)
			case t.Min == nil:
				return fmt.Errorf("The value is an integer, at most %d.", *t.Max)
			}
			return fmt.Errorf("The value is an integer from %d to %d.", *t.Min, *t.Max)
		}
		return nil
	}
	if strings.ContainsAny(value, "\n\r") {
		return errors.New("The value is one line.")
	}
	return nil
}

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

	line int
}

// Changed reports whether the value differs from the one read.
func (p *ServerProperty) Changed() bool { return p.Value != p.Original }

// Reset gives the property back the value read, whatever its type.
func (p *ServerProperty) Reset() { p.Value = p.Original }

// ServerProperties is server.properties, edited by replacing the values of
// the properties the user changed and nothing else.
type ServerProperties struct {
	// lines are the lines with their line breaks: concatenated, the file.
	lines      []string
	properties []*ServerProperty
}

// ParseServerProperties reads the text of server.properties.
func ParseServerProperties(text string) *ServerProperties {
	var lines []string
	for start := 0; start < len(text); {
		end := strings.IndexByte(text[start:], '\n')
		if end < 0 {
			end = len(text)
		} else {
			end += start + 1
		}
		lines = append(lines, text[start:end])
		start = end
	}
	s := &ServerProperties{lines: lines}
	for i, line := range lines {
		content := lineContent(line)
		eq := strings.IndexByte(content, '=')
		if strings.HasPrefix(content, "#") || eq < 0 {
			continue
		}
		comment := []string{}
		for _, next := range lines[i+1:] {
			c := strings.TrimLeftFunc(lineContent(next), isSpace)
			if !strings.HasPrefix(c, "#") {
				break
			}
			comment = append(comment, strings.TrimSpace(c[1:]))
		}
		key := strings.TrimSpace(strings.TrimLeft(content[:eq], "\ufeff"))
		s.properties = append(s.properties, &ServerProperty{Key: key, Value: content[eq+1:],
			Original: content[eq+1:], Comment: comment, Type: typeOf(comment), line: i})
	}
	return s
}

// Properties are the properties, in the order of the file.
func (s *ServerProperties) Properties() []*ServerProperty { return s.properties }

// Changed reports whether a property was changed.
func (s *ServerProperties) Changed() bool {
	return slices.ContainsFunc(s.properties, (*ServerProperty).Changed)
}

// Find is the first property of a key; nil when there is none.
func (s *ServerProperties) Find(key string) *ServerProperty {
	for _, p := range s.properties {
		if p.Key == key {
			return p
		}
	}
	return nil
}

// Set sets the value of the first property of the key. It fails, changing
// nothing, when there is none or the value is not of its type.
func (s *ServerProperties) Set(key, value string) error {
	p := s.Find(key)
	if p == nil {
		return fmt.Errorf("There is no property %s.", key)
	}
	return s.SetProperty(p, value)
}

// SetProperty sets the value of a property of this file. It fails, changing
// nothing, when the value is not of its type.
func (s *ServerProperties) SetProperty(p *ServerProperty, value string) error {
	if err := p.Type.Check(value); err != nil {
		return err
	}
	p.Value = value
	return nil
}

// Serialize is the file with the values of the changed properties replaced,
// every other character kept.
func (s *ServerProperties) Serialize() string {
	changed := map[int]*ServerProperty{}
	for _, p := range s.properties {
		if _, seen := changed[p.line]; !seen && p.Changed() {
			changed[p.line] = p
		}
	}
	var b strings.Builder
	for i, line := range s.lines {
		p := changed[i]
		if p == nil {
			b.WriteString(line)
			continue
		}
		content := lineContent(line)
		b.WriteString(content[:strings.IndexByte(content, '=')+1])
		b.WriteString(p.Value)
		b.WriteString(line[len(content):])
	}
	return b.String()
}

// lineContent is a line without its line break.
func lineContent(line string) string {
	return strings.TrimRight(strings.TrimRight(line, "\n"), "\r")
}

func isSpace(r rune) bool { return strings.TrimSpace(string(r)) == "" }

var (
	allowedRegex     = regexp.MustCompile(`(?i)^Allowed values:(.*)$`)
	quotedRegex      = regexp.MustCompile(`"([^"]*)"`)
	listRestRegex    = regexp.MustCompile(`^[\s,.]*(or[\s,.]*)?$`)
	bareBooleanRegex = regexp.MustCompile(`^true,?\s+(or\s+)?false\.?$`)
	// "Integers in the range [1, 65535]", "0-65535".
	rangeRegex = regexp.MustCompile(`(?i)^(?:Integers in the range\s*)?\[?\s*(-?\d+)\s*(?:,|-)\s*(-?\d+)\s*\]?\.?$`)
	// "Any positive integer", "Positive integer equal to 5 or greater.".
	integerRegex     = regexp.MustCompile(`(?i)\binteger\b`)
	nonNegativeRegex = regexp.MustCompile(`(?i)\bnon-negative\b`)
	positiveRegex    = regexp.MustCompile(`(?i)\bpositive\b`)
	// "..., or 0 to disable limits", "If set to 0 or removed then ...".
	orZeroRegex = regexp.MustCompile(`(?i)\b(?:or|set to)\s+0\b`)
	// "at least 5", "equal to 5 or greater".
	atLeastRegex = regexp.MustCompile(`(?i)\bat least\s+(-?\d+)\b|(-?\d+)\s+or\s+(?:greater|more|higher|above)\b`)
	// "no greater than 2147483647", "at most 8".
	atMostRegex = regexp.MustCompile(`(?i)\b(?:no (?:greater|more|higher) than|at most)\s+(-?\d+)\b`)
)

// typeOf is the type that the "Allowed values:" line of a comment gives.
func typeOf(comment []string) PropertyType {
	allowed, found := "", false
	for _, line := range comment {
		if m := allowedRegex.FindStringSubmatch(line); m != nil {
			allowed, found = strings.TrimSpace(m[1]), true
			break
		}
	}
	if !found {
		return TextType
	}
	var quoted []string
	for _, m := range quotedRegex.FindAllStringSubmatch(allowed, -1) {
		quoted = append(quoted, m[1])
	}
	rest := quotedRegex.ReplaceAllString(allowed, "")
	boolean := PropertyType{Kind: KindBoolean, Choices: []string{"true", "false"}}
	if len(quoted) == 0 && bareBooleanRegex.MatchString(allowed) {
		return boolean
	}
	if len(quoted) >= 2 && listRestRegex.MatchString(rest) {
		if len(quoted) == 2 && slices.Contains(quoted, "true") && slices.Contains(quoted, "false") {
			return boolean
		}
		return PropertyType{Kind: KindChoice, Choices: quoted}
	}
	if len(quoted) > 0 {
		return TextType
	}
	if m := rangeRegex.FindStringSubmatch(allowed); m != nil {
		return PropertyType{Kind: KindInteger, Choices: []string{}, Min: number(m[1]), Max: number(m[2])}
	}
	if !integerRegex.MatchString(allowed) {
		return TextType
	}
	// The least value is the one that the line names ("equal to 5 or
	// greater"); otherwise 0 for a non-negative integer and for a positive
	// one that may also be 0 ("or 0 to disable limits", "If set to 0"), and 1
	// for any other positive integer. A comment may say what 0 does in
	// another line than the one of the allowed values.
	zero := nonNegativeRegex.MatchString(allowed) ||
		slices.ContainsFunc(comment, orZeroRegex.MatchString)
	t := PropertyType{Kind: KindInteger, Choices: []string{}}
	switch m := atLeastRegex.FindStringSubmatch(allowed); {
	case m != nil && m[1] != "":
		t.Min = number(m[1])
	case m != nil:
		t.Min = number(m[2])
	case zero:
		t.Min = new(int64)
	case positive(allowed):
		one := int64(1)
		t.Min = &one
	}
	if m := atMostRegex.FindStringSubmatch(allowed); m != nil {
		t.Max = number(m[1])
	}
	return t
}

// positive reports whether text has the word "positive" not right after
// "non-".
func positive(text string) bool {
	for _, loc := range positiveRegex.FindAllStringIndex(text, -1) {
		if loc[0] < 4 || !strings.EqualFold(text[loc[0]-4:loc[0]], "non-") {
			return true
		}
	}
	return false
}

// number is the number of a comment; nil for one that is too large for the
// type, which then bounds nothing.
func number(text string) *int64 {
	n, err := strconv.ParseInt(text, 10, 64)
	if err != nil {
		return nil
	}
	return &n
}
