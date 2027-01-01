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

	"github.com/LiteLDev/lip/sdk/go/internal/archive"
	"github.com/LiteLDev/lip/sdk/go/internal/compat"
	"github.com/LiteLDev/lip/sdk/go/internal/doc"
	"github.com/LiteLDev/lip/sdk/go/internal/fetch"
	"github.com/LiteLDev/lip/sdk/go/internal/gitproto"
	"github.com/LiteLDev/lip/sdk/go/internal/graph"
	"github.com/LiteLDev/lip/sdk/go/internal/install"
	"github.com/LiteLDev/lip/sdk/go/internal/liperr"
	"github.com/LiteLDev/lip/sdk/go/internal/pkgfile"
	"github.com/LiteLDev/lip/sdk/go/internal/ref"
	"github.com/LiteLDev/lip/sdk/go/internal/semver"
	"github.com/LiteLDev/lip/sdk/go/internal/txn"
)

var (
	errAlreadyExplicitlyInstalled = errors.New("engine: package already explicitly installed")
	errNoPackageFound             = errors.New("engine: no package found for a package argument")
)

// hostErr marks an error returned directly by a host interface so toLipError
// preserves the host's error untouched (protocol/lip-sdk.3.scd, "Errors").
type hostErr struct{ err error }

func (e *hostErr) Error() string { return e.err.Error() }
func (e *hostErr) Unwrap() error { return e.err }

// toLipError wraps non-host internal errors in *liperr.Error with the stable code.
func toLipError(err error) error {
	if err == nil {
		return nil
	}
	var he *hostErr
	if errors.As(err, &he) {
		return he.err
	}
	var ihe *install.HostError
	if errors.As(err, &ihe) {
		return ihe.Err
	}
	var le *liperr.Error
	if errors.As(err, &le) && le == err {
		return err
	}
	return &liperr.Error{
		Code:    codeOf(err),
		Message: err.Error(),
		Err:     err,
	}
}

func codeOf(err error) string {
	if err == nil {
		return ""
	}
	if errors.Is(err, context.Canceled) || errors.Is(err, context.DeadlineExceeded) {
		return liperr.CodeTaskCancelled
	}
	weak := ""
	for _, c := range chain(err) {
		code := codeOfOne(c)
		switch {
		case code == "":
		case code != liperr.CodeDownloadFailed:
			return code
		case weak == "":
			weak = code
		}
	}
	if weak != "" {
		return weak
	}
	return liperr.CodeOperationFailed
}

func codeOfOne(err error) string {
	switch e := err.(type) {
	case *liperr.Error:
		return e.Code
	case *engineError:
		switch {
		case e.compatKind == errClientVariantNotInPackageToml:
			return liperr.CodeClientVariantInTOML
		case e.compatKind == errClientVariantNotInToothJSON:
			return liperr.CodeClientVariantInTooth
		case e.compatKind == errClientBuildInRoleVariant:
			return liperr.CodeClientBuildInRole
		case e.Code != "":
			return e.Code
		case e.kind == errAlreadyExplicitlyInstalled:
			return liperr.CodeAlreadyInstalled
		case e.kind == errNoPackageFound:
			return liperr.CodeUnresolved
		}
		return ""
	case *install.Error:
		return e.Code
	case *install.CommandFailedError:
		return liperr.CodeHookFailed
	case *txn.BusyError:
		return liperr.CodeWorkspaceLocked
	case *pkgfile.LockFormatError:
		return liperr.CodeInvalidState
	case *pkgfile.FormatError, *compat.FormatError, *archive.NotPackageError,
		*archive.DamagedError:
		return liperr.CodeInvalidPackage
	case *graph.ResolutionError:
		if errors.Is(e, graph.ErrBuildClash) {
			return liperr.CodeRoleBuildClash
		}
		return liperr.CodeUnresolved
	case *ref.Error, *ref.ModulePathError, *ref.GitRefError, *gitproto.ArgumentError, *semver.RangeError,
		*semver.FormatError:
		return liperr.CodeInvalidArgument
	case *doc.TOMLError:
		return liperr.CodeTOMLParse
	case *doc.JSONError, *doc.JSONFileError:
		return liperr.CodeJSONParse
	case *fetch.DownloadError, *fetch.UnavailableError, *archive.UnavailableError, *gitproto.StatusError,
		*gitproto.RequestError, *gitproto.ServerError, *gitproto.UnsupportedServerError,
		*gitproto.ProtocolError, *gitproto.RefNotFoundError, *url.Error, *net.OpError, *net.DNSError:
		return liperr.CodeDownloadFailed
	}
	if err == graph.ErrBuildClash {
		return liperr.CodeRoleBuildClash
	}
	word, _, _ := strings.Cut(err.Error(), ": ")
	if codes[word] {
		return word
	}
	return ""
}

