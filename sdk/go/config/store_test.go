package config

import (
	"errors"
	"os"
	"path/filepath"
	"reflect"
	"runtime"
	"strings"
	"testing"
)

func newStore(t *testing.T) (*Store, *[]error) {
	t.Helper()
	var ignored []error
	s := &Store{
		Dir:             filepath.Join(t.TempDir(), "config"),
		WorkspaceRoot:   t.TempDir(),
		InMainlandChina: func() bool { return false },
		OnIgnored:       func(err error) { ignored = append(ignored, err) },
	}
	return s, &ignored
}

func writeFile(t *testing.T, path, text string) {
	t.Helper()
	if err := os.MkdirAll(filepath.Dir(path), 0o755); err != nil {
		t.Fatal(err)
	}
	if err := os.WriteFile(path, []byte(text), 0o644); err != nil {
		t.Fatal(err)
	}
}

func readFile(t *testing.T, path string) string {
	t.Helper()
	b, err := os.ReadFile(path)
	if err != nil {
		t.Fatal(err)
	}
	return string(b)
}

func TestMissingFilesGiveTheDefaults(t *testing.T) {
	s, ignored := newStore(t)
	list, err := s.List(ScopeUser)
	if err != nil {
		t.Fatal(err)
	}
	want := []Setting{{Key: GithubProxyKey}, {Key: LanguageKey}, {Key: RunHooksKey, Value: "true", HasValue: true}}
	if !reflect.DeepEqual(list, want) {
		t.Fatalf("List = %+v, want %+v", list, want)
	}
	if restart, err := s.Restart(); err != nil || restart != RestartNever {
		t.Fatalf("Restart = %q, %v", restart, err)
	}
	if hooks, err := s.RunHooks(); err != nil || !hooks {
		t.Fatalf("RunHooks = %v, %v", hooks, err)
	}
	if len(*ignored) != 0 {
		t.Fatalf("ignored %v", *ignored)
	}
	if _, err := os.Stat(s.Dir); !os.IsNotExist(err) {
		t.Fatalf("reading created the config directory: %v", err)
	}
}

func TestSetWritesTheFileWithoutDefaults(t *testing.T) {
	s, _ := newStore(t)
	if err := s.Set(ScopeUser, GithubProxyKey, "https://proxy.example/"); err != nil {
		t.Fatal(err)
	}
	if err := s.Set(ScopeUser, RunHooksKey, "false"); err != nil {
		t.Fatal(err)
	}
	if err := s.Set(ScopeUser, LanguageKey, "zh-Hans"); err != nil {
		t.Fatal(err)
	}
	path := filepath.Join(s.Dir, FileName)
	got := readFile(t, path)
	want := "format = 4\ngithub_proxy = \"https://proxy.example/\"\nlanguage = \"zh-Hans\"\nrun_hooks = false\n"
	if got != want {
		t.Fatalf("config.toml =\n%s\nwant\n%s", got, want)
	}
	if hooks, _ := s.RunHooks(); hooks {
		t.Fatal("run_hooks not read as false")
	}
	// The default is not written.
	if err := s.Set(ScopeUser, RunHooksKey, "true"); err != nil {
		t.Fatal(err)
	}
	if err := s.Delete(ScopeUser, LanguageKey); err != nil {
		t.Fatal(err)
	}
	if got := readFile(t, path); got != "format = 4\ngithub_proxy = \"https://proxy.example/\"\n" {
		t.Fatalf("config.toml =\n%s", got)
	}
	if v, ok, err := s.GithubProxy(); err != nil || !ok || v != "https://proxy.example/" {
		t.Fatalf("GithubProxy = %q, %v, %v", v, ok, err)
	}
	entries, _ := os.ReadDir(s.Dir)
	if len(entries) != 1 {
		t.Fatalf("the config directory holds %v", entries)
	}
}

func TestEmptyGithubProxyIsConfigured(t *testing.T) {
	s, _ := newStore(t)
	s.InMainlandChina = func() bool { return true }
	if p, err := s.EffectiveGithubProxy(); err != nil || p != AutomaticGithubProxy {
		t.Fatalf("not configured in China: %q, %v", p, err)
	}
	if err := s.Set(ScopeUser, GithubProxyKey, ""); err != nil {
		t.Fatal(err)
	}
	if p, err := s.EffectiveGithubProxy(); err != nil || p != "" {
		t.Fatalf("configured empty: %q, %v", p, err)
	}
	if got := readFile(t, filepath.Join(s.Dir, FileName)); got != "format = 4\ngithub_proxy = \"\"\n" {
		t.Fatalf("config.toml =\n%s", got)
	}
}

