package lip_test

import (
	"context"
	"fmt"
	"log"
	"net/http"
	"os"
	"path/filepath"

	lip "github.com/LiteLDev/lip/sdk/go"
)

// A host creates one Lip and uses it for all its workspaces.
func Example() {
	cache, err := os.UserCacheDir()
	if err != nil {
		log.Fatal(err)
	}
	l, err := lip.New(lip.Host{
		Environment: lip.Environment{
			AppName:   "MyLauncher",
			UserAgent: "MyLauncher/1.0",
			CacheDir:  filepath.Join(cache, "MyLauncher", "Packages"),
			Transport: http.DefaultTransport,
		},
		Profile:   lip.Profile{Side: "server", Platform: "win-x64"},
		Confirmer: lip.Unattended,
	})
	if err != nil {
		log.Fatal(err)
	}
	ctx, workspace := context.Background(), "/srv/bedrock"
	err = l.Install(ctx, workspace, []string{"github.com/LiteLDev/LeviLamina"}, lip.OperationOptions{})
	if lip.CodeOf(err) == lip.CodeAlreadyInstalled {
		fmt.Println("already installed")
	} else if err != nil {
		log.Fatal(err)
	}
}
