package archive

import (
	"bytes"
	"errors"
	"io"
	"os"
	"sync"
)

// Limits of a Storage. Variables for tests.
var (
	// LargeArchive is the size above which a ZIP archive is read from its
	// file instead of being held in memory.
	LargeArchive int64 = 8 << 20
	// MemoryBudget is how much extracted data one Storage holds in memory
	// before it spills to temporary files.
	MemoryBudget int64 = 16 << 20
	// maxInMemory is the largest extracted file kept in memory.
	maxInMemory int64 = 4 << 20
	// maxHeldFiles bounds the archive files one Storage holds open.
	maxHeldFiles = 64
)

// Storage holds the files that the archives of one operation read from,
// until Close. A nil Storage keeps everything in memory.
type Storage struct {
	temp func() (*os.File, error)

	mu     sync.Mutex
	used   int64
	files  []*os.File
	spill  *os.File
	end    int64
	closed bool
}

// NewStorage returns a Storage whose temporary files temp creates; they
// must vanish when closed. Without temp it is nil.
func NewStorage(temp func() (*os.File, error)) *Storage {
	if temp == nil {
		return nil
	}
	return &Storage{temp: temp}
}

// Close releases every file held.
func (s *Storage) Close() {
	if s == nil {
		return
	}
	s.mu.Lock()
	defer s.mu.Unlock()
	s.closed = true
	for _, f := range s.files {
		f.Close()
	}
	s.files = nil
	if s.spill != nil {
		s.spill.Close()
		s.spill = nil
	}
}

func (s *Storage) canHold() bool {
	if s == nil {
		return false
	}
	s.mu.Lock()
	defer s.mu.Unlock()
	return !s.closed && len(s.files) < maxHeldFiles
}

func (s *Storage) hold(f *os.File) bool {
	s.mu.Lock()
	defer s.mu.Unlock()
	if s.closed {
		return false
	}
	s.files = append(s.files, f)
	return true
}

func (s *Storage) take(n int64) bool {
	s.mu.Lock()
	defer s.mu.Unlock()
	if s.closed || s.used+n > MemoryBudget {
		return false
	}
	s.used += n
	return true
}

func (s *Storage) give(n int64) {
	s.mu.Lock()
	s.used -= n
	s.mu.Unlock()
}

func (s *Storage) append(b []byte) (*os.File, int64, error) {
	s.mu.Lock()
	defer s.mu.Unlock()
	if s.closed {
		return nil, 0, os.ErrClosed
	}
	if s.spill == nil {
		f, err := s.temp()
		if err != nil {
			return nil, 0, err
		}
		s.spill = f
	}
	off := s.end
	if _, err := s.spill.WriteAt(b, off); err != nil {
		return nil, 0, err
	}
	s.end += int64(len(b))
	return s.spill, off, nil
}

// blob is extracted data, in memory or spilled.
type blob struct {
	mem    []byte
	file   *os.File
	view   io.ReaderAt
	chunks []chunk
	size   int64
}

type chunk struct{ at, off, n int64 } // at: offset in the blob; off: in file

func (b *blob) reader() io.ReadCloser {
	if b.view != nil {
		return io.NopCloser(io.NewSectionReader(b.view, 0, b.size))
	}
	if b.file == nil {
		return io.NopCloser(bytes.NewReader(b.mem))
	}
	return io.NopCloser(io.NewSectionReader(b, 0, b.size))
}

func (b *blob) ReadAt(p []byte, off int64) (int, error) {
	if b.file == nil {
		return bytes.NewReader(b.mem).ReadAt(p, off)
	}
	lo, hi := 0, len(b.chunks)
	for lo < hi {
		mid := (lo + hi) / 2
		if b.chunks[mid].at+b.chunks[mid].n <= off {
			lo = mid + 1
		} else {
			hi = mid
		}
	}
	total := 0
	for ; lo < len(b.chunks) && len(p) > 0; lo++ {
		c := b.chunks[lo]
		skip := off - c.at
		n := min(int64(len(p)), c.n-skip)
		got, err := b.file.ReadAt(p[:n], c.off+skip)
		total += got
		if int64(got) < n {
			if err == nil || err == io.EOF {
				err = io.ErrUnexpectedEOF
			}
			return total, err
		}
		p, off = p[n:], off+n
	}
	if len(p) > 0 {
		return total, io.EOF
	}
	return total, nil
}

const spillChunk = 1 << 20

