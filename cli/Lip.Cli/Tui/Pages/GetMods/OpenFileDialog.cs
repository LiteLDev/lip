using Lip.Cli.Tui.I18n;
using Lip.Cli.Tui.Widgets;
using Lip.Core.Catalog;
using Lip.Core.PublicApi;

namespace Lip.Cli.Tui.Pages.GetMods;

/// What lip --open opens for a file that is no modpack file (protocol/lip-uri.md, "Opening a
/// file"), such as a .mcmod file: the file, and the folder to install it into, which the user
/// chooses here. [Install…] carries out lip install of the file as every workspace operation
/// goes, with its plan to apply or cancel; nothing is installed before. Esc, and [Cancel],
/// close the dialog and install nothing.
public sealed class OpenFileDialog : Dialog {
  private const int InstallButton = 0;
  private const int ChooseButton = 1;
  private const int CancelButton = 2;

  private readonly string _file;
  private readonly TextViewer _viewer = new();
  private int _button = -1;
  // Whether the selected workspace is one of the workspace list, and which workspace that was
  // found for: opening a file starts the interface on a folder that it did not add to the list.
  private string? _checkedFor;
  private bool _listed;

  /// file: the absolute path of the file.
  public OpenFileDialog(string file) {
    _file = file;
  }

  public override IReadOnlyList<Hint> Hints => [
    CommonText.HintSwitchButtons, CommonText.HintSelect, .. _viewer.Hints, CommonText.HintCancel,
  ];

  private bool WorkspaceChosen {
    get {
      if (_checkedFor != Context.Workspace) {
        _checkedFor = Context.Workspace;
        try {
          _listed = Context.Workspaces.Read().Any(w => Context.Workspaces.Same(w, _checkedFor));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) {
          _listed = false;
        }
      }

      return _listed;
    }
  }

  public override void Draw(ScreenBuffer screen) {
    _viewer.Lines = Lines();
    if (_button < 0) {
      _button = WorkspaceChosen ? InstallButton : ChooseButton;
    }

    string[] buttons = [LinkText.InstallButton, LinkText.ChooseWorkspace, CommonText.Cancel];
    int width = Ui.DialogWidth(screen, 84);
    Rect inner = Ui.DialogFrame(
        screen, LinkText.FileTitle, width, _viewer.RowsFor(width - 4) + 4, null);
    _viewer.Draw(screen, inner.Shrink(bottom: 2));
    int x = inner.X;
    int selected = Math.Max(0, _button);
    for (int i = 0; i < buttons.Length; i++) {
      Style style = i == selected ? Theme.Selected
          : i == InstallButton && !WorkspaceChosen ? Theme.Muted
          : default;
      x = screen.Write(x, inner.Bottom - 1, $"[ {buttons[i]} ]", style, inner.Right) + 1;
    }
  }

  private List<StyledLine> Lines() {
    List<StyledLine> lines =
        [new StyledLine(LinkText.FileAsked, Theme.Warning), new StyledLine()];
    void Row(string label, string value, Style style = default) =>
        lines.Add(new StyledLine().Add(Cells.Pad(label, 10), Theme.Muted).Add(value, style));

    Row(LinkText.File, _file, Theme.Strong);
    if (WorkspaceChosen) {
      Row(LinkText.Workspace, Context.Workspace, Theme.Accent);
    } else {
      Row(LinkText.Workspace, LinkText.NoWorkspace, Theme.Bad);
    }

    lines.Add(new StyledLine());
    lines.Add(new StyledLine(LinkText.PlanFollows, Theme.Muted));
    return lines;
  }

  public override void OnKey(ConsoleKeyInfo key) {
    int selected = Math.Max(0, _button);
    switch (key.Key) {
      case ConsoleKey.Escape:
        Close();
        return;
      case ConsoleKey.Enter or ConsoleKey.Spacebar:
        Press(selected);
        return;
      case ConsoleKey.LeftArrow:
        _button = Math.Max(0, selected - 1);
        return;
      case ConsoleKey.RightArrow:
        _button = Math.Min(CancelButton, selected + 1);
        return;
      case ConsoleKey.Tab:
        _button = (selected + (Ui.IsBackTab(key) ? CancelButton : 1)) % (CancelButton + 1);
        return;
    }

    _viewer.OnKey(key);
  }

  private void Press(int button) {
    switch (button) {
      case ChooseButton:
        // The picker opens above this dialog, which shows the folder chosen once it closes.
        Context.ChooseWorkspace();
        return;
      case CancelButton:
        Close();
        return;
    }

    if (!WorkspaceChosen) {
      Context.Toast(LinkText.NoWorkspace, ToastKind.Bad);
      Context.ChooseWorkspace();
      return;
    }

    string title = GetModsText.InstallTitle(Context.FileSystem.Path.GetFileName(_file));
    if (Context.RefuseWhileServerRuns(title)) {
      return;
    }

    AppContext context = Context;
    string package = _file;
    Close();
    // A workspace without a game is offered a server instead, as Resources does.
    LipClient client = context.Client;
    context.RunOperation(
        title,
        async _ => CatalogWorkspace.Of(await client.ListPackages()),
        workspace => {
          if (workspace.Game is null) {
            context.Confirm(
                title, GetModsText.NoServer, CommonText.SetUpServer,
                () => context.Navigate(PageId.Server, PageRequest.SetUpServer));
            return;
          }

          context.PlanAndRun(
              title,
              run => client.Install(
                  [package], run.DryRun, run.Token, run.AcceptEula, confirmed: true,
                  run.Session));
        });
  }
}
