using Lip.Cli.Tui.I18n;
using Lip.Cli.Tui.Widgets;
using Lip.Sdk.Catalog;
using Lip.Sdk.PublicApi;

namespace Lip.Cli.Tui.Pages.GetMods;

/// The Resources page: the mods of one source that have a build for a server, those of the
/// catalogue (prot/lip-tui.1.scd, "Catalogue"), the default source, or the projects of
/// CurseForge whose content a server uses (prot/lip-tui.1.scd, "CurseForge"); the filters
/// choose the source, and the two are never listed together. From top to bottom: the search,
/// the order, the filters; the mods; and the details of the selected mod, at the right of the
/// mods where the page is wide enough. Enter on a mod offers to install it, which asks for the
/// version, to read its README and to open its page in the browser.
///
/// CurseForge is read a page at a time, as the mods shown come near the end of what was read,
/// in the order that CurseForge gives for the search.
public sealed class GetModsPage : Page {
  /// The areas of the page that take the keys.
  private enum Area {
    Controls,
    List,
    Details,
  }

  /// The row of the filters among the controls: it says how many are chosen, and Enter opens
  /// the filter panel.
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

  /// What reading the file of a mod for an action of the user gave: the file, or why it could
  /// not be read, or neither when the user cancelled.
  private sealed record DetailRead(CatalogDetail? Detail, string? Error);

  // The fields of the controls.
  private const int SearchField = 0;
  private const int FiltersField = 2;

  // How long the selection rests on a mod before its file is read, in milliseconds.
  private const int Rest = 300;

  // How many pages of CurseForge are read one after the other, at most, without the user
  // doing anything: when the filters select few of its projects, more are not read for ever.
  private const int MostReads = 10;

  private readonly CatalogFilters _filters = new();
  private readonly TextRow _search;
  private readonly ChoiceRow _sort;
  private readonly Form _form;
  private readonly ListView<CatalogMod> _list;
  // The files of the mods: those read, those being read, and those that could not be read
  // since the selection last moved.
  private readonly Dictionary<string, CatalogDetail> _files = new(StringComparer.Ordinal);
  private readonly HashSet<string> _detailReads = new(StringComparer.Ordinal);
  private readonly HashSet<string> _detailsFailed = new(StringComparer.Ordinal);
  private HashSet<string> _installed = new(StringComparer.OrdinalIgnoreCase);
  // The game and the LeviLamina of the selected workspace; null until they are read, and
  // while they are read again.
  private CatalogWorkspace? _workspace;
  private string? _installedOf;
  private int _installedRead;
  private CatalogIndex? _catalog;
  // What is read of CurseForge for the search and the order, null while the source is LeviMC
  // or CurseForge cannot be read; whether reading it failed; whether more of it may add mods;
  // how many pages were read since the user last did something.
  private CurseForgeFeed? _feed;
  private bool _feedFailed;
  private bool _more;
  private int _reads;
  // Since when the feed is that of the search and the order: a search that is being typed is
  // not read.
  private long _feedSince;
  // How many rows of mods are shown.
  private int _listRows = 1;
  // How many times the catalogue was read: what is read of an earlier one is dropped.
  private int _generation;
  private string? _error;
  private bool _loading;
  private Area _area = Area.List;
  private long _restedSince;
  private int _rowWidth = 1;
  // The widths of the columns at the right of the rows (Columns), and what they were measured
  // for.
  private (int Downloads, int Heat, int Updated) _columns;
  private (IReadOnlyList<CatalogMod>? Items, Language Language, long Minute) _columnsOf;
  private bool _wide;
  // The details of the selected mod.
  private readonly ModDetails _view = new();

