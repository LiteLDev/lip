using System.Text.RegularExpressions;
using Lip.Cli.Host;
using Lip.Cli.Modules.Catalog;
using Lip.Cli.Tui.I18n;
using Lip.Cli.Tui.Widgets;
using Lip.Cli.Workspaces;
using Lip.Sdk.Engine;
using Lip.Sdk.Ids;
using Lip.Sdk.PackageFile;
using Lip.Sdk.Versions;

namespace Lip.Cli.Tui.Pages.Mods;

internal enum ModAction {
  SetUpServer,
  InstallFromSource,
  UpdateAll,
  GetMods,
}

internal sealed class CatalogueWait(Action cancelled) : Dialog {
  public override IReadOnlyList<Hint> Hints => [CommonText.HintCancel];

  public override void Draw(ScreenBuffer screen) {
    string text = ModsText.ReadingCatalogue;
    int width = Math.Min(Ui.DialogWidth(screen), Math.Max(36, TextWidth.Of(text) + 4));
    Rect inner = Ui.DialogFrame(screen, ModsText.Details, width, 3);
    screen.WriteFit(inner.X, inner.Y, inner.Width, text, Theme.Muted);
  }

  public override void OnKey(ConsoleKeyInfo key) {
    if (key.Key == ConsoleKey.Escape) {
      Close();
      cancelled();
    }
  }
}

internal sealed class ServerMenu(Func<ServerMenu, bool, Menu> make) : Dialog {
  private readonly List<ConsoleKeyInfo> _moves = [];
  private Menu? _menu;
  private bool _running;

  public override IReadOnlyList<Hint> Hints => Current().Hints;

  public override void Draw(ScreenBuffer screen) => Current().Draw(screen);

  public override void OnKey(ConsoleKeyInfo key) {
    if (key.Key == ConsoleKey.Escape) {
      Close();
      return;
    }

    Menu menu = Current();
    if (key.Key is ConsoleKey.UpArrow or ConsoleKey.DownArrow) {
      _moves.Add(key);
    }

    menu.OnKey(key);
  }

  private Menu Current() {
    bool running = Context.ServerRunning;
    if (_menu is null || running != _running) {
      _running = running;
      _menu = make(this, running);
      foreach (ConsoleKeyInfo move in _moves) {
        _menu.OnKey(move);
      }
    }

    return _menu;
  }
}

public sealed partial class ModsPage : Page {
  private const int DetailRows = 4;
  private readonly ListView<ModAction> _actions;
  private readonly ListView<InstalledPackage> _list;
  private readonly FocusRing _focus = new(1);
  private string? _workspace;
  private bool _loaded;
  private bool _hasGame;
  private string? _error;
  private int _reads;
  private int _nameWidth = 1;
  private int _versionWidth = 1;
  private Dialog? _waiting;

  public ModsPage(AppContext context) : base(context) {
    _actions = new ListView<ModAction>(
        action => new StyledLine(Label(action), Disabled(action) ? Theme.Muted : default));
    _list = new ListView<InstalledPackage>(Row) {
      MultiSelect = true,
      CanCheck = CanCheck,
    };
    Refresh();
  }

  public override string Title => ModsText.Title;

  public override IReadOnlyList<Hint> Hints =>
      _focus.Index == 1
          ? [
            CommonText.HintMove,
            .. _list.HasCurrent && CanCheck(_list.Current) ? [CommonText.HintCheck] : (Hint[])[],
            CommonText.HintActions,
            CommonText.HintNext,
            .. _list.PageHints,
          ]
          : [
            CommonText.HintMove,
            .. _actions.HasCurrent && !Disabled(_actions.Current)
                ? [CommonText.HintSelect] : (Hint[])[],
            .. _focus.Count > 1 ? [CommonText.HintNext] : (Hint[])[],
          ];

  public override void OnShown() {
    Sync();
    Load();
  }

  public override void OnWorkspaceChanged() {
    if (Context.CurrentPage == PageId.Mods) {
      Sync();
      Load();
    } else {
      _workspace = null;
    }
  }

  public override void OnRequest(string request) {
    if (request == PageRequest.InstallFromSource
        && !Context.RefuseWhileServerRuns(ModsText.InstallTitle)) {
      PromptInstall();
    }
  }

  public override void OnTabIn(bool backward) =>
      _focus.Index = backward ? _focus.Count - 1 : 0;

