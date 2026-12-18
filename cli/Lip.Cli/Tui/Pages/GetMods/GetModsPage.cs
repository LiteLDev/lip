using Lip.Cli.Host;
using Lip.Cli.Modules.Catalog;
using Lip.Cli.Modules.CurseForge;
using Lip.Cli.Tui.I18n;
using Lip.Cli.Tui.Widgets;
using Lip.Sdk;
using Lip.Sdk.Engine;
using Lip.Sdk.Versions;

namespace Lip.Cli.Tui.Pages.GetMods;

/// The Resources page: browses Lip.Sdk.Catalog (levimc.org) and Lip.Sdk.CurseForge.
public sealed class GetModsPage : Page {
  private enum Area {
    Controls,
    List,
    Details,
  }

  private sealed class FiltersRow(Func<string> label, CatalogFilters filters)
      : FormField(label) {
    public override IReadOnlyList<Hint> Hints => [CommonText.HintOpen];

    public override bool OnKey(ConsoleKeyInfo key) => false;

    public override void DrawValue(ScreenBuffer screen, int x, int y, int width, bool focused) =>
        screen.WriteFit(
            x, y, width,
            filters.Count == 0 ? ModDetailsText.None : GetModsText.FiltersActive(filters.Count),
            focused ? Theme.Accent : filters.Count == 0 ? default : Theme.Good);
  }

  private sealed record DetailRead(Detail? Detail, string? Error);

  private const int SearchField = 0;
  private const int FiltersField = 2;
  private const int Rest = 300;
  private const int MostReads = 10;

  private readonly CatalogFilters _filters = new();
  private readonly TextRow _search;
  private readonly ChoiceRow _sort;
  private readonly Form _form;
  private readonly ListView<Package> _list;
  private readonly Dictionary<string, Detail> _files = new(StringComparer.Ordinal);
  private readonly HashSet<string> _detailReads = new(StringComparer.Ordinal);
  private readonly HashSet<string> _detailsFailed = new(StringComparer.Ordinal);
  private HashSet<string> _installed = new(StringComparer.OrdinalIgnoreCase);
  private WorkspaceTarget? _workspace;
  private string? _installedOf;
  private int _installedRead;
  private CatalogIndex? _catalog;

  // CurseForge pagination state.
  private (string Search, int Sort)? _cfQuery;
  private readonly List<Package> _cfItems = [];
  private int _cfIndex;
  private long _cfTotal = -1;
  private bool _cfReading;
  private bool _cfFailed;
  private bool _more;
  private int _reads;
  private long _feedSince;

  private int _listRows = 1;
  private int _generation;
  private string? _error;
  private bool _loading;
  private Area _area = Area.List;
  private long _restedSince;
  private int _rowWidth = 1;
  private (int Downloads, int Heat, int Updated) _columns;
  private (IReadOnlyList<Package>? Items, Language Language, long Minute) _columnsOf;
  private bool _wide;
  private readonly ModDetails _view = new();

  public GetModsPage(AppContext context) : base(context) {
    _search = new TextRow(() => GetModsText.Search, "", () => GetModsText.SearchExample) {
      Changed = () => {
        _cfFailed = false;
        SelectMods(keep: false);
      },
    };
    _sort = new ChoiceRow(
        () => GetModsText.Sort,
        [.. Catalog.Sorts.Select(sort => (Func<string>)(() => GetModsText.SortName(sort)))]) {
      Changed = () => {
        _cfFailed = false;
        SelectMods(keep: true);
      },
    };
    _form = new Form(_search, _sort, new FiltersRow(() => GetModsText.Filters, _filters));
    _list = new ListView<Package>(Row) { Empty = () => GetModsText.NoMatch };
  }

  public override string Title => GetModsText.Title;

  public override IReadOnlyList<Hint> Hints {
    get {
      if (_catalog is null) {
        return _error is null ? [] : [GetModsText.HintRetry];
      }

      return _area switch {
        Area.Controls => [
          .. _form.Hints,
          .. _form.Focus == SearchField ? [GetModsText.HintResults] : (Hint[])[],
          CommonText.HintNext,
        ],
        Area.List => _list.HasCurrent
            ? [.. _list.Hints, CommonText.HintActions, CommonText.HintNext, .. _list.PageHints]
            : [CommonText.HintNext],
        _ => [.. _view.Hints, CommonText.HintNext, .. _view.PageHints],
      };
    }
  }

