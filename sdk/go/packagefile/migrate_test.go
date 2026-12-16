package packagefile

import (
	"bufio"
	"compress/gzip"
	"encoding/json"
	"errors"
	"os"
	"path/filepath"
	"slices"
	"strings"
	"testing"

	"github.com/LiteLDev/lip/sdk/go/compat"
	"github.com/LiteLDev/lip/sdk/go/doc"
	"github.com/LiteLDev/lip/sdk/go/pkgfile"
)

const uuid3 = "289f771f-2c9a-4d73-9f3f-8492495a924d"

// fakeAsker answers questions from a queue, trimmed, asking again while the
// answer is not valid; with no answer left it cannot ask, like a redirected
// terminal.
type fakeAsker struct {
	answers   []string
	questions []string
	warnings  []string
}

var errCannotAsk = errors.New("cannot ask")

func (f *fakeAsker) ask(question string, check func(string) string) (string, error) {
	for {
		f.questions = append(f.questions, question)
		if len(f.answers) == 0 {
			return "", errCannotAsk
		}
		a := strings.TrimSpace(f.answers[0])
		f.answers = f.answers[1:]
		if p := check(a); p != "" {
			f.warnings = append(f.warnings, p)
			continue
		}
		return a, nil
	}
}

func migrateText(t *testing.T, tooth string, answers ...string) (*Document, []string, *fakeAsker) {
	t.Helper()
	asker := &fakeAsker{answers: answers}
	text, notes, err := MigrateTooth([]byte(tooth), asker.ask)
	if err != nil {
		t.Fatal(err)
	}
	d, err := Parse(text)
	if err != nil {
		t.Fatalf("%v\n%s", err, text)
	}
	return d, notes, asker
}

type entryRow struct{ variant, side, platform, deps string }

func rows(d *Document) []entryRow {
	var out []entryRow
	for _, v := range d.Variants {
		for _, e := range v.Entries {
			var deps []string
			for _, dep := range e.Deps {
				deps = append(deps, dep.Key+"="+dep.Range)
			}
			if e.Game != "" {
				deps = append(deps, "game="+e.Game)
			}
			out = append(out, entryRow{v.Name, e.Side, e.Platform, strings.Join(deps, ",")})
		}
	}
	return out
}

func TestMigrateLabelsTakeTheSideFromLeviLamina(t *testing.T) {
	d, notes, asker := migrateText(t, `{
	  "format_version": 3, "format_uuid": "`+uuid3+`",
	  "tooth": "github.com/LiteLDev/LegacyMoney", "version": "0.22.0",
	  "info": { "name": "Legacy Money", "description": "d", "tags": ["economy"],
	            "avatar_url": "https://example.com/a.png" },
	  "variants": [
	    { "platform": "win-x64", "dependencies": { "github.com/LiteLDev/LeviLamina": "1.0.0" } },
	    { "label": "client", "platform": "win-x64",
	      "dependencies": { "github.com/LiteLDev/LeviLamina#client": "1.0.0" } },
	    { "label": "tool", "platform": "win-x64", "dependencies": { "github.com/a/tool": "1.0.0" } }
	  ]
	}`)
	if len(asker.questions) != 0 || len(notes) != 0 {
		t.Errorf("questions %v, notes %v", asker.questions, notes)
	}
	want := []entryRow{
		{"", "server", "win-x64", "github.com/LiteLDev/LeviLamina=1.0.0"},
		{"client", "client", "win-x64", "github.com/LiteLDev/LeviLamina#client=1.0.0"},
		{"tool", "server", "win-x64", "github.com/a/tool=1.0.0"},
		{"tool", "client", "win-x64", "github.com/a/tool=1.0.0"},
	}
	if got := rows(d); !slices.Equal(got, want) {
		t.Errorf("got %v", got)
	}
	raw := d.Raw.(*doc.Object)
	if info, _ := raw.Get("info"); jsonOf(info) != `{"name":"Legacy Money","description":"d","tags":["economy"],"logo":"https://example.com/a.png"}` {
		t.Errorf("info %s", jsonOf(info))
	}
	if strings.Join(raw.Keys(), ",") != "format,id,version,info,variants" {
		t.Errorf("keys %v", raw.Keys())
	}
}

