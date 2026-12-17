package modconfig

import (
	"context"
	"errors"
	"fmt"
	"io"
	"net/http"
	"net/url"
	"os"
	"path/filepath"
	"runtime"
	"strings"
	"unicode/utf8"

	"github.com/LiteLDev/lip/sdk/go/host"
	"github.com/LiteLDev/lip/sdk/go/internal/doc"
	"github.com/LiteLDev/lip/sdk/go/internal/fetch"
	"github.com/LiteLDev/lip/sdk/go/internal/fsutil"
	"github.com/LiteLDev/lip/sdk/go/internal/hostenv"
	"github.com/LiteLDev/lip/sdk/go/internal/httpclient"
	"github.com/santhosh-tekuri/jsonschema/v6"
)

const maxSchemaSize = 8 << 20

type schemaErr struct{ msg string }

func (e *schemaErr) Error() string { return e.msg }

func writtenReference(format, text string, value any) (ref string, fromMember, ok bool) {
	if format == formatTOML {
		if ref, ok := directive(text); ok {
			return ref, false, true
		}
	}
	if o, isObject := value.(*doc.Object); isObject {
		if m, has := o.Get("$schema"); has {
			if s, isString := m.(string); isString {
				return s, true, true
			}
		}
	}
	return "", false, false
}

func directive(text string) (string, bool) {
	text = strings.TrimPrefix(text, "\ufeff")
	for _, raw := range strings.Split(text, "\n") {
		line := strings.Trim(strings.TrimRight(raw, "\r"), " \t")
		if line == "" {
			continue
		}
		if !strings.HasPrefix(line, "#") {
			return "", false
		}
		if rest, found := strings.CutPrefix(line, "#:schema"); found {
			if rest == "" || rest[0] == ' ' || rest[0] == '\t' {
				if ref := strings.Trim(rest, " \t"); ref != "" {
					return ref, true
				}
				return "", false
			}
		}
	}
	return "", false
}

func defaultReference(fileName string) string {
	return strings.TrimSuffix(fileName, filepath.Ext(fileName)) + ".schema.json"
}

// SchemaSource identifies a mod directory and host interfaces for loading and
// caching schemas.
type SchemaSource struct {
	ModDirectory string    `json:"modDirectory"`
	Host         host.Host `json:"-"`
}

type compiledSchema struct {
	reference string
	schema    *jsonschema.Schema
}

func (s SchemaSource) load(ctx context.Context, file, format, text string, value any) (*compiledSchema, error) {
	ref, _, ok := writtenReference(format, text, value)
	if !ok {
		name := defaultReference(filepath.Base(file))
		if info, err := os.Stat(filepath.Join(filepath.Dir(file), name)); err != nil || !info.Mode().IsRegular() {
			return nil, nil
		}
		ref = name
	}
	loc, err := resolveSchemaRef(file, ref)
	if err != nil {
		return nil, err
	}
	base, err := filepath.EvalSymlinks(s.ModDirectory)
	if err != nil {
		return nil, &schemaErr{"Cannot read the mod directory: " + err.Error()}
	}
	loader := &schemaLoader{
		ctx:      ctx,
		base:     base,
		client:   httpclient.ForEnv(s.Host.Environment),
		cacheDir: hostenv.CacheDir(s.Host.Environment),
	}
	c := jsonschema.NewCompiler()
	c.DefaultDraft(jsonschema.Draft2020)
	c.UseLoader(jsonschema.SchemeURLLoader{"file": loader, "https": loader})
	compiled, err := c.Compile(loc)
	if err != nil {
		if ctx != nil && ctx.Err() != nil {
			return nil, ctx.Err()
		}
		var se *schemaErr
		if errors.As(err, &se) {
			return nil, se
		}
		return nil, &schemaErr{fmt.Sprintf("%s is not a JSON Schema: %v", ref, err)}
	}
	return &compiledSchema{reference: ref, schema: compiled}, nil
}

