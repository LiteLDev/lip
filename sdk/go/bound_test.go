package lip_test

import (
	"context"
	"net/http"
	"testing"

	lip "github.com/LiteLDev/lip/sdk/go"
)

// mustNew creates a Lip of h, which has a valid environment and profile unless
// the test says otherwise.
func mustNew(t *testing.T, h lip.Host) *lip.Lip {
	t.Helper()
	l, err := lip.New(h)
	if err != nil {
		t.Fatal(err)
	}
	return l
}

// offline is an environment that sends no request.
func offline(t *testing.T) lip.Environment {
	return lip.Environment{CacheDir: t.TempDir(), Transport: http.NewFileTransport(http.Dir(t.TempDir()))}
}

// boundLip carries out the operations of a Lip on one workspace.
type boundLip struct {
	*lip.Lip
	root string
}

func (b *boundLip) Plan(ctx context.Context, requests []string, update bool) ([]lip.PlannedPackage, error) {
	return b.Lip.Plan(ctx, b.root, requests, update)
}

func (b *boundLip) Install(ctx context.Context, requests []string, options lip.OperationOptions) error {
	return b.Lip.Install(ctx, b.root, requests, options)
}

func (b *boundLip) Update(ctx context.Context, requests []string, options lip.OperationOptions) error {
	return b.Lip.Update(ctx, b.root, requests, options)
}

func (b *boundLip) Uninstall(ctx context.Context, requests []string, options lip.OperationOptions) error {
	return b.Lip.Uninstall(ctx, b.root, requests, options)
}

func (b *boundLip) PlanSetup(ctx context.Context, request lip.SetupRequest) (*lip.SetupPlan, error) {
	return b.Lip.PlanSetup(ctx, b.root, request)
}

func (b *boundLip) Setup(ctx context.Context, request lip.SetupRequest, options lip.OperationOptions) error {
	return b.Lip.Setup(ctx, b.root, request, options)
}

func (b *boundLip) Adopt(ctx context.Context) ([]string, error) { return b.Lip.Adopt(ctx, b.root) }

func (b *boundLip) Recover(ctx context.Context) error { return b.Lip.Recover(ctx, b.root) }

func (b *boundLip) Store(ctx context.Context, pkg *lip.LocalPackage) (string, error) {
	return b.Lip.Store(ctx, b.root, pkg)
}

func (b *boundLip) ReleaseLocalOwner(ctx context.Context, pathPrefix string) (bool, error) {
	return b.Lip.ReleaseLocalOwner(ctx, b.root, pathPrefix)
}