func TestInvalidKeysAndValuesChangeNothing(t *testing.T) {
	s, _ := newStore(t)
	var ke *KeyError
	if err := s.Set(ScopeUser, RestartKey, RestartOnFailure); !errors.As(err, &ke) ||
		!strings.Contains(err.Error(), "restart is a key of the workspace configuration") {
		t.Fatalf("restart in the user scope: %v", err)
	}
	if err := s.Delete(ScopeWorkspace, "nope"); !errors.As(err, &ke) ||
		!strings.Contains(err.Error(), "whose only key is restart") {
		t.Fatalf("unknown key: %v", err)
	}
	var ve *ValueError
	for _, tc := range []struct{ key, value string }{
		{GithubProxyKey, "example.com"},
		{LanguageKey, "fr"},
		{RunHooksKey, "yes"},
	} {
		if err := s.Set(ScopeUser, tc.key, tc.value); !errors.As(err, &ve) {
			t.Fatalf("Set(%s, %q) = %v", tc.key, tc.value, err)
		}
	}
	if _, _, err := s.Get(ScopeUser, "format"); !errors.As(err, &ke) {
		t.Fatalf("format is no configuration key: %v", err)
	}
	if _, err := os.Stat(s.Dir); !os.IsNotExist(err) {
		t.Fatal("an invalid change wrote a file")
	}
}

func TestInvalidFileIsIgnoredAndRewritten(t *testing.T) {
	path := ""
	for _, text := range []string{
		"this is not TOML",
		"github_proxy = \"https://p.example/\"\n", // no format
		"format = 3\n",                            // another format
		"format = 4\nrun_hooks = \"false\"\n",     // not a boolean
		"format = 4\nlanguage = \"fr\"\n",         // not a language
		"format = 4\ngithub_proxy = \"https://p.example/\"\nlanguage = 1\n",
	} {
		s, ignored := newStore(t)
		path = filepath.Join(s.Dir, FileName)
		writeFile(t, path, text)
		list, err := s.List(ScopeUser)
		if err != nil {
			t.Fatal(err)
		}
		if list[0].HasValue || list[1].HasValue || list[2].Value != "true" {
			t.Fatalf("%q: %+v", text, list)
		}
		var fe *FileError
		if len(*ignored) != 1 || !errors.As((*ignored)[0], &fe) || fe.Path != path {
			t.Fatalf("%q: ignored %v", text, *ignored)
		}
		if err := s.Set(ScopeUser, LanguageKey, "en"); err != nil {
			t.Fatal(err)
		}
		if got := readFile(t, path); got != "format = 4\nlanguage = \"en\"\n" {
			t.Fatalf("%q: rewritten as\n%s", text, got)
		}
	}
}

func TestOtherKeysAreIgnored(t *testing.T) {
	s, ignored := newStore(t)
	writeFile(t, filepath.Join(s.Dir, FileName), "format = 4\nrestart = 12\n[x]\ny = 1\n")
	if v, ok, err := s.Language(); err != nil || ok || v != "" {
		t.Fatalf("Language = %q, %v, %v", v, ok, err)
	}
	if len(*ignored) != 0 {
		t.Fatalf("ignored %v", *ignored)
	}
}

func TestWorkspaceConfiguration(t *testing.T) {
	s, _ := newStore(t)
	if err := s.Set(ScopeWorkspace, RestartKey, RestartOnFailure); err != nil {
		t.Fatal(err)
	}
	path := filepath.Join(s.WorkspaceRoot, ".lip", FileName)
	if got := readFile(t, path); got != "format = 4\nrestart = \"on-failure\"\n" {
		t.Fatalf(".lip/config.toml =\n%s", got)
	}
	if r, err := s.Restart(); err != nil || r != RestartOnFailure {
		t.Fatalf("Restart = %q, %v", r, err)
	}
	if err := s.Set(ScopeWorkspace, RestartKey, RestartNever); err != nil {
		t.Fatal(err)
	}
	if got := readFile(t, path); got != "format = 4\n" {
		t.Fatalf(".lip/config.toml =\n%s", got)
	}
	// The workspace scope never reads the user configuration.
	if _, err := os.Stat(s.Dir); !os.IsNotExist(err) {
		t.Fatal("the user configuration was written")
	}
	if p, err := s.Path(ScopeWorkspace); err != nil || p != path {
		t.Fatalf("Path = %q, %v", p, err)
	}
}

