package modconfig

import (
	"context"
	"errors"
	"os"
	"sync"
	"unicode/utf8"

	lip "github.com/LiteLDev/lip/sdk/go"
	"github.com/LiteLDev/lip/sdk/go/internal/fsutil"
)

const maxFileSize = 8 << 20

// ReadResult is returned by Read: Format is "json" or "toml".
type ReadResult struct {
	Format      string  `json:"format"`
	Value       Node    `json:"value"`
	SchemaRef   *string `json:"schemaRef,omitempty"`
	SchemaError *string `json:"schemaError,omitempty"`
	Report      *Report `json:"report,omitempty"`
}

// CheckResult is returned by Check: Reason is nil when the change is accepted.
type CheckResult struct {
	Reason *string `json:"reason,omitempty"`
	Report *Report `json:"report,omitempty"`
}

var (
	loadedMu sync.Mutex
	loaded   = map[string]*compiledSchema{}
)

func remember(file string, s *compiledSchema) {
	loadedMu.Lock()
	defer loadedMu.Unlock()
	if s == nil {
		delete(loaded, file)
		return
	}
	loaded[file] = s
}

func recall(file string) *compiledSchema {
	loadedMu.Lock()
	defer loadedMu.Unlock()
	return loaded[file]
}

func checkCtx(ctx context.Context) error {
	if ctx != nil {
		if err := ctx.Err(); err != nil {
			return &lip.Error{Code: lip.CodeTaskCancelled, Message: err.Error(), Err: err}
		}
	}
	return nil
}

func readText(file string) (string, error) {
	info, err := os.Stat(file)
	if err != nil {
		return "", &lip.Error{Code: lip.CodeModcfgRead, Message: err.Error(), Err: err}
	}
	if info.Size() > maxFileSize {
		return "", &lip.Error{Code: lip.CodeModcfgRead, Message: "the file is too large"}
	}
	data, err := os.ReadFile(file)
	if err != nil {
		return "", &lip.Error{Code: lip.CodeModcfgRead, Message: err.Error(), Err: err}
	}
	if !utf8.Valid(data) {
		return "", &lip.Error{Code: lip.CodeModcfgParse, Message: "the file is not UTF-8 text"}
	}
	return string(data), nil
}

// Read reads a mod configuration file and loads its schema.
func Read(ctx context.Context, source SchemaSource, file string) (*ReadResult, error) {
	if err := checkCtx(ctx); err != nil {
		return nil, err
	}
	resolved, err := resolveFile(source.ModDirectory, file)
	if err != nil {
		return nil, &lip.Error{Code: lip.CodeModcfgPath, Message: err.Error(), Err: err}
	}
	text, err := readText(resolved)
	if err != nil {
		return nil, err
	}
	format := formatOf(file)
	value, err := parseConfig(format, []byte(text))
	if err != nil {
		return nil, &lip.Error{Code: lip.CodeModcfgParse, Message: err.Error(), Err: err}
	}
	res := &ReadResult{Format: format, Value: fromDocValue(value), Report: emptyReport()}
	if ref, _, ok := writtenReference(format, text, value); ok {
		r := ref
		res.SchemaRef = &r
	}
	schema, err := source.load(ctx, resolved, format, text, value)
	if err != nil && ctx != nil && ctx.Err() != nil {
		return nil, &lip.Error{Code: lip.CodeTaskCancelled, Message: ctx.Err().Error(), Err: ctx.Err()}
	}
	remember(resolved, schema)
	switch {
	case err != nil:
		var se *schemaErr
		msg := err.Error()
		if errors.As(err, &se) {
			msg = se.msg
		}
		res.SchemaError = &msg
	case schema != nil:
		r := schema.reference
		res.SchemaRef = &r
		res.Report = schema.evaluate(value)
	}
	return res, nil
}

// Check validates a change from before to after at JSON Pointer location.
func Check(ctx context.Context, source SchemaSource, file string, before, after Node, location string) (*CheckResult, error) {
	if err := checkCtx(ctx); err != nil {
		return nil, err
	}
	resolved, err := resolveFile(source.ModDirectory, file)
	if err != nil {
		return nil, &lip.Error{Code: lip.CodeModcfgPath, Message: err.Error(), Err: err}
	}
	next, err := nodeToDoc(after)
	if err != nil {
		return nil, &lip.Error{Code: lip.CodeModcfgValue, Message: err.Error(), Err: err}
	}
	res := &CheckResult{Report: emptyReport()}
	if formatOf(file) == formatTOML && hasNull(after) {
		reason := "TOML holds no null."
		res.Reason = &reason
		return res, nil
	}
	schema := recall(resolved)
	if schema == nil {
		return res, nil
	}
	prev, err := nodeToDoc(before)
	if err != nil {
		return nil, &lip.Error{Code: lip.CodeModcfgValue, Message: err.Error(), Err: err}
	}
	res.Report = schema.evaluate(next)
	if reason, found := res.Report.newErrorBelow(schema.evaluate(prev), location); found {
		res.Reason = &reason
	}
	return res, nil
}

func hasNull(n Node) bool {
	if n.Type == typeNull {
		return true
	}
	for _, c := range n.Children {
		if hasNull(c) {
			return true
		}
	}
	return false
}

// Save writes value to file atomically, preserving TOML comments where
// unchanged.
func Save(ctx context.Context, source SchemaSource, file string, value Node) error {
	if err := checkCtx(ctx); err != nil {
		return err
	}
	resolved, err := resolveFile(source.ModDirectory, file)
	if err != nil {
		return &lip.Error{Code: lip.CodeModcfgPath, Message: err.Error(), Err: err}
	}
	next, err := nodeToDoc(value)
	if err != nil {
		return &lip.Error{Code: lip.CodeModcfgValue, Message: err.Error(), Err: err}
	}
	text, err := readText(resolved)
	if err != nil {
		return err
	}
	format := formatOf(file)
	var out []byte
	switch format {
	case formatTOML:
		old, perr := parseConfig(format, []byte(text))
		if perr != nil {
			return &lip.Error{Code: lip.CodeModcfgParse, Message: perr.Error(), Err: perr}
		}
		if hasNull(value) {
			return &lip.Error{Code: lip.CodeModcfgValue, Message: "TOML holds no null"}
		}
		rendered, rerr := renderTOML(text, old, next)
		if rerr != nil {
			return &lip.Error{Code: lip.CodeModcfgValue, Message: rerr.Error(), Err: rerr}
		}
		out = []byte(rendered)
	default:
		if _, perr := parseConfig(format, []byte(text)); perr != nil {
			return &lip.Error{Code: lip.CodeModcfgParse, Message: perr.Error(), Err: perr}
		}
		out, err = marshalConfig(format, next)
		if err != nil {
			return &lip.Error{Code: lip.CodeModcfgValue, Message: err.Error(), Err: err}
		}
	}
	if err := fsutil.WriteFileAtomic(resolved, out, 0o644); err != nil {
		return &lip.Error{Code: lip.CodeModcfgWrite, Message: err.Error(), Err: err}
	}
	return nil
}
