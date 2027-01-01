using System.IO.Abstractions;
using System.Security.Cryptography;
using System.Text.Json;
using Lip.Sdk.Internal.Entities;
using Lip.Sdk.Internal.Git;
using Lip.Sdk.Internal.Infrastructure;
using Lip.Sdk.Internal.Json;
using Lip.Sdk.Internal.Mcmod;
using Lip.Sdk.Internal.Mcmod.Compat;
using Lip.Sdk.Internal.Mcmod.Install;
using Lip.Sdk.Internal.Services;
using Lip.Sdk.Internal.Storage;
using Moq;
using Semver;

namespace Lip.Sdk.RegressionTests.Compatibility;

/// Checks that tooth.json files of format 3 are read through protocol/lip-compatibility.7.scd,
/// "tooth.json" and installed like lip v3 did: ToothCompat.Derive must map the same merged variant
/// PackageManifest.GetVariant picks, converted as Section 2 converts it, and McmodInstaller must
/// write exactly the files it reports for the derived entry.
public class ToothCompatCorpusTests {
  private static readonly LipEnvironment _environment = new(McmodSide.Server, "win-x64");

  private static readonly GitRemoteClient _client = new(githubProxy: null);

  private static readonly IUserInteraction _userInteraction = CreateUserInteraction();

  private static readonly CacheService _cacheService = new(new FileSystem(), _userInteraction);

  private static readonly FileDownloader _fileDownloader = new(_userInteraction);

  private static readonly ArchiveProvider _archiveProvider = new(
      _client, _cacheService, new FileSystem(), _fileDownloader);

  /// The newest version of every LiteLDev package/variant in the corpus, plus every tenth
  /// other package/variant. Entries with known upstream breakage are skipped.
  public static IEnumerable<TheoryDataRow<string, string>> Entries {
    get {
      List<(string Package, string Version)> newest = [.. LoadNewestEntries()];
      List<(string Package, string Version)> liteLDev = [
        .. newest.Where(e => e.Package.StartsWith(
            "github.com/LiteLDev/", StringComparison.Ordinal)),
      ];
      List<(string Package, string Version)> others = [
        .. newest.Except(liteLDev).Where((_, i) => i % 10 == 0),
      ];

      return liteLDev.Concat(others).Select(
          e => new TheoryDataRow<string, string>(e.Package, e.Version) {
            Skip = CorpusTests.KnownUpstreamBreakage.ContainsKey($"{e.Package}@{e.Version}")
                ? "upstream breakage"
                : null,
            TestDisplayName = $"{e.Package}@{e.Version}",
          });
    }
  }

  [WinX64Theory]
  [MemberData(nameof(Entries))]
  public async Task Derive_CorpusEntry_MapsGetVariant(string package, string version) {
    // Arrange
    Ref reference = Ref.Parse(package, allowFile: false);
    ArchiveHandle archive = await OpenArchive(
        reference.Target, SemVersion.Parse(version, SemVersionStyles.Strict));
    PackageDocument document = await new ArchiveReader().Read(archive);
    PackageManifest manifest = Assert.IsType<PackageManifest>(document.Legacy);
    // A label of a client build ("client", "client_<y>") is not read for the server
    // (protocol/lip-compatibility.7.scd, "tooth.json"); it is read, as every label is, for the client.
    bool clientBuild = reference.Variant == "client"
        || (reference.Variant.StartsWith("client_", StringComparison.Ordinal)
            && reference.Variant.Length > "client_".Length);
    LipEnvironment environment = clientBuild ? new(McmodSide.Client, "win-x64") : _environment;
    if (clientBuild) {
      Assert.Null(document.ReadFor(_environment).SelectEntry(reference.Variant, _environment));
    }

    PackageManifestVariant? expected;
    try {
      expected = manifest.GetVariant(reference.Variant, environment.Platform);
    }
    catch (KeyNotFoundException) {
      expected = null;
    }

    // Act
    PackageEntry? actual = document.ReadFor(environment).SelectEntry(reference.Variant, environment);

    // Assert
    if (expected is null || expected.Assets.Any(a => a.Type is not (
        PackageManifestAsset.AssetType.Self or PackageManifestAsset.AssetType.Zip))) {
      Assert.Null(actual);
      return;
    }

    Assert.NotNull(actual);
    Assert.Equal(
        expected.Assets.Select(a => (a.Type.ToString(), string.Join(" ", a.Urls))),
        actual.Assets.Select(a => (a.Type.ToString(), string.Join(" ", a.Urls))));
    Assert.Equal(
        expected.Assets.Select(a => a.Placements
            .Select(ToothCompat.ConvertPlacement)
            .Where(p => PackageFileParser.IsValidPlacement(p.Src, p.Dest))
            .ToList()),
        actual.Assets.Select(a => a.Placements.Select(p => (p.Src, p.Dest)).ToList()));
    Assert.Equal(
        expected.Dependencies.Select(d => d.Key.ToString()),
        actual.Dependencies.Select(d => d.Source.ToString()));
    Assert.Equal(
        ToothCompat.PreserveFiles(expected.PreserveFiles.Select(GlobListJsonConverter.Format))
            .Where(p => ToothCompat.TryParseGlob(p) is not null),
        actual.PreserveFiles.Select(g => g.Pattern));
    Assert.Equal(
        ToothCompat.RemoveFiles(expected.RemoveFiles.Select(GlobListJsonConverter.Format))
            .Where(p => ToothCompat.TryParseGlob(p) is not null),
        actual.RemoveFiles.Select(g => g.Pattern));
    Assert.Equal(
        JsonSerializer.Serialize(ToothCompat.ConvertScripts(expected.Scripts)),
        JsonSerializer.Serialize(actual.Hooks));
  }

