package engine

import (
	"context"
	"encoding/json"
	"errors"
	"fmt"
	"os"
	"path/filepath"
	"testing"

	"github.com/LiteLDev/lip/sdk/go/internal/archive"
	"github.com/LiteLDev/lip/sdk/go/internal/fetch"
	"github.com/LiteLDev/lip/sdk/go/internal/install"
	"github.com/LiteLDev/lip/sdk/go/internal/liperr"
	"github.com/LiteLDev/lip/sdk/go/internal/txn"
)

// TestCodeOf: every failure has a code of tests/sdk/conformance/sdk/errors.json
// (protocol/lip-sdk.3.scd, "Errors"), the fallback when no other names it.
func TestCodeOf(t *testing.T) {
	data, err := os.ReadFile(filepath.Join("..", "..", "..", "..", "tests", "sdk", "conformance", "sdk", "errors.json"))
	if err != nil {
		t.Fatal(err)
	}
	var f struct {
		Codes []struct {
			Code string `json:"code"`
		} `json:"codes"`
		Fallback string `json:"fallback"`
	}
	if err := json.Unmarshal(data, &f); err != nil {
		t.Fatal(err)
	}
	fixture := map[string]bool{}
	for _, c := range f.Codes {
		fixture[c.Code] = true
	}
	for c := range codes {
		if !fixture[c] {
			t.Errorf("%q is not a code of the fixture", c)
		}
	}
	if len(codes) != len(fixture) {
		t.Errorf("the engine knows %d codes, the fixture has %d", len(codes), len(fixture))
	}
	notPackage := &archive.NotPackageError{Archive: "a.zip"}
	for _, c := range []struct {
		err  error
		want string
	}{
		{nil, ""},
		{errors.New("anything"), f.Fallback},
		{&engineError{Msg: "m"}, f.Fallback},
		{context.Canceled, liperr.CodeTaskCancelled},
		{&engineError{Msg: "m", Err: fmt.Errorf("x: %w", context.DeadlineExceeded), Code: liperr.CodeInterrupted},
			liperr.CodeTaskCancelled},
		{&engineError{Msg: "m", kind: errAlreadyExplicitlyInstalled}, liperr.CodeAlreadyInstalled},
		{&engineError{Msg: "m", kind: errNoPackageFound}, liperr.CodeUnresolved},
		{&engineError{Msg: "m", kind: errNoPackageFound, compatKind: errClientVariantNotInPackageToml}, liperr.CodeClientVariantInTOML},
		{&engineError{Msg: "m", kind: errNoPackageFound, compatKind: errClientVariantNotInToothJSON}, liperr.CodeClientVariantInTooth},
		{&engineError{Msg: "m", compatKind: errClientBuildInRoleVariant, Code: liperr.CodeInvalidArgument}, liperr.CodeClientBuildInRole},
		{errRoleBuildClash, liperr.CodeRoleBuildClash},
		{&engineError{Msg: "m", kind: errNoPackageFound, Code: liperr.CodeVersionNotFound}, liperr.CodeVersionNotFound},
		{&txn.BusyError{Path: "p", Root: "r"}, liperr.CodeWorkspaceLocked},
		{&install.CommandFailedError{}, liperr.CodeHookFailed},
		{&fetch.DownloadError{Message: "m"}, liperr.CodeDownloadFailed},
		// A download failure gives way to the more specific code of its cause.
		{&install.Error{Msg: "m", Err: notPackage, Code: liperr.CodeDownloadFailed}, liperr.CodeInvalidPackage},
		{&install.Error{Msg: "m", Err: errors.New("x"), Code: liperr.CodeDownloadFailed}, liperr.CodeDownloadFailed},
		// The errors whose text starts with their code.
		{fmt.Errorf("read: %w", errors.New("ERR_PKG_NOT_FOUND")), liperr.CodeNotFound},
		{errors.New("ERR_PKG_UNSUPPORTED_ASSET: unsupported"), liperr.CodeUnsupportedAsset},
		{errors.New("ERR_PACKAGE_NOT_FOUND"), f.Fallback},
	} {
		if got := codeOf(c.err); got != c.want {
			t.Errorf("codeOf(%#v) = %q, want %q", c.err, got, c.want)
		}
	}
}
