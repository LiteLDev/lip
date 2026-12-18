using Lip.Cli.Host;
using Lip.Cli.Modules.Catalog;
using Lip.Cli.Tui.I18n;
using Lip.Cli.Tui.Widgets;
using Lip.Sdk;
using Lip.Sdk.Engine;
using Lip.Sdk.Ids;

namespace Lip.Cli.Tui.Pages.GetMods;

public sealed class LinkDialog : Dialog {
  private const int InstallButton = 0;
  private const int ChooseButton = 1;
  private const int CancelButton = 2;

  private readonly DeepLink _link;
  private readonly TextViewer _viewer = new();
  private bool _started;
  private bool _reading = true;
  private Package? _mod;
  private Detail? _detail;
  private string? _catalogError;
  private int _button = -1;
  private string? _checkedFor;
  private bool _listed;

  public LinkDialog(DeepLink link) {
    _link = link;
  }

  public override IReadOnlyList<Hint> Hints => [
    CommonText.HintSwitchButtons, CommonText.HintSelect, .. _viewer.Hints, CommonText.HintCancel,
  ];

  private bool Ready => !_reading && WorkspaceChosen;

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

  public override void OnTick() => Start();

  private void Start() {
    if (_started) {
      return;
    }

    _started = true;
    CatalogClient catalog = Context.Catalog;
    string path = _link.ModulePath;
    string key = Ids.PackageKey(path);
    Context.Background(
        async () => {
          CatalogIndex index = await catalog.LoadAsync(refresh: false);
          Package? mod = index.Packages.FirstOrDefault(p => Ids.PackageKey(p.Identifier) == key);
          Detail? detail = null;
          if (mod is not null) {
            try {
              detail = await catalog.DetailAsync(mod.Identifier);
            }
            catch (LipException) {
            }
          }

          return (mod, detail);
        },
        found => {
          (_mod, _detail) = found;
          _reading = false;
        },
        ex => {
          _catalogError = ex.Message;
          _reading = false;
        },
        anyWorkspace: true);
  }

  public override void Draw(ScreenBuffer screen) {
    Start();
    _viewer.Lines = Lines();
    if (_button < 0 && !_reading) {
      _button = !WorkspaceChosen ? ChooseButton : _mod is null ? CancelButton : InstallButton;
    }

    string[] buttons = [LinkText.InstallButton, LinkText.ChooseWorkspace, CommonText.Cancel];
    int width = Ui.DialogWidth(screen, 84);
    Rect inner = Ui.DialogFrame(
        screen, LinkText.Title, width, _viewer.RowsFor(width - 4) + 4,
        _mod is null && !_reading ? Theme.Bad : null);
    _viewer.Draw(screen, inner.Shrink(bottom: 2));
    int x = inner.X;
    int selected = Math.Max(0, _button);
    for (int i = 0; i < buttons.Length; i++) {
      Style style = i == selected ? Theme.Selected
          : i == InstallButton && !Ready ? Theme.Muted
          : default;
      x = screen.Write(x, inner.Bottom - 1, $"[ {buttons[i]} ]", style, inner.Right) + 1;
    }
  }

