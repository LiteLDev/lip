package engine

import (
	"context"
	"errors"
	"net/url"
	"slices"
	"strings"

	"github.com/LiteLDev/lip/sdk/go/internal/gitproto"
	"github.com/LiteLDev/lip/sdk/go/internal/liperr"
)

// ListRefs returns the refs of the git repository at u that start with one of
// prefixes, with the commit that each names (protocol/lip-sdk.3.scd, "Lip").
func (e *Engine) ListRefs(ctx context.Context, u *url.URL, prefixes []string) (map[string]string, error) {
	if ctx == nil {
		ctx = context.Background()
	}
	if u == nil || u.String() == "" {
		return nil, &liperr.Error{Code: liperr.CodeInvalidArgument, Message: "git remote URL is required"}
	}
	if err := ctx.Err(); err != nil {
		return nil, refsError(ctx, err)
	}
	refs, err := e.git.ListRefs(ctx, u.String(), prefixes)
	if err != nil {
		return nil, refsError(ctx, err)
	}
	out := make(map[string]string, len(refs))
	for _, r := range refs {
		if !slices.ContainsFunc(prefixes, func(p string) bool { return strings.HasPrefix(r.Name, p) }) {
			continue
		}
		oid := r.Peeled
		if oid == "" {
			oid = r.ObjectID
		}
		out[r.Name] = oid
	}
	return out, nil
}

func refsError(ctx context.Context, err error) error {
	code := liperr.CodeDownloadFailed
	var argument *gitproto.ArgumentError
	var proxy *gitproto.InvalidProxyError
	switch {
	case ctx.Err() != nil:
		code, err = liperr.CodeTaskCancelled, ctx.Err()
	case errors.Is(err, context.Canceled) || errors.Is(err, context.DeadlineExceeded):
		code = liperr.CodeTaskCancelled
	case errors.As(err, &argument):
		code = liperr.CodeInvalidArgument
	case errors.As(err, &proxy):
		code = liperr.CodeInvalidGithubProxy
	}
	return &liperr.Error{Code: code, Message: err.Error(), Err: err}
}
