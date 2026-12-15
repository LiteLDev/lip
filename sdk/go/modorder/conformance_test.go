package modorder

import (
	"encoding/json"
	"os"
	"path/filepath"
	"reflect"
	"testing"

	"github.com/LiteLDev/lip/sdk/go/pkgfile"
	"github.com/LiteLDev/lip/sdk/go/pkgmodel"
)

// The shared fixtures of protocol/lip-modorder.md (conformance/modorder/cases.json).
type conformanceCases struct {
	Cases []struct {
		Description string          `json:"description"`
		Directories []string        `json:"directories"`
		State       json.RawMessage `json:"state"`
		Preferred   []string        `json:"preferred"`
		Order       []string        `json:"order"`
	} `json:"cases"`
	Reading []struct {
		Description string   `json:"description"`
		Directories []string `json:"directories"`
		File        *string  `json:"file"`
		Load        []string `json:"load"`
	} `json:"reading"`
	Legacy []struct {
		Description string            `json:"description"`
		Files       map[string]string `json:"files"`
		Preferred   []string          `json:"preferred"`
	} `json:"legacy"`
}

func loadConformance(t *testing.T) conformanceCases {
	t.Helper()
	data, err := os.ReadFile(filepath.Join("..", "..", "..", "conformance", "modorder", "cases.json"))
	if err != nil {
		t.Fatal(err)
	}
	var c conformanceCases
	if err := json.Unmarshal(data, &c); err != nil {
		t.Fatal(err)
	}
	if len(c.Cases) == 0 || len(c.Reading) == 0 || len(c.Legacy) == 0 {
		t.Fatal("conformance/modorder/cases.json has an empty section")
	}
	return c
}

func TestConformanceWriting(t *testing.T) {
	for _, tc := range loadConformance(t).Cases {
		t.Run(tc.Description, func(t *testing.T) {
			var packages []pkgmodel.LockedPackage
			side, platform := "", ""
			if len(tc.State) > 0 && string(tc.State) != "null" {
				lf, err := pkgfile.ParseWorkspace(tc.State, "state.json")
				if err != nil {
					t.Fatal(err)
				}
				packages, side, platform = lf.Packages, lf.Side, lf.Platform
			}
			got := order(tc.Directories, packages, side, platform, tc.Preferred)
			if !reflect.DeepEqual(got, tc.Order) {
				t.Fatalf("order = %v, want %v", got, tc.Order)
			}
		})
	}
}

func TestConformanceReading(t *testing.T) {
	for _, tc := range loadConformance(t).Reading {
		t.Run(tc.Description, func(t *testing.T) {
			var file []byte
			if tc.File != nil {
				file = []byte(*tc.File)
			}
			if got := LoadOrder(tc.Directories, file); !reflect.DeepEqual(got, tc.Load) {
				t.Fatalf("LoadOrder = %v, want %v", got, tc.Load)
			}
		})
	}
}

func TestConformanceLegacy(t *testing.T) {
	for _, tc := range loadConformance(t).Legacy {
		t.Run(tc.Description, func(t *testing.T) {
			files := map[string][]byte{}
			dir := t.TempDir()
			for name, content := range tc.Files {
				files[name] = []byte(content)
				if err := os.WriteFile(filepath.Join(dir, name), []byte(content), 0o644); err != nil {
					t.Fatal(err)
				}
			}
			want := tc.Preferred
			if len(want) == 0 {
				want = nil
			}
			if got := LegacyPreferredFrom(files); !reflect.DeepEqual(got, want) {
				t.Fatalf("LegacyPreferredFrom = %v, want %v", got, want)
			}
			if got := LegacyPreferred(dir); !reflect.DeepEqual(got, want) {
				t.Fatalf("LegacyPreferred = %v, want %v", got, want)
			}
		})
	}
}
