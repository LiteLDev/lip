// The public API of the Go SDK of lip: this file is normative. It declares
// every exported identifier of this package that the SDK promises, with its
// exact signature; an identifier of the package that is not declared here is
// not part of the API. What the declarations do is defined by the other pages
// of prot/, which the doc comments name.
//
// This is an interface stub, not code: every function and method body is
// { panic("stub") }, struct types list only their exported fields, and this
// file is not part of any Go build (prot/ has no go.mod).

// Package host holds what the application that embeds the SDK says about
// itself. Its name appears in the user-facing messages of the other packages
// ("This is a bug in lip.", "Wait for the other lip command to finish").
package host // import "github.com/LiteLDev/lip/sdk/go/host"

// SetAppName sets the application name the messages of the SDK use, e.g.
// "LeviLauncher"; "" restores DefaultAppName. Call it once at start-up,
// before the SDK reports anything.
func SetAppName(name string) { panic("stub") }
