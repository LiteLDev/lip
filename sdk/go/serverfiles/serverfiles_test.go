package serverfiles

import (
	"encoding/json"
	"os"
	"reflect"
	"strings"
	"testing"

	lip "github.com/LiteLDev/lip/sdk/go"
)

func serverFile(t *testing.T) (lf, crlf string) {
	t.Helper()
	b, err := os.ReadFile("../../csharp/tests/Lip.Sdk.Tests/Config/server.properties")
	if err != nil {
		t.Skipf("the file of the server is not in this checkout: %v", err)
	}
	lf = strings.ReplaceAll(string(b), "\r\n", "\n")
	return lf, strings.ReplaceAll(lf, "\n", "\r\n")
}

func strPtr(s string) *string { return &s }

func TestParsePropertiesAndGet(t *testing.T) {
	_, crlf := serverFile(t)
	p := ParseProperties(crlf)
	if v, ok := p.Get("server-name"); !ok || v != "Dedicated Server" {
		t.Fatalf("server-name = %q, %v", v, ok)
	}
	if v, ok := p.Get("gamemode"); !ok || v != "survival" {
		t.Fatalf("gamemode = %q, %v", v, ok)
	}
	if v, ok := p.Get("level-seed"); !ok || v != "" {
		t.Fatalf("level-seed = %q, %v", v, ok)
	}
	if _, ok := p.Get("server-ip"); ok {
		t.Fatal("commented property should not be found")
	}
}

func TestCheckOfANumberFollowsTheAllowedValues(t *testing.T) {
	lf, _ := serverFile(t)
	cases := []struct {
		key, value string
		allowed    bool
	}{
		{"max-players", "1", true}, {"max-players", "30", true}, {"max-players", "0", false},
		{"max-players", "-1", false}, {"max-players", "ten", false}, {"max-players", "1.5", false},
		{"max-threads", "1", true}, {"max-threads", "0", true}, {"max-threads", "-8", false},
		{"view-distance", "5", true}, {"view-distance", "32", true}, {"view-distance", "4", false},
		{"view-distance", "0", false}, {"view-distance", "-5", false},
		{"player-idle-timeout", "0", true}, {"player-idle-timeout", "-1", false},
		{"tick-distance", "4", true}, {"tick-distance", "12", true}, {"tick-distance", "3", false},
		{"tick-distance", "13", false}, {"server-port", "65535", true}, {"server-port", "65536", false},
		{"compression-threshold", "0", true}, {"compression-threshold", "-1", false},
	}
	for _, c := range cases {
		p := ParseProperties(lf)
		if err := p.Set(c.key, c.value); (err == nil) != c.allowed {
			t.Errorf("Set(%s, %s) = %v", c.key, c.value, err)
		}
	}
}

func TestSerializeChangesOnlyChangedLines(t *testing.T) {
	lf, crlf := serverFile(t)
	for _, text := range []string{lf, crlf} {
		p := ParseProperties(text)
		for k, v := range map[string]string{"gamemode": "creative", "max-players": "20", "level-seed": "42"} {
			if err := p.Set(k, v); err != nil {
				t.Fatal(err)
			}
		}
		newline := "\n"
		if text == crlf {
			newline = "\r\n"
		}
		before, after := strings.Split(text, newline), strings.Split(p.Serialize(), newline)
		if len(before) != len(after) {
			t.Fatalf("%d lines, want %d", len(after), len(before))
		}
		var changed [][2]string
		for i := range before {
			if before[i] != after[i] {
				changed = append(changed, [2]string{before[i], after[i]})
			}
		}
		want := [][2]string{{"gamemode=survival", "gamemode=creative"}, {"max-players=10", "max-players=20"},
			{"level-seed=", "level-seed=42"}}
		if !reflect.DeepEqual(changed, want) {
			t.Fatalf("changed %q", changed)
		}
	}
}

