using System.IO.Abstractions;
using Lip.Cli.Tui.I18n;
using Lip.Cli.Tui.Widgets;
using Lip.Sdk.Mcmod;
using Lip.Sdk.Mcmod.Compat;
using Lip.Sdk.Mcmod.Editing;
using Lip.Sdk.Mcmod.Lock;
using Lip.Sdk.Modpack;
using Lip.Sdk.PublicApi;

namespace Lip.Cli.Tui.Pages.Tools;

/// The Tools page: the commands for developing packages (prot/lip-pkg.1.scd), each a row that
/// Enter carries out, with one sentence about the selected one, and whether the selected
/// workspace has a lip.toml and a tooth.json. An action that those files make fail (lip pkg
/// migrate when lip.toml exists or there is no tooth.json) is shown as disabled, with the
/// reason below its sentence, until the files change. The first action creates lip.toml, or
/// edits it when it exists, in the editor (ManifestEditor), which then takes the page. The last
/// exports the workspace as a modpack (lip pkg export): what it would share first, with its name,
/// version and worlds to change (ModpackExportDialog), then where to save it; it is disabled while
/// the workspace has no server.
public sealed class ToolsPage : Page {
  // How many ticks pass between two looks at the files of the workspace: two seconds.
  private const int RefreshTicks = 8;

  private readonly ToolAction[] _actions;
  private readonly ListView<ToolAction> _list;
  private FileStatus? _status;
  private int _ticks;

  // Counts the reads of the files, so that only the result of the last one is shown.
  private int _reads;

  // Whether the state file, as it was last read, records a server: it is read again only when
  // it changes.
  private ServerStatus? _server;

  // The lip.toml editor while it is open, and the workspace that it edits the file of.
  private ManifestEditor? _editor;
  private string? _editorWorkspace;

  // Whether the editor is being opened: Enter meanwhile opens no second one.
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
    // The editor is of the workspace that was selected; an operation in it leaves it open.
    if (_editorWorkspace is { } edited && !Context.Workspaces.Same(edited, Context.Workspace)) {
      _editor?.Close();
    }

