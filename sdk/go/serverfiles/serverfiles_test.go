package serverfiles

import (
	"encoding/json"
	"os"
	"reflect"
	"strings"
	"testing"

	"github.com/LiteLDev/lip/sdk/go/modconfig"
)

// The server.properties of BDS 1.26.63.1, shared with the tests of the C#
// SDK; kept with LF line breaks, the server ships it with CRLF.
func serverFile(t *testing.T) (lf, crlf string) {
	t.Helper()
	b, err := os.ReadFile("../../csharp/tests/Lip.Sdk.Tests/Config/server.properties")
	if err != nil {
		t.Skipf("the file of the server is not in this checkout: %v", err)
	}
	lf = strings.ReplaceAll(string(b), "\r\n", "\n")
	return lf, strings.ReplaceAll(lf, "\n", "\r\n")
}

func TestParseReadsEachActiveProperty(t *testing.T) {
	_, crlf := serverFile(t)
	p := ParseServerProperties(crlf)
	if p.Find("server-name").Value != "Dedicated Server" || p.Find("gamemode").Value != "survival" ||
		p.Find("level-seed").Value != "" {
		t.Fatal("values")
	}
	if p.Find("server-ip") != nil || p.Find("# server-ip") != nil {
		t.Fatal("a property that is commented out")
	}
	for _, prop := range p.Properties() {
		if strings.Contains(prop.Key, "#") {
			t.Fatalf("key %q", prop.Key)
		}
	}
	want := []string{"Sets the game mode for new players.",
		`Allowed values: "survival", "creative", or "adventure"`}
	if got := p.Find("gamemode").Comment; !reflect.DeepEqual(got, want) {
		t.Fatalf("comment %q", got)
	}
}

func TestTypeComesFromTheAllowedValues(t *testing.T) {
	lf, _ := serverFile(t)
	p := ParseServerProperties(lf)
	for key, kind := range map[string]PropertyKind{
		"allow-cheats": KindBoolean, "gamemode": KindChoice, "difficulty": KindChoice,
		"default-player-permission-level": KindChoice, "max-players": KindInteger,
		"server-port": KindInteger, "compression-threshold": KindInteger, "server-name": KindText,
		"level-seed": KindText, "persistent-ticking-area-max-count": KindText,
		"server-build-radius-ratio": KindText, "player-movement-action-direction-threshold": KindText,
	} {
		if got := p.Find(key).Type.Kind; got != kind {
			t.Errorf("%s: %s, want %s", key, got, kind)
		}
	}
}

func TestTypeOfAChoiceAndARangeHoldsThem(t *testing.T) {
	lf, _ := serverFile(t)
	p := ParseServerProperties(lf)
	if got := p.Find("gamemode").Type.Choices; !reflect.DeepEqual(got, []string{"survival", "creative", "adventure"}) {
		t.Fatalf("choices %q", got)
	}
	port := p.Find("server-port").Type
	if *port.Min != 1 || *port.Max != 65535 || port.Check("0") == nil || port.Check("x") == nil ||
		port.Check("19132") != nil {
		t.Fatal("server-port")
	}
	if p.Find("gamemode").Type.Check("hardcore") == nil || *p.Find("player-idle-timeout").Type.Min != 0 {
		t.Fatal("gamemode, player-idle-timeout")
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
		p := ParseServerProperties(lf)
		typ := p.Find(c.key).Type
		if typ.Kind != KindInteger || (typ.Check(c.value) == nil) != c.allowed {
			t.Errorf("%s=%s: kind %s, check %v", c.key, c.value, typ.Kind, typ.Check(c.value))
		}
		if err := p.Set(c.key, c.value); (err == nil) != c.allowed {
			t.Errorf("Set(%s, %s) = %v", c.key, c.value, err)
		}
	}
}

func ptr(n int64) *int64 { return &n }

func TestTypeOfAnIntegerHasTheBoundsThatTheAllowedValuesName(t *testing.T) {
	cases := []struct {
		allowed  string
		min, max *int64
	}{
		{"Any positive integer", ptr(1), nil},
		{"Any positive integer.", ptr(1), nil},
		{"Positive integer equal to 5 or greater.", ptr(5), nil},
		{"Any non-negative integer.", ptr(0), nil},
		{"Any positive integer, or 0 to disable limits", ptr(0), nil},
		{"An integer of at least 3", ptr(3), nil},
		{"A positive integer no greater than 2147483647", ptr(1), ptr(2147483647)},
		{"Any integer", nil, nil},
		{"An integer no greater than 8", nil, ptr(8)},
		{"An integer of at least 99999999999999999999", nil, nil},
		{"Integers in the range [4, 12]", ptr(4), ptr(12)},
		{"0-65535", ptr(0), ptr(65535)},
	}
	for _, c := range cases {
		typ := ParseServerProperties("x=1\n# Allowed values: " + c.allowed + "\n").Find("x").Type
		if typ.Kind != KindInteger || !reflect.DeepEqual(typ.Min, c.min) || !reflect.DeepEqual(typ.Max, c.max) {
			t.Errorf("%q: %s %v %v", c.allowed, typ.Kind, typ.Min, typ.Max)
		}
	}
}

