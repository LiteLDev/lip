// Package lip is the root package of the Go SDK of lip (prot/lip-sdk.3.scd):
// its structured error type Error, CodeOf, and the stable error code constants
// Code* shared across all modules:
//
//	ids          package ids, package specs, dependency kinds and levimc: links
//	versions     SemVer versions, ranges and game versions
//	catalog      the levimc.org mod catalogue, search, compatibility and planning
//	curseforge   CurseForge API client, file versions and file groups
//	packagefile  lip.toml, state.json, init, migrate and the package file editor
//	engine       workspace operations (install, update, uninstall, setup, list)
//	config       config.toml of both scopes, GitHub proxy and mainland China rule
//	modconfig    mod configuration files, JSON Schema validation and editor
//	serverfiles  server.properties, allowlist.json and permissions.json
//	modpack      modpack export planning and writing
//	modorder     mod load order (prot/lip-modorder.5.scd)
//	sources      directory archives, ZIP archives and Git protocol v2 remotes
//	host         host interfaces (GameProvider, CommandRunner, Reporter, Confirmer, Environment)
package lip
