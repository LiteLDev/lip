// Package serverfiles provides pure-text operations on server.properties,
// allowlist.json and permissions.json (prot/lip-sdk.3.scd, "serverfiles";
// prot/lip-tui.1.scd, "Configuration").
package serverfiles

import (
	"fmt"
	"regexp"
	"slices"
	"strconv"
	"strings"

	lip "github.com/LiteLDev/lip/sdk/go"
)

// PropertyType describes one typed server.properties key: Type is "string",
// "bool", "int" or "enum".
type PropertyType struct {
	Key    string   `json:"key"`
	Type   string   `json:"type"`
	Values []string `json:"values"`
}

// Properties lists the typed server.properties keys edited by the interface.
var Properties = []PropertyType{
	{Key: "server-name", Type: "string"},
	{Key: "gamemode", Type: "enum", Values: []string{"survival", "creative", "adventure"}},
	{Key: "force-gamemode", Type: "bool", Values: []string{"true", "false"}},
	{Key: "difficulty", Type: "enum", Values: []string{"peaceful", "easy", "normal", "hard"}},
	{Key: "allow-cheats", Type: "bool", Values: []string{"true", "false"}},
	{Key: "max-players", Type: "int"},
	{Key: "online-mode", Type: "bool", Values: []string{"true", "false"}},
	{Key: "allow-list", Type: "bool", Values: []string{"true", "false"}},
	{Key: "server-port", Type: "int"},
	{Key: "server-portv6", Type: "int"},
	{Key: "enable-lan-visibility", Type: "bool", Values: []string{"true", "false"}},
	{Key: "view-distance", Type: "int"},
	{Key: "tick-distance", Type: "int"},
	{Key: "player-idle-timeout", Type: "int"},
	{Key: "max-threads", Type: "int"},
	{Key: "level-name", Type: "string"},
	{Key: "level-seed", Type: "string"},
	{Key: "default-player-permission-level", Type: "enum", Values: []string{"visitor", "member", "operator"}},
	{Key: "texturepack-required", Type: "bool", Values: []string{"true", "false"}},
	{Key: "content-log-file-enabled", Type: "bool", Values: []string{"true", "false"}},
	{Key: "compression-threshold", Type: "int"},
	{Key: "compression-algorithm", Type: "enum", Values: []string{"zlib", "snappy"}},
	{Key: "correct-player-movement", Type: "bool", Values: []string{"true", "false"}},
	{Key: "server-authoritative-block-breaking", Type: "bool", Values: []string{"true", "false"}},
	{Key: "chat-restriction", Type: "enum", Values: []string{"None", "Dropped", "Disabled"}},
	{Key: "disable-player-interaction", Type: "bool", Values: []string{"true", "false"}},
	{Key: "client-side-chunk-generation-enabled", Type: "bool", Values: []string{"true", "false"}},
	{Key: "block-network-ids-are-hashes", Type: "bool", Values: []string{"true", "false"}},
	{Key: "disable-persona", Type: "bool", Values: []string{"true", "false"}},
	{Key: "disable-custom-skins", Type: "bool", Values: []string{"true", "false"}},
}

type propertyKind string

const (
	kindBool propertyKind = "bool"
	kindEnum propertyKind = "enum"
	kindInt  propertyKind = "int"
	kindStr  propertyKind = "string"
)

type parsedType struct {
	kind    propertyKind
	choices []string
	min     *int64
	max     *int64
}

func (t parsedType) check(value string) error {
	switch t.kind {
	case kindBool:
		if value != "true" && value != "false" {
			return &lip.Error{Code: lip.CodeInvalidArgument, Message: `The value is "true" or "false".`}
		}
		return nil
	case kindEnum:
		if !slices.Contains(t.choices, value) {
			return &lip.Error{Code: lip.CodeInvalidArgument, Message: "The value is one of " + strings.Join(t.choices, ", ") + "."}
		}
		return nil
	case kindInt:
		n, err := strconv.ParseInt(value, 10, 64)
		if err != nil {
			return &lip.Error{Code: lip.CodeInvalidArgument, Message: "The value is an integer."}
		}
		if (t.min != nil && n < *t.min) || (t.max != nil && n > *t.max) {
			switch {
			case t.max == nil:
				return &lip.Error{Code: lip.CodeInvalidArgument, Message: fmt.Sprintf("The value is an integer, at least %d.", *t.min)}
			case t.min == nil:
				return &lip.Error{Code: lip.CodeInvalidArgument, Message: fmt.Sprintf("The value is an integer, at most %d.", *t.max)}
			}
			return &lip.Error{Code: lip.CodeInvalidArgument, Message: fmt.Sprintf("The value is an integer from %d to %d.", *t.min, *t.max)}
		}
		return nil
	}
	if strings.ContainsAny(value, "\n\r") {
		return &lip.Error{Code: lip.CodeInvalidArgument, Message: "The value is one line."}
	}
	return nil
}

type serverProperty struct {
	key      string
	value    string
	original string
	comment  []string
	typ      parsedType
	line     int
}

func (p *serverProperty) changed() bool { return p.value != p.original }

// ServerProperties represents parsed server.properties text.
type ServerProperties struct {
	lines      []string
	properties []*serverProperty
}

// ParseProperties parses server.properties; Serialize preserves every
// character outside changed property values.
func ParseProperties(text string) *ServerProperties {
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
		s.properties = append(s.properties, &serverProperty{
			key:      key,
			value:    content[eq+1:],
			original: content[eq+1:],
			comment:  comment,
			typ:      typeOf(comment),
			line:     i,
		})
	}
	return s
}