func resolveSchemaRef(file, ref string) (string, error) {
	if strings.HasPrefix(ref, "https://") {
		u, err := url.Parse(ref)
		if err != nil || u.Host == "" {
			return "", &schemaErr{ref + " is not a URL."}
		}
		return ref, nil
	}
	if strings.HasPrefix(ref, "/") || strings.HasPrefix(ref, `\`) || strings.Contains(ref, ":") {
		return "", &schemaErr{ref + " is neither an https URL nor a file of the mod."}
	}
	rel, err := url.Parse(strings.ReplaceAll(ref, `\`, "/"))
	if err != nil {
		return "", &schemaErr{ref + " is not a relative reference."}
	}
	return fileURL(filepath.Dir(file)).ResolveReference(rel).String(), nil
}

func fileURL(dir string) *url.URL {
	p := filepath.ToSlash(dir)
	if !strings.HasPrefix(p, "/") {
		p = "/" + p
	}
	return &url.URL{Scheme: "file", Path: strings.TrimSuffix(p, "/") + "/"}
}

type schemaLoader struct {
	ctx      context.Context
	base     string
	client   *http.Client
	cacheDir string
}

func (l *schemaLoader) Load(loc string) (any, error) {
	if l.ctx != nil && l.ctx.Err() != nil {
		return nil, l.ctx.Err()
	}
	u, err := url.Parse(loc)
	if err != nil {
		return nil, &schemaErr{loc + " is not a URL."}
	}
	var body []byte
	switch u.Scheme {
	case "file":
		body, err = l.file(u)
	case "https":
		body, err = l.https(loc)
	default:
		err = &schemaErr{loc + " is neither an https URL nor a file of the mod."}
	}
	if err != nil {
		return nil, err
	}
	if !utf8.Valid(body) {
		return nil, &schemaErr{loc + " is not UTF-8 text."}
	}
	body = []byte(strings.TrimPrefix(string(body), "\ufeff"))
	v, err := jsonschema.UnmarshalJSON(strings.NewReader(string(body)))
	if err != nil {
		return nil, &schemaErr{fmt.Sprintf("%s is not a JSON Schema: %v", loc, err)}
	}
	return v, nil
}

func (l *schemaLoader) file(u *url.URL) ([]byte, error) {
	p := u.Path
	if runtime.GOOS == "windows" && len(p) > 2 && p[0] == '/' && p[2] == ':' {
		p = p[1:]
	}
	path := filepath.FromSlash(p)
	real, err := filepath.EvalSymlinks(path)
	if err != nil {
		return nil, &schemaErr{"There is no file " + path + "."}
	}
	if !within(l.base, real) {
		return nil, &schemaErr{path + " is not in the directory of the mod."}
	}
	info, err := os.Stat(real)
	if err != nil || !info.Mode().IsRegular() {
		return nil, &schemaErr{"There is no file " + path + "."}
	}
	data, err := os.ReadFile(real)
	if err != nil {
		return nil, &schemaErr{"Cannot read " + path + ": " + err.Error()}
	}
	return data, nil
}

func (l *schemaLoader) https(loc string) ([]byte, error) {
	cached := ""
	if l.cacheDir != "" {
		key, _, _ := strings.Cut(loc, "#")
		cached = filepath.Join(l.cacheDir, fetch.HTTPKey(key))
	}
	body, err := l.fetchHTTPS(loc)
	if err == nil {
		if cached != "" {
			_ = fsutil.WriteFileAtomic(cached, body, 0o644)
		}
		return body, nil
	}
	if l.ctx != nil && l.ctx.Err() != nil {
		return nil, l.ctx.Err()
	}
	if cached != "" {
		if data, readErr := os.ReadFile(cached); readErr == nil {
			return data, nil
		}
	}
	return nil, &schemaErr{fmt.Sprintf("Cannot get %s: %v", loc, err)}
}

func (l *schemaLoader) fetchHTTPS(rawURL string) ([]byte, error) {
	if !strings.HasPrefix(rawURL, "https://") {
		return nil, errors.New("not an https URL")
	}
	ctx := l.ctx
	if ctx == nil {
		ctx = context.Background()
	}
	req, err := http.NewRequestWithContext(ctx, http.MethodGet, rawURL, nil)
	if err != nil {
		return nil, err
	}
	resp, err := l.client.Do(req)
	if err != nil {
		return nil, err
	}
	defer resp.Body.Close()
	if resp.StatusCode < 200 || resp.StatusCode > 299 {
		return nil, fmt.Errorf("HTTP %d", resp.StatusCode)
	}
	data, err := io.ReadAll(io.LimitReader(resp.Body, maxSchemaSize+1))
	if err != nil {
		return nil, err
	}
	if len(data) > maxSchemaSize {
		return nil, errors.New("the schema is too large")
	}
	return data, nil
}
