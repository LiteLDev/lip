package engine

import (
	"context"
	"errors"
	"io/fs"
	"net"
	"net/url"
	"regexp"
	"runtime"
	"slices"
	"strings"
	"syscall"

	lip "github.com/LiteLDev/lip/sdk/go"
	"github.com/LiteLDev/lip/sdk/go/archive"
	"github.com/LiteLDev/lip/sdk/go/compat"
	"github.com/LiteLDev/lip/sdk/go/doc"
	"github.com/LiteLDev/lip/sdk/go/fetch"
	"github.com/LiteLDev/lip/sdk/go/gitproto"
	"github.com/LiteLDev/lip/sdk/go/graph"
	"github.com/LiteLDev/lip/sdk/go/host"
	"github.com/LiteLDev/lip/sdk/go/install"
	"github.com/LiteLDev/lip/sdk/go/pkgfile"
	"github.com/LiteLDev/lip/sdk/go/ref"
	"github.com/LiteLDev/lip/sdk/go/semver"
	"github.com/LiteLDev/lip/sdk/go/txn"
)

// ErrAlreadyExplicitlyInstalled matches (errors.Is) the failure of an install
// that requests a package already explicitly installed ("... is already
// explicitly installed ... run '... update ...' instead").
var ErrAlreadyExplicitlyInstalled = errors.New("engine: package already explicitly installed")

// ErrNoPackageFound matches (errors.Is) the failure of an operation because
// a package argument resolves to no package that can be installed in the
// workspace ("No package found for '...' that can be installed in this
// workspace ...").
var ErrNoPackageFound = errors.New("engine: no package found for a package argument")

// CodeVersionNotFound and CodeGameVersionUnsupported are lip.CodeVersionNotFound
// and lip.CodeGameVersionUnsupported, kept here for the callers of CodeOf.
const (
	// CodeVersionNotFound: no build of the game satisfies what is asked.
	CodeVersionNotFound = lip.CodeVersionNotFound
	// CodeGameVersionUnsupported: the operation needs a game that the
	// workspace does not have, and installing it was declined.
	CodeGameVersionUnsupported = lip.CodeGameVersionUnsupported
)

// CodeOf is the error code (lip.Code*; prot/lip-sdk.3.scd, "Errors") of an
// error of an operation of the engine, "" for nil: lip.CodeTaskCancelled for a
// cancelled operation (context.Canceled, context.DeadlineExceeded); else the
// code of the outermost failure in the chain of err (errors.Unwrap) that has
// one, a download failure (lip.CodeDownloadFailed) giving way to a more
// specific code of its causes; else lip.CodeOperationFailed. An error that the
// host's own interfaces gave stays reachable through errors.Unwrap.
func CodeOf(err error) string {
	if err == nil {
		return ""
	}
	if errors.Is(err, context.Canceled) || errors.Is(err, context.DeadlineExceeded) {
		return lip.CodeTaskCancelled
	}
	weak := ""
	for _, c := range chain(err) {
		code := codeOfOne(c)
		switch {
		case code == "":
		case code != lip.CodeDownloadFailed:
			return code
		case weak == "":
			weak = code
		}
	}
	if weak != "" {
		return weak
	}
	return lip.CodeOperationFailed
}

// codeOfOne is the code of one error of a chain, without its causes, or "".
func codeOfOne(err error) string {
	switch e := err.(type) {
	case *Error:
		switch {
		case e.Code != "":
			return e.Code
		case e.kind == ErrAlreadyExplicitlyInstalled:
			return lip.CodeAlreadyInstalled
		case e.kind == ErrNoPackageFound:
			return lip.CodeUnresolved
		}
		return ""
	case *install.Error:
		return e.Code
	case *install.CommandFailedError:
		return lip.CodeHookFailed
	case *txn.BusyError:
		return lip.CodeWorkspaceLocked
	case *pkgfile.LockFormatError:
		return lip.CodeInvalidState
	case *pkgfile.FormatError, *pkgfile.InstallError, *compat.FormatError, *archive.NotPackageError,
		*archive.DamagedError:
		return lip.CodeInvalidPackage
	case *graph.ResolutionError:
		return lip.CodeUnresolved
	case *ref.Error, *ref.ModulePathError, *ref.GitRefError, *gitproto.ArgumentError, *semver.RangeError,
		*semver.FormatError:
		return lip.CodeInvalidArgument
	case *doc.TOMLError:
		return lip.CodeTOMLParse
	case *doc.JSONError, *doc.JSONFileError:
		return lip.CodeJSONParse
	case *fetch.DownloadError, *fetch.UnavailableError, *archive.UnavailableError, *gitproto.StatusError,
		*gitproto.RequestError, *gitproto.ServerError, *gitproto.UnsupportedServerError,
		*gitproto.ProtocolError, *gitproto.RefNotFoundError, *url.Error, *net.OpError, *net.DNSError:
		return lip.CodeDownloadFailed
	}
	if err == graph.ErrBuildClash {
		return lip.CodeUnresolved
	}
	// The errors whose text starts with their code: those of package
	// localcontent, catalog, config and modconfig.
	word, _, _ := strings.Cut(err.Error(), ": ")
	if codes[word] {
		return word
	}
	return ""
}

