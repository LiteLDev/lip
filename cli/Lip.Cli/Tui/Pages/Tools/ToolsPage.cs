using System.IO.Abstractions;
using Lip.Cli.Commands;
using Lip.Cli.Host;
using Lip.Cli.Infrastructure;
using Lip.Cli.Modules.Modpack;
using Lip.Cli.Tui.I18n;
using Lip.Cli.Tui.Widgets;
using Lip.Sdk;
using Lip.Sdk.PackageFile;
using Lip.Sdk.Versions;

namespace Lip.Cli.Tui.Pages.Tools;

public sealed class ToolsPage : Page {
  private const int RefreshTicks = 8;
  private const string LipTomlFileName = "lip.toml";
  private const string ToothJsonFileName = "tooth.json";

  private readonly ToolAction[] _actions;
  private readonly ListView<ToolAction> _list;
  private FileStatus? _status;
  private int _ticks;
  private int _reads;
  private ServerStatus? _server;
  private ManifestEditor? _editor;
  private string? _editorWorkspace;
  private bool _opening;

  public ToolsPage(AppContext context) : base(context) {
    _actions = [
      new ToolAction(
          () => _status is { LipToml: true } ? ManifestEditorText.Edit : ToolsText.Init,
          () => _status is { LipToml: true }
              ? ManifestEditorText.EditAbout
              : ToolsText.InitAbout,
          OpenEditor, () => null),
      new ToolAction(
          () => ToolsText.Migrate, () => ToolsText.MigrateAbout, Migrate, MigrateReason),
      new ToolAction(
          () => ToolsText.Export, () => ToolsText.ExportAbout, ExportModpack, ExportReason),
    ];
    _list = new ListView<ToolAction>(action => new StyledLine(
        action.Label(), action.Reason() is null ? default : Theme.Muted)) {
      Wrap = true,
      Items = _actions,
    };
  }

  public override string Title => ToolsText.Title;

  public override IReadOnlyList<Hint> Hints =>
      _editor is { } editor ? editor.Hints
          : _list.Current.Reason() is null ? [.. _list.Hints, CommonText.HintSelect]
          : _list.Hints;

  public override bool CanLeave => _editor is not { Dirty: true };

  public override void ConfirmLeave(Action leave) {
    if (_editor is { } editor) {
      editor.ConfirmDiscard(() => {
        editor.Close();
        leave();
      });
    } else {
      leave();
    }
  }

  public override void OnShown() => LoadStatus();

  public override void OnWorkspaceChanged() {
    if (_editorWorkspace is { } edited && !Context.Workspaces.Same(edited, Context.Workspace)) {
      _editor?.Close();
    }

    _opening = false;
    _status = null;
    if (Context.CurrentPage == PageId.Tools) {
      LoadStatus();
    }
  }

  public override void OnTick() {
    _editor?.OnTick();
    if (Context.CurrentPage == PageId.Tools && Context.Idle && ++_ticks >= RefreshTicks) {
      LoadStatus();
    }
  }

  public override void Draw(ScreenBuffer screen, Rect area, bool focused) {
    if (_editor is { } editor) {
      editor.Draw(screen, area, focused);
      return;
    }

    int y = area.Y;
    _list.Draw(
        screen, new Rect(area.X, y, area.Width, Math.Min(_actions.Length, area.Height)), focused);
    y += _actions.Length;
    if (y < area.Bottom) {
      screen.Write(area.X, y++, new string('─', area.Width), Theme.Border);
    }

    foreach (string line in TextWidth.Wrap(_list.Current.About(), area.Width)) {
      if (y < area.Bottom) {
        screen.Write(area.X, y++, line, default, area.Right);
      }
    }

    if (_list.Current.Reason() is { } reason) {
      foreach (string line in TextWidth.Wrap(reason, area.Width)) {
        if (y < area.Bottom) {
          screen.Write(area.X, y++, line, Theme.Warning, area.Right);
        }
      }
    }

    y++;
    string[] labels = [CommonText.WorkspaceSelected, LipTomlFileName, ToothJsonFileName];
    int labelWidth = labels.Max(TextWidth.Of) + 2;
    int valueWidth = area.Width - labelWidth;
    if (valueWidth < 1) {
      return;
    }

    for (int i = 0; i < labels.Length && y < area.Bottom; i++, y++) {
      screen.WriteFit(area.X, y, labelWidth, labels[i], Theme.Muted);
      int x = area.X + labelWidth;
      if (i == 0) {
        screen.WriteFit(x, y, valueWidth, Context.Workspace);
      } else if (_status is { } status) {
        bool found = i == 1 ? status.LipToml : status.ToothJson;
        screen.WriteFit(
            x, y, valueWidth, found ? ToolsText.Found : ToolsText.Missing,
            found ? Theme.Good : Theme.Muted);
      } else {
        screen.WriteFit(x, y, valueWidth, "…", Theme.Muted);
      }
    }
  }

