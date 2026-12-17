package modconfig

import (
	"context"
	"crypto/sha256"
	"encoding/hex"
	"errors"
	"io"
	"net/http"
	"os"
	"path/filepath"
	"reflect"
	"strings"
	"testing"

	"github.com/LiteLDev/lip/sdk/go/host"
	"github.com/LiteLDev/lip/sdk/go/internal/doc"
	"github.com/LiteLDev/lip/sdk/go/internal/hosttest"
)

func write(t *testing.T, dir, rel, text string) {
	t.Helper()
	p := filepath.Join(dir, filepath.FromSlash(rel))
	if err := os.MkdirAll(filepath.Dir(p), 0o755); err != nil {
		t.Fatal(err)
	}
	if err := os.WriteFile(p, []byte(text), 0o644); err != nil {
		t.Fatal(err)
	}
}

func TestFiles(t *testing.T) {
	dir := t.TempDir()
	write(t, dir, "config/a.json", "{}")
	write(t, dir, "config/sub/deep/b.toml", "")
	write(t, dir, "config/c.txt", "")
	write(t, dir, "config.toml", "")
	write(t, dir, "money.json", "{}")
	write(t, dir, "data/config.json", "{}")
	got := Files(dir)
	want := []string{"config.toml", "config/a.json", "config/sub/deep/b.toml"}
	if !reflect.DeepEqual(got, want) {
		t.Fatalf("Files = %v, want %v", got, want)
	}
}

func TestResolveRejectsEscapes(t *testing.T) {
	dir := t.TempDir()
	write(t, dir, "config/a.json", "{}")
	write(t, filepath.Dir(dir), "outside.json", "{}")
	if _, err := resolveFile(dir, "config/a.json"); err != nil {
		t.Fatalf("a config file: %v", err)
	}
	for _, rel := range []string{"../outside.json", "config/../../outside.json", "manifest.json",
		"data/config.json", `config\a.json`, "/config/a.json", "config/missing.json", "config/"} {
		if _, err := resolveFile(dir, rel); err == nil {
			t.Errorf("resolveFile(%q) succeeded", rel)
		}
	}
	link := filepath.Join(dir, "config", "link.json")
	if err := os.Symlink(filepath.Join(filepath.Dir(dir), "outside.json"), link); err == nil {
		if _, err := resolveFile(dir, "config/link.json"); err == nil {
			t.Errorf("a link out of the mod directory was resolved")
		}
	}
}

func TestParseJSONAcceptsCommentsAndTrailingCommas(t *testing.T) {
	v, err := parseConfig(formatJSON, []byte("{\n // c\n \"a\": 1, /* x */ \"b\": [1, 2,],\n}\n"))
	if err != nil {
		t.Fatal(err)
	}
	o := v.(*doc.Object)
	if !reflect.DeepEqual(o.Keys(), []string{"a", "b"}) {
		t.Fatalf("keys = %v", o.Keys())
	}
}

func TestWrittenReference(t *testing.T) {
	jv, _ := parseConfig(formatJSON, []byte(`{"$schema": "s.json", "a": 1}`))
	if ref, member, ok := writtenReference(formatJSON, "", jv); !ok || !member || ref != "s.json" {
		t.Fatalf("json: %q %v %v", ref, member, ok)
	}
	text := "\n# hello\n#:schema  https://x/y.json \nkey = 1\n"
	tv, _ := parseConfig(formatTOML, []byte(text))
	if ref, member, ok := writtenReference(formatTOML, text, tv); !ok || member || ref != "https://x/y.json" {
		t.Fatalf("toml directive: %q %v %v", ref, member, ok)
	}
	text = "key = 1\n#:schema late.json\n"
	tv, _ = parseConfig(formatTOML, []byte(text))
	if _, _, ok := writtenReference(formatTOML, text, tv); ok {
		t.Fatalf("a directive after a key was read")
	}
	text = "\"$schema\" = \"k.json\"\n"
	tv, _ = parseConfig(formatTOML, []byte(text))
	if ref, member, ok := writtenReference(formatTOML, text, tv); !ok || !member || ref != "k.json" {
		t.Fatalf("toml key: %q %v %v", ref, member, ok)
	}
	if defaultReference("money.json") != "money.schema.json" {
		t.Fatalf("default reference")
	}
}

