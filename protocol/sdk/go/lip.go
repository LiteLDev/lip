// The public API of the Go SDK of lip: this file is normative. It declares
// every exported identifier of this package that the SDK promises, with its
// exact signature; an identifier of the package that is not declared here is
// not part of the API (protocol/lip-protocol.7.scd). What the declarations do is
// defined by protocol/lip-sdk.3.scd and the other pages of protocol/.
//
// This is an interface stub, not code: every function and method body is
// { panic("stub") }, struct types list only their exported fields, and this
// file is not part of any Go build (protocol/ has no go.mod).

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
package lip // import "github.com/LiteLDev/lip/sdk/go"

// Error is a structured failure of an SDK operation (protocol/lip-sdk.3.scd,
// "Errors"): Code is one of the Code* constants below, Message is a detail for
// people (match Code, never Message), and Err is the underlying cause if any.
type Error struct {
	Code    string
	Message string
	Err     error
}

func (e *Error) Error() string { panic("stub") }
func (e *Error) Unwrap() error { panic("stub") }

// CodeOf returns the stable error code (one of Code*) of err, or "" for nil.
// Context cancellation returns CodeTaskCancelled; an error without an explicit
// code returns CodeOperationFailed.
func CodeOf(err error) string { panic("stub") }

// The 30 stable error codes of the SDK (protocol/lip-sdk.3.scd, "Errors";
// tests/sdk/conformance/sdk/errors.json).
const (
	CodeTaskCancelled          = "ERR_PKG_TASK_CANCELLED"
	CodeNotFound               = "ERR_PKG_NOT_FOUND"
	CodeVersionNotFound        = "ERR_PKG_VERSION_NOT_FOUND"
	CodeFetchLLDB              = "ERR_FETCH_LL_DB"
	CodeGameVersionUnsupported = "ERR_PKG_GAME_VERSION_UNSUPPORTED"
	CodeLLNoCompatibleVersion  = "ERR_LL_NO_COMPATIBLE_VERSION"
	CodeLLVersionUnsupported   = "ERR_LL_VERSION_UNSUPPORTED"
	CodeLocalNotFound          = "ERR_PKG_LOCAL_NOT_FOUND"
	CodeLocalNotAPackage       = "ERR_PKG_LOCAL_NOT_A_PACKAGE"
	CodeNotAModpack            = "ERR_NOT_A_MODPACK"
	CodeInvalidGithubProxy     = "ERR_PKG_INVALID_GITHUB_PROXY"
	CodeWorkspaceLocked        = "ERR_PKG_WORKSPACE_LOCKED"
	CodeInterrupted            = "ERR_PKG_INTERRUPTED"
	CodeInvalidArgument        = "ERR_PKG_INVALID_ARGUMENT"
	CodeInvalidPackage         = "ERR_PKG_INVALID_PACKAGE"
	CodeInvalidState           = "ERR_PKG_INVALID_STATE"
	CodeTOMLParse              = "ERR_TOML_PARSE"
	CodeJSONParse              = "ERR_JSON_PARSE"
	CodeAlreadyInstalled       = "ERR_PKG_ALREADY_INSTALLED"
	CodeNotInstalled           = "ERR_PKG_NOT_INSTALLED"
	CodeUnresolved             = "ERR_PKG_UNRESOLVED"
	CodeClientVariantInTOML    = "ERR_PKG_CLIENT_VARIANT_IN_TOML"
	CodeClientVariantInTooth   = "ERR_PKG_CLIENT_VARIANT_IN_TOOTH"
	CodeClientBuildInRole      = "ERR_PKG_CLIENT_BUILD_IN_ROLE"
	CodeRoleBuildClash         = "ERR_PKG_ROLE_BUILD_CLASH"
	CodeDownloadFailed         = "ERR_PKG_DOWNLOAD_FAILED"
	CodeFileConflict           = "ERR_PKG_FILE_CONFLICT"
	CodeHookFailed             = "ERR_PKG_HOOK_FAILED"
	CodeUnsupportedAsset       = "ERR_PKG_UNSUPPORTED_ASSET"
	CodeOperationFailed        = "ERR_PKG_OPERATION_FAILED"
)