  public GetModsPage(AppContext context) : base(context) {
    _search = new TextRow(() => GetModsText.Search, "", () => GetModsText.SearchExample) {
      Changed = () => {
        _feedFailed = false;
        SelectMods(keep: false);
      },
    };
    _sort = new ChoiceRow(
        () => GetModsText.Sort,
        [.. Enum.GetValues<CatalogSort>().Select(
            sort => (Func<string>)(() => GetModsText.SortName(sort)))]) {
      Changed = () => {
        _feedFailed = false;
        SelectMods(keep: true);
      },
    };
    _form = new Form(_search, _sort, new FiltersRow(() => GetModsText.Filters, _filters));
    _list = new ListView<CatalogMod>(Row) { Empty = () => GetModsText.NoMatch };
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

  /// Whether the details have more rows than fit: they take the focus only then.
  private bool DetailsScroll => _view.Scrollable;

  public override void OnShown() {
    // The catalogue is asked for each time: Context.Catalog keeps what it read for ten
    // minutes, shared with whatever else shows the catalogue, and reads it again after that.
    Load();
    if (_catalog is not null && _feedFailed) {
      _feedFailed = false;
      SelectMods(keep: true);
    }

    LoadInstalled();
  }

  public override void OnWorkspaceChanged() => LoadInstalled();

  /// Tab from the sidebar goes to the search, and Shift+Tab to the details when they scroll,
  /// otherwise to the mods.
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

  /// Reads more of CurseForge when the mods shown come near the end of what was read, and the
  /// file of the selected mod once the selection rested on it for a moment.
  public override void OnTick() {
    if (Context.CurrentPage != PageId.GetMods) {
      return;
    }

    ReadMore();
    if (!_list.HasCurrent || Environment.TickCount64 - _restedSince <= Rest) {
      return;
    }

    string id = _list.Current.Id;
    if (!_files.ContainsKey(id) && !_detailsFailed.Contains(id)) {
      ReadDetail(id);
    }
  }

  #region Reading

  /// Reads the catalogue, unless it is being read. A catalogue that was read before stays
  /// shown meanwhile, and when it cannot be read again.
  private void Load() {
    if (_loading) {
      return;
    }

    _loading = true;
    _error = null;
    ModCatalogClient catalog = Context.Catalog;
    // The catalogue is of no workspace: what was read counts whichever one is selected now.
    Context.Background(
        () => catalog.GetIndexAsync(),
        index => {
          _loading = false;
          if (ReferenceEquals(index, _catalog)) {
            // What is shown is what the catalogue still holds.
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

  /// Reads which packages the selected workspace has, for the marks of the mods. The marks of
  /// another workspace are not shown meanwhile.
  private void LoadInstalled() {
    if (_installedOf != Context.Workspace) {
      _installedOf = Context.Workspace;
      _installed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    }

    int read = ++_installedRead;
    _workspace = null;
    LipClient client = Context.Client;
    Context.Background(
        () => client.ListPackages(),
        packages => {
          if (read == _installedRead) {
            _installed = new HashSet<string>(
                packages.Select(package => package.Identity.Split('#')[0]),
                StringComparer.OrdinalIgnoreCase);
            _workspace = CatalogWorkspace.Of(packages);
          }
        },
        _ => {
          if (read == _installedRead) {
            _installed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
          }
        });
  }

  /// Reads the file of a mod of the catalogue that is shown, unless it is being read; the page
  /// keeps it once it is read.
  private void ReadDetail(string id) {
    if (!_detailReads.Add(id)) {
      return;
    }

    int generation = _generation;
    void Read(CatalogDetail? detail) {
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

    Context.Background(() => GetDetail(id), Read, _ => Read(null), anyWorkspace: true);
  }

  /// The file of a mod, from where the mod is listed.
  private Task<CatalogDetail> GetDetail(string id, CancellationToken cancellationToken = default) =>
      CurseForgeCatalogClient.IsProject(id)
          ? Context.CurseForge.GetDetailAsync(id, cancellationToken)
          : Context.Catalog.GetDetailAsync(id, cancellationToken);

  /// The values of the filters, from the catalogue or from what was read of CurseForge; with
  /// no source to choose when CurseForge cannot be read by this build.
  private void BuildFilters() {
    if (_catalog is not null) {
      _filters.Build(
          _catalog, Context.CurseForge.Available ? _feed?.Listing.Mods ?? [] : null);
    }
  }

  /// Reads the next page of CurseForge when the mods shown, and those of the next screen, come
  /// near the end of what is shown, and more of CurseForge may add mods.
  private void ReadMore() {
    if (_feed is not { } feed || !_more || _feedFailed || feed.Reading || _reads >= MostReads
        || Environment.TickCount64 - _feedSince <= Rest
        || (_list.Items.Count > 0 && _list.Selected + (2 * _listRows) < _list.Items.Count)) {
      return;
    }

    _reads++;
    Context.Background(
        async () => {
          await feed.ReadNextAsync();
          return true;
        },
        _ => {
          if (ReferenceEquals(feed, _feed)) {
            BuildFilters();
            SelectMods(keep: true);
          }
        },
        _ => {
          if (ReferenceEquals(feed, _feed)) {
            _feedFailed = true;
            BuildFilters();
            SelectMods(keep: true);
          }
        },
        anyWorkspace: true);
  }

  /// Carries out an action of the user that needs the file of a mod: at once when the file was
  /// read, otherwise once it is, behind a dialog that Esc cancels. then gets the file, or
  /// null and why when it cannot be read. Esc abandons the request for the file too, unless
  /// the details of the mod wait for the same file.
  private void WithDetail(CatalogMod mod, Action<CatalogDetail?, string?> then) {
    if (_files.TryGetValue(mod.Id, out CatalogDetail? known)) {
      then(known, null);
      return;
    }

    string id = mod.Id;
    int generation = _generation;
    Context.RunOperation(
        mod.Name,
        async token => {
          try {
            return new DetailRead(await GetDetail(id, token), null);
          }
          catch (OperationCanceledException) when (token.IsCancellationRequested) {
            return new DetailRead(null, null);
          }
          catch (CatalogUnavailableException ex) {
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

  /// The mods that the search and the filters select, in the chosen order. keep: the selected
  /// mod stays selected when it is still among them; otherwise the first one is.
  private void SelectMods(bool keep) {
    if (_catalog is null) {
      return;
    }

    string? before = _list.HasCurrent ? _list.Current.Id : null;
    CatalogSort sort = (CatalogSort)_sort.Selected;
    CurseForgeFeed? feed =
        Context.CurseForge.Available && _filters.Source == CatalogSource.CurseForge
            ? Context.CurseForge.Feed(_search.Value, sort)
            : null;
    if (!ReferenceEquals(feed, _feed)) {
      _feed = feed;
      _feedFailed = false;
      _feedSince = Environment.TickCount64;
      _reads = 0;
      BuildFilters();
    }

    if (feed is null) {
      _list.Items = CatalogQuery.Select(_catalog, _search.Value, _filters.ToFilter(), sort);
      _more = false;
    } else {
      // What was read stays listed when more cannot be.
      CurseForgeListing listing = feed.Listing;
      _list.Items = CatalogQuery.Select(listing, _filters.ToFilter());
      _more = !_feedFailed && !listing.Exhausted;
    }

    if (!keep || before is null || !_list.Select(mod => mod.Id == before)) {
      _list.Selected = 0;
    }

    if ((_list.HasCurrent ? _list.Current.Id : null) != before) {
      Rested();
    }
  }

  /// Another mod is selected: its details are shown from their start, and its file is read
  /// once the selection rests, again when it could not be read before.
  private void Rested() {
    _restedSince = Environment.TickCount64;
    _reads = 0;
    _view.ScrollToStart();
    _detailsFailed.Clear();
  }

  #endregion

  #region Drawing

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

    // The details are at the right of the mods where there is room, and below them otherwise.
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

    string reading = _feedFailed && _feed is not null
        ? $" · {GetModsText.CurseForgeFailed}"
        : _feed is { Reading: true } ? $" · {GetModsText.ReadingMore}" : "";
    Rule(
        screen, list, $"{GetModsText.Count(_list.Items.Count)} · {GetModsText.Installed}{reading}",
        focused && _area == Area.List);
    // The last column is that of the marks of rows above and below.
    _rowWidth = Math.Max(1, list.Width - 1);
    _listRows = Math.Max(1, list.Height - 1);
    _list.Draw(screen, list.Shrink(top: 1), focused && _area == Area.List);

    CatalogMod? mod = _list.HasCurrent ? _list.Current : null;
    if (details.Height >= 2) {
      Rule(
          screen, details, mod?.Name ?? ModDetailsText.Details,
          focused && _area == Area.Details);
    }

    // Below the mods there are too few rows for an empty one.
    _view.Spaced = _wide;
    _view.Show(
        mod, mod is null ? null : _files.GetValueOrDefault(mod.Id),
        mod is not null && _detailsFailed.Contains(mod.Id));
    _view.Draw(screen, details.Shrink(top: 1));
    if (_area == Area.Details && !DetailsScroll) {
      _area = Area.List;
    }
  }

  /// While the catalogue is read, that it is; when it cannot be read, a short message, why, and
  /// a button that reads it again.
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

  /// A line across the top row of rect with a title in it, which stands out while what is
  /// below it has the focus.
  private static void Rule(ScreenBuffer screen, Rect rect, string title, bool focused) {
    if (rect.Width < 6 || rect.Height < 1) {
      return;
    }

    screen.Write(rect.X, rect.Y, new string('─', rect.Width), Theme.Border);
    screen.WriteFit(
        rect.X + 1, rect.Y, rect.Width - 2, $" {title} ", focused ? Theme.Accent : Theme.Strong);
  }

  /// The texts at the right of a row of a mod: its downloads, its heat and how long ago it
  /// was updated, each empty when there is none or it is not known.
  private (string Downloads, string Heat, string Updated) Stats(CatalogMod mod) => (
      mod.Downloads is > 0 and { } count ? "↓ " + Cells.Compact(count) : "",
      mod.Heat > 0 ? "♨ " + Cells.Compact(mod.Heat) : "",
      Cells.Ago(mod.Updated, Context.Now));

  /// How wide the columns of the downloads, of the heat and of the dates are: as their
  /// widest texts among the mods listed, measured again when the mods, the language or the
  /// minute change.
  private (int Downloads, int Heat, int Updated) Columns() {
    long minute = Context.Now.ToUnixTimeSeconds() / 60;
    if (!ReferenceEquals(_columnsOf.Items, _list.Items) || _columnsOf.Language != L.Current
        || _columnsOf.Minute != minute) {
      int downloads = 0;
      int heat = 0;
      int updated = 0;
      foreach (CatalogMod mod in _list.Items) {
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

  /// A mod as a row of the list: a mark when it is installed, its name and its author, and at
  /// the right, each in a column of its own, its downloads, its heat (♨, which a mod of the
  /// catalogue has only) and how long ago it was updated. A count is left out when there is
  /// none or it is not known, and a column that no mod has a value in. A narrow list has no
  /// date, and a narrower one no downloads.
  private StyledLine Row(CatalogMod mod) {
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
        .Add(_installed.Contains(mod.Id) ? "✓ " : "  ", Theme.Good)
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

  #endregion

  #region Keys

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

  /// The search, the order and the filters: ↑ and ↓ go from one to the next, and on to the
  /// mods; Enter opens the filters, and goes from the search to the mods it found.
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

  /// The mods: Enter shows the actions of the selected one; ↑ on the first goes to the
  /// controls; → goes to the details at the right, and ↓ on the last to the details below.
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

  /// The details: they scroll; Esc, ← and Shift+Tab go back to the mods, and so does ↑ at
  /// their start where they are below the mods.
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
      // On to the sidebar; the page is entered at the mods again.
      _area = Area.List;
    }

    return false;
  }

  private bool ToControls() {
    _area = Area.Controls;
    _form.Focus = FiltersField;
    return true;
  }

  /// The details take the focus only while they have more rows than fit.
  private bool ToDetails() {
    if (!_list.HasCurrent || !DetailsScroll) {
      return false;
    }

    _area = Area.Details;
    return true;
  }

  #endregion

  #region Actions

  /// The actions of a mod. It cannot be installed while the server of the workspace runs, and
  /// a mod without a page has none to open: the action is there, and says why it cannot be
  /// chosen.
  private void ShowActions(CatalogMod mod) {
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

  /// Asks for the variant and the version, among those that fit the game and the LeviLamina
  /// that the workspace has now. A workspace without a game is offered a server instead, unless
  /// the mod is a modpack: lip install installs only a modpack there, and sets the workspace up
  /// for it (prot/lip-install.1.scd, "The game and the loader"), so every version of it that
  /// does so is offered. Without the file of the mod there is no version to choose from, and the user can
  /// still write one.
  private void ChooseVersion(CatalogMod mod) {
    if (_workspace is { } known) {
      ChooseVersion(mod, known);
      return;
    }

    // What the workspace has is not read yet: it is read behind a dialog, so that no key
    // goes elsewhere meanwhile.
    LipClient client = Context.Client;
    Context.RunOperation(
        mod.Name,
        async _ => CatalogWorkspace.Of(await client.ListPackages()),
        workspace => ChooseVersion(mod, workspace));
  }

  private void ChooseVersion(CatalogMod mod, CatalogWorkspace workspace) {
    if (workspace.Game is null && !mod.Modpack) {
      Context.Confirm(
          mod.Name, GetModsText.NoServer, CommonText.SetUpServer,
          () => Context.Navigate(PageId.Server, PageRequest.SetUpServer));
      return;
    }

    WithDetail(
        mod, (detail, _) => Context.Show(new VersionDialog(mod, detail, workspace, Install)));
  }

  private void ShowReadme(CatalogMod mod) =>
      WithDetail(mod, (detail, error) => {
        if (detail is null) {
          Context.Toast(error ?? ModDetailsText.NoFile, ToastKind.Bad);
        } else {
          string readme = detail.Readme(Languages.Code(L.Current)) ?? ModDetailsText.NoReadme;
          Context.Show(new ViewerDialog(mod.Name, readme));
        }
      });

  /// lip install of a package argument, as every workspace operation goes.
  private void Install(string package) {
    LipClient client = Context.Client;
    Context.PlanAndRun(
        GetModsText.InstallTitle(package),
        run => client.Install(
            [package], run.DryRun, run.Token, run.AcceptEula, confirmed: true, run.Session));
  }

  #endregion
}
