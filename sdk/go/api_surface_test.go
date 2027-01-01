package lip

import (
	"fmt"
	"go/ast"
	"go/build"
	"go/importer"
	"go/parser"
	"go/token"
	"go/types"
	"io/fs"
	"maps"
	"os"
	"path/filepath"
	"slices"
	"sort"
	"strings"
	"testing"
)

const modulePath = "github.com/LiteLDev/lip/sdk/go"

// checkPackage type-checks the Go files of dir that are no tests.
func checkPackage(t *testing.T, fset *token.FileSet, imp types.Importer, dir string) *types.Package {
	t.Helper()
	paths, err := filepath.Glob(filepath.Join(dir, "*.go"))
	if err != nil {
		t.Fatal(err)
	}
	var files []*ast.File
	for _, p := range paths {
		if strings.HasSuffix(p, "_test.go") {
			continue
		}
		f, err := parser.ParseFile(fset, p, nil, parser.SkipObjectResolution)
		if err != nil {
			t.Fatal(err)
		}
		files = append(files, f)
	}
	conf := types.Config{Importer: imp}
	pkg, err := conf.Check(modulePath, fset, files, nil)
	if err != nil {
		t.Fatalf("type-check %s: %v", dir, err)
	}
	return pkg
}

// describer writes types without the package of a type of this module, so that
// an alias of an internal type reads as the type that the contract declares.
type describer struct{ t *testing.T }

func (d describer) text(t types.Type) string {
	return types.TypeString(t, func(p *types.Package) string {
		if p.Path() == modulePath || strings.HasPrefix(p.Path(), modulePath+"/") {
			return ""
		}
		return p.Path()
	})
}

func (d describer) signature(s *types.Signature) string {
	list := func(tuple *types.Tuple, variadic bool) string {
		var out []string
		for i := range tuple.Len() {
			text := d.text(types.Unalias(tuple.At(i).Type()))
			if variadic && i == tuple.Len()-1 {
				text = "..." + text
			}
			out = append(out, text)
		}
		return "(" + strings.Join(out, ", ") + ")"
	}
	return "func" + list(s.Params(), s.Variadic()) + " -> " + list(s.Results(), false)
}

// declaration describes the exported part of a type.
func (d describer) declaration(named *types.Named) string {
	switch u := named.Underlying().(type) {
	case *types.Struct:
		var fields []string
		for i := range u.NumFields() {
			if f := u.Field(i); f.Exported() {
				fields = append(fields, fmt.Sprintf("%s %s `%s` embedded=%v", f.Name(), d.text(f.Type()), u.Tag(i), f.Embedded()))
			}
		}
		return "struct{" + strings.Join(fields, "; ") + "}"
	case *types.Interface:
		var methods []string
		for i := range u.NumMethods() {
			m := u.Method(i)
			if !m.Exported() {
				d.t.Errorf("%s has the unexported method %s", named.Obj().Name(), m.Name())
			}
			methods = append(methods, m.Name()+d.signature(m.Signature()))
		}
		sort.Strings(methods)
		return "interface{" + strings.Join(methods, "; ") + "}"
	default:
		return d.text(u)
	}
}

// surface describes every exported item of pkg by its name, the methods of its
// types included. An alias stands for the type that it names.
func (d describer) surface(pkg *types.Package) map[string]string {
	out := map[string]string{}
	for _, name := range pkg.Scope().Names() {
		if !token.IsExported(name) {
			continue
		}
		switch o := pkg.Scope().Lookup(name).(type) {
		case *types.Const:
			out["const "+name] = d.text(o.Type()) + " = " + o.Val().ExactString()
		case *types.Var:
			out["var "+name] = d.text(o.Type())
		case *types.Func:
			out["func "+name] = d.signature(o.Signature())
		case *types.TypeName:
			named, ok := types.Unalias(o.Type()).(*types.Named)
			if !ok {
				d.t.Errorf("%s is no named type", name)
				continue
			}
			if named.Obj().Name() != name {
				d.t.Errorf("%s names the type %s", name, named.Obj().Name())
			}
			out["type "+name] = d.declaration(named)
			if types.IsInterface(named) {
				continue
			}
			byValue := types.NewMethodSet(named)
			all := types.NewMethodSet(types.NewPointer(named))
			for i := range all.Len() {
				m := all.At(i).Obj().(*types.Func)
				if !m.Exported() {
					continue
				}
				recv := "*" + name
				if byValue.Lookup(m.Pkg(), m.Name()) != nil {
					recv = name
				}
				out["method "+recv+"."+m.Name()] = d.signature(m.Signature())
			}
		}
	}
	return out
}

// TestPublicAPISurface enforces protocol/sdk/go/*.go:
//  1. The root package lip is the only package of sdk/go that is not internal.
//  2. Every exported item of it, the fields and methods of its types included,
//     is one that the contract declares, and the other way round.
func TestPublicAPISurface(t *testing.T) {
	var public []string
	err := filepath.WalkDir(".", func(p string, d fs.DirEntry, err error) error {
		if err != nil {
			return err
		}
		if d.IsDir() {
			if name := d.Name(); name == "internal" || name == "testdata" || strings.HasPrefix(name, ".") && p != "." {
				return filepath.SkipDir
			}
			return nil
		}
		if dir := filepath.ToSlash(filepath.Dir(p)); strings.HasSuffix(p, ".go") && !slices.Contains(public, dir) {
			public = append(public, dir)
		}
		return nil
	})
	if err != nil {
		t.Fatal(err)
	}
	if !slices.Equal(public, []string{"."}) {
		t.Errorf("public packages = %q, want only the root", public)
	}

	// The source importer needs no C compiler without cgo.
	cgo := build.Default.CgoEnabled
	build.Default.CgoEnabled = false
	defer func() { build.Default.CgoEnabled = cgo }()
	fset := token.NewFileSet()
	imp := importer.ForCompiler(fset, "source", nil)
	d := describer{t}
	contract := filepath.Join("..", "..", "protocol", "sdk", "go")
	if _, err := os.Stat(contract); err != nil {
		t.Fatal(err)
	}
	want := d.surface(checkPackage(t, fset, imp, contract))
	got := d.surface(checkPackage(t, fset, imp, "."))

	// REQ-SDK-002: match every public declaration against the Go stubs in both directions.
	for _, name := range slices.Sorted(maps.Keys(want)) {
		if text, ok := got[name]; !ok {
			t.Errorf("missing %s: %s", name, want[name])
		} else if text != want[name] {
			t.Errorf("%s:\n  got:  %s\n  want: %s", name, text, want[name])
		}
	}
	for _, name := range slices.Sorted(maps.Keys(got)) {
		if _, ok := want[name]; !ok {
			t.Errorf("undeclared %s: %s", name, got[name])
		}
	}
}
