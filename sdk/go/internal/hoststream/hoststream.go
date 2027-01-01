// Package hoststream reads the files of host archive readers as streams.
package hoststream

import (
	"bytes"
	"context"
	"errors"
	"io"

	"github.com/LiteLDev/lip/sdk/go/internal/host"
)

// Open opens a file of r, through OpenStream when r has it.
func Open(ctx context.Context, r host.ArchiveReader, file string) (io.ReadCloser, error) {
	if s, ok := r.(host.StreamArchiveReader); ok {
		rc, err := s.OpenStream(ctx, file)
		if err != nil {
			return nil, err
		}
		if rc == nil {
			return nil, errors.New("the archive gave no stream for '" + file + "'")
		}
		return rc, nil
	}
	data, err := r.Open(ctx, file)
	if err != nil {
		return nil, err
	}
	return io.NopCloser(bytes.NewReader(data)), nil
}

// Stream is a stream that the SDK gives a host: it stops when ctx ends and
// maps read errors with wrap.
func Stream(ctx context.Context, rc io.ReadCloser, wrap func(error) error) io.ReadCloser {
	return &stream{ctx: ctx, rc: rc, wrap: wrap}
}

type stream struct {
	ctx  context.Context
	rc   io.ReadCloser
	wrap func(error) error
}

func (s *stream) Read(p []byte) (int, error) {
	if s.ctx != nil {
		if err := s.ctx.Err(); err != nil {
			return 0, s.wrap(err)
		}
	}
	n, err := s.rc.Read(p)
	if err != nil && err != io.EOF {
		if s.ctx != nil && s.ctx.Err() != nil {
			err = s.ctx.Err()
		}
		err = s.wrap(err)
	}
	return n, err
}

func (s *stream) Close() error { return s.rc.Close() }
