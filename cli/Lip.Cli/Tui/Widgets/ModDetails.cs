using System.Globalization;
using Lip.Cli.Modules.Catalog;
using Lip.Cli.Tui.I18n;
using Lip.Cli.Tui.Pages.GetMods;

namespace Lip.Cli.Tui.Widgets;

/// The details of a mod of the catalogue (Lip.Sdk.Catalog.Package & Detail).
public sealed class ModDetails {
  private Package? _mod;
  private Detail? _detail;
  private bool _failed;
  private List<StyledLine> _lines = [];
  private (Package Mod, Detail? Detail, bool Failed, int Width, bool Spaced,
      Language Language)? _linesOf;
  private int _top;
  private int _rows = 1;

  public bool Spaced { get; set; } = true;

  public bool Scrollable => _lines.Count > _rows;

  public bool AtStart => _top == 0;

  public IReadOnlyList<Hint> Hints => Scrollable ? [CommonText.HintScroll] : [];

  public IReadOnlyList<Hint> PageHints =>
      Scrollable ? [CommonText.HintPage, CommonText.HintEnds] : [];

  public void Show(Package? mod, Detail? detail = null, bool failed = false) {
    if (mod?.Identifier != _mod?.Identifier) {
      _top = 0;
    }

    _mod = mod;
    _detail = detail;
    _failed = failed;
  }

  public void ScrollToStart() => _top = 0;

  public int RowsFor(int width) {
    Build(width);
    return _lines.Count;
  }

  public bool OnKey(ConsoleKeyInfo key) {
    if (!Scrollable) {
      return false;
    }

    int last = _lines.Count - _rows;
    int top = Math.Clamp(_top, 0, last);
    int? moved = key.Key switch {
      ConsoleKey.UpArrow => top - 1,
      ConsoleKey.DownArrow => top + 1,
      ConsoleKey.PageUp => top - _rows,
      ConsoleKey.PageDown => top + _rows,
      ConsoleKey.Home => 0,
      ConsoleKey.End => last,
      _ => null,
    };
    if (moved is not { } to) {
      return false;
    }

    _top = Math.Clamp(to, 0, last);
    return true;
  }

  public void Draw(ScreenBuffer screen, Rect rect) {
    _rows = Math.Max(1, rect.Height);
    if (rect.Height < 1 || rect.Width < 2) {
      _lines = [];
      _linesOf = null;
      return;
    }

    Build(rect.Width);
    _top = Math.Clamp(_top, 0, Math.Max(0, _lines.Count - _rows));
    for (int i = 0; i < _rows && _top + i < _lines.Count; i++) {
      screen.Write(rect.X, rect.Y + i, _lines[_top + i], rect.Right - 1);
    }

    Ui.ScrollMarks(screen, rect, _top > 0, _top + _rows < _lines.Count);
  }

  private void Build(int width) {
    if (_mod is null) {
      _lines = [];
      _linesOf = null;
      return;
    }

    (Package, Detail?, bool, int, bool, Language) of =
        (_mod, _detail, _failed, width - 1, Spaced, L.Current);
    if (_linesOf != of) {
      _linesOf = of;
      _lines = Lines(_mod, _detail, _failed, width - 1, Spaced);
    }
  }

  public static bool IsCurseForge(Package mod) =>
      mod.Identifier.StartsWith("curseforge.com/", StringComparison.OrdinalIgnoreCase);

  public static string Latest(Detail? detail, bool failed) =>
      detail is not null
          ? (detail.Latest?.Version ?? detail.Versions.FirstOrDefault()?.Version ?? "—")
              + (detail.Latest?.Variant is { Length: > 0 } variant ? $" #{variant}" : "")
          : failed ? "—" : CommonText.Loading;

  public static string Categories(Package mod) => IsCurseForge(mod) ? ""
      : string.Join(", ", Catalog.Categories(mod).Select(category => category switch {
        "modpack" => ModDetailsText.Modpack,
        "library" => ModDetailsText.Library,
        "addon" => ModDetailsText.Addon,
        "world" => ModDetailsText.World,
        _ => "",
      }).Where(label => label.Length > 0));

  public static string? PickReadme(Detail detail, string language) {
    string[] wanted = language switch {
      "zh-Hans" => ["zh-Hans", "zh-Hant"],
      "zh-Hant" => ["zh-Hant", "zh-Hans"],
      _ => [language],
    };
    foreach (string lang in wanted) {
      if (detail.Readmes.FirstOrDefault(
          r => string.Equals(r.Lang, lang, StringComparison.OrdinalIgnoreCase)) is { } hit) {
        return hit.Text;
      }
    }

    if (language.StartsWith("zh", StringComparison.Ordinal)
        && detail.Readmes.FirstOrDefault(r =>
            string.Equals(r.Lang, "zh", StringComparison.OrdinalIgnoreCase)
            || r.Lang.StartsWith("zh-", StringComparison.OrdinalIgnoreCase)
            || r.Lang.StartsWith("zh_", StringComparison.OrdinalIgnoreCase)) is { } zh) {
      return zh.Text;
    }

    return detail.Readmes.FirstOrDefault()?.Text;
  }

  public static DateTimeOffset? ParseTimestamp(string? text) =>
      DateTimeOffset.TryParse(
          text, CultureInfo.InvariantCulture,
          DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal,
          out DateTimeOffset dt)
          ? dt
          : null;