  public override void Draw(ScreenBuffer screen, Rect area, bool focused) {
    if (area.Width < 1 || area.Height < 1) {
      return;
    }

    if (Context.ServerRunning && area.Height > _actions.Items.Count + 1) {
      screen.WriteFit(area.X, area.Y, area.Width, ModsText.ServerRuns, Theme.Warning);
      area = area.Shrink(top: 1);
    }

    bool onList = _focus.Index == 1;
    Rect actions = new(
        area.X, area.Y, area.Width, Math.Min(_actions.Items.Count, area.Height));
    _actions.Draw(screen, actions, focused && !onList);

    int top = actions.Bottom + 1;
    int details = area.Bottom - top >= DetailRows + 3 ? DetailRows : 0;
    DrawList(
        screen, new Rect(area.X, top, area.Width, Math.Max(0, area.Bottom - top - details)),
        focused && onList);
    if (details > 0) {
      DrawDetails(screen, new Rect(area.X, area.Bottom - details, area.Width, details));
    }
  }

  public override bool OnKey(ConsoleKeyInfo key) {
    if (_focus.OnKey(key)) {
      return true;
    }

    if (_focus.Index == 0) {
      if (key.Key == ConsoleKey.Enter) {
        if (_actions.HasCurrent && !Disabled(_actions.Current)) {
          Run(_actions.Current);
        }

        return true;
      }

      if (_actions.OnKey(key)) {
        return true;
      }

      if (key.Key == ConsoleKey.DownArrow && _focus.Next()) {
        _list.Selected = 0;
        return true;
      }

      return false;
    }

    if (key.Key == ConsoleKey.Enter) {
      if (_list.HasCurrent) {
        ShowActions();
      }

      return true;
    }

    if (_list.OnKey(key)) {
      return true;
    }

    if (key.Key == ConsoleKey.UpArrow && _focus.Previous()) {
      _actions.Selected = _actions.Items.Count - 1;
      return true;
    }

    return false;
  }

  private void Sync() {
    if (_workspace == Context.Workspace) {
      return;
    }

    _workspace = Context.Workspace;
    _loaded = false;
    _error = null;
    _list.Checked.Clear();
    _list.Items = [];
    _list.Selected = 0;
    _actions.Selected = 0;
    Refresh();
  }

  private void Load() {
    LipWorkspace client = Context.Client;
    int read = ++_reads;
    Context.Background(
        async () => {
          InstalledState installed = await client.ReadInstalledAsync(withState: true);
          return (HasGame: installed.Game is not null, installed.Packages, installed.State);
        },
        data => {
          if (read != _reads) {
            return;
          }

          bool first = !_loaded;
          _loaded = true;
          _error = null;
          string? highlighted = _list.HasCurrent ? _list.Current.Identity : null;
          _hasGame = data.HasGame;
          _list.Items = ListedMods(data.Packages, data.State);
          if (highlighted is not null) {
            _list.Select(p => p.Identity == highlighted);
          }

          Refresh();
          if (first) {
            _actions.Selected = 0;
            if (_list.Items.Any(CanCheck)) {
              _focus.Index = 1;
            }
          }
        },
        exception => {
          if (read != _reads) {
            return;
          }

          _loaded = true;
          _error = exception.Message;
          _hasGame = false;
          _list.Items = [];
          Refresh();
        });
  }