const sampleSchema = `{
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

func newMod(t *testing.T, rel, text string) (SchemaSource, string) {
	t.Helper()
	dir := t.TempDir()
	write(t, dir, rel, text)
	return SchemaSource{ModDirectory: dir}, rel
}

func TestReadWithSchemaNextToFile(t *testing.T) {
	ctx := context.Background()
	src, rel := newMod(t, "config/demo.json", `{"port": 70000, "name": "x", "tags": ["a"]}`)
	write(t, src.ModDirectory, "config/demo.schema.json", sampleSchema)
	res, err := Read(ctx, src, rel)
	if err != nil {
		t.Fatal(err)
	}
	if res.SchemaRef == nil || *res.SchemaRef != "demo.schema.json" || res.SchemaError != nil {
		t.Fatalf("ref %v error %v", res.SchemaRef, res.SchemaError)
	}
	if res.Report.Titles["/port"] != "Port" || res.Report.Descriptions["/port"] != "The port." {
		t.Fatalf("titles %v descriptions %v", res.Report.Titles, res.Report.Descriptions)
	}
	if res.Report.Titles["/name"] != "Name" || res.Report.Titles["/tags/0"] != "Tag" || res.Report.Titles[""] != "Demo" {
		t.Fatalf("titles %v", res.Report.Titles)
	}
	if len(res.Report.Errors["/port"]) == 0 || len(res.Report.Errors["/name"]) == 0 {
		t.Fatalf("errors %v", res.Report.Errors)
	}
	if len(res.Report.Errors["/tags/0"]) != 0 {
		t.Fatalf("errors %v", res.Report.Errors)
	}
}

func TestReadSchemaOutsideModIsNotUsed(t *testing.T) {
	ctx := context.Background()
	src, rel := newMod(t, "config/demo.json", `{"$schema": "../../outside.schema.json", "port": 1}`)
	write(t, filepath.Dir(src.ModDirectory), "outside.schema.json", `{"type":"string"}`)
	res, err := Read(ctx, src, rel)
	if err != nil {
		t.Fatal(err)
	}
	if res.SchemaError == nil || len(res.Report.Errors) != 0 {
		t.Fatalf("error %v report %v", res.SchemaError, res.Report.Errors)
	}
	for _, ref := range []string{"/etc/x.json", "file:///etc/x.json", "http://x/y.json", `C:\x.json`} {
		src2, rel2 := newMod(t, "config/demo.json", `{"$schema": "`+strings.ReplaceAll(ref, `\`, `\\`)+`"}`)
		res, err := Read(ctx, src2, rel2)
		if err != nil || res.SchemaError == nil {
			t.Errorf("%s: err %v schema error %v", ref, err, res.SchemaError)
		}
	}
}

type schemaTransport struct {
	fn func(req *http.Request) (*http.Response, error)
}

func (s *schemaTransport) RoundTrip(req *http.Request) (*http.Response, error) { return s.fn(req) }

func TestReadHTTPSSchemaUsesFetchAndCache(t *testing.T) {
	ctx := context.Background()
	src, rel := newMod(t, "config/demo.json", `{"$schema": "https://example.test/s.json", "port": "x"}`)
	cacheDir := filepath.Join(t.TempDir(), "cache")
	calls := 0
	env := &hosttest.Env{
		Cache: cacheDir,
		RoundTripper: &schemaTransport{fn: func(req *http.Request) (*http.Response, error) {
			calls++
			if req.URL.String() != "https://example.test/s.json" {
				t.Fatalf("fetched %q", req.URL.String())
			}
			body := `{"type":"object","properties":{"port":{"type":"integer"}}}`
			return &http.Response{
				StatusCode: 200,
				Body:       io.NopCloser(strings.NewReader(body)),
				Request:    req,
			}, nil
		}},
	}
	src.Host = host.Host{Environment: env}
	res, err := Read(ctx, src, rel)
	if err != nil || res.SchemaError != nil || len(res.Report.Errors["/port"]) == 0 {
		t.Fatalf("err %v, schema error %v, errors %v", err, res.SchemaError, res.Report)
	}
	sum := sha256.Sum256([]byte("https://example.test/s.json"))
	entries, _ := os.ReadDir(cacheDir)
	if len(entries) != 1 || entries[0].Name() != "http-"+hex.EncodeToString(sum[:]) {
		t.Fatalf("cache entries %v", entries)
	}
	env.RoundTripper = &schemaTransport{fn: func(*http.Request) (*http.Response, error) { return nil, errors.New("offline") }}
	res, err = Read(ctx, src, rel)
	if err != nil || res.SchemaError != nil || len(res.Report.Errors["/port"]) == 0 {
		t.Fatalf("cached: err %v, schema error %v", err, res.SchemaError)
	}
	env.Cache = ""
	res, _ = Read(ctx, src, rel)
	if res.SchemaError == nil {
		t.Fatalf("offline without a cache was used")
	}
	if calls != 1 {
		t.Fatalf("calls = %d", calls)
	}
}

func setMember(o *Node, key string, v Node) {
	for i, k := range o.Keys {
		if k == key {
			o.Children[i] = v
			return
		}
	}
	o.Keys = append(o.Keys, key)
	o.Children = append(o.Children, v)
}

func TestCheckRejectsNewErrorsOnly(t *testing.T) {
	ctx := context.Background()
	src, rel := newMod(t, "config/demo.json", `{"port": 80, "name": "a"}`)
	write(t, src.ModDirectory, "config/demo.schema.json", sampleSchema)
	res, err := Read(ctx, src, rel)
	if err != nil {
		t.Fatal(err)
	}
	before := res.Value
	after := cloneNode(before)
	setMember(&after, "name", Node{Type: typeString, Text: "b"})
	got, err := Check(ctx, src, rel, before, after, "/name")
	if err != nil || got.Reason != nil {
		t.Fatalf("existing error: %v %v", err, got.Reason)
	}
	after = cloneNode(before)
	setMember(&after, "port", Node{Type: typeNumber, Text: "70000"})
	got, _ = Check(ctx, src, rel, before, after, "/port")
	if got.Reason == nil {
		t.Fatalf("a port out of range was taken")
	}
	got, _ = Check(ctx, src, rel, before, after, "/name")
	if got.Reason != nil {
		t.Fatalf("reason %q", *got.Reason)
	}
	after = cloneNode(before)
	setMember(&after, "port", Node{Type: typeNumber, Text: "8080"})
	got, _ = Check(ctx, src, rel, before, after, "/port")
	if got.Reason != nil || len(got.Report.Errors["/name"]) == 0 {
		t.Fatalf("reason %v errors %v", got.Reason, got.Report.Errors)
	}
}

func TestCheckTOMLNull(t *testing.T) {
	ctx := context.Background()
	src, rel := newMod(t, "config/demo.toml", "a = 1\n")
	res, _ := Read(ctx, src, rel)
	after := cloneNode(res.Value)
	setMember(&after, "a", Node{Type: typeNull})
	got, err := Check(ctx, src, rel, res.Value, after, "/a")
	if err != nil || got.Reason == nil {
		t.Fatalf("%v %+v", err, got)
	}
}

func TestSaveJSONWritesWholeFileInOrder(t *testing.T) {
	ctx := context.Background()
	src, rel := newMod(t, "config/demo.json", "{\n // note\n \"b\": 1, \"a\": [1,],\n}\n")
	res, err := Read(ctx, src, rel)
	if err != nil {
		t.Fatal(err)
	}
	setMember(&res.Value, "c", Node{Type: typeString, Text: "x"})
	if err := Save(ctx, src, rel, res.Value); err != nil {
		t.Fatal(err)
	}
	data, _ := os.ReadFile(filepath.Join(src.ModDirectory, "config", "demo.json"))
	want := "{\n  \"b\": 1,\n  \"a\": [\n    1\n  ],\n  \"c\": \"x\"\n}\n"
	if string(data) != want {
		t.Fatalf("got %q want %q", data, want)
	}
}

func TestSaveTOMLKeepsComments(t *testing.T) {
	ctx := context.Background()
	text := "# top\nname = \"x\" # trailing\nport = 80\n\n[server]\nhost = \"a\"\n# keep me\ndebug = false\n"
	src, rel := newMod(t, "config/demo.toml", text)
	res, err := Read(ctx, src, rel)
	if err != nil {
		t.Fatal(err)
	}
	setMember(&res.Value, "port", Node{Type: typeNumber, Text: "81"})
	setMember(&res.Value.Children[2], "debug", Node{Type: typeBoolean, Bool: true})
	if err := Save(ctx, src, rel, res.Value); err != nil {
		t.Fatal(err)
	}
	data, _ := os.ReadFile(filepath.Join(src.ModDirectory, "config", "demo.toml"))
	want := "# top\nname = \"x\" # trailing\nport = 81\n\n[server]\nhost = \"a\"\n# keep me\ndebug = true\n"
	if string(data) != want {
		t.Fatalf("got %q want %q", data, want)
	}
}
