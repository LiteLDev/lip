package packagefile

import (
	"bufio"
	"compress/gzip"
	"context"
	"encoding/json"
	"errors"
	"os"
	"path/filepath"
	"strings"
	"testing"

	"github.com/LiteLDev/lip/sdk/go/internal/compat"
	"github.com/LiteLDev/lip/sdk/go/internal/doc"
	"github.com/LiteLDev/lip/sdk/go/internal/pkgfile"
)

const uuid3 = "289f771f-2c9a-4d73-9f3f-8492495a924d"

type fakeAsker struct {
	answers   []string
	questions []string
	notes     []string
}

func (f *fakeAsker) AskValid(question string, validate func(answer string) *string) *string {
	for {
		f.questions = append(f.questions, question)
		if len(f.answers) == 0 {
			return nil
		}
		a := strings.TrimSpace(f.answers[0])
		f.answers = f.answers[1:]
		if p := validate(a); p != nil {
			continue
		}
		return &a
	}
}

func (f *fakeAsker) Note(note string) {
	f.notes = append(f.notes, note)
}

func jsonOf(v any) string { return string(doc.MarshalJSONCompact(v)) }

func toothWith(body string) string {
	return `{"format_version": 3, "format_uuid": "` + uuid3 + `", "tooth": "example.com/pkg", "version": "1.0.0", "variants": [{"platform": "win-x64", ` + body + `}]}`
}

func TestInit(t *testing.T) {
	ctx := context.Background()
	dir := t.TempDir()
	if _, err := Init(ctx, dir, InitOptions{ID: "not a path"}); err == nil {
		t.Error("an id that is not one")
	}
	d, err := Init(ctx, dir, InitOptions{ID: "github.com/owner/repo"})
	if err != nil {
		t.Fatal(err)
	}
	if d.ID != "github.com/owner/repo" || d.Version != "0.1.0" {
		t.Fatalf("Init returned %+v", d)
	}
	data, _ := os.ReadFile(filepath.Join(dir, packageFileName))
	v, err := doc.ParseTOML(data)
	if err != nil {
		t.Fatal(err)
	}
	if got := jsonOf(v); got != `{"format":4,"id":"github.com/owner/repo","version":"0.1.0","variants":{"":[{"side":"server","platform":"win-x64"}]}}` {
		t.Errorf("wrote %s", got)
	}
	if _, err := Init(ctx, dir, InitOptions{ID: "github.com/owner/other"}); err == nil {
		t.Error("replaced lip.toml")
	}
	if b, _ := os.ReadFile(filepath.Join(dir, packageFileName)); string(b) != string(data) {
		t.Error("changed lip.toml")
	}
}

func TestMigrateFailsAndChangesNothing(t *testing.T) {
	ctx := context.Background()
	for name, files := range map[string]map[string]string{
		"no tooth.json": {},
		"lip.toml":      {"tooth.json": toothWith(`"assets": []`), "lip.toml": "x"},
		"format 4":      {"tooth.json": `{"format_version": 4}`},
		"not JSON":      {"tooth.json": `{"format_version": 3,}`},
		"not format 3":  {"tooth.json": `{"format_version": 3, "tooth": 1}`},
	} {
		dir := t.TempDir()
		for f, text := range files {
			_ = os.WriteFile(filepath.Join(dir, f), []byte(text), 0o644)
		}
		if _, err := Migrate(ctx, dir, &fakeAsker{}); err == nil {
			t.Errorf("%s: no error", name)
		}
		entries, _ := os.ReadDir(dir)
		if len(entries) != len(files) {
			t.Errorf("%s: %d files", name, len(entries))
		}
		for f, text := range files {
			if b, _ := os.ReadFile(filepath.Join(dir, f)); string(b) != text {
				t.Errorf("%s: %s changed", name, f)
			}
		}
	}
}