  private static IReadOnlyList<InstalledPackage> ListedMods(
      IReadOnlyList<InstalledPackage> all, StateFile? state) {
    // Leave out the game, the loader, and implicit dependencies only needed by the game/loader.
    HashSet<string> neededByMods = new(StringComparer.OrdinalIgnoreCase);
    if (state is not null) {
      Dictionary<string, StatePackage> byKey = new(StringComparer.OrdinalIgnoreCase);
      foreach (StatePackage pkg in state.Packages) {
        string key = Ids.Identity(pkg.Manifest.Id, pkg.Variant);
        byKey[key] = pkg;
      }

      Queue<StatePackage> queue = new();
      foreach (StatePackage pkg in state.Packages) {
        if (pkg.Explicit && !GameSetup.IsGameId(pkg.Manifest.Id)
            && !GameSetup.IsLoaderRepository(pkg.Manifest.Id)) {
          string key = Ids.Identity(pkg.Manifest.Id, pkg.Variant);
          if (neededByMods.Add(key)) {
            queue.Enqueue(pkg);
          }
        }
      }

      while (queue.Count > 0) {
        StatePackage current = queue.Dequeue();
        VariantEntries? v = current.Manifest.Variants.FirstOrDefault(
            x => string.Equals(x.Name, current.Variant, StringComparison.Ordinal));
        if (v is null) {
          continue;
        }

        foreach (Lip.Sdk.PackageFile.Entry entry in v.Entries) {
          foreach (Dependency dep in entry.Deps) {
            if (byKey.TryGetValue(dep.Key, out StatePackage? target)
                && !GameSetup.IsGameId(target.Manifest.Id)
                && !GameSetup.IsLoaderRepository(target.Manifest.Id)
                && neededByMods.Add(dep.Key)) {
              queue.Enqueue(target);
            }
          }
        }
      }
    }

    return [
      .. all
          .Where(p => !GameSetup.IsGameId(p.Id) && !GameSetup.IsLoaderRepository(p.Id)
              && (p.Explicit || state is null || neededByMods.Contains(p.Identity)))
          .OrderBy(p => p.Explicit ? 0 : 1)
          .ThenBy(p => Ids.PackageKey(p.Identity), StringComparer.Ordinal),
    ];
  }

  private void Refresh() {
    bool read = _loaded && _error is null;
    bool mods = _list.Items.Any(CanCheck);
    List<ModAction> actions = [];
    if (read && !_hasGame) {
      actions.Add(ModAction.SetUpServer);
    }

    actions.Add(ModAction.InstallFromSource);
    if (mods) {
      actions.Add(ModAction.UpdateAll);
    } else if (read) {
      actions.Add(ModAction.GetMods);
    }

    ModAction? current = _actions.HasCurrent ? _actions.Current : null;
    _actions.Items = actions;
    if (current is { } action) {
      _actions.Select(a => a == action);
    }

    _focus.Count = _list.Items.Count > 0 ? 2 : 1;
    if (_focus.Index >= _focus.Count) {
      _focus.Index = 0;
    }
  }

  private static bool CanCheck(InstalledPackage package) => package.Explicit;

  private bool Disabled(ModAction action) =>
      action is ModAction.InstallFromSource or ModAction.UpdateAll && Context.ServerRunning;

  private static string Label(ModAction action) =>
      action switch {
        ModAction.SetUpServer => CommonText.SetUpServer,
        ModAction.InstallFromSource => ModsText.InstallFromSource,
        ModAction.UpdateAll => ModsText.UpdateAll,
        _ => CommonText.GetMods,
      };

  private static string Detail(ModAction action) =>
      action switch {
        ModAction.SetUpServer => ModsText.SetUpServerDetail,
        ModAction.InstallFromSource => ModsText.InstallFromSourceDetail,
        ModAction.UpdateAll => ModsText.UpdateAllDetail,
        _ => ModsText.GetModsDetail,
      };

  private static string Detail(InstalledPackage package) =>
      package.Explicit ? ModsText.ExplicitDetail : ModsText.DependencyDetail;

  private static string DisplayName(InstalledPackage package) => Ids.DisplayId(package.Identity);

  private static string? RepositoryOf(InstalledPackage package) {
    if (string.IsNullOrEmpty(package.Ref)
        || package.Ref.StartsWith("https://", StringComparison.OrdinalIgnoreCase)
        || package.Ref.StartsWith("file:", StringComparison.OrdinalIgnoreCase)) {
      return null;
    }

    int at = package.Ref.IndexOf('@');
    return at < 0 ? package.Ref : package.Ref[..at];
  }

  private static string UpdateArgumentOf(InstalledPackage package) {
    if (string.IsNullOrEmpty(package.Ref)) {
      return package.Identity;
    }

    if (package.Ref.StartsWith("file:", StringComparison.OrdinalIgnoreCase)
        && Uri.TryCreate(package.Ref, UriKind.Absolute, out Uri? uri)) {
      return uri.LocalPath;
    }

    if (package.Ref.StartsWith("https://", StringComparison.OrdinalIgnoreCase)) {
      return package.Ref;
    }

    int at = package.Ref.IndexOf('@');
    if (at < 0) {
      return package.Ref;
    }

    string gitRef = package.Ref[(at + 1)..];
    return gitRef.StartsWith("branch:", StringComparison.Ordinal)
        || gitRef.StartsWith("tag:", StringComparison.Ordinal)
        || gitRef.StartsWith("rev:", StringComparison.Ordinal)
        ? package.Ref
        : package.Ref[..at];
  }

