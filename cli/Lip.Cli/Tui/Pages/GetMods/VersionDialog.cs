using Lip.Cli.Host;
using Lip.Cli.Modules.Catalog;
using Lip.Cli.Tui.I18n;
using Lip.Cli.Tui.Widgets;
using Lip.Sdk.Versions;

namespace Lip.Cli.Tui.Pages.GetMods;

/// The game and LeviLamina installed in a workspace, for filtering catalogue versions.
public sealed record WorkspaceTarget(GameVersion? Game, string? Loader);

public sealed class VersionDialog : Dialog {
  private sealed record Row(DetailVersion? Version);

  private readonly Package _mod;
  private readonly Detail? _detail;
  private readonly WorkspaceTarget _workspace;
  private readonly IReadOnlyList<string> _variants;
  private readonly Action<string> _install;
  private readonly ListView<Row> _list;
  private int _variant;
  private bool _onTabs;

  public VersionDialog(
      Package mod, Detail? detail, WorkspaceTarget workspace, Action<string> install) {
    _mod = mod;
    _detail = detail;
    _workspace = workspace;
    _install = install;
    _variants = ServerVariants(detail);
    int latest = Math.Max(0, _variants.ToList().IndexOf(detail?.Latest?.Variant ?? ""));
    int fits = Enumerable.Range(0, _variants.Count).FirstOrDefault(i => MatchingVersions(i).Count > 0, -1);
    _variant = MatchingVersions(latest).Count > 0 || fits < 0 ? latest : fits;
    _list = new ListView<Row>(Render) { Wrap = !Switchable };
    Refresh();
  }

  public override IReadOnlyList<Hint> Hints => _onTabs
      ? [CommonText.HintChange, new Hint("↓/Tab", CommonText.HintNext.Text), CommonText.HintClose]
      : [
        CommonText.HintMove,
        CommonText.HintSelect,
        .. Switchable ? [GetModsText.HintVariant, CommonText.HintNext] : (Hint[])[],
        .. _list.PageHints,
        CommonText.HintClose,
      ];

  private string Variant => _variants[_variant];

  private bool Tabs => _variants.Count > 1 || _variants[0].Length > 0;

  private bool Switchable => _variants.Count > 1;

  private bool Unfiltered => _workspace.Game is null;

  private static IReadOnlyList<string> ServerVariants(Detail? detail) {
    if (detail is null) {
      return [""];
    }

    List<string> variants = [
      .. detail.Versions
          .SelectMany(v => Catalog.OfferedVariants(v, "server", ""))
          .Distinct(StringComparer.Ordinal)
          .OrderBy(v => v.Length == 0 ? 0 : 1),
    ];
    return variants.Count == 0 ? [""] : variants;
  }

  private IReadOnlyList<DetailVersion> MatchingVersions(int variant) {
    if (_detail is null) {
      return [];
    }

    string vName = _variants[variant];
    return Unfiltered
        ? [.. _detail.Versions.Where(v => SetsUp(v, vName))]
        : [.. _detail.Versions.Where(v => Catalog.Fits(v, vName, _workspace.Game, _workspace.Loader))];
  }

  private static bool SetsUp(DetailVersion version, string variant) =>
      Catalog.OfferedVariants(version, "server", "").Contains(variant)
      && (version.Variants.Count == 0
          || (version.Variants.TryGetValue(variant, out IReadOnlyList<Entry>? entries)
              && entries.Any(e => e.Side == "server"
                  && (e.Platform.Length == 0 || e.Platform == GameSetup.ServerPlatform)
                  && e.Deps.Keys.Any(GameSetup.IsGameId))));

  private static bool NeedsLoader(Detail detail, string variant) =>
      detail.Versions.Any(v =>
          v.Variants.TryGetValue(variant, out IReadOnlyList<Entry>? entries)
          && entries.Any(e => e.Side == "server"
              && e.Deps.Keys.Any(GameSetup.IsLoaderRepository)));

  private string PackageArg(string? version) =>
      _mod.Identifier + (Variant.Length == 0 ? "" : "#" + Variant)
          + (version is null ? "" : "@" + version);

  private (string Text, Style Style)? Note() {
    if (_detail is null) {
      return (ModDetailsText.NoFile, Theme.Muted);
    }

    if (Unfiltered || _list.Items.Count > 1
        || !_detail.Versions.Any(v => Catalog.OfferedVariants(v, "server", "").Contains(Variant))) {
      return null;
    }

    string game = _workspace.Game?.Patch ?? _workspace.Game?.Release ?? "";
    return (
        !NeedsLoader(_detail, Variant) ? GetModsText.NoVersionForGame(game)
            : _workspace.Loader is { } loader ? GetModsText.NoVersionForLoader(loader)
            : GetModsText.NoVersionWithoutLoader(game),
        Theme.Warning);
  }