func TestMigrateEverySelectedEntryAgreesWithDerive(t *testing.T) {
	tooth := `{
	  "format_version": 3, "format_uuid": "` + uuid3 + `",
	  "tooth": "github.com/o/tool", "version": "1.0.0",
	  "variants": [
	    { "dependencies": { "github.com/o/common": ">=1.0.0" } },
	    { "platform": "win-*", "dependencies": { "github.com/o/win": "1.*" } },
	    { "label": "client", "platform": "win-x64",
	      "dependencies": { "github.com/o/c": "^2.0.0", "github.com/LiteLDev/LeviLamina#client": "1.0.0" } }
	  ]
	}`
	d, _, _ := migrateText(t, tooth, "win-x64, win-arm64", "win-x64, linux-x64")
	for _, v := range d.Variants {
		for _, e := range v.Entries {
			derived, err := compat.Derive([]byte(tooth), e.Side, e.Platform, nil)
			if err != nil {
				t.Fatal(err)
			}
			de, _ := derived.EntriesOf(v.Name)
			if len(de) != 1 || !slices.Equal(de[0].Deps, e.Deps) {
				t.Errorf("%s %s %s: %v, derived %v", v.Name, e.Side, e.Platform, e.Deps, de)
			}
		}
	}
	var got []string
	for _, r := range rows(d) {
		got = append(got, r.variant+"/"+r.side+"/"+r.platform)
	}
	want := []string{"/server/win-x64", "/client/win-x64", "/server/linux-x64", "/client/linux-x64",
		"/server/win-arm64", "/client/win-arm64", "client/client/win-x64"}
	if !slices.Equal(got, want) {
		t.Errorf("got %v", got)
	}
}

func TestMigratePlatformPatternAsksForMatchingPlatformsOnce(t *testing.T) {
	d, _, asker := migrateText(t, `{
	  "format_version": 3, "format_uuid": "`+uuid3+`",
	  "tooth": "github.com/o/tool", "version": "1.0.0",
	  "variants": [
	    { "platform": "win-*", "dependencies": { "github.com/o/a": "1.0.0" } },
	    { "label": "lua", "platform": "win-*" },
	    { "platform": "linux-x64", "dependencies": { "github.com/o/b": "1.0.0" } }
	  ]
	}`, "linux-x64", "win-x64,win-arm64")
	if len(asker.questions) != 2 || !strings.Contains(asker.questions[0], "'win-*'") ||
		len(asker.warnings) != 1 || !strings.Contains(asker.warnings[0], "'linux-x64' does not match 'win-*'") {
		t.Errorf("questions %v, warnings %v", asker.questions, asker.warnings)
	}
	var got []string
	for _, r := range rows(d) {
		got = append(got, r.variant+"/"+r.side+"/"+r.platform+"/"+r.deps)
	}
	// An array of tables without tables is written inline, before the
	// arrays of tables: the variant "lua" comes first in the file.
	slices.SortStableFunc(got, func(a, b string) int {
		return strings.Compare(a[:strings.IndexByte(a, '/')], b[:strings.IndexByte(b, '/')])
	})
	want := []string{
		"/server/win-x64/github.com/o/a=1.0.0", "/client/win-x64/github.com/o/a=1.0.0",
		"/server/win-arm64/github.com/o/a=1.0.0", "/client/win-arm64/github.com/o/a=1.0.0",
		"/server/linux-x64/github.com/o/b=1.0.0", "/client/linux-x64/github.com/o/b=1.0.0",
		"lua/server/win-x64/", "lua/client/win-x64/", "lua/server/win-arm64/", "lua/client/win-arm64/",
	}
	if !slices.Equal(got, want) {
		t.Errorf("got %v", got)
	}
}

func TestMigrateQuestionWithoutTerminalFails(t *testing.T) {
	asker := &fakeAsker{}
	_, _, err := MigrateTooth([]byte(`{"format_version": 3, "format_uuid": "`+uuid3+`",
	  "tooth": "example.com/engine", "version": "1.0.0", "variants": [ { "label": "lua" } ]}`), asker.ask)
	if !errors.Is(err, errCannotAsk) {
		t.Errorf("err %v", err)
	}
}