func TestMigrateDirectoryAndNotes(t *testing.T) {
	ctx := context.Background()
	dir := t.TempDir()
	tooth := `{"format_version": 3, "format_uuid": "` + uuid3 + `",
	  "tooth": "example.com/mod", "version": "1.0.0",
	  "variants": [ { "platform": "linux-x64",
	    "dependencies": { "github.com/LiteLDev/bds#linux": "1.21.130" } } ]}`
	if err := os.WriteFile(filepath.Join(dir, toothFileName), []byte(tooth), 0o644); err != nil {
		t.Fatal(err)
	}
	asker := &fakeAsker{}
	d, err := Migrate(ctx, dir, asker)
	if err != nil {
		t.Fatalf("Migrate: %v", err)
	}
	if d.ID != "example.com/mod" || d.Version != "1.0.0" {
		t.Fatalf("migrated doc = %+v", d)
	}
	if len(asker.notes) == 0 || !strings.Contains(asker.notes[0], `became "github.com/LiteLDev/minecraft#linux"`) {
		t.Errorf("notes = %q", asker.notes)
	}
	if _, err := os.Stat(filepath.Join(dir, toothFileName)); !os.IsNotExist(err) {
		t.Error("tooth.json was not deleted")
	}
	if _, err := os.Stat(filepath.Join(dir, packageFileName)); err != nil {
		t.Error("lip.toml was not created")
	}
	e := d.SelectEntry("", sideServer, "linux-x64")
	if e == nil || len(e.Deps) != 1 || e.Deps[0].Key != "github.com/LiteLDev/minecraft#linux" || e.Deps[0].Range != "1.21.130" {
		t.Fatalf("server entry = %+v", e)
	}
}

func TestParseFakeDependenciesAndGameBuilds(t *testing.T) {
	parse := func(deps string) (*Entry, error) {
		d, err := Parse([]byte("format = 4\nid = \"example.com/a\"\nversion = \"1.0.0\"\n" +
			"[[variants.\"\"]]\nside = \"server\"\nplatform = \"win-x64\"\n[variants.\"\".deps]\n" + deps))
		if err != nil {
			return nil, err
		}
		return d.SelectEntry("", sideServer, "win-x64"), nil
	}
	e, err := parse("\"@library\" = \"*\"\n\"@future\" = \"anything\"\n\"minecraft#windows\" = \"1.21.130\"\n")
	if err != nil {
		t.Fatal(err)
	}
	if e.Modpack || len(e.Deps) != 1 || e.Deps[0].Key != "github.com/LiteLDev/minecraft#windows" || e.Deps[0].Range != "1.21.130" {
		t.Errorf("entry %+v", e)
	}
	for _, bad := range []string{
		"\"@library\" = \"1\"\n", "\"@modpack\" = \"^1\"\n",
		"\"minecraft#client\" = \"*\"\n", "\"bds#x\" = \"*\"\n",
		"minecraft = \"*\"\n\"bds#linux\" = \"*\"\n",
	} {
		if _, err := parse(bad); err == nil {
			t.Errorf("%q is valid", bad)
		}
	}
}

func clientBuildBase(label string) (string, bool) {
	if label == "client" {
		return "", true
	}
	if rest, ok := strings.CutPrefix(label, "client_"); ok && rest != "" {
		return rest, true
	}
	return "", false
}

func TestMigrateAgreesWithDeriveConformance(t *testing.T) {
	f, err := os.Open(filepath.Join("..", "..", "..", "..", "tests", "sdk", "conformance", "migrate", "derive.jsonl.gz"))
	if err != nil {
		t.Fatal(err)
	}
	defer f.Close()
	gz, err := gzip.NewReader(f)
	if err != nil {
		t.Fatal(err)
	}
	platforms := []string{"win-x64", "win-arm64", "linux-x64"}
	errCannotAsk := errors.New("cannot ask")
	literal := false
	answer := func(question string, check func(string) string) (string, error) {
		if strings.Contains(question, "not a runtime identifier") {
			literal = true
		}
		if strings.Contains(question, "version range") {
			return "", errCannotAsk
		}
		var rids []string
		for _, p := range platforms {
			if check(p) == "" {
				rids = append(rids, p)
			}
		}
		if len(rids) == 0 {
			return "", errCannotAsk
		}
		return strings.Join(rids, ","), nil
	}
	sc := bufio.NewScanner(gz)
	sc.Buffer(nil, 16<<20)
	migrated, compared := 0, 0
	seen := map[string]bool{}
	for sc.Scan() {
		var row struct {
			Name  string `json:"name"`
			Tooth string `json:"tooth"`
		}
		if err := json.Unmarshal(sc.Bytes(), &row); err != nil {
			t.Fatal(err)
		}
		if seen[row.Tooth] {
			continue
		}
		seen[row.Tooth] = true
		literal = false
		text, _, err := migrateTooth([]byte(row.Tooth), answer)
		if err != nil || literal {
			continue
		}
		clientLabels := strings.Contains(row.Tooth, `"client`)
		migrated++
		d, err := Parse(text)
		if err != nil {
			t.Errorf("%s: %v\n%s", row.Name, err, text)
			continue
		}
		for _, v := range d.Variants {
			if _, client := clientBuildBase(v.Name); client {
				continue
			}
			for _, e := range v.Entries {
				if clientLabels && e.Side == sideClient {
					continue
				}
				derived, err := compat.Derive([]byte(row.Tooth), e.Side, e.Platform, nil)
				if err != nil {
					t.Errorf("%s: %s %s: derive: %v", row.Name, e.Side, e.Platform, err)
					continue
				}
				dtext, err := doc.MarshalTOML(derived.Raw)
				if err != nil {
					t.Fatal(err)
				}
				dd, err := pkgfile.ParseTOML(dtext)
				if err != nil {
					continue
				}
				want := dd.SelectEntry(v.Name, e.Side, e.Platform)
				if want == nil {
					t.Errorf("%s: %q %s %s: derive has no entry", row.Name, v.Name, e.Side, e.Platform)
					continue
				}
				compared++
				if !sameEntry(e, fromModelEntry(want)) {
					t.Errorf("%s: %q %s %s:\n got %+v\nwant %+v", row.Name, v.Name, e.Side, e.Platform, e, fromModelEntry(want))
				}
			}
		}
	}
	if err := sc.Err(); err != nil {
		t.Fatal(err)
	}
	if migrated < 100 || compared < 300 {
		t.Fatalf("migrated %d files, compared %d entries", migrated, compared)
	}
}