// store reads all of r, keeping it in memory within the budget and in a
// temporary file beyond it. hint is the expected size, or -1.
func (s *Storage) store(r io.Reader, hint int64) (*blob, error) {
	if s == nil {
		b, err := io.ReadAll(r)
		return &blob{mem: b, size: int64(len(b))}, err
	}
	b := &blob{}
	var mem bytes.Buffer
	if hint >= 0 && hint <= maxInMemory && s.take(hint) {
		mem.Grow(int(hint) + bytes.MinRead)
		_, err := mem.ReadFrom(io.LimitReader(r, hint+1))
		if err != nil {
			s.give(hint)
			return nil, err
		}
		if int64(mem.Len()) <= hint {
			s.give(hint - int64(mem.Len()))
			b.mem, b.size = mem.Bytes(), int64(mem.Len())
			return b, nil
		}
		s.give(hint)
		r = io.MultiReader(bytes.NewReader(mem.Bytes()), r)
		mem = bytes.Buffer{}
		hint = -1
	}
	var held int64
	buf := make([]byte, 128<<10)
	var pending []byte
	spilling := false
	flush := func() error {
		if len(pending) == 0 {
			return nil
		}
		f, off, err := s.append(pending)
		if err != nil {
			return &FileError{Message: "Could not write extracted data to a temporary file in the package cache.", Err: err}
		}
		b.file = f
		n := int64(len(pending))
		if k := len(b.chunks); k > 0 && b.chunks[k-1].off+b.chunks[k-1].n == off {
			b.chunks[k-1].n += n
		} else {
			b.chunks = append(b.chunks, chunk{at: b.size, off: off, n: n})
		}
		b.size += n
		pending = pending[:0]
		return nil
	}
	if hint > maxInMemory {
		spilling = true
	}
	for {
		n, err := r.Read(buf)
		if n > 0 {
			if !spilling && (held+int64(n) > maxInMemory || !s.take(int64(n))) {
				spilling = true
				pending = append(pending, mem.Bytes()...)
				mem = bytes.Buffer{}
				s.give(held)
				held = 0
			}
			if spilling {
				if pending == nil {
					pending = make([]byte, 0, spillChunk+len(buf))
				}
				pending = append(pending, buf[:n]...)
				if len(pending) >= spillChunk {
					if ferr := flush(); ferr != nil {
						return nil, ferr
					}
				}
			} else {
				held += int64(n)
				mem.Write(buf[:n])
			}
		}
		if err == io.EOF {
			break
		}
		if err != nil {
			s.give(held)
			return nil, err
		}
	}
	if spilling {
		if err := flush(); err != nil {
			return nil, err
		}
		return b, nil
	}
	b.mem, b.size = mem.Bytes(), int64(mem.Len())
	return b, nil
}

// CachedZip is a download of the package cache, validated.
type CachedZip struct {
	mem  []byte
	file *os.File
	size int64
	st   *Storage
}

// ReadCachedZip validates the download at path. A large one stays in its
// file when st can hold it; keep is false when the file is about to be
// moved, in which case nothing is kept and Reopen must follow.
func (s *Storage) ReadCachedZip(path, subject string, keep bool) (*CachedZip, error) {
	f, err := openShared(path)
	if err != nil {
		return nil, err
	}
	info, err := f.Stat()
	if err != nil {
		f.Close()
		return nil, err
	}
	size := info.Size()
	if size > LargeArchive && s.canHold() {
		if err := ValidateZipReader(f, size, subject); err != nil {
			f.Close()
			return nil, err
		}
		if !keep {
			f.Close()
			return &CachedZip{size: size, st: s}, nil
		}
		if s.hold(f) {
			return &CachedZip{file: f, size: size, st: s}, nil
		}
	}
	defer f.Close()
	b := make([]byte, size)
	if _, err := io.ReadFull(io.NewSectionReader(f, 0, size), b); err != nil {
		return nil, err
	}
	if err := ValidateZipReader(bytes.NewReader(b), size, subject); err != nil {
		return nil, err
	}
	return &CachedZip{mem: b, size: size, st: s}, nil
}

