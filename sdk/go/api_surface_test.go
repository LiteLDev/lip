package lip

import (
	"bytes"
	"fmt"
	"go/ast"
	"go/parser"
	"go/printer"
	"go/token"
	"io/fs"
	"os"
	"path/filepath"
	"slices"
	"sort"
	"strings"
	"testing"
)

type apiSurface struct {
	pkgName string
	consts  map[string]string
	vars    map[string]string
	funcs   map[string]string
	types   map[string]string
	methods map[string]string
}

func newAPISurface(pkgName string) *apiSurface {
	return &apiSurface{
		pkgName: pkgName,
		consts:  map[string]string{},
		vars:    map[string]string{},
		funcs:   map[string]string{},
		types:   map[string]string{},
		methods: map[string]string{},
	}
}

func exprString(fset *token.FileSet, e ast.Expr) string {
	if e == nil {
		return ""
	}
	var buf bytes.Buffer
	_ = printer.Fprint(&buf, fset, e)
	return buf.String()
}

func funcSig(fset *token.FileSet, ft *ast.FuncType) string {
	formatList := func(fl *ast.FieldList) string {
		if fl == nil || len(fl.List) == 0 {
			return "()"
		}
		var parts []string
		for _, field := range fl.List {
			ts := exprString(fset, field.Type)
			n := len(field.Names)
			if n == 0 {
				n = 1
			}
			for i := 0; i < n; i++ {
				parts = append(parts, ts)
			}
		}
		return "(" + strings.Join(parts, ", ") + ")"
	}
	return "func" + formatList(ft.Params) + " -> " + formatList(ft.Results)
}

func typeDesc(fset *token.FileSet, ts *ast.TypeSpec) string {
	if ts.Assign.IsValid() {
		return "= " + exprString(fset, ts.Type)
	}
	switch t := ts.Type.(type) {
	case *ast.StructType:
		var fields []string
		if t.Fields != nil {
			for _, f := range t.Fields.List {
				ft := exprString(fset, f.Type)
				tag := ""
				if f.Tag != nil {
					tag = " " + f.Tag.Value
				}
				if len(f.Names) == 0 {
					// Embedded field
					base := strings.TrimPrefix(ft, "*")
					if i := strings.LastIndexByte(base, '.'); i >= 0 {
						base = base[i+1:]
					}
					if ast.IsExported(base) {
						fields = append(fields, ft+tag)
					}
					continue
				}
				for _, n := range f.Names {
					if ast.IsExported(n.Name) {
						fields = append(fields, n.Name+" "+ft+tag)
					}
				}
			}
		}
		return "struct{" + strings.Join(fields, "; ") + "}"
	case *ast.InterfaceType:
		var members []string
		if t.Methods != nil {
			for _, m := range t.Methods.List {
				if len(m.Names) == 0 {
					members = append(members, exprString(fset, m.Type))
					continue
				}
				for _, n := range m.Names {
					if ast.IsExported(n.Name) {
						if ft, ok := m.Type.(*ast.FuncType); ok {
							members = append(members, n.Name+funcSig(fset, ft))
						} else {
							members = append(members, n.Name+" "+exprString(fset, m.Type))
						}
					}
				}
			}
		}
		sort.Strings(members)
		return "interface{" + strings.Join(members, "; ") + "}"
	default:
		return exprString(fset, ts.Type)
	}
}

func extractFile(fset *token.FileSet, f *ast.File, s *apiSurface) {
	for _, decl := range f.Decls {
		switch d := decl.(type) {
		case *ast.GenDecl:
			for _, spec := range d.Specs {
				switch sp := spec.(type) {
				case *ast.ValueSpec:
					typ := exprString(fset, sp.Type)
					for i, n := range sp.Names {
						if !ast.IsExported(n.Name) {
							continue
						}
						switch d.Tok {
						case token.CONST:
							val := ""
							if i < len(sp.Values) {
								if lit, ok := sp.Values[i].(*ast.BasicLit); ok {
									val = lit.Value
								}
							}
							s.consts[n.Name] = typ + "=" + val
						case token.VAR:
							// Allow untyped slice/var initializers like `var Sorts = []string{...}`
							if typ == "" && i < len(sp.Values) {
								if cl, ok := sp.Values[i].(*ast.CompositeLit); ok {
									typ = exprString(fset, cl.Type)
								}
							}
							s.vars[n.Name] = typ
						}
					}
				case *ast.TypeSpec:
					if ast.IsExported(sp.Name.Name) {
						s.types[sp.Name.Name] = typeDesc(fset, sp)
					}
				}
			}
		case *ast.FuncDecl:
			if !ast.IsExported(d.Name.Name) {
				continue
			}
			if d.Recv == nil || len(d.Recv.List) == 0 {
				s.funcs[d.Name.Name] = funcSig(fset, d.Type)
				continue
			}
			recv := exprString(fset, d.Recv.List[0].Type)
			base := strings.TrimPrefix(recv, "*")
			if !ast.IsExported(base) {
				continue
			}
			s.methods[recv+"."+d.Name.Name] = funcSig(fset, d.Type)
		}
	}
}