func TestMigrateLeviLaminaClientLabelMergesIntoDefaultVariantWithRaisedRange(t *testing.T) {
	d, notes, _ := migrateText(t, `{
	  "format_version": 3, "format_uuid": "`+uuid3+`",
	  "tooth": "github.com/engsr6982/FastMiner", "version": "0.21.1",
	  "variants": [
	    { "platform": "win-x64", "dependencies": { "github.com/LiteLDev/LeviLamina": "26.60.*" } },
	    { "label": "client", "platform": "win-x64",
	      "dependencies": { "github.com/LiteLDev/LeviLamina#client": "26.60.*" } }
	  ]
	}`)
	want := []entryRow{
		{"", "server", "win-x64", "github.com/LiteLDev/LeviLamina=26.60.*"},
		{"", "client", "win-x64", "github.com/LiteLDev/LeviLamina=~26.60.8"},
	}
	if got := rows(d); !slices.Equal(got, want) {
		t.Errorf("got %v", got)
	}
	if len(notes) != 2 ||
		!strings.HasPrefix(notes[0], `variants.client (client, win-x64).deps["github.com/LiteLDev/LeviLamina#client"]: became "github.com/LiteLDev/LeviLamina" = "~26.60.8".`) ||
		!strings.Contains(notes[0], "The range '26.60.*' was raised to '~26.60.8'") ||
		!strings.HasPrefix(notes[1], `variants.client (client, win-x64): became an entry of the variant ""`) {
		t.Errorf("notes %q", notes)
	}
}

func TestMigrateOnlyClientLabelBecomesDefaultVariant(t *testing.T) {
	for rng, want := range map[string]string{
		">=26.60.9":            ">=26.60.9",
		"*":                    ">=26.60.8",
		">=26.60.8-rc.1":       ">=26.60.8",
		"26.60.7 || >=26.70.0": ">=26.70.0",
		"^26.0.0":              "^26.60.8",
	} {
		d, notes, _ := migrateText(t, `{"format_version": 3, "format_uuid": "`+uuid3+`",
		  "tooth": "example.com/mod", "version": "1.0.0",
		  "variants": [ { "label": "client", "platform": "win-x64",
		    "dependencies": { "github.com/LiteLDev/LeviLamina#client": "`+rng+`" } } ]}`)
		got := rows(d)
		if len(got) != 1 || got[0] != (entryRow{"", "client", "win-x64", "github.com/LiteLDev/LeviLamina=" + want}) {
			t.Errorf("%s: %v", rng, got)
		}
		if len(notes) != 2 || strings.Contains(notes[0], "was raised") != (rng != want) {
			t.Errorf("%s: notes %q", rng, notes)
		}
	}
}

func TestMigrateClientLabelWithClientEntryInDefaultIsKeptWithNote(t *testing.T) {
	d, notes, _ := migrateText(t, `{"format_version": 3, "format_uuid": "`+uuid3+`",
	  "tooth": "example.com/mod", "version": "1.0.0",
	  "variants": [
	    { "platform": "win-x64", "dependencies": { "example.com/lib": "1.*" } },
	    { "label": "client", "platform": "win-x64",
	      "dependencies": { "github.com/LiteLDev/LeviLamina#client": "26.60.*" } }
	  ]}`)
	want := []entryRow{
		{"", "server", "win-x64", "example.com/lib=1.*"},
		{"", "client", "win-x64", "example.com/lib=1.*"},
		{"client", "client", "win-x64", "github.com/LiteLDev/LeviLamina=~26.60.8"},
	}
	if got := rows(d); !slices.Equal(got, want) {
		t.Errorf("got %v", got)
	}
	if len(notes) != 2 || !strings.HasPrefix(notes[1], `variants.client (client, win-x64): was kept, as the variant "" already has an entry for the client and win-x64.`) {
		t.Errorf("notes %q", notes)
	}
}

func TestMigrateLeviLaminaClientRangeOfToothJSONEraIsKept(t *testing.T) {
	d, notes, _ := migrateText(t, `{"format_version": 3, "format_uuid": "`+uuid3+`",
	  "tooth": "example.com/mod", "version": "1.0.0",
	  "variants": [ { "label": "client", "platform": "win-x64",
	    "dependencies": { "github.com/LiteLDev/LeviLamina#client": "<=26.60.7" } } ]}`)
	if got := rows(d); len(got) != 1 || got[0].variant != "client" ||
		got[0].deps != "github.com/LiteLDev/LeviLamina#client=<=26.60.7" || len(notes) != 0 {
		t.Errorf("got %v, notes %q", got, notes)
	}
}

