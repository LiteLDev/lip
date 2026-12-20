package deeplink

import (
	"encoding/json"
	"os"
	"path/filepath"
	"testing"
)

// The shared fixtures of protocol/lip-uri.7.scd (tests/sdk/conformance/deeplink/cases.json).
type conformanceCases struct {
	MaxLength int `json:"maxLength"`
	Valid     []struct {
		Description     string  `json:"description"`
		URI             string  `json:"uri"`
		Action          string  `json:"action"`
		ModulePath      string  `json:"modulePath"`
		Version         *string `json:"version"`
		Variant         string  `json:"variant"`
		Side            *string `json:"side"`
		PackageArgument string  `json:"packageArgument"`
	} `json:"valid"`
	Invalid []struct {
		Description string `json:"description"`
		URI         string `json:"uri"`
	} `json:"invalid"`
	Format []struct {
		Description string  `json:"description"`
		ModulePath  string  `json:"modulePath"`
		Version     *string `json:"version"`
		Variant     string  `json:"variant"`
		Side        *string `json:"side"`
		URI         string  `json:"uri"`
	} `json:"format"`
}

func loadConformance(t *testing.T) conformanceCases {
	t.Helper()
	data, err := os.ReadFile(filepath.Join("..", "..", "..", "..", "tests", "sdk", "conformance", "deeplink", "cases.json"))
	if err != nil {
		t.Fatal(err)
	}
	var c conformanceCases
	if err := json.Unmarshal(data, &c); err != nil {
		t.Fatal(err)
	}
	if len(c.Valid) == 0 || len(c.Invalid) == 0 || len(c.Format) == 0 {
		t.Fatal("tests/sdk/conformance/deeplink/cases.json has an empty section")
	}
	return c
}

func deref(s *string) string {
	if s == nil {
		return ""
	}
	return *s
}

func TestConformanceMaxLength(t *testing.T) {
	if c := loadConformance(t); c.MaxLength != MaxLength {
		t.Fatalf("maxLength = %d, MaxLength = %d", c.MaxLength, MaxLength)
	}
}

func TestConformanceValid(t *testing.T) {
	for _, tc := range loadConformance(t).Valid {
		t.Run(tc.Description, func(t *testing.T) {
			got, err := Parse(tc.URI)
			if err != nil {
				t.Fatalf("Parse(%q): %v", tc.URI, err)
			}
			want := Request{Action: tc.Action, ModulePath: tc.ModulePath, Version: deref(tc.Version),
				Variant: tc.Variant, Side: deref(tc.Side)}
			if got != want {
				t.Fatalf("Parse(%q) = %+v, want %+v", tc.URI, got, want)
			}
			if pa := got.PackageArgument(); pa != tc.PackageArgument {
				t.Fatalf("PackageArgument() = %q, want %q", pa, tc.PackageArgument)
			}
		})
	}
}

func TestConformanceInvalid(t *testing.T) {
	for _, tc := range loadConformance(t).Invalid {
		t.Run(tc.Description, func(t *testing.T) {
			if got, err := Parse(tc.URI); err == nil {
				t.Fatalf("Parse(%q) = %+v, want an error", tc.URI, got)
			}
		})
	}
}

func TestConformanceFormat(t *testing.T) {
	for _, tc := range loadConformance(t).Format {
		t.Run(tc.Description, func(t *testing.T) {
			r := Request{Action: ActionInstall, ModulePath: tc.ModulePath, Version: deref(tc.Version),
				Variant: tc.Variant, Side: deref(tc.Side)}
			if got := r.String(); got != tc.URI {
				t.Fatalf("String() = %q, want %q", got, tc.URI)
			}
			back, err := Parse(tc.URI)
			if err != nil || back != r {
				t.Fatalf("Parse(%q) = %+v, %v; want %+v", tc.URI, back, err, r)
			}
		})
	}
}
