package engine

import (
	"context"
	"encoding/json"
	"errors"
	"fmt"
	"os"
	"path/filepath"
	"testing"

	lip "github.com/LiteLDev/lip/sdk/go"
	"github.com/LiteLDev/lip/sdk/go/internal/archive"
	"github.com/LiteLDev/lip/sdk/go/internal/fetch"
	"github.com/LiteLDev/lip/sdk/go/internal/install"
	"github.com/LiteLDev/lip/sdk/go/internal/txn"
)

// TestCodeOf: every failure has a code of conformance/sdk/errors.json
// (prot/lip-sdk.3.scd, "Errors"), the fallback when no other names it.
func TestCodeOf(t *testing.T) {
	data, err := os.ReadFile(filepath.Join("..", "..", "..", "conformance", "sdk", "errors.json"))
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
		{context.Canceled, lip.CodeTaskCancelled},
		{&engineError{Msg: "m", Err: fmt.Errorf("x: %w", context.DeadlineExceeded), Code: lip.CodeInterrupted},
			lip.CodeTaskCancelled},
		{&engineError{Msg: "m", kind: errAlreadyExplicitlyInstalled}, lip.CodeAlreadyInstalled},
		{&engineError{Msg: "m", kind: errNoPackageFound}, lip.CodeUnresolved},
		{&engineError{Msg: "m", kind: errNoPackageFound, compatKind: errClientVariantNotInPackageToml}, lip.CodeClientVariantInTOML},
		{&engineError{Msg: "m", kind: errNoPackageFound, compatKind: errClientVariantNotInToothJSON}, lip.CodeClientVariantInTooth},
		{&engineError{Msg: "m", compatKind: errClientBuildInRoleVariant, Code: lip.CodeInvalidArgument}, lip.CodeClientBuildInRole},
		{errRoleBuildClash, lip.CodeRoleBuildClash},
		{&engineError{Msg: "m", kind: errNoPackageFound, Code: lip.CodeVersionNotFound}, lip.CodeVersionNotFound},
		{&txn.BusyError{Path: "p", Root: "r"}, lip.CodeWorkspaceLocked},
		{&install.CommandFailedError{}, lip.CodeHookFailed},
		{&fetch.DownloadError{Message: "m"}, lip.CodeDownloadFailed},
		// A download failure gives way to the more specific code of its cause.
		{&install.Error{Msg: "m", Err: notPackage, Code: lip.CodeDownloadFailed}, lip.CodeInvalidPackage},
		{&install.Error{Msg: "m", Err: errors.New("x"), Code: lip.CodeDownloadFailed}, lip.CodeDownloadFailed},
		// The errors whose text starts with their code (catalog, localcontent).
		{fmt.Errorf("read: %w", errors.New("ERR_PKG_NOT_FOUND")), lip.CodeNotFound},
		{errors.New("ERR_PKG_INDEX_TIMEOUT: the mod catalogue did not respond in time"), lip.CodeIndexTimeout},
		{errors.New("ERR_PACKAGE_NOT_FOUND"), f.Fallback},
	} {
		if got := codeOf(c.err); got != c.want {
			t.Errorf("codeOf(%#v) = %q, want %q", c.err, got, c.want)
		}
	}
}