// Writers write the game as github.com/LiteLDev/minecraft
// (prot/lip-package.7.scd, "Dependency kinds").
func TestMigrateWritesTheGameAsMinecraft(t *testing.T) {
	d, notes, _ := migrateText(t, `{"format_version": 3, "format_uuid": "`+uuid3+`",
	  "tooth": "example.com/mod", "version": "1.0.0",
	  "variants": [ { "platform": "win-x64",
	    "dependencies": { "github.com/LiteLDev/bds": "1.21.130", "github.com/LiteLDev/LeviLamina": "1.*" } } ]}`)
	raw := d.Raw.(*doc.Object)
	v, _ := raw.Get("variants")
	entries, _ := v.(*doc.Object).Get("")
	deps, _ := entries.([]any)[0].(*doc.Object).Get("deps")
	if got := strings.Join(deps.(*doc.Object).Keys(), ","); got != "github.com/LiteLDev/minecraft,github.com/LiteLDev/LeviLamina" {
		t.Errorf("deps %s", got)
	}
	if len(notes) != 1 || !strings.Contains(notes[0], `became "github.com/LiteLDev/minecraft"`) {
		t.Errorf("notes %q", notes)
	}
}

func TestDroppedFields(t *testing.T) {
	_, notes, _ := migrateText(t, `{"format_version": 3, "format_uuid": "`+uuid3+`",
	  "tooth": "example.com/mod", "version": "1.0.0",
	  "variants": [ { "platform": "win-x64",
	    "scripts": { "pre_pack": ["x"], "custom": [], "install": ["echo"] } } ]}`)
	if len(notes) != 1 || notes[0] != "variants[0].scripts.pre_pack: lip.toml only has install and uninstall hooks; it was dropped." {
		t.Errorf("notes %q", notes)
	}
}

// lip pkg migrate keeps the templates of tooth.json, and the lip.toml it
// writes reads back as the package file migrated.
func toothWith(members string) string {
	return `{
  "format_version": 3, "format_uuid": "` + uuid3 + `",
  "tooth": "github.com/test/tool", "version": "1.2.3",
  "info": { "name": "Tool", "description": "", "tags": [] },
  "variants": [ { "label": "", "platform": "win-x64", ` + members + ` } ]
}`
}

func migrateRepo(t *testing.T, tooth string) (string, *Entry) {
	t.Helper()
	dir := t.TempDir()
	if err := os.WriteFile(filepath.Join(dir, ToothFileName), []byte(tooth), 0o644); err != nil {
		t.Fatal(err)
	}
	asker := &fakeAsker{}
	if _, err := Migrate(dir, asker.ask); err != nil {
		t.Fatal(err)
	}
	if _, err := os.Stat(filepath.Join(dir, ToothFileName)); err == nil {
		t.Error("tooth.json is left")
	}
	if _, err := os.Stat(filepath.Join(dir, FileName+".tmp")); err == nil {
		t.Error("lip.toml.tmp is left")
	}
	data, err := os.ReadFile(filepath.Join(dir, FileName))
	if err != nil {
		t.Fatal(err)
	}
	d, err := Parse(data)
	if err != nil {
		t.Fatalf("%v\n%s", err, data)
	}
	return string(data), d.SelectEntry("", "server", "win-x64")
}

