package migrate

import "testing"

// An escape block may have more than one '%', so that it does not end
// inside a text that holds "}%}".
func TestRenderTemplateEscapeBlocks(t *testing.T) {
	for in, want := range map[string]string{
		"a{%{{{x}}}%}b":       "a{{x}}b",
		"{%%{a}%}b{{x}}}%%}c": "a}%}b{{x}}c",
		"{%%%{}%%}%%%}":       "}%%",
	} {
		got, err := RenderTemplate(in, nil)
		if err != nil || got != want {
			t.Errorf("%q: %q %v, want %q", in, got, err, want)
		}
	}
}
