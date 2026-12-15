package catalog

import (
	"context"
	"encoding/json"
	"errors"
	"fmt"
	"time"
)

// Single files of levimc.org that a launcher reads besides the catalogue's
// index and the files of its mods: LeviLamina's file of the catalogue (the
// loader list) and the lists of versions of the client. Each is read with
// the client's HTTP client, and a Source keeps each as it keeps the
// catalogue (protocol/lip-catalog.md, "Files"): fresh for MaxAge, then asked
// for again with its validators, a 304 keeping it, and the cached copy used,
// however old, when it cannot be read again.

// fetchDocument fetches url (conditionally with prev), within
// RequestTimeout: notModified reports a 304, and body is nil then. A
// failure is ErrIndexUnavailable, ErrPackageNotFound for a 404, or the
// context's error.
func (c *Client) fetchDocument(ctx context.Context, url string, prev Validator) (body json.RawMessage, notModified bool, v Validator, err error) {
	ctx2, cancel := context.WithTimeout(ctx, requestTimeout)
	defer cancel()
	notModified, v, err = c.getJSONIfChanged(ctx2, url, prev, &body)
	switch {
	case err == nil:
		return body, notModified, v, nil
	case errors.Is(err, ErrPackageNotFound):
		return nil, false, Validator{}, err
	case ctx.Err() != nil:
		return nil, false, Validator{}, ctx.Err()
	}
	return nil, false, Validator{}, fmt.Errorf("%w: %v", ErrIndexUnavailable, err)
}

// FetchLoaderDB reads the loader list (protocol/lip-catalog.md,
// "Compatibility of the client"): LeviLamina's file of the catalogue
// (LeviLaminaID, which index.json does not list) through
// LoaderDBFromDetail. It fails as FetchDetail does; a launcher reports that
// the loader list cannot be read (BlockLoaderDBUnavailable, a nil
// PlanInput.DB) then.
func (c *Client) FetchLoaderDB(ctx context.Context) (LoaderDB, error) {
	d, err := c.FetchDetail(ctx, LeviLaminaID)
	if err != nil {
		return nil, err
	}
	return LoaderDBFromDetail(d), nil
}

// document is the file at url: from the cache while it is fresh (MaxAge),
// otherwise fetched again, conditionally with the cached copy's validator,
// and kept in the cache. When it cannot be fetched and the cache has a
// copy, that copy is returned, however old, with stale set and the error.
func (s *Source) document(ctx context.Context, url string, refresh bool) (body json.RawMessage, stale bool, err error) {
	client := s.Client
	if client == nil {
		client = NewClient()
	}
	var cached *cachedDocument
	if s.Cache != nil {
		if doc, e := s.Cache.load(); e == nil && doc.Documents[url] != nil {
			cached = doc.Documents[url]
			at, maxAge := cached.FetchedAt, s.maxAge()
			if !refresh && maxAge > 0 && s.now().Sub(at) < maxAge && at.Before(s.now().Add(time.Minute)) {
				return cached.Body, false, nil
			}
		}
	}
	prev := Validator{}
	if cached != nil {
		prev = cached.Validator
	}
	fetched, notModified, v, ferr := client.fetchDocument(ctx, url, prev)
	if ferr != nil {
		if ctx.Err() == nil && cached != nil {
			return cached.Body, true, ferr
		}
		return nil, false, ferr
	}
	if notModified {
		fetched = cached.Body
	}
	if s.Cache != nil {
		_ = s.Cache.saveDocument(url, &cachedDocument{FetchedAt: s.now(), Validator: v, Body: fetched})
	}
	return fetched, false, nil
}

// LoaderDB is the loader list (Client.FetchLoaderDB), LeviLamina's file
// read as Load reads the catalogue: from the cache while fresh, else asked
// for again; with stale set (and the error) when only the cached copy could
// be read. An error without a list means the loader list cannot be read.
func (s *Source) LoaderDB(ctx context.Context, refresh bool) (db LoaderDB, stale bool, err error) {
	client := s.Client
	if client == nil {
		client = NewClient()
	}
	body, stale, err := s.document(ctx, DetailURL(client.base(), LeviLaminaID), refresh)
	if body == nil {
		return nil, false, err
	}
	var d Detail
	if jerr := json.Unmarshal(body, &d); jerr != nil {
		return nil, false, fmt.Errorf("%w: %v", ErrIndexUnavailable, jerr)
	}
	return LoaderDBFromDetail(&d), stale, err
}
