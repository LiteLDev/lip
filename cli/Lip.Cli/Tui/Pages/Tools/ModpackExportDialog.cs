using Lip.Cli.Modules.Modpack;
using Lip.Cli.Tui.I18n;
using Lip.Cli.Tui.Widgets;
using Lip.Sdk.Versions;

namespace Lip.Cli.Tui.Pages.Tools;

public sealed class ModpackExportDialog : Dialog {
  private const int Form = 0;
  private const int Summary = 1;
  private const int Buttons = 2;

  private readonly ModpackPlan _plan;
  private readonly string _defaultId;
  private readonly Action<ModpackMeta, IReadOnlyList<string>, string> _chosen;
  private readonly TextRow _name;
  private readonly TextRow _version;
  private readonly ToggleRow _noWorlds;
  private readonly Form _form;
  private readonly TextViewer _summary = new();
  private readonly ButtonRow _buttons;
  private int _focus;
  private string? _error;
  private (bool NoWorlds, Language Language)? _shown;

  public ModpackExportDialog(
      ModpackPlan plan,
      string defaultId,
      string name,
      Action<ModpackMeta, IReadOnlyList<string>, string> chosen) {
    _plan = plan;
    _defaultId = defaultId;
    _chosen = chosen;
    _name = new TextRow(() => ToolsText.Name, name, () => "my-modpack") { Changed = Edited };
    _version = new TextRow(() => ToolsText.Version, "1.0.0", () => "1.0.0") { Changed = Edited };
    _noWorlds = new ToggleRow(() => ToolsText.NoWorlds) { Changed = Edited };
    _form = new Form(_name, _version, _noWorlds);
    _buttons = new ButtonRow(
        new Button(() => ToolsText.SaveAs, Confirm), new Button(() => CommonText.Cancel, Close));
  }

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
      _summary.Lines = Lines(_plan, _noWorlds.On);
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

  private void Move(int step) {
    do {
      _focus = (_focus + step + 3) % 3;
    } while (_focus == Summary && !_summary.Scrollable);

    if (_focus == Form) {
      _form.Focus = step > 0 ? 0 : _form.Fields.Count - 1;
    }
  }

  private void Edited() => _error = null;

  private void Confirm() {
    string version = _version.Value;
    if (Versions.Parse(version) is null) {
      _error = ToolsText.NotAVersion;
      _focus = Form;
      _form.Focus = 1;
      return;
    }

    string name = _name.Value.Length == 0 ? _defaultId[(_defaultId.LastIndexOf('/') + 1)..] : _name.Value;
    List<string> excluded = _noWorlds.On
        ? [.. _plan.Items.Where(i => i.Kind == Kind.World).Select(i => i.Id)]
        : [];
    string defaultFile = $"{_defaultId[(_defaultId.LastIndexOf('/') + 1)..]}-{version}.mcmodpack";
    ModpackMeta meta = new(_defaultId, version, name, "");
    Close();
    _chosen(meta, excluded, defaultFile);
  }

  private static List<StyledLine> Lines(ModpackPlan plan, bool noWorlds) {
    List<StyledLine> lines = [];
    void Group(string title, IEnumerable<string> items) {
      List<string> list = [.. items];
      lines.Add(new StyledLine(ToolsText.Group(title, list.Count), Theme.Strong));
      lines.AddRange(list.Select(item => new StyledLine("  " + item)));
    }

    List<string> pinned = [$"github.com/LiteLDev/minecraft {plan.Game.Patch ?? plan.Game.Release}"];
    if (plan.Loader is { } loader) {
      pinned.Add($"github.com/LiteLDev/LeviLamina {loader}");
    }

    List<string> modFolders = [
      .. plan.Items
          .Where(i => i.Kind == Kind.Mod)
          .Select(i => $"{i.Detail ?? i.Name}/  {ToolsText.Files(i.Files.Count)}"),
    ];
    Dictionary<string, int> bundledModCounts = new(StringComparer.Ordinal);
    List<string> otherFiles = [];
    foreach (ModpackItem file in plan.Items.Where(i => i.Kind == Kind.File)) {
      string path = file.Detail ?? file.Name;
      if (path.StartsWith("mods/", StringComparison.Ordinal)
          && path.IndexOf('/', 5) is int slash and > 5) {
        string folder = path[..slash];
        bundledModCounts[folder] = bundledModCounts.GetValueOrDefault(folder) + 1;
      } else {
        otherFiles.Add(file.Name);
      }
    }

    foreach ((string folder, int count) in bundledModCounts.OrderBy(kv => kv.Key, StringComparer.Ordinal)) {
      modFolders.Add($"{folder}/  {ToolsText.Files(count)}");
    }

    Group(ToolsText.Pinned, pinned);
    Group(ToolsText.Packs, plan.Items
        .Where(i => i.Kind is Kind.BehaviorPack or Kind.ResourcePack or Kind.SkinPack)
        .Select(i => $"{i.Detail ?? i.Name}/  {ToolsText.Files(i.Files.Count)}"));
    Group(ToolsText.Worlds, noWorlds ? [] : plan.Items
        .Where(i => i.Kind == Kind.World)
        .Select(i => $"{i.Detail ?? i.Name}/  {ToolsText.Files(i.Files.Count)}"));
    Group(ToolsText.ModFolders, modFolders);
    Group(ToolsText.OtherFiles, otherFiles);
    Group(ToolsText.ConfigFiles, plan.Items
        .Where(i => i.Kind == Kind.Config)
        .Select(i => i.Name));
    return lines;
  }
}
