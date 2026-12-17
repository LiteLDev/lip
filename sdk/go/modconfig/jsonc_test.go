package modconfig

import "testing"

func TestStripJSONExtensions(t *testing.T) {
	for in, want := range map[string]string{
		`{"a": 1}`:                          `{"a": 1}`,
		"{\"a\": 1, // c\n}":                "{\"a\": 1  \n}",
		"[1, /* x */ ]":                     "[1   ]",
		"[1,\n/* a\nb */\n]":                "[1\n \n\n]",
		`{"u": "http://x/*y*/", "b": [2,]}`: `{"u": "http://x/*y*/", "b": [2]}`,
		`{"q": "a\"//b",}`:                  `{"q": "a\"//b"}`,
		`{"a": 1 /* open`:                   `{"a": 1 /* open`,
		`[1,,]`:                             `[1,]`,
		"{}// end":                          "{} ",
	} {
		if got := string(stripJSONExtensions([]byte(in))); got != want {
			t.Errorf("stripJSONExtensions(%q) = %q, want %q", in, got, want)
		}
	}
}

func TestParseJSONWithExtensions(t *testing.T) {
	v, err := parseConfig(formatJSON, []byte("{\n  // the answer\n  \"a\": [1, 2, /* three */],\n}\n"))
	if err != nil {
		t.Fatal(err)
	}
	if n := fromDocValue(v); n.Type != typeObject || len(n.Children) != 1 || len(n.Children[0].Children) != 2 {
		t.Fatalf("parsed %+v", n)
	}
	for _, bad := range []string{`{"a": 1 /* open`, `[1,,]`, `{'a': 1}`} {
		if _, err := parseConfig(formatJSON, []byte(bad)); err == nil {
			t.Errorf("parseConfig(%q) succeeded", bad)
		}
	}
}