  public override bool OnKey(ConsoleKeyInfo key) {
    if (_editor is { } editor) {
      return editor.OnKey(key);
    }

    if (_opening) {
      return true;
    }

    if (key.Key == ConsoleKey.Enter) {
      if (_list.Current.Reason() is null) {
        _list.Current.Run();
      } else {
        LoadStatus();
      }

      return true;
    }

    return _list.OnKey(key);
  }

  private void LoadStatus() {
    _ticks = 0;
    int read = ++_reads;
    IFileSystem fs = Context.FileSystem;
    string workspace = Context.Workspace;
    ServerStatus? server = _server;
    Context.Background(
        () => Task.Run(() => {
          ServerStatus now = HasServer(fs, workspace, server);
          return (Server: now, Files: new FileStatus(
              fs.File.Exists(fs.Path.Join(workspace, LipTomlFileName)),
              fs.File.Exists(fs.Path.Join(workspace, ToothJsonFileName)),
              now.Server));
        }),
        found => {
          if (read == _reads) {
            _server = found.Server;
            _status = found.Files;
          }
        },
        _ => {
          if (read == _reads) {
            _status = null;
          }
        });
  }

  private string? MigrateReason() =>
      _status switch {
        { LipToml: true } => ToolsText.Exists(LipTomlFileName),
        { ToothJson: false } => ToolsText.NoFile(ToothJsonFileName),
        _ => null,
      };

  private string? ExportReason() => _status is { Server: false } ? ToolsText.NoServer : null;

  private static ServerStatus HasServer(
      IFileSystem fs, string workspace, ServerStatus? known) {
    string path = fs.Path.Join(workspace, PackageFile.StateFileName);
    IFileInfo file = fs.FileInfo.New(path);
    (DateTime, long)? written = file.Exists ? (file.LastWriteTimeUtc, file.Length) : null;
    if (known is { } status && status.Workspace == workspace && status.Written == written) {
      return status;
    }

    bool server;
    try {
      StateFile? state = written is null ? null : PackageFile.ReadState(workspace);
      server = state is { Side: "server", Game: not null };
    }
    catch (Exception ex) when (ex is not OperationCanceledException) {
      server = true;
    }

    return new ServerStatus(workspace, written, server);
  }

  public override void OnTabIn(bool backward) => _editor?.TabIn(backward);

  private void OpenEditor() {
    IFileSystem fs = Context.FileSystem;
    string workspace = Context.Workspace;
    _opening = true;
    Context.Background(
        () => Task.FromResult(PackageFileStore.Read(fs, workspace)),
        file => {
          _opening = false;
          PackageDraft draft;
          try {
            draft = file.Written is { } written ? PackageDraft.Read(written) : PackageDraft.New();
          }
          catch (PackageDraftException ex) {
            CannotEdit(ex);
            return;
          }

          _editorWorkspace = workspace;
          _editor = new ManifestEditor(Context, file, draft, () => {
            _editor = null;
            _editorWorkspace = null;
            LoadStatus();
          });
        },
        ex => {
          _opening = false;
          CannotEdit(ex);
        });
  }

  private void CannotEdit(Exception ex) =>
      Context.Message(
          ManifestEditorText.EditTitle, $"{ManifestEditorText.CannotEdit} {ex.Message}",
          Theme.Warning);

