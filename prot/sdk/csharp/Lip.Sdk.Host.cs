// The public API of the C# SDK of lip (package Lip.Sdk, assembly Lip.Sdk): namespace
// Lip.Sdk.Host, the host interfaces (prot/lip-sdk.3.scd, "Host interfaces").
//
// The files of prot/sdk/csharp/ are the normative API of the C# SDK: the public types and
// members that carry out what the clients of the SDK need (the lip command-line program, and the
// capabilities that the launchers LeviLauncher and LeviLauncher-Android need of all SDKs of lip),
// with every public type that their signatures reach. A public type or member of Lip.Sdk that
// these files do not declare is not part of the API (prot/lip-protocol.7.scd). What the SDK does
// is defined by the other pages of prot/; the doc comments name them.
//
// The SDK has no platform code: what depends on the system it runs on (directories, the proxy,
// the time zone and the locales of the system, running programs, Wine, the Visual C++ runtime,
// Rosetta 2, installing the game) is the host's, which gives it to the SDK through these
// interfaces. lip implements them; so does a launcher.
//
// Convention: declarations only. Every member with a body has the body `=> throw null!;`;
// initializers of fields and properties are left out, and so is `async` (a method that returns
// Task or ValueTask is asynchronous). Of the attributes, only those that change how the API is
// called (nullability, [Flags], [Obsolete]) are kept. A type lists its public properties and
// fields, but of its methods and constructors only those that are part of the API; a class
// none of whose constructors is part of the API lists an internal one, so that it gets no
// default one.

using Lip.Sdk.Versions;
using System.Net;

namespace Lip.Sdk.Host;

/// <summary>
/// What the host tells the SDK about where it runs (Environment): its name and User-Agent, its
/// platform, its per-user directories, the time zone and locales of the user, the proxy of the
/// system, its environment variables and the HTTP transport. The SDK reads the system only
/// through it. lip implements it (prot/lip-userspace.7.scd, "Directories").
/// </summary>
public interface IEnvironment {
  /// <summary>
  /// The name of the host, such as "lip".
  /// </summary>
  string AppName { get; }

  /// <summary>
  /// The User-Agent of the HTTP requests of the host.
  /// </summary>
  string UserAgent { get; }

  /// <summary>
  /// The platform that the host runs on, such as win-x64, linux-x64 or osx-arm64.
  /// </summary>
  string Platform { get; }

  /// <summary>
  /// The absolute directory of the configuration of the user (config.toml).
  /// </summary>
  string ConfigDirectory { get; }

  /// <summary>
  /// The absolute directory of what can be deleted without losing anything (the cache).
  /// </summary>
  string CacheDirectory { get; }

  /// <summary>
  /// The absolute directory of what the host installs to run programs.
  /// </summary>
  string DataDirectory { get; }

  /// <summary>
  /// The absolute directory of the state of the host.
  /// </summary>
  string StateDirectory { get; }

  /// <summary>
  /// The IANA or Windows id of the time zone of the user, or null when it is not known.
  /// </summary>
  string? TimeZone { get; }

  /// <summary>
  /// The locales of the user, such as zh_CN.UTF-8 or zh-CN, most important first; an entry may be
  /// null or empty.
  /// </summary>
  IReadOnlyList<string?> Locales { get; }

  /// <summary>
  /// The proxy of the system for a URL, or null when the URL is reached directly. The proxy that
  /// the environment variables http_proxy, https_proxy, all_proxy and no_proxy name comes before
  /// it (HostProxy); a proxy that needs credentials carries them as the user information of its
  /// URL.
  /// </summary>
  Uri? ProxyFor(Uri destination);

  /// <summary>
  /// The value of an environment variable of the host, or null when it has none.
  /// </summary>
  string? GetEnvironmentVariable(string name);

  /// <summary>
  /// The handler that the HTTP requests of the SDK go through, or null for the handler of .NET
  /// with HostProxy as its proxy. It is read once, by HostEnvironment.ConfigureHttp.
  /// </summary>
  HttpMessageHandler? HttpHandler { get; }
}

