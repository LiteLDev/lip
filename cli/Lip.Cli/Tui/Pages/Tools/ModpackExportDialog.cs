using Lip.Cli.Tui.I18n;
using Lip.Cli.Tui.Widgets;
using Lip.Sdk.Mcmod;
using Lip.Sdk.Modpack;
using Semver;

namespace Lip.Cli.Tui.Pages.Tools;

/// Shows what exporting the workspace as a modpack shares (the dry run of lip pkg export,
/// prot/lip-pkg.1.scd), and lets the user change its name and version and leave out the
/// worlds. The form, the list of what is shared while it scrolls, and the buttons are the areas
/// that ↑↓ and Tab go round; Save as… (or Enter in the form) hands the options and their plan
/// on, Esc or Cancel closes.
public sealed class ModpackExportDialog : Dialog {
  private const int Form = 0;
  private const int Summary = 1;
  private const int Buttons = 2;

  private readonly ModpackPlan _withWorlds;
  private readonly ModpackPlan _withoutWorlds;
  private readonly Action<ModpackOptions, ModpackPlan> _chosen;
  private readonly TextRow _name;
  private readonly TextRow _version;
  private readonly ToggleRow _noWorlds;
  private readonly Form _form;
  private readonly TextViewer _summary = new();
  private readonly ButtonRow _buttons;
  private int _focus;
  private string? _error;
  // What the list of what is shared was written for: whether the worlds are left out, and the
  // language of the interface.
  private (bool NoWorlds, Language Language)? _shown;

  /// withWorlds and withoutWorlds are the plans with the default options and without the
  /// worlds; name is the name that the modpack has by default. chosen gets the options and the
  /// plan of the workspace with them, once the dialog is closed.
  public ModpackExportDialog(
      ModpackPlan withWorlds, ModpackPlan withoutWorlds, string name,
      Action<ModpackOptions, ModpackPlan> chosen) {
    _withWorlds = withWorlds;
    _withoutWorlds = withoutWorlds;
    _chosen = chosen;
    _name = new TextRow(() => ToolsText.Name, name, () => "my-modpack") { Changed = Edited };
    _version = new TextRow(() => ToolsText.Version, withWorlds.Version, () => "1.0.0") {
      Changed = Edited,
    };
    _noWorlds = new ToggleRow(() => ToolsText.NoWorlds) { Changed = Edited };
    _form = new Form(_name, _version, _noWorlds);
    _buttons = new ButtonRow(
        new Button(() => ToolsText.SaveAs, Confirm), new Button(() => CommonText.Cancel, Close));
  }

  private ModpackPlan Plan => _noWorlds.On ? _withoutWorlds : _withWorlds;

  public override IReadOnlyList<Hint> Hints =>
      _focus switch {
        Form => [
          CommonText.HintMoveFields, .. _form.Fields[_form.Focus].Hints, CommonText.HintConfirm,
          CommonText.HintCancel,
        ],
        Summary => [
          CommonText.HintScroll, CommonText.HintNext, CommonText.HintPage, CommonText.HintEnds,
          CommonText.HintCancel,
        ],
        _ => [CommonText.HintSwitch, CommonText.HintSelect, CommonText.HintNext, CommonText.HintCancel],
      };

  public override void Draw(ScreenBuffer screen) {
    if (_shown != (_noWorlds.On, Context.Language)) {
      _shown = (_noWorlds.On, Context.Language);
      _summary.Lines = Lines(Plan);
    }

    int width = Ui.DialogWidth(screen, 96);
    List<string> error = _error is null ? [] : TextWidth.Wrap(_error, width - 4);
    int fixedRows = _form.Fields.Count + error.Count + 1 + 1 + 1;
    Rect inner = Ui.DialogFrame(
        screen, ToolsText.ExportTitle, width,
        fixedRows + _summary.RowsFor(width - 4) + 2 + 1);
    int y = inner.Y;
    _form.Draw(screen, new Rect(inner.X, y, inner.Width, _form.Fields.Count), _focus == Form);
    y += _form.Fields.Count;
    foreach (string line in error) {
      screen.Write(inner.X, y++, line, Theme.Bad, inner.Right);
    }

    screen.Write(inner.X, y++, new string('─', inner.Width), Theme.Border);
    screen.Write(
        inner.X, y++, ToolsText.Shares, _focus == Summary ? Theme.Accent : Theme.Strong,
        inner.Right);
    int rows = Math.Max(1, inner.Bottom - 2 - y);
    _summary.Draw(screen, new Rect(inner.X, y, inner.Width, rows));
    screen.Write(inner.X, inner.Bottom - 2, new string('─', inner.Width), Theme.Border);
    _buttons.Draw(screen, inner.X, inner.Bottom - 1, _focus == Buttons, inner.Right);
    if (_focus == Summary && !_summary.Scrollable) {
      _focus = Buttons;
    }
  }