func TestMigrateTemplates(t *testing.T) {
	text, e := migrateRepo(t, toothWith(`"assets": [ { "type": "zip",
	  "urls": [ "https://example.com/v{{version}}/tool-{{ version }}.zip" ] } ]`))
	if !strings.Contains(text, `"https://example.com/v{{version}}/tool-{{ version }}.zip"`) ||
		e.Assets[0].URLs[0] != "https://example.com/v1.2.3/tool-1.2.3.zip" {
		t.Errorf("version in URL:\n%s", text)
	}

	text, e = migrateRepo(t, toothWith(`"scripts": { "install": [ "echo {{tooth}} {{info.name}}" ] }`))
	if !strings.Contains(text, `"echo {{id}} {{info.name}}"`) || e.Hooks.PostInstall[0] != "echo github.com/test/tool Tool" {
		t.Errorf("tooth variable:\n%s", text)
	}

	text, e = migrateRepo(t, toothWith(`"assets": [ { "type": "self", "placements": [
	  { "type": "dir", "src": "out\\{{version}}", "dest": "./plugins/{{info.name}}" } ] } ],
	  "preserve_files": [ "{{info.name}}.json" ]`))
	if !strings.Contains(text, `"out/{{version}}/"`) || !strings.Contains(text, `"plugins/{{info.name}}/"`) ||
		!strings.Contains(text, `"**/{{info.name}}.json"`) ||
		e.Assets[0].Place[0] != (Placement{Src: "out/1.2.3/", Dest: "plugins/Tool/"}) || e.Preserve[0] != "**/Tool.json" {
		t.Errorf("paths:\n%s", text)
	}

	text, e = migrateRepo(t, toothWith(`"scripts": { "install": [ "echo {{format_version}}" ] }`))
	if !strings.Contains(text, `"echo 3"`) || e.Hooks.PostInstall[0] != "echo 3" {
		t.Errorf("format_version:\n%s", text)
	}

	text, e = migrateRepo(t, toothWith(`"scripts": { "install": [ "echo {{ '{{' }}x}}" ] }`))
	if strings.Contains(text, `"echo {{x}}"`) || e.Hooks.PostInstall[0] != "echo {{x}}" {
		t.Errorf("braces:\n%s", text)
	}

	text, e = migrateRepo(t, `{
	  "format_version": 2, "tooth": "github.com/test/tool", "version": "1.2.3",
	  "info": { "name": "Tool", "description": "", "author": "", "tags": [] },
	  "asset_url": "https://example.com/v$(version)/tool.zip",
	  "files": { "place": [ { "src": "bin/*", "dest": "tools/$(version)/" } ] },
	  "platforms": [ { "goos": "windows", "goarch": "amd64",
	    "commands": { "post_install": [ "echo $(path)" ] } } ]
	}`)
	if !strings.Contains(text, `"https://example.com/v{{version}}/tool.zip"`) ||
		!strings.Contains(text, `"tools/{{version}}/"`) || !strings.Contains(text, `"echo {{id}}"`) ||
		e.Assets[0].URLs[0] != "https://example.com/v1.2.3/tool.zip" || e.Hooks.PostInstall[0] != "echo github.com/test/tool" {
		t.Errorf("format 2:\n%s", text)
	}
}

