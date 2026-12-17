package modconfig

import (
	"fmt"

	"github.com/LiteLDev/lip/sdk/go/internal/doc"
)

func parseConfig(format string, data []byte) (any, error) {
	switch format {
	case formatJSON:
		v, err := doc.ParseJSON(stripJSONExtensions(data), "the file")
		if err != nil {
			return nil, fmt.Errorf("The file is not valid JSON: %w", err)
		}
		return v, nil
	case formatTOML:
		return doc.ParseTOML(data)
	}
	return nil, fmt.Errorf("unknown format %q", format)
}

func marshalConfig(format string, v any) ([]byte, error) {
	switch format {
	case formatJSON:
		return doc.MarshalJSONFile(v), nil
	case formatTOML:
		return doc.MarshalTOML(v)
	}
	return nil, fmt.Errorf("unknown format %q", format)
}
