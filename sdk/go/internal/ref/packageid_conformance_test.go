package ref

import (
	"encoding/json"
	"os"
	"path/filepath"
	"testing"
)

// The shared fixtures of package ids (lip-package(7), "Package ids";
// tests/sdk/conformance/package-id/cases.json).
func TestPackageIDConformance(t *testing.T) {
	data, err := os.ReadFile(filepath.Join("..", "..", "..", "..", "tests", "sdk", "conformance", "package-id", "cases.json"))
	if err != nil {
		t.Fatal(err)
	}
	var cases struct {
		Valid   []string `json:"valid"`
		Invalid []string `json:"invalid"`
	}
	if err := json.Unmarshal(data, &cases); err != nil {
		t.Fatal(err)
	}
	if len(cases.Valid) == 0 || len(cases.Invalid) == 0 {
		t.Fatal("no cases")
	}
	for _, id := range cases.Valid {
		if err := CheckModulePath(id); err != nil {
			t.Errorf("CheckModulePath(%q) = %v, want nil", id, err)
		}
	}
	for _, id := range cases.Invalid {
		if CheckModulePath(id) == nil {
			t.Errorf("CheckModulePath(%q) = nil, want an error", id)
		}
	}
}
