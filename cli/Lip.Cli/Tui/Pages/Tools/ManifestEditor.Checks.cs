using Lip.Cli.Host;
using Lip.Cli.Modules.Catalog;
using Lip.Cli.Tui.Widgets;
using Lip.Sdk;
using Lip.Sdk.Ids;
using Lip.Sdk.Sources;
using Lip.Sdk.Versions;
using Semver;

namespace Lip.Cli.Tui.Pages.Tools;

public sealed partial class ManifestEditor {
  private const long Debounce = 500;

  private sealed class DependencyCheck {
    public long Due { get; set; }
    public bool Running { get; set; }
    public RemoteCheck? Result { get; set; }
    public int Generation { get; set; }
  }

  private readonly Dictionary<DependencyDraft, DependencyCheck> _checks =
      new(ReferenceEqualityComparer.Instance);
  private readonly Dictionary<string, Task<PackageLookup>> _lookups = new(StringComparer.Ordinal);
  private readonly CancellationTokenSource _cancel = new();

  private IEnumerable<DependencyDraft> Dependencies() =>
      _draft.Variants.SelectMany(v => v.Entries).SelectMany(e => e.Dependencies);

  private void Schedule(DependencyDraft dependency, bool now = false) {
    if (!_checks.TryGetValue(dependency, out DependencyCheck? check)) {
      check = new DependencyCheck();
      _checks[dependency] = check;
    }

    check.Generation++;
    check.Result = null;
    check.Due = Environment.TickCount64 + (now ? 0 : Debounce);
    Changed();
  }

  private void Forget() {
    HashSet<DependencyDraft> kept = new(Dependencies(), ReferenceEqualityComparer.Instance);
    foreach (DependencyDraft gone in _checks.Keys.Where(d => !kept.Contains(d)).ToList()) {
      _checks.Remove(gone);
    }
  }

  public void OnTick() {
    long now = Environment.TickCount64;
    foreach (DependencyDraft dependency in Dependencies()) {
      if (_checks.TryGetValue(dependency, out DependencyCheck? check) && check.Result is null
          && !check.Running && check.Due <= now
          && PackageDraftChecks.DependencyKey(dependency, []) is null
          && !dependency.Package.StartsWith('@')) {
        Start(dependency, check);
      }
    }
  }

  private void Start(DependencyDraft dependency, DependencyCheck check) {
    check.Running = true;
    int generation = check.Generation;
    Task<PackageLookup> lookup = Lookup(dependency.Id);
    _context.Background(
        () => lookup,
        found => {
          check.Running = false;
          if (generation == check.Generation) {
            check.Result = DependencyChecks.Check(dependency, found);
          }
        },
        ex => {
          check.Running = false;
          if (generation == check.Generation) {
            check.Result = new RemoteCheck(RemoteStatus.Unknown, RemoteReason.CannotCheck, ex.Message);
          }
        });
  }

  private Status DependencyStatus(DependencyDraft dependency, EntryDraft entry) {
    if (PackageDraftChecks.DependencyKey(dependency, entry.Dependencies) is { } key) {
      return key.Kind == DraftProblemKind.IgnoredFakeDependency
          ? new Status(Mark.Unknown, ManifestEditorText.Problem(key), Remote: true)
          : Local(key);
    }

    if (PackageDraftChecks.DependencyRange(dependency) is { } range) {
      return Local(range);
    }

    if (dependency.Package.StartsWith('@')) {
      return Status.Valid;
    }

    if (!_checks.TryGetValue(dependency, out DependencyCheck? check) || check.Result is null) {
      return new Status(Mark.Checking, null, Remote: true);
    }

    RemoteCheck result = check.Result;
    Mark mark = result.Status switch {
      RemoteStatus.Valid => Mark.Valid,
      RemoteStatus.Invalid => Mark.Invalid,
      _ => Mark.Unknown,
    };
    return new Status(mark, ManifestEditorText.Remote(result), Remote: true);
  }

  internal Task<PackageLookup> Lookup(string id) {
    string key = Ids.PackageKey(id);
    lock (_lookups) {
      if (_lookups.TryGetValue(key, out Task<PackageLookup>? known)
          && (!known.IsCompleted || known is { IsCompletedSuccessfully: true, Result.Error: null })) {
        return known;
      }

      LipWorkspace client = _context.Client;
      CatalogClient catalog = _context.Catalog;
      IServerSetup setup = _context.ServerSetup;
      CancellationToken token = _cancel.Token;
      Task<PackageLookup> lookup = Task.Run(() => ReadLookup(id, client, catalog, setup, token));
      _lookups[key] = lookup;
      return lookup;
    }
  }

  private PackageLookup? Known(string id) {
    lock (_lookups) {
      return _lookups.TryGetValue(Ids.PackageKey(id), out Task<PackageLookup>? known)
          && known.IsCompletedSuccessfully
              ? known.Result
              : null;
    }
  }