  private bool DetailsScroll => _view.Scrollable;

  private bool CurseForgeAvailable => Context.CurseForge is { ApiKey.Length: > 0 };

  public override void OnShown() {
    Load();
    if (_catalog is not null && _cfFailed) {
      _cfFailed = false;
      SelectMods(keep: true);
    }

    LoadInstalled();
  }

  public override void OnWorkspaceChanged() => LoadInstalled();

  public override void OnTabIn(bool backward) {
    if (_catalog is null) {
      return;
    }

    if (backward) {
      _area = DetailsScroll && _list.HasCurrent ? Area.Details : Area.List;
    } else {
      _area = Area.Controls;
      _form.Focus = SearchField;
    }
  }

  public override void OnTick() {
    if (Context.CurrentPage != PageId.GetMods) {
      return;
    }

    ReadMore();
    if (!_list.HasCurrent || Environment.TickCount64 - _restedSince <= Rest) {
      return;
    }

    string id = _list.Current.Identifier;
    if (!_files.ContainsKey(id) && !_detailsFailed.Contains(id)) {
      ReadDetail(id);
    }
  }

  private void Load() {
    if (_loading) {
      return;
    }

    _loading = true;
    _error = null;
    CatalogClient catalog = Context.Catalog;
    Context.Background(
        () => catalog.LoadAsync(refresh: false),
        index => {
          _loading = false;
          if (ReferenceEquals(index, _catalog)) {
            return;
          }

          _catalog = index;
          _generation++;
          _files.Clear();
          _detailReads.Clear();
          _detailsFailed.Clear();
          BuildFilters();
          SelectMods(keep: true);
        },
        ex => {
          _loading = false;
          if (_catalog is null) {
            _error = ex.Message;
          }
        },
        anyWorkspace: true);
  }

  private void LoadInstalled() {
    if (_installedOf != Context.Workspace) {
      _installedOf = Context.Workspace;
      _installed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    }

    int read = ++_installedRead;
    _workspace = null;
    LipWorkspace client = Context.Client;
    Context.Background(
        async () => {
          Engine engine = await client.OpenEngineAsync();
          GameVersion? game = await engine.GameAsync();
          IReadOnlyList<InstalledPackage> packages = await engine.PackagesAsync();
          return (game, packages);
        },
        data => {
          if (read == _installedRead) {
            _installed = new HashSet<string>(
                data.packages.Select(p => p.Id),
                StringComparer.OrdinalIgnoreCase);
            string? loader = data.packages.FirstOrDefault(p => GameSetup.IsLoaderRepository(p.Id))?.Version;
            _workspace = new WorkspaceTarget(data.game, loader);
          }
        },
        _ => {
          if (read == _installedRead) {
            _installed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
          }
        });
  }

  private void ReadDetail(string id) {
    if (!_detailReads.Add(id)) {
      return;
    }

    int generation = _generation;
    void Done(Detail? detail) {
      if (generation != _generation) {
        return;
      }

      _detailReads.Remove(id);
      if (detail is null) {
        _detailsFailed.Add(id);
      } else {
        _files[id] = detail;
        _detailsFailed.Remove(id);
      }
    }

    Context.Background(() => GetDetailAsync(id), Done, _ => Done(null), anyWorkspace: true);
  }

