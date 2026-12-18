using System.IO.Abstractions;
using Lip.Cli.Host;
using Lip.Cli.Infrastructure;
using Lip.Cli.Modules.Catalog;
using Lip.Cli.Modules.CurseForge;
using Lip.Cli.Servers;
using Lip.Cli.Tui.I18n;
using Lip.Cli.Tui.Widgets;
using Lip.Cli.Workspaces;
using Lip.Sdk.Engine;
using Semver;

namespace Lip.Cli.Tui;

/// The services of the interface for its pages and its dialogs.
public sealed class AppContext {
  private readonly App _app;
  private readonly AppOptions _options;

  internal AppContext(App app, AppOptions options) {
    _app = app;
    _options = options;
    ServerSetup = options.ServerSetup ?? ClientServerSetup.Instance;
  }

  #region The workspace

  public LipWorkspace Client => _app.ClientOfWorkspace;

  public string Workspace => _app.SelectedWorkspace;

  public WorkspaceList Workspaces => _app.WorkspaceList;

  public IFileSystem FileSystem => _app.WorkspaceList.FileSystem;

  public string FullPath(string path) => _app.FullPath(path);

  public void SwitchWorkspace(string workspace, Action? switched = null) =>
      _app.SwitchWorkspace(workspace, switched);

  public bool AddWorkspace(string path, out string? error, Action? switched = null) =>
      _app.AddWorkspace(path, out error, switched);

  public void NotifyWorkspaceChanged() => _app.WorkspaceChanged();

  public LipWorkspace ClientFor(string directory) => _app.ClientFor(directory);

  #endregion

  #region The parts of lip

  public string Version => _options.Version;

  public CatalogClient Catalog => _options.Catalog;

  public CurseForgeClient? CurseForge => _options.CurseForge ?? (
      Client.CurseForge.ApiKey.Length > 0 ? Client.CurseForge : null);

  public DateTimeOffset Now => _options.Now?.Invoke() ?? DateTimeOffset.UtcNow;

  public Func<string?, CancellationToken, Task<string?>>? ProbeGithub => _options.ProbeGithub;

  public IServerSetup ServerSetup { get; }

  public Task<SelfUpdateResult> SelfUpdate(LipWorkspace workspace, bool checkOnly) =>
      _options.SelfUpdate is { } update
          ? update(workspace, checkOnly)
          : workspace.SelfUpdate(SemVersion.Parse(Version), checkOnly);

  public Task<DaemonState?> DaemonStatus(CancellationToken cancellationToken = default) =>
      _options.DaemonStatus is { } status
          ? status(cancellationToken)
          : Task.FromResult<DaemonState?>(null);

  public void OpenUrl(string url) {
    if (!Uri.TryCreate(url, UriKind.Absolute, out Uri? uri)
        || uri.Scheme is not ("http" or "https")) {
      Toast(url, ToastKind.Bad);
    } else if (_options.OpenUrl is { } open) {
      open(uri.AbsoluteUri);
    } else if (!App.OpenInBrowser(uri.AbsoluteUri, out string? error)) {
      Toast(error!, ToastKind.Bad);
    }
  }

  #endregion

  #region The server

  public ServerSessions Servers => _app.ServerSessions;

  public WorkspaceServer? Server => _app.ServerSessions.Find(Workspace);

  public bool ServerRunning => IsServerRunning(Workspace);

  public bool IsServerRunning(string workspace) => _app.IsServerRunning(workspace);

  public bool ServerRunsElsewhere => _app.ServerRunsElsewhere(Workspace);

  public bool ServerRunsNow(string workspace) => _app.ServerRunsNow(workspace);

  public bool RefuseWhileServerRuns(string title) => _app.RefuseWhileServerRuns(title);

  public bool ManagedServers => _app.Managed;

  public void StartServer(string title) => _app.StartServer(title);

  #endregion

  #region Navigation and dialogs

  public void Navigate(PageId page, string? request = null) => _app.Navigate(page, request);

  public PageId CurrentPage => _app.CurrentPage;

  public bool ContentFocused => _app.ContentFocused;

  public void FocusContent() => _app.Focus(content: true);

  public void FocusSidebar() => _app.Focus(content: false);

  public void ChooseWorkspace() => _app.ChooseWorkspace();

  public void Show(Dialog dialog) => _app.Show(dialog);

  public void Close(Dialog dialog) => _app.Close(dialog);

  public bool Idle => _app.Idle;

  public void Confirm(
      string title, string question, string confirm, Action confirmed, string? cancel = null) =>
      Show(new ConfirmDialog(
          title, [new StyledLine(question)], [confirm, cancel ?? CommonText.Cancel],
          choice => {
            if (choice == 0) {
              confirmed();
            }
          }));

  public void Message(string title, string message, Style style = default) =>
      Show(new ConfirmDialog(title, [new StyledLine(message, style)], [CommonText.Close]));

  public void ShowMenu(string title, params MenuItem[] items) => Show(new Menu(title, items));

  public void Toast(string text, ToastKind kind = ToastKind.Info) => _app.Toast(text, kind);

  public void RequestQuit() => _app.RequestQuit();

  public void Quit() => _app.Quit();

  public void Farewell(string message) => _options.Farewell?.Invoke(message);

  #endregion

  #region Operations

  public void Post(Action action) => _app.Post(action);

  public bool RunOperation(
      string title,
      Func<CancellationToken, Task> action,
      Action<Operation>? succeeded = null,
      bool cancellable = false) =>
      _app.RunOperation(title, action, succeeded, cancellable);

  public bool RunOperation<T>(
      string title,
      Func<CancellationToken, Task<T>> action,
      Action<T> succeeded,
      bool cancellable = false) {
    T? result = default;
    return _app.RunOperation(
        title, async token => result = await action(token), _ => succeeded(result!), cancellable);
  }

  public void Background<T>(
      Func<Task<T>> work,
      Action<T> done,
      Action<Exception>? failed = null,
      bool anyWorkspace = false) =>
      _app.Background(work, done, failed, anyWorkspace);

  public void PlanAndRun(
      string title,
      Func<OperationRun, Task<PlanOutcome>> operation,
      Action? done = null,
      LipWorkspace? targetWorkspace = null,
      Action? notApplied = null) =>
      _app.PlanAndRun(title, operation, done, targetWorkspace, notApplied);

  public void ShowResult(string title, Operation operation, string? done = null) =>
      _app.ShowResult(title, operation, done ?? CommonText.Done);

  public void ShowFailure(
      string title,
      Exception exception,
      bool cancelled = false,
      IReadOnlyList<StyledLine>? log = null) =>
      _app.ShowFailure(title, exception, cancelled, log ?? []);

  #endregion

  #region Language

  public Language Language => _app.Language;

  public Language? LanguageSetting => _app.LanguageSetting;

  public LanguageScope LanguageScope => _app.LanguageScope;

  public Language? ClientLanguage => _options.ClientLanguage;

  public void SetLanguage(Language? setting) => _app.SetLanguage(setting);

  #endregion
}