  private static string? SourceNoteOf(InstalledPackage package) {
    if (string.IsNullOrEmpty(package.Ref)) {
      return null;
    }

    if (package.Ref.StartsWith("https://", StringComparison.OrdinalIgnoreCase)) {
      return package.Ref;
    }

    if (package.Ref.StartsWith("file:", StringComparison.OrdinalIgnoreCase)
        && Uri.TryCreate(package.Ref, UriKind.Absolute, out Uri? uri)) {
      return uri.LocalPath;
    }

    int at = package.Ref.IndexOf('@');
    if (at >= 0) {
      string gitRef = package.Ref[(at + 1)..];
      if (gitRef.StartsWith("branch:", StringComparison.Ordinal)
          || gitRef.StartsWith("tag:", StringComparison.Ordinal)
          || gitRef.StartsWith("rev:", StringComparison.Ordinal)) {
        return gitRef;
      }
    }

    return null;
  }

  private StyledLine Row(InstalledPackage package) {
    Style style = package.Explicit ? default : Theme.Muted;
    return new StyledLine(PackageCells.PadMiddle(DisplayName(package), _nameWidth) + "  ", style)
        .Add(TextWidth.Fit(package.Version, _versionWidth), style);
  }

  private void DrawList(ScreenBuffer screen, Rect rect, bool focused) {
    if (rect.Height < 1) {
      return;
    }

    if (!_loaded) {
      screen.WriteFit(rect.X, rect.Y, rect.Width, CommonText.Loading, Theme.Muted);
      return;
    }

    if (_error is { } error) {
      List<string> lines = TextWidth.Wrap(error, rect.Width);
      for (int i = 0; i < lines.Count && i < rect.Height; i++) {
        screen.Write(rect.X, rect.Y + i, lines[i], Theme.Bad, rect.Right);
      }

      return;
    }

    if (_list.Items.Count == 0) {
      screen.WriteFit(rect.X, rect.Y, rect.Width, CommonText.NoMods, Theme.Muted);
      return;
    }

    string version = ModsText.Version;
    int widest = Math.Max(TextWidth.Of(version), Math.Min(24, rect.Width / 3));
    _versionWidth = Math.Clamp(
        _list.Items.Max(p => TextWidth.Of(p.Version)), TextWidth.Of(version), widest);
    _nameWidth = Math.Max(1, rect.Width - 4 - 2 - _versionWidth - 1);

    string header = ModsText.Installed(_list.Items.Count);
    if (_list.Checked.Count > 0) {
      header += " · " + ModsText.Checked(_list.Checked.Count);
    }

    screen.WriteFit(rect.X, rect.Y, 4 + _nameWidth, header, Theme.Muted);
    screen.Write(rect.X + 4 + _nameWidth + 2, rect.Y, version, Theme.Muted, rect.Right);
    _list.Draw(screen, rect.Shrink(top: 1), focused);
  }

  private void DrawDetails(ScreenBuffer screen, Rect rect) {
    StyledLine title;
    string detail;
    string? source = null;
    Style style = Theme.Muted;
    if (_focus.Index == 0 && _actions.HasCurrent) {
      title = new StyledLine(Label(_actions.Current).TrimEnd('…'), Theme.Strong);
      detail = Detail(_actions.Current);
      if (Disabled(_actions.Current)) {
        detail = CommonText.StopServerFirst;
        style = Theme.Warning;
      }
    } else if (_focus.Index == 1 && _list.HasCurrent) {
      InstalledPackage package = _list.Current;
      int room = Math.Max(1, rect.Width - TextWidth.Of(package.Version) - 2);
      title = new StyledLine(PackageCells.FitMiddle(DisplayName(package), room), Theme.Strong)
          .Add("  " + package.Version);
      detail = Detail(package);
      source = SourceNoteOf(package);
    } else {
      return;
    }

    screen.Write(rect.X, rect.Y, new string('─', rect.Width), Theme.Border);
    screen.Write(rect.X, rect.Y + 1, title, rect.Right);
    int bottom = source is null ? rect.Bottom : rect.Bottom - 1;
    int rows = Math.Max(0, bottom - (rect.Y + 2));
    List<string> lines = TextWidth.Wrap(detail, rect.Width);
    if (rows > 0 && lines.Count > rows) {
      lines[rows - 1] = TextWidth.Fit(string.Join(' ', lines.Skip(rows - 1)), rect.Width);
    }

    for (int i = 0; i < lines.Count && i < rows; i++) {
      screen.Write(rect.X, rect.Y + 2 + i, lines[i], style, rect.Right);
    }

    if (source is not null && bottom >= rect.Y + 2) {
      string label = ModsText.Source + "  ";
      int room = rect.Width - TextWidth.Of(label);
      if (room > 0) {
        screen.Write(
            rect.X, bottom,
            new StyledLine(label, Theme.Muted).Add(PackageCells.FitMiddle(source, room)),
            rect.Right);
      }
    }
  }

