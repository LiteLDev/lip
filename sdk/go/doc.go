// Package lip is the root package of the Go SDK of lip (protocol/lip-sdk.3.scd):
// its structured error type Error, CodeOf, and the stable error code constants
// Code* shared across all 7 core modules:
//
//	ids          package ids, package specs, dependency kinds and levimc: links
//	versions     SemVer versions, ranges and game versions
//	sources      directory archives, ZIP archives and Git protocol v2 remotes
//	packagefile  lip.toml, state.json, init and migrate
//	config       configuration of both scopes, GitHub proxy and mainland China rule
//	host         host interfaces (GameProvider, CommandRunner, Reporter, Confirmer, AssetHandler, SourceProvider, Environment)
//	engine       workspace operations (install, update, uninstall, setup, list)
package lip