  public override void OnKey(ConsoleKeyInfo key) {
    if (key.Key == ConsoleKey.Escape) {
      Close();
      return;
    }

    // Tab goes from field to field in the form, and from area to area.
    if (key.Key == ConsoleKey.Tab && (_focus != Form || !_form.OnKey(key))) {
      Move(Ui.IsBackTab(key) ? -1 : 1);
      return;
    }

    switch (_focus) {
      case Form:
        if (key.Key == ConsoleKey.Enter) {
          Confirm();
        } else if (key.Key != ConsoleKey.Tab && !_form.OnKey(key)
            && key.Key is ConsoleKey.DownArrow or ConsoleKey.UpArrow) {
          Move(key.Key == ConsoleKey.UpArrow ? -1 : 1);
        }

        return;
      case Summary:
        if (!_summary.OnKey(key) && key.Key is ConsoleKey.UpArrow or ConsoleKey.DownArrow) {
          Move(key.Key == ConsoleKey.UpArrow ? -1 : 1);
        }

        return;
      default:
        if (!_buttons.OnKey(key) && key.Key == ConsoleKey.UpArrow) {
          Move(-1);
        }

        return;
    }
  }

  /// Moves the focus to the next or the previous area, round; the list of what is shared takes
  /// it only while it scrolls.
  private void Move(int step) {
    do {
      _focus = (_focus + step + 3) % 3;
    } while (_focus == Summary && !_summary.Scrollable);

    if (_focus == Form) {
      _form.Focus = step > 0 ? 0 : _form.Fields.Count - 1;
    }
  }

  private void Edited() => _error = null;

  /// Hands the options on, unless the version is not one.
  private void Confirm() {
    string version = _version.Value;
    if (!SemVersion.TryParse(version, SemVersionStyles.Strict, out _)) {
      _error = ToolsText.NotAVersion;
      _focus = Form;
      _form.Focus = 1;
      return;
    }

    string? name = _name.Value.Length == 0 ? null : _name.Value;
    ModpackPlan plan = Plan with { Version = version };
    Close();
    _chosen(new ModpackOptions(Version: version, Name: name, NoWorlds: _noWorlds.On), plan);
  }

  /// What the plan shares, by group: the heading of each with how many it has, then them.
  private static List<StyledLine> Lines(ModpackPlan plan) {
    List<StyledLine> lines = [];
    void Group(string title, IEnumerable<string> items) {
      List<string> list = [.. items];
      lines.Add(new StyledLine(ToolsText.Group(title, list.Count), Theme.Strong));
      lines.AddRange(list.Select(item => new StyledLine("  " + item)));
    }

    Group(ToolsText.Pinned, plan.Pinned.Select(p => $"{p.Identity} {p.Version}"));
    Group(ToolsText.Packs, plan.Packs.Select(d => $"{d.Path}/  {ToolsText.Files(d.Files.Count)}"));
    Group(ToolsText.Addons, plan.Addons.Select(a => $"{InternalPackages.Display(a.Id)}  "
        + string.Join(", ", a.Packs.Select(p => p.Path + "/"))));
    Group(ToolsText.Worlds, plan.Worlds.Select(d => $"{d.Path}/  {ToolsText.Files(d.Files.Count)}"));
    Group(ToolsText.ModFolders, plan.BundledModDirectories.Select(
        d => $"{d}/  {ToolsText.Files(plan.FilesIn(d))}"));
    Group(ToolsText.OtherFiles, plan.Files
        .Where(f => !plan.BundledModDirectories.Any(
            d => f.Path.StartsWith(d + "/", StringComparison.Ordinal)))
        .Select(f => f.Path));
    Group(ToolsText.ConfigFiles, plan.Configs.Select(f => f.Path));
    return lines;
  }
}