  public override void Draw(ScreenBuffer screen) {
    int width = Ui.DialogWidth(screen, 64);
    (string Text, Style Style)? note = Note();
    List<string> noteRows = note is null ? [] : TextWidth.Wrap(note.Value.Text, width - 4);
    int above = (Tabs ? 2 : 0) + noteRows.Count;
    Rect inner = Ui.DialogFrame(screen, _mod.Name, width, above + _list.Items.Count + 4);
    int y = inner.Y;
    if (Tabs) {
      DrawTabs(screen, inner.X, y, inner.Width);
      screen.Write(inner.X, y + 1, new string('─', inner.Width), Theme.Border);
      y += 2;
    }

    foreach (string row in noteRows) {
      screen.Write(inner.X, y++, row, note!.Value.Style, inner.Right);
    }

    _list.Draw(
        screen, new Rect(inner.X, y, inner.Width, Math.Max(0, inner.Bottom - 2 - y)), !_onTabs);
    screen.Write(inner.X, inner.Bottom - 2, new string('─', inner.Width), Theme.Border);
    screen.WriteFit(
        inner.X, inner.Bottom - 1, inner.Width,
        _list.Current.Version is { } version ? PackageArg(version.Version) : PackageArg(null) + "@…",
        Theme.Muted);
  }

  private void DrawTabs(ScreenBuffer screen, int x, int y, int width) {
    List<string> cells = [
      .. _variants.Select((variant, i) => {
        string name = variant.Length == 0 ? GetModsText.DefaultVariant : variant;
        return i == _variant ? $"[{name}]" : $" {name} ";
      }),
    ];
    int[] widths = [.. cells.Select(TextWidth.Of)];
    Style Of(int i) => i != _variant ? default : _onTabs ? Theme.Selected : Theme.Accent;
    if (widths.Sum() <= width) {
      for (int i = 0; i < cells.Count; i++) {
        x = screen.Write(x, y, cells[i], Of(i));
      }

      return;
    }

    int room = Math.Max(1, width - 4);
    int first = 0;
    while (first < _variant && widths[first.._variant].Sum() + widths[_variant] > room) {
      first++;
    }

    while (first > 0 && widths[(first - 1)..].Sum() <= room) {
      first--;
    }

    int at = x + 2;
    int end = x + 2 + room;
    int shown = first;
    for (; shown < cells.Count; shown++) {
      if (widths[shown] > end - at) {
        if (shown == first || end - at >= 4) {
          screen.Write(at, y, TextWidth.Fit(cells[shown], end - at), Of(shown));
        }

        break;
      }

      at = screen.Write(at, y, cells[shown], Of(shown));
    }

    if (first > 0) {
      screen.Write(x, y, "‹", Theme.Muted);
    }

    if (shown < cells.Count) {
      screen.Write(x + width - 1, y, "›", Theme.Muted);
    }
  }

  public override void OnKey(ConsoleKeyInfo key) {
    switch (key.Key) {
      case ConsoleKey.Escape:
        Close();
        return;
      case ConsoleKey.Tab when Switchable:
        _onTabs = !_onTabs;
        return;
      case ConsoleKey.LeftArrow when Switchable:
        Switch(_variants.Count - 1);
        return;
      case ConsoleKey.RightArrow when Switchable:
        Switch(1);
        return;
    }

    if (_onTabs) {
      if (key.Key == ConsoleKey.DownArrow) {
        _onTabs = false;
        _list.Selected = 0;
      }

      return;
    }

    switch (key.Key) {
      case ConsoleKey.Enter or ConsoleKey.Spacebar:
        if (_list.Current.Version is { } version) {
          Close();
          _install(PackageArg(version.Version));
        } else {
          Custom();
        }

        return;
      case ConsoleKey.UpArrow when Switchable && _list.Selected == 0:
        _onTabs = true;
        return;
    }

    _list.OnKey(key);
  }

  private void Switch(int step) {
    _variant = (_variant + step) % _variants.Count;
    Refresh();
  }

  private void Refresh() {
    IReadOnlyList<DetailVersion> versions = MatchingVersions(_variant);
    _list.Items = [.. versions.Select(version => new Row(version)), new Row(null)];
    DetailVersion? latest = versions.FirstOrDefault(v => Versions.IsStable(v.Version))
        ?? versions.FirstOrDefault();
    _list.Selected = latest is null ? 0 : versions.ToList().IndexOf(latest);
  }

  private static StyledLine Render(Row row) =>
      row.Version is not { } version
          ? new StyledLine(GetModsText.Custom)
          : new StyledLine()
              .Add(Cells.Pad(version.Version, 22) + " ")
              .Add(Cells.Pad(Cells.Date(ModDetails.ParseTimestamp(version.Released)), 12), Theme.Muted)
              .Add(Versions.IsPrerelease(version.Version) ? GetModsText.Prerelease : "", Theme.Warning);

  private void Custom() {
    AppContext context = Context;
    string package = PackageArg(null);
    Close();
    context.Show(new PromptDialog(
        GetModsText.CustomTitle,
        [new PromptField(package + "@", "", GetModsText.CustomExample)],
        values => _install($"{package}@{values[0].TrimStart('@')}"),
        () => context.Show(this),
        values => values[0].TrimStart('@').Length == 0 ? CommonText.Required : null));
  }
}