  private async Task<Detail> GetDetailAsync(string id, CancellationToken ct = default) {
    if (id.StartsWith("curseforge.com/", StringComparison.OrdinalIgnoreCase)
        && long.TryParse(id["curseforge.com/".Length..], out long projectId)
        && Context.CurseForge is { } cf) {
      IReadOnlyList<string> versions = await cf.PackagesAsync(projectId, ct);
      List<DetailVersion> detailVersions = [
        .. versions.Select(v => new DetailVersion(
            v, 4, "",
            new Dictionary<string, IReadOnlyList<Entry>> {
              [""] = [new Entry("server", GameSetup.ServerPlatform, new Dictionary<string, string>())],
            },
            null, [])),
      ];
      return new Detail(
          id, id, "", "", "", "", null, [], ["server"], [GameSetup.ServerPlatform],
          new Dictionary<string, string>(), 0, null, "", "", 0, ["addon"], null,
          detailVersions.Count > 0 ? new DetailLatest(detailVersions[0].Version, "") : null,
          new Dictionary<string, DetailDependency>(), detailVersions, []);
    }

    return await Context.Catalog.DetailAsync(id, ct);
  }

  private void BuildFilters() {
    if (_catalog is not null) {
      _filters.Build(_catalog, CurseForgeAvailable ? [.. _cfItems] : null);
    }
  }

  private void ReadMore() {
    if (_filters.Source != CatalogSource.CurseForge || !CurseForgeAvailable
        || !_more || _cfFailed || _cfReading || _reads >= MostReads
        || Environment.TickCount64 - _feedSince <= Rest
        || (_list.Items.Count > 0 && _list.Selected + (2 * _listRows) < _list.Items.Count)) {
      return;
    }

    CurseForgeClient cf = Context.CurseForge!;
    (string search, int sortField) = _cfQuery ?? ("", 2);
    int index = _cfIndex;
    _cfReading = true;
    _reads++;
    Context.Background(
        () => cf.BrowseAsync(search, sortField, index),
        feed => {
          _cfReading = false;
          if (_cfQuery != (search, sortField)) {
            return;
          }

          foreach (CurseForgeProject p in feed.Items) {
            _cfItems.Add(ToPackage(p));
          }

          _cfIndex = index + 50;
          _cfTotal = feed.Total;
          BuildFilters();
          SelectMods(keep: true);
        },
        _ => {
          _cfReading = false;
          if (_cfQuery == (search, sortField)) {
            _cfFailed = true;
            BuildFilters();
            SelectMods(keep: true);
          }
        },
        anyWorkspace: true);
  }

  private static Package ToPackage(CurseForgeProject p) => new(
      p.Id, p.Name, p.Summary, p.Owner, p.Url, null, "none", p.Tags,
      ["server"], [GameSetup.ServerPlatform], new Dictionary<string, string>(),
      0, p.Downloads, 0, 0, p.Updated, p.Created, 0, ["addon"], false,
      new Games(p.GameVersions, null), [], [], "", []);

  private void WithDetail(Package mod, Action<Detail?, string?> then) {
    if (_files.TryGetValue(mod.Identifier, out Detail? known)) {
      then(known, null);
      return;
    }

    string id = mod.Identifier;
    int generation = _generation;
    Context.RunOperation(
        mod.Name,
        async token => {
          try {
            return new DetailRead(await GetDetailAsync(id, token), null);
          }
          catch (OperationCanceledException) when (token.IsCancellationRequested) {
            return new DetailRead(null, null);
          }
          catch (LipException ex) {
            return new DetailRead(null, ex.Message);
          }
        },
        result => {
          if (result.Detail is { } detail && generation == _generation) {
            _files[id] = detail;
            _detailsFailed.Remove(id);
          }

          if (result.Detail is not null || result.Error is not null) {
            then(result.Detail, result.Error);
          }
        },
        cancellable: true);
  }