  private void Run(ModAction action) {
    switch (action) {
      case ModAction.SetUpServer:
        Context.Navigate(PageId.Server, PageRequest.SetUpServer);
        break;
      case ModAction.InstallFromSource:
        PromptInstall();
        break;
      case ModAction.UpdateAll:
        UpdateAll();
        break;
      case ModAction.GetMods:
        Context.Navigate(PageId.GetMods);
        break;
    }
  }

  private void ShowActions() {
    InstalledPackage package = _list.Current;
    InstalledPackage[] targets = _list.Checked.Count > 0 ? [.. _list.Targets] : [];
    Context.Show(new ServerMenu((menu, running) => Actions(menu, running, package, targets)));
  }

  private Menu Actions(
      ServerMenu shown, bool running, InstalledPackage package, InstalledPackage[] targets) {
    MenuItem Item(string label, Action run, string? reason = null) =>
        new(
            label,
            () => {
              shown.Close();
              run();
            },
            Enabled: reason is null, Reason: reason);
    MenuItem Change(string label, Action run, string? reason = null) =>
        Item(label, run, reason ?? (running ? CommonText.StopServerFirst : null));

    string identity = package.Identity;
    string displayName = DisplayName(package);
    string title;
    List<MenuItem> items;
    if (targets.Length > 0) {
      string[] sources = [.. targets.Select(UpdateArgumentOf).Distinct()];
      string[] identities = [.. targets.Select(p => p.Identity)];
      title = ModsText.Checked(targets.Length);
      items = [
        Item(ModsText.DetailsOf(Cells.BareName(displayName)), () => ShowDetails(identity)),
        Change(
            ModsText.UpdateChecked(targets.Length),
            () => Update(sources, ModsText.UpdateChecked(targets.Length))),
        Change(
            ModsText.UninstallChecked(targets.Length),
            () => Uninstall(identities, ModsText.UninstallChecked(targets.Length))),
        Item(ModsText.UncheckAll, _list.Checked.Clear),
      ];
    } else {
      title = displayName;
      items = [Item(ModsText.Details, () => ShowDetails(identity))];
      items.Add(Change(
          ModsText.Update,
          () => Update([UpdateArgumentOf(package)], ModsText.UpdateOperation(displayName))));
      items.Add(Change(
          ModsText.UpdateTo, () => PromptUpdateTo(package),
          RepositoryOf(package) is null ? ModsText.UpdateToNeedsRepository : null));
      if (package.Explicit) {
        items.Add(Change(
            ModsText.Uninstall,
            () => Uninstall([identity], ModsText.UninstallOperation(displayName))));
      }
    }

    return new Menu(title, items);
  }

  private void ShowDetails(string identity) {
    // Internal packages, such as local content, come from no repository and are in no
    // catalogue (protocol/lip-package.7.scd, "Internal packages").
    if (identity.StartsWith("levimc.internal/", StringComparison.OrdinalIgnoreCase)) {
      Context.Message(ModsText.Details, ModsText.NotInCatalogue);
      return;
    }

    CancellationTokenSource cancel = new();
    Task<CatalogIndex> read = Context.Catalog.LoadAsync(refresh: false, cancel.Token);
    if (read.IsCompletedSuccessfully) {
      cancel.Dispose();
      ShowDetails(read.Result, identity);
      return;
    }

    CatalogueWait wait = new(() => {
      _waiting = null;
      cancel.Cancel();
    });
    _waiting = wait;
    Context.Show(wait);
    Context.Background(
        () => read,
        index => {
          cancel.Dispose();
          if (EndWait(wait)) {
            ShowDetails(index, identity);
          }
        },
        _ => {
          cancel.Dispose();
          if (EndWait(wait)) {
            Context.Message(ModsText.Details, ModsText.CatalogueUnreadable, Theme.Bad);
          }
        },
        anyWorkspace: true);
  }

