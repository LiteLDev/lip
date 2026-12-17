package packagefile

import (
	"bytes"
	"errors"
	"io/fs"
	"os"
	"path/filepath"
	"unicode/utf8"

	"github.com/LiteLDev/lip/sdk/go/doc"
)

// PackageFileText is a lip.toml as the editor read it: its path, and, when
// it exists, its text and its value as written, templates not rendered.
type PackageFileText struct {
	Path string
	// Text is the text of the file, without a byte order mark; nil when the
	// file does not exist.
	Text *string
	// Written is the value of the text; nil when the file does not exist.
	Written *doc.Object
	// BOM is whether the file starts with a UTF-8 byte order mark.
	BOM bool
}

// Exists reports whether the file existed when it was read.
func (f *PackageFileText) Exists() bool { return f.Text != nil }

// PackageFileUpdate is what the editor writes to lip.toml: the text, and
// whether it keeps the text of the file that was read, its comments among
// it, where the values did not change.
type PackageFileUpdate struct {
	Text      string
	KeepsText bool
	Changed   bool
}

var utf8BOM = []byte{0xEF, 0xBB, 0xBF}

// ReadFile reads the lip.toml of a directory; one that does not exist has
// no text. The error is a *doc.TOMLError when it is not a TOML file that
// represents a JSON object, and another error when it cannot be read.
func ReadFile(directory string) (*PackageFileText, error) {
	path := filepath.Join(directory, FileName)
	data, err := os.ReadFile(path)
	if errors.Is(err, fs.ErrNotExist) {
		return &PackageFileText{Path: path}, nil
	}
	if err != nil {
		return nil, err
	}
	return ParseFileText(path, data)
}

// ParseFileText is the PackageFileText of the bytes of a lip.toml at path.
func ParseFileText(path string, data []byte) (*PackageFileText, error) {
	bom := bytes.HasPrefix(data, utf8BOM)
	if bom {
		data = data[len(utf8BOM):]
	}
	if !utf8.Valid(data) {
		return nil, &doc.TOMLError{Message: "The file is not valid UTF-8 text. Save it with the UTF-8 encoding."}
	}
	text := string(data)
	v, _, err := doc.ParseTOMLSyntax(text)
	if err != nil {
		return nil, err
	}
	return &PackageFileText{Path: path, Text: &text, Written: v.(*doc.Object), BOM: bom}, nil
}

// UpdateFile is the text to write for a draft: for a file that exists, its
// text changed as little as it can be, or written whole when it cannot be;
// otherwise written whole.
func UpdateFile(file *PackageFileText, draft *PackageDraft) (PackageFileUpdate, error) {
	updated := draft.ToJSON(file.Written)
	if file.Text != nil && file.Written != nil {
		if doc.Equal(file.Written, updated) {
			return PackageFileUpdate{Text: *file.Text, KeepsText: true, Changed: false}, nil
		}
		if patched, ok := patchTOML(*file.Text, file.Written, updated); ok {
			return PackageFileUpdate{Text: patched, KeepsText: true, Changed: true}, nil
		}
	}
	whole, err := doc.MarshalTOML(updated)
	if err != nil {
		return PackageFileUpdate{}, err
	}
	return PackageFileUpdate{Text: string(whole), KeepsText: !file.Exists(), Changed: true}, nil
}

// Unchanged reports whether the file is still as it was read: false when it
// was changed, created or deleted since.
func Unchanged(file *PackageFileText) bool {
	data, err := os.ReadFile(file.Path)
	if errors.Is(err, fs.ErrNotExist) {
		if _, statErr := os.Stat(file.Path); errors.Is(statErr, fs.ErrNotExist) {
			return !file.Exists()
		}
		return false
	}
	if err != nil || !file.Exists() {
		return false
	}
	now, err := ParseFileText(file.Path, data)
	return err == nil && *now.Text == *file.Text && now.BOM == file.BOM
}

// WriteFile writes the text to the file atomically (prot/lip-protocol.7.scd,
// "Files"): to a file next to it that then replaces it. A byte order mark
// that the file had is kept.
func WriteFile(file *PackageFileText, text string) error {
	temporary := file.Path + ".tmp"
	data := []byte(text)
	if file.BOM {
		data = append(bytes.Clone(utf8BOM), data...)
	}
	if err := os.WriteFile(temporary, data, 0o644); err != nil {
		_ = os.Remove(temporary)
		return err
	}
	if err := os.Rename(temporary, file.Path); err != nil {
		_ = os.Remove(temporary)
		return err
	}
	return nil
}