  private void Migrate() {
    LipWorkspace client = Context.Client;
    Context.RunOperation(
        ToolsText.Migrate,
        ct => PackageFile.MigrateAsync(
            client.WorkspaceRoot, new DialogAsker(client.UserInteraction), ct),
        done => {
          LoadStatus();
          Context.ShowResult(ToolsText.Migrate, done, ToolsText.Migrated);
        });
  }

  private void ExportModpack() {
    LipWorkspace client = Context.Client;
    IFileSystem fs = Context.FileSystem;
    string workspace = Context.Workspace;
    string name = fs.Path.GetFileName(fs.Path.TrimEndingDirectorySeparator(workspace));
    string defaultId = PkgExportCommand.DefaultModpackId(name);
    _opening = true;
    Context.Background(
        async () => {
          StateFile? state = PackageFile.ReadState(workspace);
          if (state?.Game is not { } rec || Versions.ParseGame(rec.Build) is not { } g) {
            throw new LipException(
                ErrorCodes.PkgGameVersionUnsupported,
                "This workspace has no game installed by lip.");
          }

          return await Modpack.PlanAsync(workspace, state, g with { BuildHint = rec.BuildHint });
        },
        plan => {
          _opening = false;
          Context.Show(new ModpackExportDialog(
              plan, defaultId, name,
              (meta, excluded, defaultFile) => Context.Show(PathPicker.SaveFile(
                  ToolsText.SaveTitle, workspace, defaultFile, ".mcmodpack",
                  file => SaveModpack(client, plan, meta, excluded, file)))));
        },
        ex => {
          _opening = false;
          Context.Message(ToolsText.ExportTitle, ex.Message, Theme.Warning);
        });
  }

  private void SaveModpack(
      LipWorkspace client, ModpackPlan plan, ModpackMeta meta, IReadOnlyList<string> excluded,
      string file) {
    IFileSystem fs = Context.FileSystem;
    Context.Background(
        () => Task.FromResult(fs.File.Exists(file)),
        exists => {
          if (exists) {
            Context.Confirm(
                ToolsText.ExportTitle, ToolsText.Replace(fs.Path.GetFileName(file)),
                CommonText.Overwrite,
                () => WriteModpack(client, plan, meta, excluded, file, overwrite: true));
          } else {
            WriteModpack(client, plan, meta, excluded, file, overwrite: false);
          }
        },
        anyWorkspace: true);
  }

  private void WriteModpack(
      LipWorkspace client, ModpackPlan plan, ModpackMeta meta, IReadOnlyList<string> excluded,
      string file, bool overwrite) {
    IFileSystem fs = Context.FileSystem;
    string? written = null;
    Context.RunOperation(
        ToolsText.ExportTitle,
        async ct => {
          if (!overwrite) {
            await plan.WriteAsync(client.WorkspaceRoot, excluded, meta, file, cancellationToken: ct);
            written = file;
            return;
          }

          string temporary = $"{file}.{Guid.NewGuid():N}.tmp";
          try {
            await plan.WriteAsync(client.WorkspaceRoot, excluded, meta, temporary, cancellationToken: ct);
            fs.File.Move(temporary, file, overwrite: true);
            written = file;
          }
          finally {
            if (fs.File.Exists(temporary)) {
              fs.File.Delete(temporary);
            }
          }
        },
        done => Context.ShowResult(ToolsText.ExportTitle, done, ToolsText.Exported(written!)));
  }

  private sealed class DialogAsker(IUserInteraction ui) : IAsker {
    public string? AskValid(string question, Func<string, string?> validate) =>
        ui.AskValid(question, validate).GetAwaiter().GetResult();

    public void Note(string note) =>
        ui.PrintWarning(note).GetAwaiter().GetResult();
  }

  private sealed record ToolAction(
      Func<string> Label, Func<string> About, Action Run, Func<string?> Reason);

  private readonly record struct FileStatus(bool LipToml, bool ToothJson, bool Server);

  private sealed record ServerStatus(string Workspace, (DateTime, long)? Written, bool Server);
}