  private bool EndWait(Dialog wait) {
    if (!ReferenceEquals(_waiting, wait)) {
      return false;
    }

    _waiting = null;
    Context.Close(wait);
    return true;
  }

  private void ShowDetails(CatalogIndex index, string identity) {
    string idKey = Ids.PackageKey(identity.Split('#')[0]);
    Package? mod = index.Packages.FirstOrDefault(p => Ids.PackageKey(p.Identifier) == idKey);
    if (mod is not null) {
      Context.Show(new ModDetailsDialog(mod));
    } else {
      Context.Message(ModsText.Details, ModsText.NotInCatalogue);
    }
  }

  private void PromptInstall(int selected = 0) =>
      Context.Show(new ChoiceDialog(
          ModsText.InstallTitle,
          [
            new ChoiceItem(ModsText.Browse, ModsText.BrowseDetail),
            new ChoiceItem(ModsText.TypeSource, ModsText.TypeSourceDetail),
          ],
          chosen => {
            if (chosen == 0) {
              BrowseInstall();
            } else {
              TypeInstall();
            }
          },
          selected: selected));

  private void BrowseInstall() {
    System.IO.Abstractions.IPath paths = Context.FileSystem.Path;
    WorkspaceList workspaces = Context.Workspaces;
    string workspace = Context.Workspace;
    Context.Show(PathPicker.OpenFile(
        ModsText.InstallLocal, Context.Workspace,
        [".zip", ".mcmod", ".mcmodpack", ".mcpack", ".mcaddon", ".mcworld", ".toml"],
        path => {
          string name = paths.GetFileName(path);
          Install([path], name.Length > 0 ? name : path);
        },
        cancel: () => PromptInstall(0),
        validate: path => workspaces.Same(path, workspace) ? ModsText.IsWorkspace : null,
        orFolder: true));
  }

  private void TypeInstall() =>
      Context.Show(new PromptDialog(
          ModsText.InstallTitle,
          [new PromptField(ModsText.Source, "", ModsText.SourcePlaceholder)],
          values => {
            List<string> arguments = SplitArguments(values[0]);
            Install(arguments, string.Join(' ', arguments));
          },
          cancel: () => PromptInstall(1),
          validate: values =>
              SplitArguments(values[0]).Count == 0 ? CommonText.Required : null));

  private void Install(IReadOnlyList<string> arguments, string name) {
    LipWorkspace client = Context.Client;
    Context.PlanAndRun(
        ModsText.InstallOperation(name),
        async run => {
          if (run.DryRun) {
            return PlanOutcome.Of(await run.Engine.PlanAsync(arguments, update: false, run.Token));
          }

          LipClients.UseOptions(client, false, false, GameConsent.License, run.AcceptEula);
          try {
            bool ignoreScripts = await client.IgnoreScriptsAsync(false, run.Token);
            await run.Engine.InstallAsync(
                arguments, new OperationOptions(DryRun: false, IgnoreScripts: ignoreScripts),
                run.Token);
            return PlanOutcome.Empty;
          }
          finally {
            LipClients.UseOptions(client, false, false);
          }
        });
  }

  private void PromptUpdateTo(InstalledPackage package) {
    if (RepositoryOf(package) is not { } repository
        || Context.RefuseWhileServerRuns(ModsText.UpdateToTitle)) {
      return;
    }

    Context.Show(new PromptDialog(
        ModsText.UpdateToTitle,
        [new PromptField(repository + "@", "", ModsText.RefPlaceholder)],
        values => {
          string argument = $"{repository}@{RefOf(values[0])}";
          Update([argument], ModsText.UpdateOperation(argument));
        },
        validate: values => RefOf(values[0]) is null ? ModsText.RefInvalid : null));
  }

