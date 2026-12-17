package modconfig

import (
	"os"
	"path/filepath"
	"strings"
	"testing"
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

func openEditor(t *testing.T, rel, text, schema string) (*Editor, string) {
	t.Helper()
	dir := t.TempDir()
	write(t, dir, rel, text)
	if schema != "" {
		write(t, dir, "config/demo.schema.json", schema)
	}
	src := SchemaSource{ModDir: dir}
	read, err := Read(src, rel)
	if err != nil {
		t.Fatal(err)
	}
	return NewEditor(src, rel, read), dir
}

func path(tokens ...string) []string { return tokens }

func numNode(text string) *Node { return NewValue(TypeNumber, text) }
func str(text string) *Node     { return NewValue(TypeString, text) }

func TestEditorValidEditIsTakenAndMakesTheFileDirty(t *testing.T) {
	e, _ := openEditor(t, "config/demo.json", `{"port": 80, "name": "ab"}`, editorSchema)
	if e.IsDirty() {
		t.Fatal("dirty after reading")
	}
	if o := e.Set(path("port"), numNode("8080")); !o.Taken {
		t.Fatalf("Set: %+v", o)
	}
	if !e.IsDirty() || e.Get(path("port")).Text != "8080" {
		t.Fatalf("dirty %v, port %+v", e.IsDirty(), e.Get(path("port")))
	}
}

func TestEditorEditThatAddsAnErrorIsRefused(t *testing.T) {
	e, _ := openEditor(t, "config/demo.json", `{"port": 80, "name": "ab"}`, editorSchema)
	o := e.Set(path("port"), numNode("70000"))
	if o.Taken || o.Problem != ProblemSchema || !strings.Contains(o.Reason, "70,000") {
		t.Fatalf("Set: %+v", o)
	}
	if e.Get(path("port")).Text != "80" || e.IsDirty() {
		t.Fatal("a refused edit changed the value")
	}
}

func TestEditorExistingErrorsDoNotStopEdits(t *testing.T) {
	e, _ := openEditor(t, "config/demo.json", `{"port": 0, "name": "a"}`, editorSchema)
	if len(e.Report().Below("/port")) == 0 {
		t.Fatal("no error at /port")
	}
	if !e.Set(path("port"), numNode("-5")).Taken || !e.Set(path("name"), str("b")).Taken {
		t.Fatal("an existing error stopped an edit")
	}
	if !e.Set(path("port"), numNode("80")).Taken || len(e.Report().Below("/port")) != 0 {
		t.Fatal("fixing the error did not clear it")
	}
}

func TestEditorMembersAndElements(t *testing.T) {
	e, _ := openEditor(t, "config/demo.json", `{"port": 80, "tags": ["a"]}`, editorSchema)
	if !e.AddElement(path("tags"), str("b")).Taken || len(e.Get(path("tags")).Children) != 2 {
		t.Fatal("AddElement")
	}
	if e.AddElement(path("tags"), numNode("1")).Taken {
		t.Fatal("a number was taken as a tag")
	}
	if !e.Remove(path("tags", "0")).Taken || e.Get(path("tags", "0")).Text != "b" {
		t.Fatal("Remove of an element")
	}
	if o := e.Remove(path("port")); o.Taken || o.Problem != ProblemSchema {
		t.Fatalf("Remove of a required member: %+v", o)
	}
	if !e.AddMember(path(), "extra", NewValue(TypeBoolean, "true")).Taken {
		t.Fatal("AddMember")
	}
	if o := e.AddMember(path(), "extra", NewValue(TypeBoolean, "false")); o.Problem != ProblemExists || o.Name != "extra" {
		t.Fatalf("AddMember of an existing member: %+v", o)
	}
	if o := e.AddMember(path(), "", NewValue(TypeBoolean, "false")); o.Problem != ProblemEmptyName {
		t.Fatalf("AddMember of an empty name: %+v", o)
	}
	if !e.Remove(path("extra")).Taken {
		t.Fatal("Remove of a member")
	}
	for _, o := range []Outcome{e.Remove(path()), e.Remove(path("missing")), e.AddElement(path("port"), numNode("1")),
		e.Set(path("tags", "9"), str("x")), e.AddMember(path("tags"), "x", str("x"))} {
		if o.Taken || o.Problem != ProblemFailed {
			t.Fatalf("an edit of a missing place: %+v", o)
		}
	}
}

func TestEditorTOMLTakesNoNull(t *testing.T) {
	e, _ := openEditor(t, "config/demo.toml", "a = 1\n", "")
	if o := e.Set(path("a"), NewValue(TypeNull, "")); o.Taken || o.Problem != ProblemTOMLNull {
		t.Fatalf("Set null: %+v", o)
	}
	if !e.IsTOML() || !e.AddMember(path(), "b", str("x")).Taken || e.AddMember(path(), "c", NewValue(TypeNull, "")).Taken {
		t.Fatal("TOML members")
	}
	j, _ := openEditor(t, "config/demo.json", `{"a": 1}`, "")
	if j.IsTOML() || !j.Set(path("a"), NewValue(TypeNull, "")).Taken {
		t.Fatal("JSON takes null")
	}
}

func TestEditorSchemaMemberIsReadOnly(t *testing.T) {
	e, _ := openEditor(t, "config/demo.json", `{"$schema": "demo.schema.json", "port": 80}`, editorSchema)
	if !e.IsReadOnly(path("$schema")) || e.IsReadOnly(path("port")) {
		t.Fatal("IsReadOnly")
	}
	if e.Set(path("$schema"), str("x")).Problem != ProblemReadOnly || e.Remove(path("$schema")).Problem != ProblemReadOnly {
		t.Fatal("the $schema member was edited")
	}
	if o := e.Set(path(), NewValue(TypeObject, "")); o.Problem != ProblemReadOnly {
		t.Fatalf("a new root without $schema: %+v", o)
	}
	root := e.Root().Clone()
	root.Children[1] = numNode("81")
	if o := e.Set(path(), root); !o.Taken {
		t.Fatalf("a new root with $schema: %+v", o)
	}
	e, _ = openEditor(t, "config/demo.json", `{"port": 80}`, editorSchema)
	if e.IsReadOnly(path("$schema")) {
		t.Fatal("a file without the member has a read-only $schema")
	}
	e, _ = openEditor(t, "config/demo.toml", "\"$schema\" = \"x.json\"\na = 1\n", "")
	if !e.IsReadOnly(path("$schema")) {
		t.Fatal("the TOML key $schema is not read-only")
	}
	e, _ = openEditor(t, "config/demo.toml", "#:schema x.json\na = 1\n", "")
	if e.IsReadOnly(path("$schema")) {
		t.Fatal("the TOML directive is a member")
	}
}

func TestEditorSaveWritesWhatWasEdited(t *testing.T) {
	e, dir := openEditor(t, "config/demo.toml", "# c\na = 1 # one\n[t]\nb = [1]\n", "")
	if !e.Set(path("a"), numNode("2")).Taken || !e.AddElement(path("t", "b"), numNode("2")).Taken {
		t.Fatal("edits")
	}
	if err := e.Save(); err != nil {
		t.Fatal(err)
	}
	if e.IsDirty() {
		t.Fatal("dirty after Save")
	}
	got, _ := os.ReadFile(filepath.Join(dir, "config", "demo.toml"))
	if string(got) != "# c\na = 2 # one\n[t]\nb = [1, 2]\n" {
		t.Fatalf("saved %q", got)
	}
}

func TestEditorRootAndScalars(t *testing.T) {
	e, _ := openEditor(t, "config/demo.json", "5", "")
	if !e.Set(path(), str("s")).Taken || e.Root().Text != "s" {
		t.Fatal("Set of the root")
	}
	e, _ = openEditor(t, "config/demo.json", "[1, [2]]", "")
	if !e.Set(path("1", "0"), numNode("9")).Taken || e.Get(path("1", "0")).Text != "9" {
		t.Fatal("Set of a nested element")
	}
	if p := Pointer(path("a/b", "c~d")); p != "/a~1b/c~0d" {
		t.Fatalf("Pointer = %q", p)
	}
}

func TestNewValue(t *testing.T) {
	if NewValue(TypeObject, "").Type != TypeObject || NewValue(TypeArray, "").Type != TypeArray ||
		!NewValue(TypeBoolean, "true").Bool || NewValue(TypeNumber, "1.5").Text != "1.5" ||
		NewValue(TypeNumber, "abc") != nil || NewValue(TypeNull, "").Type != TypeNull ||
		NewValue(TypeString, "x").Text != "x" {
		t.Fatal("NewValue")
	}
}