  public static List<StyledLine> Lines(
      Package mod, Detail? detail, bool failed, int width, bool spaced = true) {
    width = Math.Max(8, width);
    List<StyledLine> lines = [];
    if (mod.Description.Length > 0) {
      lines.AddRange(TextWidth.Wrap(mod.Description, width).Select(row => new StyledLine(row)));
      if (spaced) {
        lines.Add(new StyledLine());
      }
    }

    bool cf = IsCurseForge(mod);
    IReadOnlyList<string> gameVersions = mod.Games?.Server ?? [];
    IEnumerable<string> tags = Catalog.Facets([mod]).Tags
        .Select(tag => ModDetailsText.Tag(tag, CatalogFilters.TagLabel(tag)));
    List<(string Name, string Value, Style Style)> fields = [
      (ModDetailsText.Author, mod.Owner, Theme.Accent),
      (
        ModDetailsText.Source,
        cf ? ModDetailsText.SourceName(CatalogSource.CurseForge) : "",
        default),
      (
        ModDetailsText.Downloads, mod.Downloads is > 0 and { } count ? Cells.Count(count) : "",
        default),
      (ModDetailsText.Heat, mod.Heat > 0 ? Cells.Count(mod.Heat) : "", Theme.Warning),
      (ModDetailsText.Id, mod.Identifier, default),
      (ModDetailsText.Latest, Latest(detail, failed), default),
      (ModDetailsText.Platform, string.Join(", ", mod.Platform), default),
      (
        ModDetailsText.Game,
        string.Join(", ", gameVersions.Take(3)) + (gameVersions.Count > 3 ? ", …" : ""),
        default),
      (ModDetailsText.Category, Categories(mod), Theme.Tag),
      (ModDetailsText.Tags, string.Join(", ", tags), Theme.Tag),
      (
        ModDetailsText.License,
        cf ? "" : (string.IsNullOrEmpty(mod.License) ? ModDetailsText.None : mod.License),
        default),
      (
        ModDetailsText.Depends,
        string.Join(", ", mod.Deps.Select(d => $"{Cells.BareName(d.Key)} {d.Value}")),
        default),
      (ModDetailsText.Updated, Cells.Day(ParseTimestamp(mod.Updated)), default),
    ];
    int names = fields.Max(field => TextWidth.Of(field.Name)) + 2;
    foreach ((string name, string value, Style style) in fields.Where(f => f.Value.Length > 0)) {
      List<string> rows = TextWidth.Wrap(value, Math.Max(4, width - names));
      for (int i = 0; i < rows.Count; i++) {
        lines.Add(new StyledLine()
            .Add(Cells.Pad(i == 0 ? name : "", names), Theme.Muted)
            .Add(rows[i], style));
      }
    }

    return lines;
  }
}

public sealed class ModDetailsDialog : Dialog {
  private readonly Package _mod;
  private readonly ModDetails _details = new();
  private readonly ButtonRow _buttons;
  private readonly CancellationTokenSource _closed = new();
  private Detail? _detail;
  private bool _failed;
  private bool _reading;

  public ModDetailsDialog(Package mod, Detail? detail = null) {
    _mod = mod;
    _detail = detail;
    _buttons = new ButtonRow(
        new Button(() => ModDetailsText.Readme, ShowReadme),
        new Button(() => ModDetailsText.OpenInBrowser, () => Context.OpenUrl(_mod.Url)) {
          Enabled = () => _mod.Url.Length > 0,
        },
        new Button(() => CommonText.Close, Leave));
  }

  private void Leave() {
    _closed.Cancel();
    Close();
  }

  public override IReadOnlyList<Hint> Hints => [
    CommonText.HintSwitchButtons, CommonText.HintSelect, .. _details.Hints,
    .. _details.PageHints, CommonText.HintClose,
  ];

  public override void Draw(ScreenBuffer screen) {
    Read();
    _details.Show(_mod, _detail, _failed);
    int width = Ui.DialogWidth(screen, 76);
    Rect inner = Ui.DialogFrame(screen, _mod.Name, width, _details.RowsFor(width - 4) + 4);
    _details.Draw(screen, inner.Shrink(bottom: 2));
    _buttons.Draw(screen, inner.X, inner.Bottom - 1, true, inner.Right);
  }

  public override void OnKey(ConsoleKeyInfo key) {
    if (key.Key == ConsoleKey.Escape) {
      Leave();
      return;
    }

    if (key.Key == ConsoleKey.Tab) {
      ConsoleKey step = Ui.IsBackTab(key) ? ConsoleKey.LeftArrow : ConsoleKey.RightArrow;
      if (!_buttons.OnKey(new ConsoleKeyInfo('\0', step, false, false, false))) {
        ConsoleKey back = Ui.IsBackTab(key) ? ConsoleKey.RightArrow : ConsoleKey.LeftArrow;
        while (_buttons.OnKey(new ConsoleKeyInfo('\0', back, false, false, false))) {
        }
      }

      return;
    }

    if (!_buttons.OnKey(key)) {
      _details.OnKey(key);
    }
  }

  private void Read() {
    if (_reading || _detail is not null) {
      return;
    }

    _reading = true;
    CatalogClient catalog = Context.Catalog;
    string id = _mod.Identifier;
    CancellationToken closed = _closed.Token;
    Context.Background(
        () => catalog.DetailAsync(id, closed),
        detail => _detail = detail,
        _ => _failed = true,
        anyWorkspace: true);
  }

  private void ShowReadme() {
    if (_detail is not null) {
      string readme = ModDetails.PickReadme(_detail, Languages.Code(L.Current))
          ?? ModDetailsText.NoReadme;
      Context.Show(new ViewerDialog(_mod.Name, readme));
    } else if (_failed) {
      Context.Toast(ModDetailsText.NoFile, ToastKind.Bad);
    } else {
      Context.Toast(CommonText.Loading);
    }
  }
}