// codes are the error codes of the SDK (lip.Code*).
var codes = map[string]bool{}

func init() {
	for _, c := range []string{
		lip.CodeTaskCancelled, lip.CodeIndexTimeout, lip.CodeIndexUnavailable, lip.CodeNotFound,
		lip.CodeVersionNotFound, lip.CodeQueryFailed, lip.CodeFetchLLDB, lip.CodeGameVersionUnsupported,
		lip.CodeLLNoCompatibleVersion, lip.CodeLLVersionUnsupported, lip.CodeNoAndroidBuild,
		lip.CodeLocalNotFound, lip.CodeLocalNotAPackage, lip.CodeNotAModpack, lip.CodeInvalidGithubProxy,
		lip.CodeWorkspaceLocked, lip.CodeInterrupted, lip.CodeInvalidArgument, lip.CodeInvalidPackage,
		lip.CodeInvalidState, lip.CodeTOMLParse, lip.CodeJSONParse, lip.CodeAlreadyInstalled,
		lip.CodeNotInstalled, lip.CodeUnresolved, lip.CodeDownloadFailed, lip.CodeFileConflict,
		lip.CodeHookFailed, lip.CodeOperationFailed, lip.CodeModcfgPath, lip.CodeModcfgRead,
		lip.CodeModcfgParse, lip.CodeModcfgValue, lip.CodeModcfgWrite,
	} {
		codes[c] = true
	}
}

// Error is an operation that cannot be carried out. Error() is the message
// for the user;
// the cause, if any, is reachable through errors.Unwrap.
type Error struct {
	Msg string
	Err error
	// Code is the error code of the failure (lip.Code*), "" when its causes
	// tell it (CodeOf).
	Code string
	// kind is the sentinel the error matches with errors.Is, if any.
	kind error
	// compatKind: compat_legacy_variants.go.
	compatKind error
}

func (e *Error) Error() string { return e.Msg }

func (e *Error) Unwrap() error { return e.Err }

// Is: e.compatKind is compat_legacy_variants.go.
func (e *Error) Is(target error) bool {
	return e.kind != nil && target == e.kind || e.compatKind != nil && target == e.compatKind
}

// FormatError tells why an operation failed in plain words: the message of each
// failure followed by the messages of its causes that add something
// ("caused by: ..."), with credentials in URLs masked, then a line
// "hint: ..." for every hint that applies.
func FormatError(err error) string {
	if err == nil {
		return ""
	}
	failures := unwrapFailures(err)
	var b strings.Builder
	b.WriteString(redact(summarize(failures)))
	var hints []string
	for _, f := range failures {
		for _, c := range chain(f) {
			for _, h := range hintsOf(c) {
				if !slices.Contains(hints, h) {
					hints = append(hints, h)
				}
			}
		}
	}
	for _, h := range hints {
		b.WriteString("\nhint: " + h)
	}
	return b.String()
}

// unwrapFailures is ErrorReporter.Unwrap: the failures inside aggregates.
func unwrapFailures(err error) []error {
	switch agg := err.(type) {
	case *fetch.AggregateError:
		return flatten(agg.Errs)
	case *gitproto.AggregateError:
		return flatten(agg.Errs)
	}
	return []error{err}
}

func flatten(errs []error) []error {
	var out []error
	for _, e := range errs {
		out = append(out, unwrapFailures(e)...)
	}
	return out
}

// chain is an error and its causes, outermost first; an error with several
// causes is followed by the chains of each of them.
func chain(err error) []error {
	var out []error
	for cur := err; cur != nil; cur = errors.Unwrap(cur) {
		out = append(out, cur)
		if multi, ok := cur.(interface{ Unwrap() []error }); ok {
			for _, inner := range multi.Unwrap() {
				out = append(out, chain(inner)...)
			}
			break
		}
	}
	return out
}

