package lip

import (
	"encoding/json"
	"errors"
	"go/ast"
	"go/parser"
	"go/token"
	"os"
	"path/filepath"
	"slices"
	"strconv"
	"testing"
)

// errorsFixture is tests/sdk/conformance/sdk/errors.json (protocol/lip-sdk.3.scd, "Errors").
type errorsFixture struct {
	Codes []struct {
		Code string `json:"code"`
	} `json:"codes"`
	Fallback string            `json:"fallback"`
	Retired  map[string]string `json:"retired"`
}

// declaredCodes are the string constants named Code* of a Go file, in their
// order: name and value.
func declaredCodes(t *testing.T, path string) (names, values []string) {
	t.Helper()
	f, err := parser.ParseFile(token.NewFileSet(), path, nil, 0)
	if err != nil {
		t.Fatal(err)
	}
	for _, d := range f.Decls {
		g, ok := d.(*ast.GenDecl)
		if !ok || g.Tok != token.CONST {
			continue
		}
		for _, s := range g.Specs {
			v := s.(*ast.ValueSpec)
			for i, n := range v.Names {
				if len(n.Name) < 5 || n.Name[:4] != "Code" || i >= len(v.Values) {
					continue
				}
				lit, ok := v.Values[i].(*ast.BasicLit)
				if !ok || lit.Kind != token.STRING {
					t.Fatalf("%s: %s is not a string literal", path, n.Name)
				}
				value, _ := strconv.Unquote(lit.Value)
				names, values = append(names, n.Name), append(values, value)
			}
		}
	}
	return names, values
}

// TestConformanceErrors: the package declares a constant for exactly the
// codes of tests/sdk/conformance/sdk/errors.json, in its order, spelled as
// protocol/sdk/go/errors.go spells them; the fallback is CodeOperationFailed, and
// no retired spelling is declared.
func TestConformanceErrors(t *testing.T) {
	data, err := os.ReadFile(filepath.Join("..", "..", "tests", "sdk", "conformance", "sdk", "errors.json"))
	if err != nil {
		t.Fatal(err)
	}
	var f errorsFixture
	if err := json.Unmarshal(data, &f); err != nil {
		t.Fatal(err)
	}
	var want []string
	for _, c := range f.Codes {
		want = append(want, c.Code)
	}
	names, values := declaredCodes(t, "errors.go")
	// REQ-SDK-001, INV-SDK-001: the public codes and fallback must match the shared fixture.
	if !slices.Equal(values, want) {
		t.Errorf("declared codes = %q\nwant %q", values, want)
	}
	protNames, protValues := declaredCodes(t, filepath.Join("..", "..", "protocol", "sdk", "go", "errors.go"))
	if !slices.Equal(protNames, names) || !slices.Equal(protValues, values) {
		t.Errorf("protocol/sdk/go/errors.go declares %q = %q\nsdk/go declares %q = %q", protNames, protValues, names, values)
	}
	inner, innerValues := declaredCodes(t, filepath.Join("internal", "liperr", "liperr.go"))
	if !slices.Equal(inner, names) || !slices.Equal(innerValues, values) {
		t.Errorf("internal/liperr declares %q = %q\nsdk/go declares %q = %q", inner, innerValues, names, values)
	}
	if f.Fallback != CodeOperationFailed {
		t.Errorf("fallback = %q, CodeOperationFailed = %q", f.Fallback, CodeOperationFailed)
	}
	if got := CodeOf(errors.New("uncoded failure")); got != f.Fallback {
		t.Errorf("CodeOf(uncoded failure) = %q, want %q", got, f.Fallback)
	}
	for retired, by := range f.Retired {
		if slices.Contains(values, retired) || !slices.Contains(values, by) {
			t.Errorf("retired %q (by %q): declared %q", retired, by, values)
		}
	}
}

func TestErrorAndCodeOf(t *testing.T) {
	if CodeOf(nil) != "" {
		t.Fatal("CodeOf(nil) != \"\"")
	}
	e := &Error{Code: CodeNotFound, Message: "missing"}
	if e.Error() != "missing" || e.Unwrap() != nil || CodeOf(e) != CodeNotFound {
		t.Fatalf("Error = %+v", e)
	}
	wrapped := &Error{Code: CodeDownloadFailed, Message: "dl failed", Err: &Error{Code: CodeInvalidPackage, Message: "bad pkg"}}
	if CodeOf(wrapped) != CodeInvalidPackage {
		t.Fatalf("download failed should yield to specific cause, got %q", CodeOf(wrapped))
	}
}