/// <summary>
/// The environment that the SDK reads for the work that runs: the one that Use made current for
/// the calling asynchronous flow, otherwise Default. A host that carries out the commands of
/// several users side by side in one process, as the daemon of lip does (prot/lip-daemon.1.scd),
/// makes the environment of each current for its work.
/// </summary>
public static class HostEnvironment {
  /// <summary>
  /// The environment of the process: the host sets it before it calls the SDK.
  /// </summary>
  public static IEnvironment? Default { get; set; }

  /// <summary>
  /// The current environment. Throws InvalidOperationException when the host has given none.
  /// </summary>
  public static IEnvironment Current => throw null!;

  /// <summary>
  /// Makes environment the current one for the rest of the calling asynchronous flow.
  /// </summary>
  public static void Use(IEnvironment environment) => throw null!;

  /// <summary>
  /// Configures every HTTP request made through Flurl: it is traced (RunTrace) with its method,
  /// URL, status and duration, or the error it failed with; it goes through HostProxy, or through
  /// the handler of the environment when it has one; and it asks for HTTP/2, falling back to
  /// HTTP/1.1. beforeCall, when given, is called before each request, after it is traced.
  /// </summary>
  public static void ConfigureHttp(IEnvironment environment, Action? beforeCall = null) =>
      throw null!;
}

/// <summary>
/// The proxy of the HTTP requests of the SDK, for the current environment (HostEnvironment): the
/// one that its environment variables http_proxy, https_proxy, all_proxy and no_proxy (or their
/// uppercase names) name, as .NET reads them for a process, read through
/// IEnvironment.GetEnvironmentVariable; without them, IEnvironment.ProxyFor.
/// </summary>
public sealed class HostProxy : IWebProxy {
  public static readonly HostProxy Instance;

  public ICredentials? Credentials { get; set; }

  public Uri? GetProxy(Uri destination) => throw null!;

  public bool IsBypassed(Uri host) => throw null!;

  /// <summary>
  /// The proxy for a URL in an environment, or null when it is reached directly.
  /// </summary>
  public static Uri? For(IEnvironment environment, Uri destination) => throw null!;
}

/// <summary>
/// Runs the hook commands of a workspace for the SDK (CommandRunner; prot/lip-workspace.7.scd,
/// "Running programs"). The host knows the platform of the workspace and chooses the program
/// that runs a command: lip runs it with sh, with cmd, or with cmd through Wine, and prepares the
/// system for it ("System dependencies").
/// </summary>
public interface ICommandRunner {
  /// <summary>
  /// Runs command with the workspace root directory as its working directory, with the
  /// environment variables of the host and those of environment on top of them, and returns its
  /// exit code. output receives what it writes to its standard output and standard error; when
  /// null, the host decides where that goes. Throws
  /// Infrastructure.CommandFailedException when the command cannot be started, and
  /// OperationCanceledException when cancellationToken is cancelled; anything else that it throws,
  /// such as a failure to prepare the system, the operation throws as it is.
  /// </summary>
  Task<int> RunAsync(
      string directory,
      string command,
      IReadOnlyDictionary<string, string> environment,
      Stream? output,
      CancellationToken cancellationToken);
}

/// <summary>
/// Tells the user what the SDK does (Reporter).
/// </summary>
public interface IReporter {
  void Info(string message);

  void Success(string message);

  void Warning(string message);

  void Error(string message);

  /// <summary>
  /// The progress of a task of the SDK.
  /// </summary>
  void Progress(Progress progress);
}

/// <summary>
/// A stage of a task of the SDK (prot/lip-sdk.3.scd, "Progress").
/// </summary>
public enum ProgressStage {
  Task,
  Resolve,
  GitFetch,
  Download,
  Extract,
  Place,
  Scripts,
  Remove,
  CacheClean,
}

/// <summary>
/// What the Current and Total of a progress count (prot/lip-sdk.3.scd, "Progress").
/// </summary>
public enum ProgressUnit {
  Packages,
  Objects,
  Blobs,
  Bytes,
  Files,
  Commands,
}

/// <summary>
/// The progress of a task of the SDK (prot/lip-sdk.3.scd, "Progress"): Id names the task, Package
/// the package it is for, if any; Total 0 means unknown; Done is true once, when the task ends.
/// </summary>
public sealed record Progress(
    string Id,
    ProgressStage Stage,
    string? Package,
    ProgressUnit Unit,
    long Current,
    long Total,
    bool Done) {
}

