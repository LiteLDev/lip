package host

import "context"

// Unattended is the ready-made Confirmer of a host that can ask nobody
// (prot/lip-sdk.3.scd, "Unattended hosts"): ConfirmGame answers false, as
// the license of the game is never accepted on nobody's behalf, and
// ConfirmHooks answers true, as a host that assumes yes does; a host that
// does not assume yes answers ConfirmHooks with false itself.
var Unattended Confirmer = unattended{}

type unattended struct{}

func (unattended) ConfirmHooks(context.Context, []HookConfirmation) (bool, error) { return true, nil }

func (unattended) ConfirmGame(context.Context, *GameVersion, GameVersion) (bool, error) {
	return false, nil
}
