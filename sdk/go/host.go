package lip

import "github.com/LiteLDev/lip/sdk/go/internal/host"

// ProgressStage identifies the phase measured by a Progress record.
type ProgressStage = host.ProgressStage

const (
	StageTask       ProgressStage = "task"
	StageResolve    ProgressStage = "resolve"
	StageGitFetch   ProgressStage = "git_fetch"
	StageDownload   ProgressStage = "download"
	StageExtract    ProgressStage = "extract"
	StagePlace      ProgressStage = "place"
	StageScripts    ProgressStage = "scripts"
	StageRemove     ProgressStage = "remove"
	StageCacheClean ProgressStage = "cache_clean"
)

// ProgressUnit identifies what Current and Total count in a Progress record.
type ProgressUnit = host.ProgressUnit

const (
	UnitPackages ProgressUnit = "packages"
	UnitObjects  ProgressUnit = "objects"
	UnitBlobs    ProgressUnit = "blobs"
	UnitBytes    ProgressUnit = "bytes"
	UnitFiles    ProgressUnit = "files"
	UnitCommands ProgressUnit = "commands"
)

// Progress is one measured progress record reported to Reporter.
type Progress = host.Progress

// HookConfirmation describes a package whose hook commands need confirmation.
type HookConfirmation = host.HookConfirmation

// ArchiveReader is a read-only archive interface exchanged between the SDK and
// host interfaces.
type ArchiveReader = host.ArchiveReader

// StreamArchiveReader is an optional ArchiveReader that gives the content of a
// file as a stream of the bytes Open returns; the caller closes it.
type StreamArchiveReader = host.StreamArchiveReader

// AssetPlanRequest is passed to AssetHandler.PlanInstall during early
// validation.
type AssetPlanRequest = host.AssetPlanRequest

// PlannedWrite is one file write planned by AssetHandler.PlanInstall.
type PlannedWrite = host.PlannedWrite

// AssetPlanResult is returned by AssetHandler.PlanInstall.
type AssetPlanResult = host.AssetPlanResult

// PackageAssetState describes one package's files, asset types and persisted
// asset_data passed to AssetHandler.FinalizeAssets and ScanUnowned.
type PackageAssetState = host.PackageAssetState

// AssetFinalizeRequest is passed to AssetHandler.FinalizeAssets.
type AssetFinalizeRequest = host.AssetFinalizeRequest

// FileWrite is one journaled file write returned by
// AssetHandler.FinalizeAssets.
type FileWrite = host.FileWrite

// UnownedScanRequest is passed to AssetHandler.ScanUnowned during Lip.Adopt.
type UnownedScanRequest = host.UnownedScanRequest

// AdoptedContent is one unowned content item returned by
// AssetHandler.ScanUnowned.
type AdoptedContent = host.AdoptedContent

// AssetHandler handles non-built-in asset types (any asset type other than
// "self" and "zip") and discovers unowned content during Lip.Adopt.
type AssetHandler = host.AssetHandler

// SourceQuery identifies a remote source location and workspace environment for
// SourceProvider.
type SourceQuery = host.SourceQuery

// ProvidedVersion is one candidate version returned by
// SourceProvider.ListVersions.
type ProvidedVersion = host.ProvidedVersion

// ProvidedPackage is a synthetic package returned by SourceProvider.ReadPackage
// or SourceProvider.ReadLocal.
type ProvidedPackage = host.ProvidedPackage

// SourceProvider resolves third-party remote sources (such as CurseForge) and
// local content packages not natively recognized by the core SDK.
type SourceProvider = host.SourceProvider

// GameProvider provides and installs the game of a workspace. The SDK never
// uninstalls the game.
type GameProvider = host.GameProvider

// CommandRunner runs hook commands in a workspace for the SDK.
type CommandRunner = host.CommandRunner

// Reporter receives user-facing messages and progress updates from the SDK.
// Implementations must be safe for concurrent use.
type Reporter = host.Reporter

// Confirmer asks the user before running hooks or installing/changing the game.
type Confirmer = host.Confirmer

// Unattended is the ready-made Confirmer for hosts that can ask nobody and
// assume yes: ConfirmHooks answers true and ConfirmGame answers false.
var Unattended Confirmer = host.Unattended

// Environment tells the SDK about the host system. Transport sends every HTTP
// request of the SDK and chooses its proxy.
type Environment = host.Environment

// Profile is the environment of the workspaces of the host: Side is "server" or
// "client", ProtectedDirs names workspace-relative root directories that are
// never deleted, and Concurrent lets operations on one workspace overlap.
type Profile = host.Profile

// Config holds the settings of the user that the SDK follows: GithubProxy is a
// github_proxy value, "" being direct; with IgnoreScripts no hook command runs.
type Config = host.Config

// Host is what a host gives to a Lip; every interface may be nil.
type Host = host.Host