/// <summary>
/// The hook commands of a package that the user has not let run (prot/lip-workspace.7.scd,
/// "Confirming hook commands"): Identity and Version of the package, whether it is being
/// uninstalled, and its commands, each "stage: command".
/// </summary>
public sealed record HookConfirmation(
    string Identity,
    string Version,
    bool Uninstall,
    IReadOnlyList<string> Commands) {
}

/// <summary>
/// Asks the user for what the SDK may not decide alone (Confirmer).
/// </summary>
public interface IConfirmer {
  /// <summary>
  /// Whether the user lets the hook commands of the packages, those that need a confirmation,
  /// run (prot/lip-workspace.7.scd, "Confirming hook commands"). The SDK asks it whenever the
  /// operation runs hook commands, before it starts to change the workspace: also when no
  /// package needs a confirmation (packages is then empty), and also when the user gave -y, or
  /// confirmed the plan, so that the answer is yes whatever the host answers. What it throws, the
  /// operation throws as it is, having changed nothing.
  /// </summary>
  Task<bool> ConfirmHooksAsync(
      IReadOnlyList<HookConfirmation> packages,
      CancellationToken cancellationToken);

  /// <summary>
  /// Whether the user lets the operation install the game wanted in the workspace
  /// (IGameProvider.InstallAsync): current is the game installed, which it replaces, or null
  /// when none is. When the user declines, the operation fails and changes nothing.
  /// </summary>
  Task<bool> ConfirmGameAsync(
      GameVersion? current,
      GameVersion wanted,
      CancellationToken cancellationToken);
}

/// <summary>
/// The ready-made confirmer of a host that can ask nobody and assumes yes (prot/lip-sdk.3.scd,
/// "Unattended hosts"): it lets the hook commands run, and never lets an operation install or
/// change the game, whose license is never accepted on nobody's behalf. A host that does not
/// assume yes answers ConfirmHooksAsync with false itself. An engine whose host has no
/// confirmer (Engine.EngineFactory.Open) is given one.
/// </summary>
public sealed class Unattended : IConfirmer {
  /// <summary>True.</summary>
  public Task<bool> ConfirmHooksAsync(
      IReadOnlyList<HookConfirmation> packages,
      CancellationToken cancellationToken) => throw null!;

  /// <summary>False.</summary>
  public Task<bool> ConfirmGameAsync(
      GameVersion? current,
      GameVersion wanted,
      CancellationToken cancellationToken) => throw null!;
}

/// <summary>
/// Installs the game of a workspace for the SDK (GameProvider; prot/lip-package.7.scd,
/// "Dependency kinds"): what satisfies the virtual dependency github.com/LiteLDev/minecraft, and
/// its legacy alias github.com/LiteLDev/bds. lip installs the server; a launcher, the client.
/// The SDK never uninstalls the game.
/// </summary>
public interface IGameProvider {
  /// <summary>
  /// The game installed in the workspace whose root is workspace, or null when none is.
  /// </summary>
  Task<GameVersion?> InstalledAsync(string workspace, CancellationToken cancellationToken);

  /// <summary>
  /// Installs the game version (prot/lip-package.7.scd, "Game versions") in the workspace,
  /// replacing the one installed. build is the build hint, as the variant of the dependency
  /// names it (minecraft#v, bds#v): windows, linux, or "" for the one the host chooses.
  /// progress, when given, receives the progress.
  /// </summary>
  Task InstallAsync(
      string workspace,
      GameVersion version,
      string build,
      IProgress<Progress>? progress,
      CancellationToken cancellationToken);
}

/// <summary>
/// The host interfaces that a client of the SDK (PublicApi.LipClient) or an engine
/// (Engine.EngineFactory.Open) is created with (prot/lip-sdk.3.scd, "host", Host; "Host
/// interfaces"). CommandRunner runs the hook commands; GameProvider installs the game; Reporter
/// and Confirmer tell and ask the user. Environment is the environment of the operations of an
/// engine; without it, and for a client, HostEnvironment.Current. The record is not named Host,
/// which is the name of its namespace.
/// </summary>
public sealed record HostServices(ICommandRunner CommandRunner) {
  public IGameProvider? GameProvider { get; init; }

  public IReporter? Reporter { get; init; }

  public IConfirmer? Confirmer { get; init; }

  public IEnvironment? Environment { get; init; }
}