// summarize is ErrorReporter.Summarize.
func summarize(failures []error) string {
	var b strings.Builder
	for _, f := range failures {
		if len(failures) > 1 {
			if b.Len() > 0 {
				b.WriteString("\n")
			}
			b.WriteString("• ")
		}
		shown := ""
		for _, cause := range chain(f) {
			message := strings.TrimSpace(cause.Error())
			if message == "" || strings.Contains(shown, message) {
				continue
			}
			if shown == "" {
				b.WriteString(message)
			} else {
				b.WriteString("\n  caused by: " + message)
			}
			shown += message
		}
	}
	return b.String()
}

// networkHint is the hint for a server that could not be reached.
func networkHint() string {
	return "The package manager could not reach the server. Check your network connection. If GitHub is slow or" +
		" blocked where you are, set a GitHub proxy in " + host.AppName() + "'s settings."
}

// hintsOf is ErrorReporter.Hints: what the user can do about an error.
func hintsOf(err error) []string {
	status, isHTTP := httpStatus(err)
	switch {
	case isHTTP && (status == 404 || status == 401):
		return []string{"The repository or file does not exist, or is private. Check the package name and" +
			" version for typos, and that the repository is public."}
	case isHTTP && (status == 403 || status == 429):
		return []string{"The server refused the request, possibly because too many requests were sent." +
			" Wait a while and try again, or set a GitHub proxy in " + host.AppName() + "'s settings."}
	case isHTTP && status >= 500:
		return []string{"The server had a problem. Try again later."}
	case isHTTP:
		return []string{networkHint()}
	}
	switch e := err.(type) {
	case *url.Error, *net.OpError, *net.DNSError:
		return []string{networkHint()}
	case *install.CommandFailedError:
		return []string{"A hook command of a package failed. To install or uninstall without running hook" +
			" commands, pass --ignore-scripts (the package may then need manual setup)."}
	case *graph.ResolutionError:
		return []string{"If the reasons above are about versions that do not fit together, request other" +
			" versions, or install with --no-dependencies to choose them yourself."}
	case syscall.Errno:
		return errnoHints(e)
	}
	return nil
}

// httpStatus is the status of an HttpRequestException: 0 when there was no
// response.
func httpStatus(err error) (int, bool) {
	switch e := err.(type) {
	case *gitproto.StatusError:
		return e.StatusCode, true
	case *gitproto.RequestError:
		return e.StatusCode, true
	case *fetch.DownloadError:
		return e.StatusCode, true
	}
	return 0, false
}

func errnoHints(errno syscall.Errno) []string {
	switch {
	case errors.Is(errno, fs.ErrPermission):
		return []string{"The package manager is not allowed to access a file. Check that it is not read-only and that you" +
			" may write to the workspace."}
	case runtime.GOOS == "windows" && (errno == 32 || errno == 33):
		// ERROR_SHARING_VIOLATION, ERROR_LOCK_VIOLATION.
		return []string{"A file is in use by another program. Stop the server and other programs that use" +
			" the workspace, then try again."}
	case runtime.GOOS == "windows" && (errno == 0x70 || errno == 0x27), runtime.GOOS != "windows" && errno == 28:
		// ERROR_DISK_FULL, ERROR_HANDLE_DISK_FULL; ENOSPC.
		return []string{"The disk is full. Free some space, then try again."}
	}
	return nil
}

var (
	urlPattern      = regexp.MustCompile(`\b[A-Za-z][A-Za-z0-9+.-]*://[^\s'"<>]+`)
	userInfoPattern = regexp.MustCompile(`^([^:]+://)[^/?#@]+@`)
	queryPattern    = regexp.MustCompile(`([?&][^=&#]+)=([^&#]*)`)
)

// redact is ErrorReporter.Redact: masks credentials in the URLs of a text,
// the user info (https://user:token@host/) and the values of query
// parameters (?token=...), except the harmless git 'service' parameter.
func redact(text string) string {
	return urlPattern.ReplaceAllStringFunc(text, func(u string) string {
		u = userInfoPattern.ReplaceAllString(u, "${1}***@")
		return queryPattern.ReplaceAllStringFunc(u, func(p string) string {
			m := queryPattern.FindStringSubmatch(p)
			if m[1] == "?service" || m[1] == "&service" || m[2] == "" {
				return p
			}
			return m[1] + "=***"
		})
	})
}