func TestTypeOfAPositiveIntegerWhoseCommentSaysWhatZeroDoesMayBeZero(t *testing.T) {
	p := ParseServerProperties("threads=8\n# If set to 0 or removed then it will use as many as possible.\n" +
		"# Allowed values: Any positive integer.\n" +
		"players=10\n# The maximum number of players.\n# Allowed values: Any positive integer\n")
	if *p.Find("threads").Type.Min != 0 || *p.Find("players").Type.Min != 1 {
		t.Fatal("min")
	}
}

func TestSerializeChangesOnlyTheLinesOfTheChangedProperties(t *testing.T) {
	lf, crlf := serverFile(t)
	for _, text := range []string{lf, crlf} {
		p := ParseServerProperties(text)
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

func TestSerializeUnchangedIsTheFile(t *testing.T) {
	text := "\ufeffa = 1\r\n# about a\n\nb=x=y"
	p := ParseServerProperties(text)
	if p.Serialize() != text || p.Find("b").Value != "x=y" {
		t.Fatalf("Serialize = %q", p.Serialize())
	}
	if err := p.Set("a", "2"); err != nil {
		t.Fatal(err)
	}
	if err := p.Set("b", "z"); err != nil {
		t.Fatal(err)
	}
	if !p.Find("b").Changed() || !p.Changed() {
		t.Fatal("Changed")
	}
	if got := p.Serialize(); got != "\ufeffa =2\r\n# about a\n\nb=z" {
		t.Fatalf("Serialize = %q", got)
	}
	p.Find("b").Reset()
	if p.Find("b").Value != "x=y" {
		t.Fatal("Reset")
	}
}

func TestSetAValueNotOfTheTypeFails(t *testing.T) {
	lf, _ := serverFile(t)
	p := ParseServerProperties(lf)
	for k, v := range map[string]string{"allow-cheats": "yes", "max-players": "ten", "no-such-key": "1",
		"server-name": "a\nb"} {
		if p.Set(k, v) == nil {
			t.Errorf("Set(%s, %q) succeeded", k, v)
		}
	}
	if p.Changed() {
		t.Fatal("changed")
	}
}

func compact(t *testing.T, n *modconfig.Node) string {
	t.Helper()
	b, err := SerializePlayerList(n)
	if err != nil {
		t.Fatal(err)
	}
	var v any
	if err := json.Unmarshal(b, &v); err != nil {
		t.Fatal(err)
	}
	// The order of the members is checked on the text itself.
	s := strings.Join(strings.Fields(string(b)), "")
	return s
}

func TestPlayerListsAddAndChangePlayers(t *testing.T) {
	allowlist, err := ParsePlayerList(nil)
	if err != nil {
		t.Fatal(err)
	}
	Allow(allowlist, "Steve", "")
	Allow(allowlist, "Alex", "123")
	if got := compact(t, allowlist); got != `[{"ignoresPlayerLimit":false,"name":"Steve"},`+
		`{"ignoresPlayerLimit":false,"name":"Alex","xuid":"123"}]` {
		t.Fatalf("allowlist %s", got)
	}
	permissions, err := ParsePlayerList([]byte(`[{"permission": "member", "xuid": "1"}, // c
	]`))
	if err != nil {
		t.Fatal(err)
	}
	if SetPermission(permissions, "1", "operator") != nil || SetPermission(permissions, "2", "visitor") != nil {
		t.Fatal("SetPermission")
	}
	if got := compact(t, permissions); got != `[{"permission":"operator","xuid":"1"},{"permission":"visitor","xuid":"2"}]` {
		t.Fatalf("permissions %s", got)
	}
	if SetPermission(permissions, "1", "admin") == nil {
		t.Fatal("SetPermission of admin")
	}
	if PlayerText(permissions.Children[0], "xuid") != "1" || PlayerText(permissions.Children[0], "none") != "" {
		t.Fatal("PlayerText")
	}
	bob, _ := ParsePlayerList([]byte(`[{"permission": "visitor", "name": "Bob"}]`))
	if SetPermission(bob, "", "operator") != nil || len(bob.Children) != 2 ||
		PlayerText(bob.Children[0], "permission") != "visitor" {
		t.Fatal("an entry without a xuid was changed")
	}
	if _, err := ParsePlayerList([]byte("{}")); err == nil {
		t.Fatal("an object was read as a list")
	}
}