  private List<StyledLine> Lines() {
    List<StyledLine> lines = [new StyledLine(LinkText.Asked, Theme.Warning), new StyledLine()];
    void Row(string label, string value, Style style = default) =>
        lines.Add(new StyledLine().Add(Cells.Pad(label, 10), Theme.Muted).Add(value, style));

    string? linkVersion = _link.Version.Length == 0 ? null : _link.Version;
    Row(LinkText.Package, _link.PackageArgument(), Theme.Strong);
    Row(LinkText.Name, _mod?.Name ?? (_reading ? "…" : LinkText.Unknown));
    Row(LinkText.Author, _mod is { Owner.Length: > 0 } ? _mod.Owner
        : _reading ? "…" : LinkText.Unknown);
    Row(LinkText.Version, linkVersion ?? LinkText.Latest(_detail?.Latest?.Version));
    Row(LinkText.Variant, _link.Variant == "" ? GetModsText.DefaultVariant : _link.Variant);
    Row(LinkText.Dependencies, Dependencies());
    if (WorkspaceChosen) {
      Row(LinkText.Workspace, Context.Workspace, Theme.Accent);
    } else {
      Row(LinkText.Workspace, LinkText.NoWorkspace, Theme.Bad);
    }

    lines.Add(new StyledLine());
    if (_reading) {
      lines.Add(new StyledLine(CommonText.Loading, Theme.Muted));
    } else if (_catalogError is { } error) {
      lines.Add(new StyledLine(LinkText.CatalogueUnreadable(error), Theme.Bad));
    } else if (_mod is null) {
      lines.Add(new StyledLine(LinkText.NotListed, Theme.Bad));
    } else {
      lines.Add(new StyledLine(LinkText.Listed, Theme.Good));
      if (linkVersion is { } version && _detail is { Versions.Count: > 0 } detail
          && !detail.Versions.Any(v => v.Version == version)) {
        lines.Add(new StyledLine(LinkText.VersionNotListed(version), Theme.Warning));
      }
    }

    lines.Add(new StyledLine(LinkText.PlanFollows, Theme.Muted));
    return lines;
  }

  private string Dependencies() {
    if (_reading) {
      return "…";
    }

    IReadOnlyDictionary<string, string>? needs = null;
    string? linkVersion = _link.Version.Length == 0 ? null : _link.Version;
    string? version = linkVersion ?? _detail?.Latest?.Version;
    if (_detail?.Versions.FirstOrDefault(v => v.Version == version) is { } dv
        && dv.Variants.TryGetValue(_link.Variant, out IReadOnlyList<Entry>? entries)) {
      Dictionary<string, string> all = new(StringComparer.OrdinalIgnoreCase);
      foreach (Entry e in entries.Where(e => e.Side == "server")) {
        foreach ((string id, string range) in e.Deps) {
          if (!id.StartsWith('@')) {
            all.TryAdd(id, range);
          }
        }
      }

      needs = all;
    } else if (_mod is not null && linkVersion is null && _link.Variant == "") {
      needs = _mod.Deps;
    }

    return needs is null ? LinkText.Unknown
        : needs.Count == 0 ? LinkText.None
        : string.Join(", ", needs.Select(
            pair => $"{GameSetup.Abbreviate(pair.Key)} {pair.Value}".TrimEnd()));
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
        Context.ChooseWorkspace();
        return;
      case CancelButton:
        Close();
        return;
    }

    if (_reading) {
      Context.Toast(CommonText.Loading);
      return;
    }

    if (!WorkspaceChosen) {
      Context.Toast(LinkText.NoWorkspace, ToastKind.Bad);
      Context.ChooseWorkspace();
      return;
    }

    string package = _link.PackageArgument();
    string title = GetModsText.InstallTitle(package);
    if (Context.RefuseWhileServerRuns(title)) {
      return;
    }

    AppContext context = Context;
    bool setsUp = _mod?.Modpack == true;
    Close();
    LipWorkspace client = context.Client;
    context.RunOperation(
        title,
        async ct => await (await client.OpenEngineAsync(ct)).GameAsync(ct),
        game => {
          if (game is null && !setsUp) {
            context.Confirm(
                title, GetModsText.NoServer, CommonText.SetUpServer,
                () => context.Navigate(PageId.Server, PageRequest.SetUpServer));
            return;
          }

          context.PlanAndRun(
              title,
              async run => {
                if (run.DryRun) {
                  return PlanOutcome.Of(await run.Engine.PlanAsync([package], update: false, run.Token));
                }

                LipClients.UseOptions(client, false, false, GameConsent.License, run.AcceptEula);
                try {
                  bool ignore = await client.IgnoreScriptsAsync(false, run.Token);
                  await run.Engine.InstallAsync(
                      [package], new OperationOptions(DryRun: false, IgnoreScripts: ignore), run.Token);
                  return PlanOutcome.Empty;
                }
                finally {
                  LipClients.UseOptions(client, false, false);
                }
              });
        });
  }
}