// Source opens the validated download, which is now at path.
func (z *CachedZip) Source(path, description string) (*ZipSource, error) {
	if z.file == nil && z.mem == nil {
		again, err := z.st.ReadCachedZip(path, capitalize(description), true)
		if err != nil {
			return nil, err
		}
		z = again
	}
	var src *ZipSource
	var err error
	if z.file != nil {
		src, err = newZipSource(heldOpener(z.file, z.size), description, true, "")
	} else {
		src, err = newZipSource(bytesOpener(z.mem), description, true, "")
	}
	if err != nil {
		return nil, err
	}
	src.storage, src.fixed = z.st, true
	return src, nil
}

func heldOpener(r io.ReaderAt, size int64) zipOpener {
	return func() (io.ReaderAt, int64, zipStamp, io.Closer, error) {
		return r, size, zipStamp{}, io.NopCloser(nil), nil
	}
}

// OpenLocalZip is OpenLocalZip, copying a large file to a temporary file
// of s instead of memory.
func (s *Storage) OpenLocalZip(path string) (*ZipSource, error) {
	if s.canHold() {
		if info, err := os.Stat(path); err == nil && info.Mode().IsRegular() && info.Size() > LargeArchive {
			if f, size, ok := s.snapshot(path); ok {
				z, err := newZipSource(heldOpener(f, size), "the local file "+path, false, "The local file "+path)
				if err != nil {
					return nil, err
				}
				z.storage, z.fixed = s, true
				return z, nil
			}
		}
	}
	z, err := OpenLocalZip(path)
	if err != nil {
		return nil, err
	}
	z.storage, z.fixed = s, true
	return z, nil
}

// snapshot copies a file; when that fails, the caller reads it the usual
// way, which reports why.
func (s *Storage) snapshot(path string) (*os.File, int64, bool) {
	in, err := os.Open(path)
	if err != nil {
		return nil, 0, false
	}
	defer in.Close()
	out, err := s.temp()
	if err != nil {
		return nil, 0, false
	}
	n, err := io.CopyBuffer(out, in, make([]byte, 256<<10))
	if err != nil || !s.hold(out) {
		out.Close()
		return nil, 0, false
	}
	return out, n, true
}

// OpenEmbeddedZip is OpenEmbeddedZip, reading a stored entry in place and
// spilling a large extracted one to a temporary file of s.
func (s *Storage) OpenEmbeddedZip(pkg Source, src string) (*ZipSource, error) {
	desc, subject := "'"+src+"' in the archive of the package", "The file '"+src+"' in the archive of the package"
	wrap := func(z *ZipSource, err error) (*ZipSource, error) {
		if err != nil {
			var unavailable *UnavailableError
			if errors.As(err, &unavailable) {
				return nil, err
			}
			return nil, &UnavailableError{Message: err.Error(), Err: err}
		}
		z.storage, z.fixed = s, true
		return z, nil
	}
	inner := pkg
	if d, ok := inner.(*DeferredSource); ok {
		if l, err := d.Load(); err == nil {
			inner = l
		}
	}
	if outer, ok := inner.(*ZipSource); ok {
		if s == nil {
			s = outer.storage
		}
		if w, size, ok := outer.window(src); ok {
			return wrap(newZipSource(heldOpener(w, size), desc, false, subject))
		}
	}
	if s == nil {
		return wrap(OpenEmbeddedZip(pkg, src))
	}
	rc, err := pkg.Open(src)
	if err != nil {
		return nil, &UnavailableError{
			Message: "The archive of the package has no file '" + src + "', which an asset names as its src.",
			Err:     err,
		}
	}
	defer rc.Close()
	hint, ok := pkg.Size(src)
	if !ok {
		hint = -1
	}
	b, err := s.store(rc, hint)
	if err != nil {
		return nil, &UnavailableError{Message: "Could not read '" + src + "' from the archive of the package.", Err: err}
	}
	return wrap(newZipSource(heldOpener(b, b.size), desc, false, subject))
}

// window is the content of a stored entry of a fixed archive in place.
func (s *ZipSource) window(key string) (io.ReaderAt, int64, bool) {
	if !s.fixed {
		return nil, 0, false
	}
	s.mu.Lock()
	e, ok := s.entries[key]
	s.mu.Unlock()
	if !ok || e.method != zipStored || e.offsetErr != nil {
		return nil, 0, false
	}
	r, size, _, c, err := s.open()
	if err != nil {
		return nil, 0, false
	}
	c.Close()
	if e.compressedSize > uint64(size) || uint64(e.offset) > uint64(size)-e.compressedSize {
		return nil, 0, false
	}
	return io.NewSectionReader(r, e.offset, int64(e.compressedSize)), int64(e.compressedSize), true
}