  private void SelectMods(bool keep) {
    if (_catalog is null) {
      return;
    }

    string? before = _list.HasCurrent ? _list.Current.Identifier : null;
    string sort = Catalog.Sorts[Math.Clamp(_sort.Selected, 0, Catalog.Sorts.Count - 1)];

    if (_filters.Source == CatalogSource.CurseForge && CurseForgeAvailable) {
      int cfSort = sort switch {
        "updated" => 3,
        "newest" => 11,
        _ => 2,
      };
      (string, int) nextQuery = (_search.Value.Trim(), cfSort);
      if (_cfQuery != nextQuery) {
        _cfQuery = nextQuery;
        _cfItems.Clear();
        _cfIndex = 0;
        _cfTotal = -1;
        _cfFailed = false;
        _feedSince = Environment.TickCount64;
        _reads = 0;
        BuildFilters();
      }

      Query q = _filters.ToQuery("", "relevance");
      _list.Items = Catalog.Search(_cfItems, q);
      _more = !_cfFailed && (_cfTotal < 0 || _cfIndex < _cfTotal);
    } else {
      List<Package> serverOnly = [
        .. _catalog.Packages.Where(p =>
            p.Side.Any(s => string.Equals(s, "server", StringComparison.OrdinalIgnoreCase))),
      ];
      IReadOnlyList<Package> searched = Catalog.Search(serverOnly, _filters.ToQuery(_search.Value, sort));
      _list.Items = _filters.FilterExcludedDeps(searched);
      _more = false;
    }

    if (!keep || before is null || !_list.Select(mod => mod.Identifier == before)) {
      _list.Selected = 0;
    }

    if ((_list.HasCurrent ? _list.Current.Identifier : null) != before) {
      Rested();
    }
  }

  private void Rested() {
    _restedSince = Environment.TickCount64;
    _reads = 0;
    _view.ScrollToStart();
    _detailsFailed.Clear();
  }

  public override void Draw(ScreenBuffer screen, Rect area, bool focused) {
    if (_catalog is null) {
      DrawUnavailable(screen, area, focused);
      return;
    }

    _form.Draw(
        screen, new Rect(area.X, area.Y, area.Width, Math.Min(3, area.Height)),
        focused && _area == Area.Controls);
    Rect body = area.Shrink(top: 3);
    if (body.Height < 2) {
      return;
    }

    _wide = body.Width >= 84;
    Rect list;
    Rect details;
    if (_wide) {
      int left = body.Width * 11 / 20;
      list = new Rect(body.X, body.Y, left, body.Height);
      details = new Rect(body.X + left + 2, body.Y, body.Width - left - 2, body.Height);
    } else {
      int below = body.Height >= 7 ? Math.Clamp((body.Height - 2) / 2, 2, 8) + 1 : 0;
      list = new Rect(body.X, body.Y, body.Width, body.Height - below);
      details = new Rect(body.X, list.Bottom, body.Width, below);
    }

    string reading = _cfFailed && _filters.Source == CatalogSource.CurseForge
        ? $" · {GetModsText.CurseForgeFailed}"
        : _cfReading ? $" · {GetModsText.ReadingMore}" : "";
    Rule(
        screen, list, $"{GetModsText.Count(_list.Items.Count)} · {GetModsText.Installed}{reading}",
        focused && _area == Area.List);
    _rowWidth = Math.Max(1, list.Width - 1);
    _listRows = Math.Max(1, list.Height - 1);
    _list.Draw(screen, list.Shrink(top: 1), focused && _area == Area.List);

    Package? mod = _list.HasCurrent ? _list.Current : null;
    if (details.Height >= 2) {
      Rule(
          screen, details, mod?.Name ?? ModDetailsText.Details,
          focused && _area == Area.Details);
    }

    _view.Spaced = _wide;
    _view.Show(
        mod, mod is null ? null : _files.GetValueOrDefault(mod.Identifier),
        mod is not null && _detailsFailed.Contains(mod.Identifier));
    _view.Draw(screen, details.Shrink(top: 1));
    if (_area == Area.Details && !DetailsScroll) {
      _area = Area.List;
    }
  }

  private void DrawUnavailable(ScreenBuffer screen, Rect area, bool focused) {
    if (_error is null) {
      screen.WriteFit(area.X, area.Y, area.Width, CommonText.Loading, Theme.Muted);
      return;
    }

    int y = area.Y;
    screen.WriteFit(area.X, y++, area.Width, GetModsText.Unavailable, Theme.Bad);
    int most = Math.Max(0, area.Height - 4);
    foreach (string line in TextWidth.Wrap(_error, area.Width).Take(most)) {
      screen.Write(area.X, y++, line, Theme.Muted, area.Right);
    }

    screen.WriteFit(
        area.X, y + 1, area.Width, $"[ {CommonText.Retry} ]",
        focused ? Theme.Selected : Theme.SelectedInactive);
  }