  private static string? RefOf(string text) {
    string value = text.Trim();
    if (value.StartsWith('@')) {
      value = value[1..];
    }

    if (Versions.Parse(value) is not null) {
      return value;
    }

    if (value.StartsWith("rev:", StringComparison.Ordinal)) {
      string commit = value["rev:".Length..];
      return CommitRegex().IsMatch(commit) ? $"rev:{commit.ToLowerInvariant()}" : null;
    }

    if (value.StartsWith("branch:", StringComparison.Ordinal)
        || value.StartsWith("tag:", StringComparison.Ordinal)) {
      string name = value[(value.IndexOf(':') + 1)..];
      return name.Length > 0 && !name.Contains(' ') && !name.Contains("..") ? value : null;
    }

    return null;
  }

  private void UpdateAll() {
    List<string> args = [];
    List<(string DisplayName, string LocalPath)> missingLocal = [];
    System.IO.Abstractions.IFileSystem fs = Context.FileSystem;
    foreach (InstalledPackage package in _list.Items.Where(CanCheck)) {
      if (package.Ref.StartsWith("file:", StringComparison.OrdinalIgnoreCase)
          && Uri.TryCreate(package.Ref, UriKind.Absolute, out Uri? uri)
          && !fs.File.Exists(uri.LocalPath)
          && !fs.Directory.Exists(uri.LocalPath)) {
        missingLocal.Add((Ids.DisplayId(package.Identity), uri.LocalPath));
        continue;
      }

      string arg = UpdateArgumentOf(package);
      if (!args.Contains(arg, StringComparer.Ordinal)) {
        args.Add(arg);
      }
    }

    if (args.Count == 0 && missingLocal.Count == 0) {
      return;
    }

    Update(args, ModsText.UpdateAll, missingLocal);
  }

  private void Update(
      IReadOnlyList<string> arguments,
      string title,
      IReadOnlyList<(string DisplayName, string LocalPath)>? missingLocal = null) {
    LipWorkspace client = Context.Client;
    Context.PlanAndRun(
        title,
        async run => {
          if (missingLocal is not null) {
            foreach ((string displayName, string localPath) in missingLocal) {
              await client.UserInteraction.PrintWarning(
                  $"Keeping package '{displayName}' as it is: {localPath}, which it was"
                  + " installed from, does not exist any more.");
            }
          }

          if (arguments.Count == 0) {
            return PlanOutcome.Empty;
          }

          if (run.DryRun) {
            return PlanOutcome.Of(await run.Engine.PlanAsync(arguments, update: true, run.Token));
          }

          LipClients.UseOptions(client, false, false, GameConsent.Always, acceptEula: true);
          try {
            bool ignoreScripts = await client.IgnoreScriptsAsync(false, run.Token);
            await run.Engine.UpdateAsync(
                arguments, new OperationOptions(DryRun: false, IgnoreScripts: ignoreScripts),
                run.Token);
            return PlanOutcome.Empty;
          }
          finally {
            LipClients.UseOptions(client, false, false);
          }
        },
        _list.Checked.Clear);
  }

  private void Uninstall(IReadOnlyList<string> identities, string title) {
    LipWorkspace client = Context.Client;
    Context.PlanAndRun(
        title,
        async run => {
          if (run.DryRun) {
            bool ignoreScripts = await client.IgnoreScriptsAsync(false, run.Token);
            await run.Engine.UninstallAsync(
                identities, new OperationOptions(DryRun: true, IgnoreScripts: ignoreScripts),
                run.Token);
            return PlanOutcome.Of([
              .. identities.Select(id => new PlannedPackage(id, "", "uninstall", false)),
            ]);
          }

          bool ignore = await client.IgnoreScriptsAsync(false, run.Token);
          await run.Engine.UninstallAsync(
              identities, new OperationOptions(DryRun: false, IgnoreScripts: ignore), run.Token);
          return PlanOutcome.Empty;
        },
        _list.Checked.Clear);
  }

  private static List<string> SplitArguments(string text) {
    List<string> words = [];
    System.Text.StringBuilder word = new();
    bool quoted = false;
    bool any = false;
    foreach (char c in text) {
      if (c == '"') {
        quoted = !quoted;
        any = true;
      } else if (char.IsWhiteSpace(c) && !quoted) {
        if (any) {
          words.Add(word.ToString());
          word.Clear();
          any = false;
        }
      } else {
        word.Append(c);
        any = true;
      }
    }

    if (any) {
      words.Add(word.ToString());
    }

    words.RemoveAll(w => w.Length == 0);
    return words;
  }

  [GeneratedRegex(@"^[0-9a-fA-F]{40}\z")]
  private static partial Regex CommitRegex();
}