func parseSurfaceFiles(t *testing.T, paths []string) *apiSurface {
	t.Helper()
	fset := token.NewFileSet()
	var s *apiSurface
	for _, p := range paths {
		f, err := parser.ParseFile(fset, p, nil, 0)
		if err != nil {
			t.Fatalf("parse %s: %v", p, err)
		}
		if s == nil {
			s = newAPISurface(f.Name.Name)
		}
		extractFile(fset, f, s)
	}
	if s == nil {
		t.Fatalf("no Go files in %v", paths)
	}
	return s
}

func compareMap(t *testing.T, pkg, kind string, want, got map[string]string) {
	t.Helper()
	for k, wv := range want {
		gv, ok := got[k]
		if !ok {
			t.Errorf("%s: missing exported %s %s (want %s)", pkg, kind, k, wv)
			continue
		}
		if gv != wv {
			t.Errorf("%s: exported %s %s mismatch:\n  got:  %s\n  want: %s", pkg, kind, k, gv, wv)
		}
	}
	for k, gv := range got {
		if _, ok := want[k]; !ok {
			t.Errorf("%s: undeclared exported %s %s (%s)", pkg, kind, k, gv)
		}
	}
}

// TestPublicAPISurface enforces protocol/lip-sdk.3.scd and protocol/sdk/go/*.go:
//  1. Only root lip and the 7 lip-sdk(3) non-internal core packages exist in sdk/go.
//  2. Every exported symbol in every public package matches protocol/sdk/go/*.go
//     verbatim with zero missing and zero undeclared public symbols.
func TestPublicAPISurface(t *testing.T) {
	expectedPkgs := []string{
		".",
		"config",
		"engine",
		"host",
		"ids",
		"packagefile",
		"sources",
		"versions",
	}

	// 1. Discover every non-internal Go package under sdk/go.
	foundSet := map[string]bool{}
	err := filepath.WalkDir(".", func(p string, d fs.DirEntry, err error) error {
		if err != nil {
			return err
		}
		if d.IsDir() {
			name := d.Name()
			if name == "internal" || name == "testdata" || strings.HasPrefix(name, ".") && p != "." {
				return filepath.SkipDir
			}
			return nil
		}
		if strings.HasSuffix(d.Name(), ".go") && !strings.HasSuffix(d.Name(), "_test.go") {
			dir := filepath.ToSlash(filepath.Dir(p))
			foundSet[dir] = true
		}
		return nil
	})
	if err != nil {
		t.Fatal(err)
	}
	var foundPkgs []string
	for k := range foundSet {
		foundPkgs = append(foundPkgs, k)
	}
	sort.Strings(foundPkgs)
	if !slices.Equal(foundPkgs, expectedPkgs) {
		t.Fatalf("public Go packages mismatch:\n  got:  %v\n  want: %v", foundPkgs, expectedPkgs)
	}

	// 2. Compare each public package against protocol/sdk/go/<name>.go.
	protDir := filepath.Join("..", "..", "protocol", "sdk", "go")
	for _, relDir := range expectedPkgs {
		stubName := relDir + ".go"
		if relDir == "." {
			stubName = "lip.go"
		}
		stubPath := filepath.Join(protDir, stubName)
		want := parseSurfaceFiles(t, []string{stubPath})

		entries, err := os.ReadDir(relDir)
		if err != nil {
			t.Fatal(err)
		}
		var implFiles []string
		for _, e := range entries {
			if e.IsDir() {
				continue
			}
			name := e.Name()
			if strings.HasSuffix(name, ".go") && !strings.HasSuffix(name, "_test.go") {
				implFiles = append(implFiles, filepath.Join(relDir, name))
			}
		}
		sort.Strings(implFiles)
		got := parseSurfaceFiles(t, implFiles)

		// REQ-SDK-002: match every public declaration against the Go stubs in both directions.
		label := fmt.Sprintf("package %s (%s)", want.pkgName, relDir)
		if got.pkgName != want.pkgName {
			t.Errorf("%s: package name = %q, want %q", label, got.pkgName, want.pkgName)
		}
		compareMap(t, label, "const", want.consts, got.consts)
		compareMap(t, label, "var", want.vars, got.vars)
		compareMap(t, label, "func", want.funcs, got.funcs)
		compareMap(t, label, "type", want.types, got.types)
		compareMap(t, label, "method", want.methods, got.methods)
	}
}