  private static void Rule(ScreenBuffer screen, Rect rect, string title, bool focused) {
    if (rect.Width < 6 || rect.Height < 1) {
      return;
    }

    screen.Write(rect.X, rect.Y, new string('─', rect.Width), Theme.Border);
    screen.WriteFit(
        rect.X + 1, rect.Y, rect.Width - 2, $" {title} ", focused ? Theme.Accent : Theme.Strong);
  }

  private (string Downloads, string Heat, string Updated) Stats(Package mod) => (
      mod.Downloads is > 0 and { } count ? "↓ " + Cells.Compact(count) : "",
      mod.Heat > 0 ? "♨ " + Cells.Compact(mod.Heat) : "",
      Cells.Ago(ModDetails.ParseTimestamp(mod.Updated), Context.Now));

  private (int Downloads, int Heat, int Updated) Columns() {
    long minute = Context.Now.ToUnixTimeSeconds() / 60;
    if (!ReferenceEquals(_columnsOf.Items, _list.Items) || _columnsOf.Language != L.Current
        || _columnsOf.Minute != minute) {
      int downloads = 0;
      int heat = 0;
      int updated = 0;
      foreach (Package mod in _list.Items) {
        (string d, string h, string u) = Stats(mod);
        downloads = Math.Max(downloads, TextWidth.Of(d));
        heat = Math.Max(heat, TextWidth.Of(h));
        updated = Math.Max(updated, TextWidth.Of(u));
      }

      _columnsOf = (_list.Items, L.Current, minute);
      _columns = (downloads, heat, updated);
    }

    return _columns;
  }

  private StyledLine Row(Package mod) {
    (int downloadsWidth, int heatWidth, int updatedWidth) = Columns();
    (string downloads, string heat, string updated) = Stats(mod);
    bool counted = _rowWidth >= 36 && downloadsWidth > 0;
    bool dated = _rowWidth >= 36 + updatedWidth && updatedWidth > 0;
    bool hot = heatWidth > 0;
    int room = Math.Max(
        4,
        _rowWidth - 2 - (counted ? downloadsWidth + 2 : 0) - (hot ? heatWidth + 2 : 0)
            - (dated ? updatedWidth + 2 : 0));
    string name = TextWidth.Fit(mod.Name, room);
    int rest = room - TextWidth.Of(name);
    string owner = rest > 5 && mod.Owner.Length > 0 ? TextWidth.Fit(" · " + mod.Owner, rest) : "";
    StyledLine line = new StyledLine()
        .Add(_installed.Contains(mod.Identifier) ? "✓ " : "  ", Theme.Good)
        .Add(name)
        .Add(Cells.Pad(owner, rest), Theme.Muted);
    if (counted) {
      line.Add(Cells.PadLeft(downloads, downloadsWidth + 2), Theme.Accent with { Bold = false });
    }

    if (hot) {
      line.Add(Cells.PadLeft(heat, heatWidth + 2), Theme.Warning);
    }

    return dated ? line.Add(Cells.PadLeft(updated, updatedWidth + 2)) : line;
  }

  public override bool OnKey(ConsoleKeyInfo key) {
    if (_catalog is null) {
      if (_error is not null && key.Key is ConsoleKey.Enter or ConsoleKey.Spacebar) {
        Load();
        return true;
      }

      return false;
    }

    return _area switch {
      Area.Controls => ControlsKey(key),
      Area.List => ListKey(key),
      _ => DetailsKey(key),
    };
  }

  private bool ControlsKey(ConsoleKeyInfo key) {
    if (key.Key == ConsoleKey.Enter) {
      if (_form.Focus == FiltersField) {
        Context.Show(new FilterDialog(
            _filters, () => _list.Items.Count, () => {
              _reads = 0;
              SelectMods(keep: true);
            }));
        return true;
      }

      if (_form.Focus == SearchField) {
        _area = Area.List;
        return true;
      }

      return false;
    }

    if (_form.OnKey(key)) {
      return true;
    }

    if (key.Key == ConsoleKey.DownArrow || (key.Key == ConsoleKey.Tab && !Ui.IsBackTab(key))) {
      _area = Area.List;
      return true;
    }

    return false;
  }