func TestLiprcIsConverted(t *testing.T) {
	s, ignored := newStore(t)
	liprc := filepath.Join(s.Dir, LiprcFileName)
	writeFile(t, liprc, `{"format_version": 3, "github_proxy": "https://old.example/", "cache_dir": "x"}`)
	var migrated []string
	s.OnMigrated = func(from, to string) { migrated = append(migrated, from, to) }

	// A dry run reads it and changes nothing.
	s.DryRun = true
	if v, ok, err := s.GithubProxy(); err != nil || !ok || v != "https://old.example/" {
		t.Fatalf("dry run: %q, %v, %v", v, ok, err)
	}
	if _, err := os.Stat(liprc); err != nil {
		t.Fatal("a dry run deleted liprc.json")
	}
	if _, err := os.Stat(filepath.Join(s.Dir, FileName)); !os.IsNotExist(err) {
		t.Fatal("a dry run wrote config.toml")
	}

	s.DryRun = false
	if v, ok, err := s.GithubProxy(); err != nil || !ok || v != "https://old.example/" {
		t.Fatalf("GithubProxy = %q, %v, %v", v, ok, err)
	}
	if _, err := os.Stat(liprc); !os.IsNotExist(err) {
		t.Fatal("liprc.json was kept")
	}
	if got := readFile(t, filepath.Join(s.Dir, FileName)); got != "format = 4\ngithub_proxy = \"https://old.example/\"\n" {
		t.Fatalf("config.toml =\n%s", got)
	}
	if want := []string{liprc, filepath.Join(s.Dir, FileName)}; !reflect.DeepEqual(migrated, want) {
		t.Fatalf("OnMigrated %v", migrated)
	}
	if len(*ignored) != 0 {
		t.Fatalf("ignored %v", *ignored)
	}
}

func TestLiprcWithoutVersionIsConverted(t *testing.T) {
	s, _ := newStore(t)
	writeFile(t, filepath.Join(s.Dir, LiprcFileName), `{"github_proxy": 1}`)
	if _, ok, err := s.GithubProxy(); err != nil || ok {
		t.Fatalf("GithubProxy: %v, %v", ok, err)
	}
	if got := readFile(t, filepath.Join(s.Dir, FileName)); got != "format = 4\n" {
		t.Fatalf("config.toml =\n%s", got)
	}
}

func TestOtherLiprcIsKept(t *testing.T) {
	for _, text := range []string{`{"format_version": 2, "github_proxy": "https://x/"}`, `[]`, `{"a": 1,}`} {
		s, ignored := newStore(t)
		liprc := filepath.Join(s.Dir, LiprcFileName)
		writeFile(t, liprc, text)
		if _, ok, err := s.GithubProxy(); err != nil || ok {
			t.Fatalf("%s: %v, %v", text, ok, err)
		}
		if len(*ignored) != 1 {
			t.Fatalf("%s: ignored %v", text, *ignored)
		}
		if readFile(t, liprc) != text {
			t.Fatalf("%s: changed", text)
		}
		if _, err := os.Stat(filepath.Join(s.Dir, FileName)); !os.IsNotExist(err) {
			t.Fatalf("%s: config.toml written", text)
		}
	}
}

func TestDir(t *testing.T) {
	if runtime.GOOS == "windows" {
		t.Setenv("APPDATA", `C:\Users\u\AppData\Roaming`)
		if got := Dir(); got != `C:\Users\u\AppData\Roaming\lip` {
			t.Fatalf("Dir() = %q", got)
		}
		return
	}
	t.Setenv("XDG_CONFIG_HOME", "/xdg")
	if got := Dir(); got != "/xdg/lip" {
		t.Fatalf("Dir() = %q", got)
	}
	t.Setenv("HOME", "/home/u")
	for _, xdg := range []string{"", "relative"} {
		t.Setenv("XDG_CONFIG_HOME", xdg)
		if got := Dir(); got != "/home/u/.config/lip" {
			t.Fatalf("XDG_CONFIG_HOME=%q: Dir() = %q", xdg, got)
		}
	}
}

func TestKeys(t *testing.T) {
	if got := Keys(ScopeUser); !reflect.DeepEqual(got, []string{GithubProxyKey, LanguageKey, RunHooksKey}) {
		t.Fatalf("user keys %v", got)
	}
	if got := Keys(ScopeWorkspace); !reflect.DeepEqual(got, []string{RestartKey}) {
		t.Fatalf("workspace keys %v", got)
	}
	if d, ok := Default(ScopeUser, RunHooksKey); !ok || d != "true" {
		t.Fatalf("Default(run_hooks) = %q, %v", d, ok)
	}
	if _, ok := Default(ScopeUser, GithubProxyKey); ok {
		t.Fatal("github_proxy has a default")
	}
	if !IsBoolean(ScopeUser, RunHooksKey) || IsBoolean(ScopeUser, LanguageKey) {
		t.Fatal("IsBoolean")
	}
}
