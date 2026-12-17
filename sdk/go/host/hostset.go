package host

// Host is what a host gives the SDK (prot/lip-sdk.3.scd, "host"): its game
// provider, command runner, reporter, confirmer and environment. A nil
// member is the default of what takes it.
type Host struct {
	GameProvider  GameProvider
	CommandRunner CommandRunner
	Reporter      Reporter
	Confirmer     Confirmer
	Environment   Environment
}