var codes = map[string]bool{}

func init() {
	for _, c := range []string{
		liperr.CodeTaskCancelled, liperr.CodeNotFound, liperr.CodeVersionNotFound, liperr.CodeFetchLLDB,
		liperr.CodeGameVersionUnsupported, liperr.CodeLLNoCompatibleVersion, liperr.CodeLLVersionUnsupported,
		liperr.CodeLocalNotFound, liperr.CodeLocalNotAPackage, liperr.CodeNotAModpack, liperr.CodeInvalidGithubProxy,
		liperr.CodeWorkspaceLocked, liperr.CodeInterrupted, liperr.CodeInvalidArgument, liperr.CodeInvalidPackage,
		liperr.CodeInvalidState, liperr.CodeTOMLParse, liperr.CodeJSONParse, liperr.CodeAlreadyInstalled,
		liperr.CodeNotInstalled, liperr.CodeUnresolved, liperr.CodeClientVariantInTOML, liperr.CodeClientVariantInTooth,
		liperr.CodeClientBuildInRole, liperr.CodeRoleBuildClash, liperr.CodeDownloadFailed, liperr.CodeFileConflict,
		liperr.CodeHookFailed, liperr.CodeUnsupportedAsset, liperr.CodeOperationFailed,
	} {
		codes[c] = true
	}
}

type engineError struct {
	Msg        string
	Err        error
	Code       string
	kind       error
	compatKind error
}

func (e *engineError) Error() string { return e.Msg }
func (e *engineError) Unwrap() error { return e.Err }
func (e *engineError) Is(target error) bool {
	return e.kind != nil && target == e.kind || e.compatKind != nil && target == e.compatKind
}

func formatError(err error) string {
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

func networkHint() string {
	return "The package manager could not reach the server. Check your network connection. If GitHub is slow or" +
		" blocked where you are, set a GitHub proxy in lip's settings."
}

func hintsOf(err error) []string {
	status, isHTTP := httpStatus(err)
	switch {
	case isHTTP && (status == 404 || status == 401):
		return []string{"The repository or file does not exist, or is private. Check the package name and" +
			" version for typos, and that the repository is public."}
	case isHTTP && (status == 403 || status == 429):
		return []string{"The server refused the request, possibly because too many requests were sent." +
			" Wait a while and try again, or set a GitHub proxy in lip's settings."}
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
		return []string{"A file is in use by another program. Stop the server and other programs that use" +
			" the workspace, then try again."}
	case runtime.GOOS == "windows" && (errno == 0x70 || errno == 0x27), runtime.GOOS != "windows" && errno == 28:
		return []string{"The disk is full. Free some space, then try again."}
	}
	return nil
}

var (
	urlPattern      = regexp.MustCompile(`\b[A-Za-z][A-Za-z0-9+.-]*://[^\s'"<>]+`)
	userInfoPattern = regexp.MustCompile(`^([^:]+://)[^/?#@]+@`)
	queryPattern    = regexp.MustCompile(`([?&][^=&#]+)=([^&#]*)`)
)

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