  private bool ListKey(ConsoleKeyInfo key) {
    if (key.Key == ConsoleKey.Enter) {
      if (_list.HasCurrent) {
        ShowActions(_list.Current);
      }

      return true;
    }

    if (key.Key == ConsoleKey.Tab) {
      return Ui.IsBackTab(key) ? ToControls() : ToDetails();
    }

    int before = _list.Selected;
    if (_list.OnKey(key)) {
      if (before != _list.Selected) {
        Rested();
      }

      return true;
    }

    return key.Key switch {
      ConsoleKey.UpArrow => ToControls(),
      ConsoleKey.RightArrow when _wide => ToDetails(),
      ConsoleKey.DownArrow when !_wide => ToDetails(),
      _ => false,
    };
  }

  private bool DetailsKey(ConsoleKeyInfo key) {
    if (key.Key is ConsoleKey.Escape or ConsoleKey.LeftArrow || Ui.IsBackTab(key)
        || (key.Key == ConsoleKey.UpArrow && _view.AtStart && !_wide)) {
      _area = Area.List;
      return true;
    }

    if (_view.OnKey(key)) {
      return true;
    }

    if (key.Key == ConsoleKey.Tab) {
      _area = Area.List;
    }

    return false;
  }

  private bool ToControls() {
    _area = Area.Controls;
    _form.Focus = FiltersField;
    return true;
  }

  private bool ToDetails() {
    if (!_list.HasCurrent || !DetailsScroll) {
      return false;
    }

    _area = Area.Details;
    return true;
  }

  private void ShowActions(Package mod) {
    bool running = Context.ServerRunning;
    bool page = mod.Url.Length > 0;
    Context.ShowMenu(
        mod.Name,
        new MenuItem(
            GetModsText.Install, () => ChooseVersion(mod), Enabled: !running,
            Reason: running ? CommonText.StopServerFirst : null),
        new MenuItem(ModDetailsText.Readme, () => ShowReadme(mod)),
        new MenuItem(
            ModDetailsText.OpenInBrowser, () => Context.OpenUrl(mod.Url), Enabled: page,
            Reason: page ? null : ModDetailsText.NoPage));
  }

  private void ChooseVersion(Package mod) {
    if (_workspace is { } known) {
      ChooseVersion(mod, known);
      return;
    }

    LipWorkspace client = Context.Client;
    Context.RunOperation(
        mod.Name,
        async ct => {
          Engine engine = await client.OpenEngineAsync(ct);
          GameVersion? game = await engine.GameAsync(ct);
          IReadOnlyList<InstalledPackage> packages = await engine.PackagesAsync(ct);
          string? loader = packages.FirstOrDefault(p => GameSetup.IsLoaderRepository(p.Id))?.Version;
          return new WorkspaceTarget(game, loader);
        },
        workspace => ChooseVersion(mod, workspace));
  }

  private void ChooseVersion(Package mod, WorkspaceTarget workspace) {
    if (workspace.Game is null && !mod.Modpack) {
      Context.Confirm(
          mod.Name, GetModsText.NoServer, CommonText.SetUpServer,
          () => Context.Navigate(PageId.Server, PageRequest.SetUpServer));
      return;
    }

    WithDetail(
        mod, (detail, _) => Context.Show(new VersionDialog(mod, detail, workspace, Install)));
  }

  private void ShowReadme(Package mod) =>
      WithDetail(mod, (detail, error) => {
        if (detail is null) {
          Context.Toast(error ?? ModDetailsText.NoFile, ToastKind.Bad);
        } else {
          string readme = ModDetails.PickReadme(detail, Languages.Code(L.Current))
              ?? ModDetailsText.NoReadme;
          Context.Show(new ViewerDialog(mod.Name, readme));
        }
      });

  private void Install(string package) {
    LipWorkspace client = Context.Client;
    Context.PlanAndRun(
        GetModsText.InstallTitle(package),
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
  }
}
