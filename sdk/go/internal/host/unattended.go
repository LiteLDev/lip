package host

import (
	"context"

	"github.com/LiteLDev/lip/sdk/go/internal/versions"
)

// Unattended is the ready-made Confirmer for hosts that can ask nobody and
// assume yes (protocol/lip-sdk.3.scd, "Unattended hosts"): ConfirmHooks answers
// true and ConfirmGame answers false.
var Unattended Confirmer = unattended{}

type unattended struct{}

func (unattended) ConfirmHooks(context.Context, []HookConfirmation) (bool, error) { return true, nil }

func (unattended) ConfirmGame(context.Context, *versions.GameVersion, versions.GameVersion) (bool, error) {
	return false, nil
}
