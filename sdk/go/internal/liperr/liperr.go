// Package liperr is the structured error of the SDK and its stable codes.
package liperr

import (
	"context"
	"errors"
	"strings"
)

// Error is a structured failure of an SDK operation (protocol/lip-sdk.3.scd,
// "Errors"): Code is one of the Code* constants below, Message is a detail for
// people (match Code, never Message), and Err is the underlying cause if any.
type Error struct {
	Code    string
	Message string
	Err     error
}

// Error returns the human-readable failure message.
func (e *Error) Error() string {
	if e == nil {
		return ""
	}
	if e.Message != "" {
		return e.Message
	}
	if e.Err != nil {
		return e.Err.Error()
	}
	return e.Code
}

// Unwrap returns the underlying cause error, if any.
func (e *Error) Unwrap() error {
	if e == nil {
		return nil
	}
	return e.Err
}

// CodeOf returns the stable error code (one of Code*) of err, or "" for nil.
// Context cancellation returns CodeTaskCancelled; an error without an explicit
// code returns CodeOperationFailed.
func CodeOf(err error) string {
	if err == nil {
		return ""
	}
	if errors.Is(err, context.Canceled) || errors.Is(err, context.DeadlineExceeded) {
		return CodeTaskCancelled
	}
	weak := ""
	for _, c := range errorChain(err) {
		code := codeOfOne(c)
		switch {
		case code == "":
		case code != CodeDownloadFailed:
			return code
		case weak == "":
			weak = code
		}
	}
	if weak != "" {
		return weak
	}
	return CodeOperationFailed
}

func errorChain(err error) []error {
	var out []error
	for cur := err; cur != nil; cur = errors.Unwrap(cur) {
		out = append(out, cur)
		if multi, ok := cur.(interface{ Unwrap() []error }); ok {
			for _, inner := range multi.Unwrap() {
				out = append(out, errorChain(inner)...)
			}
			break
		}
	}
	return out
}

func codeOfOne(err error) string {
	if e, ok := err.(*Error); ok {
		if e.Code != "" {
			return e.Code
		}
		return ""
	}
	if coded, ok := err.(interface{ ErrorCode() string }); ok {
		if code := coded.ErrorCode(); code != "" {
			return code
		}
	}
	word, _, _ := strings.Cut(err.Error(), ": ")
	if knownCodes[word] {
		return word
	}
	return ""
}

var knownCodes = map[string]bool{
	CodeTaskCancelled:          true,
	CodeNotFound:               true,
	CodeVersionNotFound:        true,
	CodeFetchLLDB:              true,
	CodeGameVersionUnsupported: true,
	CodeLLNoCompatibleVersion:  true,
	CodeLLVersionUnsupported:   true,
	CodeLocalNotFound:          true,
	CodeLocalNotAPackage:       true,
	CodeNotAModpack:            true,
	CodeInvalidGithubProxy:     true,
	CodeWorkspaceLocked:        true,
	CodeInterrupted:            true,
	CodeInvalidArgument:        true,
	CodeInvalidPackage:         true,
	CodeInvalidState:           true,
	CodeTOMLParse:              true,
	CodeJSONParse:              true,
	CodeAlreadyInstalled:       true,
	CodeNotInstalled:           true,
	CodeUnresolved:             true,
	CodeClientVariantInTOML:    true,
	CodeClientVariantInTooth:   true,
	CodeClientBuildInRole:      true,
	CodeRoleBuildClash:         true,
	CodeDownloadFailed:         true,
	CodeFileConflict:           true,
	CodeHookFailed:             true,
	CodeUnsupportedAsset:       true,
	CodeOperationFailed:        true,
}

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