func TestSerializeUnchangedIsIdentical(t *testing.T) {
	text := "\ufeffa = 1\r\n# about a\n\nb=x=y"
	p := ParseProperties(text)
	if p.Serialize() != text {
		t.Fatalf("Serialize = %q", p.Serialize())
	}
	if v, ok := p.Get("b"); !ok || v != "x=y" {
		t.Fatalf("Get(b) = %q, %v", v, ok)
	}
	if err := p.Set("a", "2"); err != nil {
		t.Fatal(err)
	}
	if err := p.Set("b", "z"); err != nil {
		t.Fatal(err)
	}
	if got := p.Serialize(); got != "\ufeffa =2\r\n# about a\n\nb=z" {
		t.Fatalf("Serialize = %q", got)
	}
}

func TestSetInvalidFails(t *testing.T) {
	lf, _ := serverFile(t)
	p := ParseProperties(lf)
	for k, v := range map[string]string{"allow-cheats": "yes", "max-players": "ten", "no-such-key": "1",
		"server-name": "a\nb"} {
		err := p.Set(k, v)
		if err == nil {
			t.Errorf("Set(%s, %q) succeeded", k, v)
		} else if lip.CodeOf(err) != lip.CodeInvalidArgument {
			t.Errorf("Set(%s, %q) code = %q", k, v, lip.CodeOf(err))
		}
	}
}

func compactJSON(t *testing.T, s string) string {
	t.Helper()
	var v any
	if err := json.Unmarshal([]byte(s), &v); err != nil {
		t.Fatalf("invalid json %q: %v", s, err)
	}
	return strings.Join(strings.Fields(s), "")
}

func TestAddAndRemovePlayer(t *testing.T) {
	out, err := AddPlayer("", "allowlist", Player{Name: "Steve"})
	if err != nil {
		t.Fatal(err)
	}
	out, err = AddPlayer(out, "allowlist", Player{Name: "Alex", Xuid: strPtr("123")})
	if err != nil {
		t.Fatal(err)
	}
	if got := compactJSON(t, out); got != `[{"ignoresPlayerLimit":false,"name":"Steve"},{"ignoresPlayerLimit":false,"name":"Alex","xuid":"123"}]` {
		t.Fatalf("allowlist = %s", got)
	}
	out, err = RemovePlayer(out, "allowlist", "Steve")
	if err != nil {
		t.Fatal(err)
	}
	if got := compactJSON(t, out); got != `[{"ignoresPlayerLimit":false,"name":"Alex","xuid":"123"}]` {
		t.Fatalf("allowlist after remove = %s", got)
	}

	perms := `[{"permission": "member", "xuid": "1"}, // comment
	]`
	perms, err = AddPlayer(perms, "permissions", Player{Xuid: strPtr("1"), Permission: strPtr("operator")})
	if err != nil {
		t.Fatal(err)
	}
	perms, err = AddPlayer(perms, "permissions", Player{Xuid: strPtr("2"), Permission: strPtr("visitor")})
	if err != nil {
		t.Fatal(err)
	}
	if got := compactJSON(t, perms); got != `[{"permission":"operator","xuid":"1"},{"permission":"visitor","xuid":"2"}]` {
		t.Fatalf("permissions = %s", got)
	}
	perms, err = RemovePlayer(perms, "permissions", "1")
	if err != nil {
		t.Fatal(err)
	}
	if got := compactJSON(t, perms); got != `[{"permission":"visitor","xuid":"2"}]` {
		t.Fatalf("permissions after remove = %s", got)
	}

	if _, err := AddPlayer("[]", "permissions", Player{Xuid: strPtr("1"), Permission: strPtr("admin")}); lip.CodeOf(err) != lip.CodeInvalidArgument {
		t.Fatalf("invalid permission code = %q", lip.CodeOf(err))
	}
	if _, err := AddPlayer("{}", "allowlist", Player{Name: "Bob"}); lip.CodeOf(err) != lip.CodeJSONParse {
		t.Fatalf("object as list code = %q", lip.CodeOf(err))
	}
}
