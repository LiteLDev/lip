package host

import (
	"context"
	"encoding/json"
	"os"
	"path/filepath"
	"reflect"
	"slices"
	"strings"
	"testing"

	"github.com/LiteLDev/lip/sdk/go/internal/versions"
)

func TestUnattended(t *testing.T) {
	ok, err := Unattended.ConfirmHooks(context.Background(), []HookConfirmation{{Identity: "a/b", Version: "1.0.0"}})
	if err != nil || !ok {
		t.Fatalf("Unattended.ConfirmHooks = %v, %v; want true, nil", ok, err)
	}
	ok, err = Unattended.ConfirmGame(context.Background(), nil, versions.GameVersion{Build: "1.21.130.4", Release: "1.21.130"})
	if err != nil || ok {
		t.Fatalf("Unattended.ConfirmGame = %v, %v; want false, nil", ok, err)
	}
}

// INV-SDK-001: Progress JSON fields, stages, units, and unknownTotal match tests/sdk/conformance/sdk/progress.json.
func TestConformanceProgress(t *testing.T) {
	data, err := os.ReadFile(filepath.Join("..", "..", "..", "..", "tests", "sdk", "conformance", "sdk", "progress.json"))
	if err != nil {
		t.Fatal(err)
	}
	var f struct {
		Fields       []string            `json:"fields"`
		Stages       []string            `json:"stages"`
		Units        []string            `json:"units"`
		StageUnits   map[string][]string `json:"stageUnits"`
		UnknownTotal int64               `json:"unknownTotal"`
	}
	if err := json.Unmarshal(data, &f); err != nil {
		t.Fatal(err)
	}

	// Verify Progress JSON field names.
	typ := reflect.TypeOf(Progress{})
	var gotFields []string
	for i := 0; i < typ.NumField(); i++ {
		tag := strings.Split(typ.Field(i).Tag.Get("json"), ",")[0]
		gotFields = append(gotFields, tag)
	}
	if !slices.Equal(gotFields, f.Fields) {
		t.Errorf("Progress JSON fields = %v, want %v", gotFields, f.Fields)
	}

	gotStages := []string{
		string(StageTask),
		string(StageResolve),
		string(StageGitFetch),
		string(StageDownload),
		string(StageExtract),
		string(StagePlace),
		string(StageScripts),
		string(StageRemove),
		string(StageCacheClean),
	}
	if !slices.Equal(gotStages, f.Stages) {
		t.Errorf("Progress stages = %v, want %v", gotStages, f.Stages)
	}

	gotUnits := []string{
		string(UnitPackages),
		string(UnitObjects),
		string(UnitBlobs),
		string(UnitBytes),
		string(UnitFiles),
		string(UnitCommands),
	}
	if !slices.Equal(gotUnits, f.Units) {
		t.Errorf("Progress units = %v, want %v", gotUnits, f.Units)
	}

	for stage, units := range f.StageUnits {
		if !slices.Contains(gotStages, stage) {
			t.Errorf("stageUnits references unknown stage %q", stage)
		}
		for _, u := range units {
			if !slices.Contains(gotUnits, u) {
				t.Errorf("stageUnits[%q] references unknown unit %q", stage, u)
			}
		}
	}

	var zero Progress
	if zero.Total != f.UnknownTotal {
		t.Errorf("zero Progress.Total = %d, want unknownTotal %d", zero.Total, f.UnknownTotal)
	}
}