func (p *ServerProperties) find(key string) *serverProperty {
	for _, prop := range p.properties {
		if prop.key == key {
			return prop
		}
	}
	return nil
}

// Get returns the value of key, or ("", false) when not present.
func (p *ServerProperties) Get(key string) (string, bool) {
	prop := p.find(key)
	if prop == nil {
		return "", false
	}
	return prop.value, true
}

// Set sets the value of key, validating it against the property's type.
func (p *ServerProperties) Set(key, value string) error {
	prop := p.find(key)
	if prop == nil {
		return &lip.Error{Code: lip.CodeInvalidArgument, Message: fmt.Sprintf("There is no property %s.", key)}
	}
	if err := prop.typ.check(value); err != nil {
		return err
	}
	prop.value = value
	return nil
}

// Serialize returns the server.properties text with only changed property
// values replaced.
func (p *ServerProperties) Serialize() string {
	changed := map[int]*serverProperty{}
	for _, prop := range p.properties {
		if _, seen := changed[prop.line]; !seen && prop.changed() {
			changed[prop.line] = prop
		}
	}
	var b strings.Builder
	for i, line := range p.lines {
		prop := changed[i]
		if prop == nil {
			b.WriteString(line)
			continue
		}
		content := lineContent(line)
		b.WriteString(content[:strings.IndexByte(content, '=')+1])
		b.WriteString(prop.value)
		b.WriteString(line[len(content):])
	}
	return b.String()
}

func lineContent(line string) string {
	return strings.TrimRight(strings.TrimRight(line, "\n"), "\r")
}

func isSpace(r rune) bool { return strings.TrimSpace(string(r)) == "" }

var (
	allowedRegex     = regexp.MustCompile(`(?i)^Allowed values:(.*)$`)
	quotedRegex      = regexp.MustCompile(`"([^"]*)"`)
	listRestRegex    = regexp.MustCompile(`^[\s,.]*(or[\s,.]*)?$`)
	bareBooleanRegex = regexp.MustCompile(`^true,?\s+(or\s+)?false\.?$`)
	rangeRegex       = regexp.MustCompile(`(?i)^(?:Integers in the range\s*)?\[?\s*(-?\d+)\s*(?:,|-)\s*(-?\d+)\s*\]?\.?$`)
	integerRegex     = regexp.MustCompile(`(?i)\binteger\b`)
	nonNegativeRegex = regexp.MustCompile(`(?i)\bnon-negative\b`)
	positiveRegex    = regexp.MustCompile(`(?i)\bpositive\b`)
	orZeroRegex      = regexp.MustCompile(`(?i)\b(?:or|set to)\s+0\b`)
	atLeastRegex     = regexp.MustCompile(`(?i)\bat least\s+(-?\d+)\b|(-?\d+)\s+or\s+(?:greater|more|higher|above)\b`)
	atMostRegex      = regexp.MustCompile(`(?i)\b(?:no (?:greater|more|higher) than|at most)\s+(-?\d+)\b`)
)

func typeOf(comment []string) parsedType {
	textType := parsedType{kind: kindStr}
	allowed, found := "", false
	for _, line := range comment {
		if m := allowedRegex.FindStringSubmatch(line); m != nil {
			allowed, found = strings.TrimSpace(m[1]), true
			break
		}
	}
	if !found {
		return textType
	}
	var quoted []string
	for _, m := range quotedRegex.FindAllStringSubmatch(allowed, -1) {
		quoted = append(quoted, m[1])
	}
	rest := quotedRegex.ReplaceAllString(allowed, "")
	boolean := parsedType{kind: kindBool, choices: []string{"true", "false"}}
	if len(quoted) == 0 && bareBooleanRegex.MatchString(allowed) {
		return boolean
	}
	if len(quoted) >= 2 && listRestRegex.MatchString(rest) {
		if len(quoted) == 2 && slices.Contains(quoted, "true") && slices.Contains(quoted, "false") {
			return boolean
		}
		return parsedType{kind: kindEnum, choices: quoted}
	}
	if len(quoted) > 0 {
		return textType
	}
	if m := rangeRegex.FindStringSubmatch(allowed); m != nil {
		return parsedType{kind: kindInt, min: parseBound(m[1]), max: parseBound(m[2])}
	}
	if !integerRegex.MatchString(allowed) {
		return textType
	}
	zero := nonNegativeRegex.MatchString(allowed) ||
		slices.ContainsFunc(comment, orZeroRegex.MatchString)
	t := parsedType{kind: kindInt}
	switch m := atLeastRegex.FindStringSubmatch(allowed); {
	case m != nil && m[1] != "":
		t.min = parseBound(m[1])
	case m != nil:
		t.min = parseBound(m[2])
	case zero:
		t.min = new(int64)
	case positive(allowed):
		one := int64(1)
		t.min = &one
	}
	if m := atMostRegex.FindStringSubmatch(allowed); m != nil {
		t.max = parseBound(m[1])
	}
	return t
}

func positive(text string) bool {
	for _, loc := range positiveRegex.FindAllStringIndex(text, -1) {
		if loc[0] < 4 || !strings.EqualFold(text[loc[0]-4:loc[0]], "non-") {
			return true
		}
	}
	return false
}

func parseBound(text string) *int64 {
	n, err := strconv.ParseInt(text, 10, 64)
	if err != nil {
		return nil
	}
	return &n
}
