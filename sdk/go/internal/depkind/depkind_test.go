package depkind

import (
	"encoding/json"
	"os"
	"path/filepath"
	"slices"
	"testing"
)

// REQ-PKG-002, INV-SDK-001: implicit and declared @library rules match tests/sdk/conformance/ids/library.json.
func TestConformanceLibrary(t *testing.T) {
	data, err := os.ReadFile(filepath.Join("..", "..", "..", "..", "tests", "sdk", "conformance", "ids", "library.json"))
	if err != nil {
		t.Fatal(err)
	}
	var f struct {
		ImplicitLibrary []string `json:"implicitLibrary"`
		Cases           []struct {
			Description string            `json:"description"`
			ID          string            `json:"id"`
			Deps        map[string]string `json:"deps"`
			Library     bool              `json:"library"`
		} `json:"cases"`
	}
	if err := json.Unmarshal(data, &f); err != nil {
		t.Fatal(err)
	}

	if !slices.Equal(ImplicitLibraries, f.ImplicitLibrary) {
		t.Errorf("ImplicitLibraries = %v, want %v", ImplicitLibraries, f.ImplicitLibrary)
	}

	for _, c := range f.Cases {
		declared := c.Deps[LibraryKey] == LibraryRange
		got := declared || HasImplicitLibrary(c.ID)
		if got != c.Library {
			t.Errorf("%s (%q): library = %v, want %v", c.Description, c.ID, got, c.Library)
		}
	}
}