    // A file that was being read for the editor is of no workspace that is selected now.
    _opening = false;
    _status = null;
    if (Context.CurrentPage == PageId.Tools) {
      LoadStatus();
    }
  }

  public override void OnTick() {
    _editor?.OnTick();
    // The files may change outside the interface, or by a command that failed half way.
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
    string[] labels = [CommonText.WorkspaceSelected, PackageFormat.FileName, ToothCompat.ToothFileName];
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
      // A disabled action is not carried out: its reason is on the page. The files are looked
      // at again, should they have changed a moment ago.
      if (_list.Current.Reason() is null) {
        _list.Current.Run();
      } else {
        LoadStatus();
      }

      return true;
    }

    return _list.OnKey(key);
  }

  /// Reads, in the background, which of the two files the selected workspace has, and whether
  /// it has a server.
  private void LoadStatus() {
    _ticks = 0;
    int read = ++_reads;
    IFileSystem fs = Context.FileSystem;
    string workspace = Context.Workspace;
    ServerStatus? server = _server;
    Context.Background(
        async () => {
          ServerStatus now = await HasServer(fs, workspace, server);
          return (Server: now, Files: new FileStatus(
              fs.File.Exists(fs.Path.Join(workspace, PackageFormat.FileName)),
              fs.File.Exists(fs.Path.Join(workspace, ToothCompat.ToothFileName)),
              now.Server));
        },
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

  /// Why lip pkg migrate fails in the selected workspace, or null: it needs a tooth.json and
  /// no lip.toml (prot/lip-compatibility.7.scd, "lip pkg migrate").
  private string? MigrateReason() =>
      _status switch {
        { LipToml: true } => ToolsText.Exists(PackageFormat.FileName),
        { ToothJson: false } => ToolsText.NoFile(ToothCompat.ToothFileName),
        _ => null,
      };

  /// Why lip pkg export fails in the selected workspace, or null: it needs a server that lip
  /// set up (prot/lip-pkg.1.scd, "lip pkg export").
  private string? ExportReason() => _status is { Server: false } ? ToolsText.NoServer : null;

  /// Whether the state file of the workspace records a server that lip set up; known is what
  /// was found when it was last read, which holds while the file has not changed. A state file
  /// that cannot be read counts as one: the export then says what is wrong with it.
  private static async Task<ServerStatus> HasServer(
      IFileSystem fs, string workspace, ServerStatus? known) {
    string path = fs.Path.Join(workspace, LockStore.LipDirectory, LockStore.FileName);
    IFileInfo file = fs.FileInfo.New(path);
    (DateTime, long)? written = file.Exists ? (file.LastWriteTimeUtc, file.Length) : null;
    if (known is { } status && status.Workspace == workspace && status.Written == written) {
      return status;
    }

    bool server;
    try {
      LockFile? lockFile = written is null ? null : await new LockStore(fs).Load(workspace);
      server = lockFile is { Side: "server" }
          && lockFile.Packages.Any(p => BedrockServer.IsRepository(p.Id));
    }
    catch (Exception ex) when (ex is not OperationCanceledException) {
      server = true;
    }

    return new ServerStatus(workspace, written, server);
  }

  public override void OnTabIn(bool backward) => _editor?.TabIn(backward);

  /// Opens the lip.toml editor: on the file of the selected workspace when it has one, on a
  /// new one otherwise. A file that the editor cannot read is not opened, and the user is told
  /// why.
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

  /// lip pkg migrate: the command asks for what the tooth.json lacks through the interface.
  private void Migrate() {
    LipClient client = Context.Client;
    Context.RunOperation(ToolsText.Migrate, _ => client.Migrate(), done => {
      LoadStatus();
      Context.ShowResult(ToolsText.Migrate, done, ToolsText.Migrated);
    });
  }

  /// lip pkg export: plans the modpack, with the worlds and without them, and shows what it
  /// would share; then asks where to save it, and whether to overwrite a file that is there.
  private void ExportModpack() {
    LipClient client = Context.Client;
    IFileSystem fs = Context.FileSystem;
    string workspace = Context.Workspace;
    string name = fs.Path.GetFileName(fs.Path.TrimEndingDirectorySeparator(workspace));
    _opening = true;
    Context.Background(
        async () => (
            await client.PlanModpack(new ModpackOptions()),
            await client.PlanModpack(new ModpackOptions(NoWorlds: true))),
        plans => {
          _opening = false;
          Context.Show(new ModpackExportDialog(
              plans.Item1, plans.Item2, name,
              (options, plan) => Context.Show(PathPicker.SaveFile(
                  ToolsText.SaveTitle, workspace, plan.DefaultFileName, GameDependency.ModpackExtension,
                  file => SaveModpack(client, options, file)))));
        },
        ex => {
          _opening = false;
          Context.Message(ToolsText.ExportTitle, ex.Message, Theme.Warning);
        });
  }

  /// Writes the modpack to file, once the user agreed to overwrite a file that is there.
  private void SaveModpack(LipClient client, ModpackOptions options, string file) {
    IFileSystem fs = Context.FileSystem;
    Context.Background(
        () => Task.FromResult(fs.File.Exists(file)),
        exists => {
          if (exists) {
            Context.Confirm(
                ToolsText.ExportTitle, ToolsText.Replace(fs.Path.GetFileName(file)),
                CommonText.Overwrite, () => WriteModpack(client, options, file, overwrite: true));
          } else {
            WriteModpack(client, options, file, overwrite: false);
          }
        },
        // The modpack is of the workspace that the client is of, whichever is selected now.
        anyWorkspace: true);
  }

  private void WriteModpack(LipClient client, ModpackOptions options, string file, bool overwrite) {
    IFileSystem fs = Context.FileSystem;
    string? written = null;
    Context.RunOperation(
        ToolsText.ExportTitle,
        async _ => {
          if (!overwrite) {
            written = await client.ExportModpack(options, file, dryRun: false);
            return;
          }

          // lip pkg export writes no file that exists: the modpack is written beside the one
          // that the user agreed to replace, which it replaces only once it is whole.
          string temporary = $"{file}.{Guid.NewGuid():N}.tmp";
          try {
            await client.ExportModpack(options, temporary, dryRun: false);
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

  /// An action of the page: its label and one sentence about it, in the language of the
  /// interface when they are read, what Enter does, and why it cannot be done now, or null.
  private sealed record ToolAction(
      Func<string> Label, Func<string> About, Action Run, Func<string?> Reason);

  /// Whether the selected workspace has a lip.toml, a tooth.json, and a server that lip set up.
  private readonly record struct FileStatus(bool LipToml, bool ToothJson, bool Server);

  /// Whether the state file of a workspace, of the time it was written and the length in
  /// Written (null: there is none), records a server that lip set up.
  private sealed record ServerStatus(string Workspace, (DateTime, long)? Written, bool Server);
}
