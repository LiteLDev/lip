package modconfig

// stripJSONExtensions turns a JSON text that may contain comments ("//" to
// the end of the line, and "/*" to "*/") and a comma after the last member
// of an object or the last element of an array (protocol/lip-tui.md,
// "Configuration") into strict JSON: each comment becomes a space, keeping
// its line breaks, and each such comma is dropped. Strings are kept as they
// are. An unterminated "/*" is kept, so that the text stays invalid.
func stripJSONExtensions(data []byte) []byte {
	return dropTrailingCommas(stripJSONComments(data))
}

func stripJSONComments(src []byte) []byte {
	out := make([]byte, 0, len(src))
	inString, esc := false, false
	for i := 0; i < len(src); i++ {
		b := src[i]
		if inString {
			out = append(out, b)
			switch {
			case esc:
				esc = false
			case b == '\\':
				esc = true
			case b == '"':
				inString = false
			}
			continue
		}
		if b == '"' {
			inString = true
			out = append(out, b)
			continue
		}
		if b == '/' && i+1 < len(src) {
			switch src[i+1] {
			case '/':
				j := i + 2
				for j < len(src) && src[j] != '\n' && src[j] != '\r' {
					j++
				}
				out = append(out, ' ')
				i = j - 1
				continue
			case '*':
				end := -1
				for j := i + 2; j+1 < len(src); j++ {
					if src[j] == '*' && src[j+1] == '/' {
						end = j + 2
						break
					}
				}
				if end < 0 {
					return append(out, src[i:]...)
				}
				out = append(out, ' ')
				for _, c := range src[i:end] {
					if c == '\n' || c == '\r' {
						out = append(out, c)
					}
				}
				i = end - 1
				continue
			}
		}
		out = append(out, b)
	}
	return out
}

func dropTrailingCommas(src []byte) []byte {
	out := make([]byte, 0, len(src))
	inString, esc := false, false
	for i := 0; i < len(src); i++ {
		b := src[i]
		if inString {
			out = append(out, b)
			switch {
			case esc:
				esc = false
			case b == '\\':
				esc = true
			case b == '"':
				inString = false
			}
			continue
		}
		if b == '"' {
			inString = true
		}
		if b == ',' {
			j := i + 1
			for j < len(src) && (src[j] == ' ' || src[j] == '\t' || src[j] == '\n' || src[j] == '\r') {
				j++
			}
			if j < len(src) && (src[j] == '}' || src[j] == ']') {
				continue
			}
		}
		out = append(out, b)
	}
	return out
}