func TestMigrateFailsAndChangesNothing(t *testing.T) {
	for name, files := range map[string]map[string]string{
		"no tooth.json": {},
		"lip.toml":      {"tooth.json": toothWith(`"assets": []`), "lip.toml": "x"},
		"format 4":      {"tooth.json": `{"format_version": 4}`},
		"not JSON":      {"tooth.json": `{"format_version": 3,}`},
		"not format 3":  {"tooth.json": `{"format_version": 3, "tooth": 1}`},
	} {
		dir := t.TempDir()
		for f, text := range files {
			os.WriteFile(filepath.Join(dir, f), []byte(text), 0o644)
		}
		if _, err := Migrate(dir, (&fakeAsker{}).ask); err == nil {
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

func TestInit(t *testing.T) {
	dir := t.TempDir()
	if err := Init(dir, "not a path"); err == nil {
		t.Error("an id that is not one")
	}
	if err := Init(dir, "github.com/owner/repo"); err != nil {
		t.Fatal(err)
	}
	data, _ := os.ReadFile(filepath.Join(dir, FileName))
	v, err := doc.ParseTOML(data)
	if err != nil {
		t.Fatal(err)
	}
	if got := jsonOf(v); got != `{"format":4,"id":"github.com/owner/repo","version":"0.1.0","variants":{"":[{"side":"server","platform":"win-x64"}]}}` {
		t.Errorf("wrote %s", got)
	}
	if err := Init(dir, "github.com/owner/other"); err == nil {
		t.Error("replaced lip.toml")
	}
	if b, _ := os.ReadFile(filepath.Join(dir, FileName)); string(b) != string(data) {
		t.Error("changed lip.toml")
	}
}

// For every tooth.json of conformance/migrate/derive.jsonl.gz that can be
// migrated with the platforms win-x64, win-arm64 and linux-x64 and without
// asking for a range, every entry of the migrated file of a variant that is
// not a client variant of the tooth.json era, and that has no dependency on
// LeviLamina#client, is the entry that "tooth.json" derives for its
// environment, read the same way (prot/lip-compatibility.7.scd, "lip pkg
// migrate").
func TestMigrateAgreesWithDeriveConformance(t *testing.T) {
	f, err := os.Open(filepath.Join("..", "..", "..", "conformance", "migrate", "derive.jsonl.gz"))
	if err != nil {
		t.Fatal(err)
	}
	defer f.Close()
	gz, err := gzip.NewReader(f)
	if err != nil {
		t.Fatal(err)
	}
	platforms := []string{"win-x64", "win-arm64", "linux-x64"}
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
		text, _, err := MigrateTooth([]byte(row.Tooth), answer)
		if err != nil || literal {
			// A platform that is not a RID stands for the RIDs the user
			// names, which "tooth.json" does not read it as.
			continue
		}
		// The client entries take the form of LeviLamina's package file
		// when the tooth.json has a client variant.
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
				if clientLabels && e.Side == SideClient {
					continue
				}
				derived, err := compat.Derive([]byte(row.Tooth), e.Side, e.Platform, nil)
				if err != nil {
					t.Errorf("%s: %s %s: derive: %v", row.Name, e.Side, e.Platform, err)
					continue
				}
				// The derived package file, read as lip.toml reads it.
				dtext, err := doc.MarshalTOML(derived.Raw)
				if err != nil {
					t.Fatal(err)
				}
				dd, err := pkgfile.ParseTOML(dtext)
				if err != nil {
					continue // a template that renders otherwise in lip.toml
				}
				want := dd.SelectEntry(v.Name, e.Side, e.Platform)
				if want == nil {
					t.Errorf("%s: %q %s %s: derive has no entry", row.Name, v.Name, e.Side, e.Platform)
					continue
				}
				compared++
				if !sameEntry(e, *want) {
					t.Errorf("%s: %q %s %s:\n got %+v\nwant %+v", row.Name, v.Name, e.Side, e.Platform, e, *want)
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
	a.Raw, b.Raw = nil, nil
	return jsonOf(toAny(a)) == jsonOf(toAny(b))
}

func toAny(v any) any {
	b, _ := json.Marshal(v)
	out, _ := doc.ParseJSON(b, "")
	return out
}

// A build hint of bds is kept on minecraft: bds#linux becomes minecraft#linux.
func TestMigrateWritesTheGameBuildOnMinecraft(t *testing.T) {
	d, notes, _ := migrateText(t, `{"format_version": 3, "format_uuid": "`+uuid3+`",
	  "tooth": "example.com/mod", "version": "1.0.0",
	  "variants": [ { "platform": "linux-x64",
	    "dependencies": { "github.com/LiteLDev/bds#linux": "1.21.130" } } ]}`)
	raw := d.Raw.(*doc.Object)
	v, _ := raw.Get("variants")
	entries, _ := v.(*doc.Object).Get("")
	deps, _ := entries.([]any)[0].(*doc.Object).Get("deps")
	if got := strings.Join(deps.(*doc.Object).Keys(), ","); got != "github.com/LiteLDev/minecraft#linux" {
		t.Errorf("deps %s", got)
	}
	if len(notes) == 0 || !strings.Contains(notes[0], `became "github.com/LiteLDev/minecraft#linux"`) {
		t.Errorf("notes %q", notes)
	}
	e := d.SelectEntry("", SideServer, "linux-x64")
	if e == nil || e.Game != "1.21.130" || e.GameVariant != "linux" || len(e.Deps) != 0 {
		t.Errorf("entry %+v", e)
	}
	// The client game has no builds.
	if e := d.SelectEntry("", SideClient, "linux-x64"); e == nil || e.Game != "1.21.130" || e.GameVariant != "" {
		t.Errorf("client entry %+v", e)
	}
}

// prot/lip.toml.5.scd, "Keys": "@library" = "*" is a marker, any other fake
// dependency is ignored, and the game may have a build.
func TestParseFakeDependenciesAndGameBuilds(t *testing.T) {
	parse := func(deps string) (*Entry, error) {
		d, err := Parse([]byte("format = 4\nid = \"example.com/a\"\nversion = \"1.0.0\"\n" +
			"[[variants.\"\"]]\nside = \"server\"\nplatform = \"win-x64\"\n[variants.\"\".deps]\n" + deps))
		if err != nil {
			return nil, err
		}
		return d.SelectEntry("", SideServer, "win-x64"), nil
	}
	e, err := parse("\"@library\" = \"*\"\n\"@future\" = \"anything\"\n\"minecraft#windows\" = \"1.21.130\"\n")
	if err != nil {
		t.Fatal(err)
	}
	if e.Modpack || len(e.Deps) != 0 || e.Game != "1.21.130" || e.GameVariant != "windows" {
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