  [WinX64Theory]
  [InlineData("github.com/LiteLDev/LeviLamina")]
  [InlineData("github.com/GroupMountain/Cleaner")]
  public async Task Install_NewestVersion_WritesExactlyTheReportedFiles(string package) {
    // Arrange
    SpecVersion version = (await _archiveProvider.ListVersions(package))
        .First(v => !v.Version.IsPrerelease);
    ArchiveHandle archive = await _archiveProvider.OpenVersion(package, version);
    PackageDocument document = await new ArchiveReader().Read(archive);
    PackageEntry entry = document.ReadFor(_environment).SelectEntry("", _environment)!;
    FileSystem fs = new();
    // Hook commands are not run: only the files the package places are checked.
    McmodInstaller installer = new(fs, Mock.Of<Lip.Sdk.ICommandRunner>(), _userInteraction);

    string root = Directory.CreateTempSubdirectory("lip-compat-").FullName;
    try {
      // Act
      PackagePlan plan = await installer.PlanInstall(
          Candidate.Create(
              new Package(document.Id, "", version.Version, entry) {
                Manifest = document.ReadFor(_environment).Json,
              },
              archive,
              Ref.Parse(package, allowFile: false),
              _archiveProvider),
          new InstallContext(
              root,
              _environment,
              new LockFile { Side = "server", Platform = _environment.Platform, Packages = [] },
              DryRun: false),
          new WorkspaceView(fs));
      using (WorkspaceTransaction transaction = new(
          fs, new LockStore(fs).GetJournalPath(root), plan.WrittenPaths)) {
        await installer.Apply(plan, transaction, new FileOwners(), CancellationToken.None);
        transaction.Commit();
        transaction.Complete();
      }

      IReadOnlyList<string> files = plan.OwnedFiles;

      // Assert
      Assert.NotEmpty(files);
      Assert.Equal(
          files.Order(StringComparer.Ordinal),
          Snapshot(root).Select(f => f.Split(':')[0]));
    }
    finally {
      Directory.Delete(root, recursive: true);
    }
  }

  /// Prints nothing, but runs the actions passed to RunWithProgress (file downloads).
  private static IUserInteraction CreateUserInteraction() {
    Mock<IUserInteraction> userInteraction = new();
    userInteraction.Setup(u => u.RunWithProgress(
            It.IsAny<string>(), It.IsAny<Func<IProgress<double>, Task>>()))
        .Returns((string _, Func<IProgress<double>, Task> action) =>
            action(new Progress<double>()));
    return userInteraction.Object;
  }

  private static async Task<ArchiveHandle> OpenArchive(string spec, SemVersion version) {
    SpecVersion tag = (await _archiveProvider.ListVersions(spec))
        .First(v => v.Version.ComparePrecedenceTo(version) == 0);
    return await _archiveProvider.OpenVersion(spec, tag);
  }

  private static List<string> Snapshot(string root) => [
    .. Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories)
        .Select(f => $"{Path.GetRelativePath(root, f).Replace('\\', '/')}:"
            + Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(f))))
        .Order(StringComparer.Ordinal),
  ];

  private static IEnumerable<(string Package, string Version)> LoadNewestEntries() {
    string path = Path.Join(AppContext.BaseDirectory, "Compatibility", "corpus.json");
    using JsonDocument document = JsonDocument.Parse(File.ReadAllText(path));

    return document.RootElement.GetProperty("entries").EnumerateArray()
        .Where(e => CorpusTests.IsCandidate(e)
            && e.GetProperty("git_tag").GetBoolean()
            && !e.GetProperty("risk").GetBoolean())
        .Select(e => (
            Package: e.GetProperty("package").GetString()!,
            Version: e.GetProperty("version").GetString()!))
        .GroupBy(e => e.Package)
        .Select(g => g.MaxBy(
            e => SemVersion.Parse(e.Version, SemVersionStyles.Strict),
            SemVersion.PrecedenceComparer))
        .OrderBy(e => e.Package, StringComparer.Ordinal)
        .ToList();
  }
}
