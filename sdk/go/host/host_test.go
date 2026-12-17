package host

import (
	"context"
	"testing"

	"github.com/LiteLDev/lip/sdk/go/versions"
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
