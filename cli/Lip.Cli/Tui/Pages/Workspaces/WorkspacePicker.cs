using Lip.Cli.Tui.I18n;
using Lip.Cli.Tui.Widgets;

namespace Lip.Cli.Tui.Pages.Workspaces;

/// The workspace picker, which a page opens with AppContext.ChooseWorkspace: the workspace list
/// of the Workspace page (protocol/lip-tui.1.scd, "Workspaces") in a dialog, for a flow that needs
/// another workspace selected before it goes on. Enter on the selected workspace closes the
/// picker, and so does selecting or adding a workspace.
public sealed class WorkspacePicker : Dialog {
  // The most rows of workspaces that the picker is high enough for.
  private const int MostRows = 14;

  private readonly WorkspaceListView _list;

  public WorkspacePicker() {
    _list = new WorkspaceListView(() => Context, done: Close, onCurrent: Close, modpacks: false);
  }

  public override IReadOnlyList<Hint> Hints =>
      !_list.HasRows ? [CommonText.HintSelect, CommonText.HintClose]
          : _list.OnActions
              ? [CommonText.HintMove, CommonText.HintSelect, CommonText.HintNext,
                CommonText.HintClose]
              : [
                CommonText.HintMove, CommonText.HintActions, CommonText.HintNext,
                .. _list.PageHints, CommonText.HintClose,
              ];

  public override void OnTick() => _list.OnTick();

  public override void Draw(ScreenBuffer screen) {
    _list.Start();
    // The action, a rule, the list, a rule, and two rows about the selected row.
    int rows = Math.Clamp(_list.Rows - 2, 3, MostRows);
    Rect inner = Ui.DialogFrame(screen, WorkspacesText.Title, Ui.DialogWidth(screen), rows + 8);
    if (inner.Height < 1 || inner.Width < 1) {
      return;
    }

    int details = inner.Height >= 6 ? 3 : 0;
    _list.Draw(screen, inner.Shrink(bottom: details), focused: true);
    if (details > 0) {
      int y = inner.Bottom - details;
      screen.Write(inner.X, y, new string('─', inner.Width), Theme.Border);
      List<string> lines = _list.Details(inner.Width);
      for (int i = 0; i < lines.Count && i < details - 1; i++) {
        screen.Write(inner.X, y + 1 + i, lines[i], Theme.Muted, inner.Right);
      }
    }
  }

  public override void OnKey(ConsoleKeyInfo key) {
    _list.Start();
    if (key.Key == ConsoleKey.Escape) {
      Close();
      return;
    }

    if (key.Key == ConsoleKey.Tab) {
      // Round, between the action and the list; Tab does not go to a list without rows.
      _list.OnActions = !_list.OnActions;
      return;
    }

    _list.OnKey(key);
  }
}
