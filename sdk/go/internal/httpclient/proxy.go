package httpclient

import (
	"net/url"

	"github.com/LiteLDev/lip/sdk/go/internal/envproxy"
)

// EnvProxy returns the proxy rule of the environment variables (lip(1),
// ENVIRONMENT) for the variables that lookupEnv reads, falling back to fallback.
func EnvProxy(lookupEnv func(string) (string, bool),
	fallback func(*url.URL) (*url.URL, error)) func(*url.URL) (*url.URL, error) {
	return func(dest *url.URL) (*url.URL, error) {
		if lookupEnv == nil {
			if fallback == nil {
				return nil, nil
			}
			return fallback(dest)
		}
		return envproxy.For(dest, lookupEnv, fallback)
	}
}
