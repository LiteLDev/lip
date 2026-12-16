package doc

import (
	"strings"
	"unicode/utf16"
)

// TOMLDocumentSyntax is where the parts of a TOML document are in its text,
// for changing the text in place: the key/value pairs of the root, and each
// [table] and [[array of tables]] header with the pairs below it. Positions
// are indexes into Text, the characters of the document.
type TOMLDocumentSyntax struct {
	Text   []rune
	Items  []TOMLKeyValueSyntax
	Tables []TOMLTableSyntax
}

// TOMLKeyValueSyntax is a key/value pair: its key (the names of a dotted
// key), where it starts, where its value starts and ends, and End, the
// position after its line break (its comment included), or the end of the
// text.
type TOMLKeyValueSyntax struct {
	Keys                        []string
	Start, ValueStart, ValueEnd int
	End                         int
}

// TOMLTableSyntax is a header and the key/value pairs below it. Start is
// where the header starts, HeaderEnd the position after its line break, End
// the position after the line break of its last pair (HeaderEnd when it has
// none), and TriviaStart the end of what comes before it (the blank lines
// and comments above the header start there).
type TOMLTableSyntax struct {
	Keys                               []string
	Array                              bool
	Start, HeaderEnd, End, TriviaStart int
	Items                              []TOMLKeyValueSyntax
}

func (d *TOMLDocumentSyntax) record(start, valueStart, valueEnd, end int, header bool, key []string, array bool) {
	last := 0
	if n := len(d.Tables); n > 0 {
		last = d.Tables[n-1].End
	} else if n := len(d.Items); n > 0 {
		last = d.Items[n-1].End
	}
	if header {
		d.Tables = append(d.Tables, TOMLTableSyntax{
			Keys: key, Array: array, Start: start, HeaderEnd: end, End: end, TriviaStart: last,
		})
		return
	}
	item := TOMLKeyValueSyntax{Keys: key, Start: start, ValueStart: valueStart, ValueEnd: valueEnd, End: end}
	if n := len(d.Tables); n > 0 {
		t := &d.Tables[n-1]
		t.Items = append(t.Items, item)
		t.End = end
		return
	}
	d.Items = append(d.Items, item)
}

// ParseTOMLSyntax reads a TOML document, given as text (without a byte order
// mark), as ParseTOML reads it, and returns its value and where its parts
// are. Errors are *TOMLError.
func ParseTOMLSyntax(text string) (any, *TOMLDocumentSyntax, error) {
	if strings.ContainsRune(text, 0xFFFD) || !validUTF16(text) {
		return nil, nil, &TOMLError{Message: "The file is not valid TOML: it holds a character that is not text."}
	}
	p := &tomlParser{s: []rune(text)}
	p.syntax = &TOMLDocumentSyntax{Text: p.s}
	p.root = &tomlTable{kind: tomlHeader}
	p.cur = p.root
	if err := p.document(); err != nil {
		return nil, nil, &TOMLError{Message: "The file is not valid TOML: " + err.Error(), Err: err}
	}
	if tomlDepth(p.root, 0) >= maxJSONDepth {
		return nil, nil, &TOMLError{Message: "The file is not valid TOML: it is nested too deeply."}
	}
	v, err := tomlConvert(p.root, "")
	if err != nil {
		return nil, nil, err
	}
	return v, p.syntax, nil
}

// validUTF16 reports whether the text survives the UTF-16 round trip that
// ParseTOML makes.
func validUTF16(text string) bool {
	return string(utf16.Decode(utf16.Encode([]rune(text)))) == text
}

// MarshalTOMLAt writes the value at the keys path under its own header, as
// MarshalTOML writes a member of that path: an object as a [table] and the
// tables below it, an array of objects as an [[array of tables]]. The text
// ends with a line break.
func MarshalTOMLAt(path []string, v any) (string, error) {
	var b strings.Builder
	header := tomlPath(path)
	if list, ok := v.([]any); ok {
		for _, item := range list {
			o, ok := item.(*Object)
			if !ok {
				return "", errorsNotTable
			}
			separate(&b)
			b.WriteString("[[" + header + "]]\n")
			if err := writeTOMLTable(&b, o, path); err != nil {
				return "", err
			}
		}
		return b.String(), nil
	}
	o, ok := v.(*Object)
	if !ok {
		return "", errorsNotTable
	}
	b.WriteString("[" + header + "]\n")
	if err := writeTOMLTable(&b, o, path); err != nil {
		return "", err
	}
	return b.String(), nil
}

// IsTOMLHeaded reports whether MarshalTOML writes the value under a header
// of its own: a [table] or an [[array of tables]].
func IsTOMLHeaded(v any) bool { return isTOMLHeaded(v) }

var errorsNotTable = &TOMLError{Message: "Only a table or an array of tables is written under a header."}
