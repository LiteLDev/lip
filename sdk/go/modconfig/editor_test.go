package modconfig

import (
	"context"
	"os"
	"path/filepath"
	"testing"

	lip "github.com/LiteLDev/lip/sdk/go"
)

const editorSchema = `{
  "$schema": "https://json-schema.org/draft/2020-12/schema",
  "title": "Demo",
  "type": "object",
  "required": ["port"],
  "properties": {
    "port": {"type": "integer", "minimum": 1, "maximum": 65535, "title": "Port", "description": "The port."},
    "name": {"$ref": "#/$defs/name"},
    "tags": {"type": "array", "items": {"type": "string", "title": "Tag"}}
  },
  "$defs": {"name": {"type": "string", "minLength": 2, "title": "Name"}}
}`

func openEditor(t *testing.T, rel, text, schema string) (*ConfigEditor, SchemaSource, string) {
	t.Helper()
	dir := t.TempDir()
	write(t, dir, rel, text)
	if schema != "" {
		write(t, dir, "config/demo.schema.json", schema)
	}
	src := SchemaSource{ModDirectory: dir}
	read, err := Read(context.Background(), src, rel)
	if err != nil {
		t.Fatal(err)
	}
	return Edit(src, rel, *read), src, dir
}

func numNode(text string) Node { return Node{Type: typeNumber, Text: text} }
func strNode(text string) Node { return Node{Type: typeString, Text: text} }

func TestEditorValidAndInvalidEdits(t *testing.T) {
	e, _, _ := openEditor(t, "config/demo.json", `{"port": 80, "name": "ab"}`, editorSchema)
	if err := e.Set("/port", numNode("8080")); err != nil {
		t.Fatalf("Set valid: %v", err)
	}
	if at(&e.Value, []string{"port"}).Text != "8080" {
		t.Fatal("port not updated")
	}
	if err := e.Set("/port", numNode("70000")); lip.CodeOf(err) != lip.CodeModcfgValue {
		t.Fatalf("Set invalid code = %q, err = %v", lip.CodeOf(err), err)
	}
	if at(&e.Value, []string{"port"}).Text != "8080" {
		t.Fatal("refused edit changed value")
	}
}

func TestEditorMembersAndElements(t *testing.T) {
	e, _, _ := openEditor(t, "config/demo.json", `{"port": 80, "tags": ["a"]}`, editorSchema)
	if err := e.AddElement("/tags"); err != nil {
		t.Fatalf("AddElement: %v", err)
	}
	if err := e.Set("/tags/1", strNode("b")); err != nil {
		t.Fatalf("Set element: %v", err)
	}
	if err := e.Remove("/tags/0"); err != nil {
		t.Fatalf("Remove element: %v", err)
	}
	if at(&e.Value, []string{"tags", "0"}).Text != "b" {
		t.Fatal("unexpected tags[0]")
	}
	if err := e.Remove("/port"); lip.CodeOf(err) != lip.CodeModcfgValue {
		t.Fatalf("Remove required code = %q", lip.CodeOf(err))
	}
	if err := e.AddMember("", "extra"); err != nil {
		t.Fatalf("AddMember: %v", err)
	}
	if err := e.AddMember("", "extra"); lip.CodeOf(err) != lip.CodeModcfgValue {
		t.Fatalf("duplicate AddMember code = %q", lip.CodeOf(err))
	}
	if err := e.Remove("/extra"); err != nil {
		t.Fatalf("Remove member: %v", err)
	}
}

func TestEditorSchemaMemberIsReadOnly(t *testing.T) {
	e, _, _ := openEditor(t, "config/demo.json", `{"$schema": "demo.schema.json", "port": 80}`, editorSchema)
	if !e.IsReadOnly("/$schema") || e.IsReadOnly("/port") {
		t.Fatal("IsReadOnly")
	}
	if err := e.Set("/$schema", strNode("x")); lip.CodeOf(err) != lip.CodeModcfgValue {
		t.Fatalf("Set $schema code = %q", lip.CodeOf(err))
	}
	if err := e.Remove("/$schema"); lip.CodeOf(err) != lip.CodeModcfgValue {
		t.Fatalf("Remove $schema code = %q", lip.CodeOf(err))
	}
}

func TestEditorTOMLAndSave(t *testing.T) {
	e, src, dir := openEditor(t, "config/demo.toml", "# c\na = 1 # one\n[t]\nb = [\"x\"]\n", "")
	if err := e.Set("/a", Node{Type: typeNull}); lip.CodeOf(err) != lip.CodeModcfgValue {
		t.Fatalf("TOML null code = %q", lip.CodeOf(err))
	}
	if err := e.Set("/a", numNode("2")); err != nil {
		t.Fatal(err)
	}
	if err := e.AddElement("/t/b"); err != nil {
		t.Fatal(err)
	}
	if err := Save(context.Background(), src, "config/demo.toml", e.Value); err != nil {
		t.Fatal(err)
	}
	got, _ := os.ReadFile(filepath.Join(dir, "config", "demo.toml"))
	if string(got) != "# c\na = 2 # one\n[t]\nb = [\"x\", \"\"]\n" {
		t.Fatalf("saved %q", got)
	}
}