  private static async Task<PackageLookup> ReadLookup(
      string id, LipWorkspace client, CatalogClient catalog, IServerSetup setup,
      CancellationToken token) {
    try {
      if (GameSetup.IsGameId(id)) {
        return PackageLookup.Of(
            (await setup.GameVersions(client, token)).Select(g => g.Version));
      }

      if (id.StartsWith("levimc.internal/", StringComparison.OrdinalIgnoreCase)) {
        return PackageLookup.Of([]);
      }

      if (GameSetup.IsLoaderRepository(id)) {
        try {
          return PackageLookup.Of(await catalog.DetailAsync(GameSetup.LoaderRepository, token));
        }
        catch (LipException ex) {
          return PackageLookup.Failed(ex.Message);
        }
      }

      CatalogIndex? index = null;
      try {
        index = await catalog.LoadAsync(refresh: false, token);
      }
      catch (LipException) {
      }

      string idKey = Ids.PackageKey(id);
      if (index?.Packages.FirstOrDefault(p => Ids.PackageKey(p.Identifier) == idKey) is { } mod) {
        try {
          return PackageLookup.Of(await catalog.DetailAsync(mod.Identifier, token));
        }
        catch (LipException ex) {
          return PackageLookup.Failed(ex.Message);
        }
      }

      string proxy = await client.EffectiveGithubProxyAsync(token);
      GitRemote remote = new(new Uri($"https://{id}.git"), client.Host, proxy);
      IReadOnlyDictionary<string, string> refs = await remote.ListRefsAsync(["refs/tags/v"], token);
      List<SemVersion> versions = [];
      foreach (string name in refs.Keys) {
        if (name.StartsWith("refs/tags/v", StringComparison.Ordinal)) {
          string raw = name["refs/tags/v".Length..];
          if (SemVersion.TryParse(raw, SemVersionStyles.Strict, out SemVersion? sv)) {
            versions.Add(sv);
          }
        }
      }

      return PackageLookup.Of(versions);
    }
    catch (OperationCanceledException) when (token.IsCancellationRequested) {
      throw;
    }
    catch (Exception ex) {
      return PackageLookup.Failed(ex.Message);
    }
  }

  private void AddDependency(EntryDraft entry) =>
      _context.ShowMenu(
          ManifestEditorText.Dependencies,
          new MenuItem(ManifestEditorText.FromResources, () => _context.Show(
              new ResourcesDialog(_context.Catalog, mod => Choose(entry, mod.Identifier, null)))),
          new MenuItem(ManifestEditorText.TypeId, () => TypeId(entry, null)));

  private void DependencyMenu(EntryDraft entry, DependencyDraft dependency) =>
      _context.ShowMenu(
          dependency.Package,
          new MenuItem(
              ManifestEditorText.ChooseVersion, () => Choose(entry, dependency.Package, dependency)),
          new MenuItem(ManifestEditorText.ChooseRange, () => ChooseRange(
              entry, dependency.Package, RangePresets.Start(dependency.Range),
              Known(dependency.Id), dependency)),
          new MenuItem(ManifestEditorText.ChangeId, () => TypeId(entry, dependency)),
          new MenuItem(ManifestEditorText.Remove, () => {
            entry.Dependencies.Remove(dependency);
            Forget();
            Build(EntryKey(entry) + ".deps");
          }));

  private void TypeId(EntryDraft entry, DependencyDraft? dependency) =>
      _context.Show(new PromptDialog(
          ManifestEditorText.PackageIdTitle,
          [new PromptField(
              ManifestEditorText.PackageIdLabel, dependency?.Package ?? "", "github.com/owner/repo")],
          values => {
            if (dependency is null) {
              Choose(entry, values[0], null);
            } else {
              dependency.Package = values[0];
              Schedule(dependency, now: true);
              Build();
            }
          },
          validate: values => {
            DependencyDraft typed = new() { Package = values[0], Range = "*" };
            IEnumerable<DependencyDraft> others = entry.Dependencies.Where(d => d != dependency);
            return PackageDraftChecks.DependencyKey(typed, [.. others, typed]) is { } problem
                ? ManifestEditorText.Problem(problem)
                : null;
          }));

  private void Choose(EntryDraft entry, string key, DependencyDraft? dependency) {
    string id = key.Split('#')[0];
    Task<PackageLookup> lookup = Lookup(id);
    _context.RunOperation(
        ManifestEditorText.Looking(id),
        token => lookup.WaitAsync(token),
        found => _context.Show(new DependencyVersionDialog(
            key, found, dependency is null ? null : RangePresets.Start(dependency.Range),
            (chosen, version) => ChooseRange(entry, chosen, version, found, dependency))),
        cancellable: true);
  }

  private void ChooseRange(
      EntryDraft entry, string key, SemVersion? version, PackageLookup? lookup,
      DependencyDraft? dependency) =>
      _context.Show(new RangeDialog(
          key, version, dependency?.Range,
          lookup?.VersionsOf(DependencyChecks.Variant(key)),
          range => Apply(entry, key, range, dependency)));

  private void Apply(EntryDraft entry, string key, string range, DependencyDraft? dependency) {
    dependency ??= entry.Dependencies.FirstOrDefault(
        d => Ids.PackageKey(d.Package) == Ids.PackageKey(key));
    if (dependency is null) {
      dependency = new DependencyDraft();
      entry.Dependencies.Add(dependency);
    }

    dependency.Package = key;
    dependency.Range = range;
    Schedule(dependency, now: true);
    Build($"{EntryKey(entry)}.d{entry.Dependencies.IndexOf(dependency)}");
  }
}