func sameEntry(a, b Entry) bool {
	return jsonOf(toAny(a)) == jsonOf(toAny(b))
}

func toAny(v any) any {
	b, _ := json.Marshal(v)
	out, _ := doc.ParseJSON(b, "")
	return out
}

func TestMigrateToothWithAtDependencies(t *testing.T) {
	dir := t.TempDir()
	tooth := `{
  "format_version": 3,
  "format_uuid": "289f771f-2c9a-4d73-9f3f-8492495a924d",
  "tooth": "github.com/test/lib",
  "version": "1.0.0",
  "variants": [{
    "platform": "win-x64",
    "dependencies": {
      "@library": "*",
      "@modpack": "*",
      "@future": "whatever",
      "@future_num": 42,
      "@future_obj": {"k": true},
      "@Modpack": "ignored",
      "github.com/LiteLDev/minecraft": ">=1.21.0"
    },
    "assets": [{
      "type": "self",
      "placements": [{"type": "file", "src": "a.txt", "dest": "a.txt"}]
    }]
  }]
}`
	if err := os.WriteFile(filepath.Join(dir, "tooth.json"), []byte(tooth), 0o644); err != nil {
		t.Fatal(err)
	}
	migrated, err := Migrate(context.Background(), dir, &fakeAsker{})
	if err != nil {
		t.Fatalf("Migrate failed: %v", err)
	}
	e := migrated.SelectEntry("", "server", "win-x64")
	if e == nil || !e.Modpack {
		t.Fatalf("expected modpack entry, got %+v", e)
	}
	raw, err := os.ReadFile(filepath.Join(dir, "lip.toml"))
	if err != nil {
		t.Fatal(err)
	}
	text := string(raw)
	if !strings.Contains(text, `"@library" = "*"`) || !strings.Contains(text, `"@modpack" = "*"`) {
		t.Fatalf("missing @library/@modpack in migrated lip.toml:\n%s", text)
	}
	if strings.Contains(text, "@future") || strings.Contains(text, "@Modpack") {
		t.Fatalf("ignored @ keys should not remain:\n%s", text)
	}

	for _, bad := range []string{`"@library": "^1.0.0"`, `"@modpack": ""`, `"@library": 123`} {
		badDir := t.TempDir()
		badTooth := `{
  "format_version": 3,
  "format_uuid": "289f771f-2c9a-4d73-9f3f-8492495a924d",
  "tooth": "github.com/test/bad",
  "version": "1.0.0",
  "variants": [{"platform": "win-x64", "dependencies": {` + bad + `}}]
}`
		if err := os.WriteFile(filepath.Join(badDir, "tooth.json"), []byte(badTooth), 0o644); err != nil {
			t.Fatal(err)
		}
		if _, err := Migrate(context.Background(), badDir, &fakeAsker{}); err == nil {
			t.Errorf("Migrate accepted invalid fake dependency %s", bad)
		}
	}
}
