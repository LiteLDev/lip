using System.Text.Json.Nodes;
using Lip.Cli.Modules.Catalog;
using Semver;

namespace Lip.Cli.Tests.Tui.Screenshots;

/// A mod of the catalogue of the screenshots: its versions, from the newest, and the days on
/// which they were released. Folder: the folder in mods/ that its package installs to, which
/// "{variant}" in it names the variant of; its name when not given.
public sealed record CatalogueMod(
    string Id, string Description, string[] Tags, int Stars, int Downloads, string License,
    string[] Versions, string[] Released, string[]? Variants = null, int RequiredBy = 0,
    string[]? Depends = null, string? Folder = null) {
  /// The day of the newest release.
  public string Updated => Released[0];

  public string Name => Id[(Id.LastIndexOf('/') + 1)..];
  public string Owner => Id.Split('/')[1];

  /// The folder in mods/ that a variant of the mod installs to.
  public string FolderOf(string variant) => (Folder ?? Name).Replace("{variant}", variant);
}

/// The catalogue of the screenshots: public mods of levimc.org, by their real repositories, with
/// their real versions, the days of their releases, their licenses, the folders they install to
/// and the mods they depend on, as they were on the day that the screenshots take to be today
/// (TuiHarnessOptions.Today), and made-up descriptions and numbers. They are constants, so that
/// every run makes the same pictures: refresh them, and Today, from the releases of the
/// repositories now and then. Each version but the oldest is one for LeviLamina 26.60, and the
/// oldest one for 26.51, as Detail gives them; a mod depends on the versions of a dependency for
/// the same LeviLamina, by its minor version (0.23.*), as the real packages name them.
public static class Catalogue {
  public const string ScriptEngine = "github.com/LiteLDev/LegacyScriptEngine";
  public const string RemoteCall = "github.com/LiteLDev/LegacyRemoteCall";
  public const string Money = "github.com/LiteLDev/LegacyMoney";
  public const string Events = "github.com/LiteLDev/iListenAttentively";
  public const string Gmlib = "github.com/GroupMountain/GMLIB-Release";
  public const string Optimize = "github.com/LiteLDev/LeviOptimize";
  public const string AntiCheat = "github.com/LiteLDev/LeviAntiCheat";
  public const string Land = "github.com/IceBlcokMC/PLand";
  public const string Dimensions = "github.com/LiteLDev/MoreDimensions";

  public static readonly IReadOnlyList<CatalogueMod> Mods = [
    new(ScriptEngine, "A plugin engine for running LLSE plugins on LeviLamina",
        ["type:mod", "engine", "script"], 412, 186240, "GPL-3.0",
        ["0.23.2", "0.23.1", "0.23.0", "0.22.4"],
        Variants: ["lua", "quickjs", "nodejs", "python"], RequiredBy: 37,
        Depends: [RemoteCall, Money, Events], Folder: "legacy-script-engine-{variant}",
        Released: ["2026-12-07", "2026-11-04", "2026-11-03", "2026-10-31"]),
    new(Optimize, "A performance optimization mod for LeviLamina",
        ["type:mod", "optimization"], 286, 142877, "GPL-3.0",
        ["0.18.0", "0.17.1"], Released: ["2026-11-05", "2026-11-05"]),
    new(Gmlib, "A general mod library for LeviLamina", ["type:mod", "library"], 231, 97315,
        "", ["26.60.1", "26.60.0", "26.51.3"], RequiredBy: 58, Folder: "GMLIB",
        Released: ["2026-11-14", "2026-11-06", "2026-11-05"]),
    new(Money, "An economy core with a simple API", ["type:mod", "economy"], 164, 81422,
        "MIT", ["0.23.0", "0.22.0"], RequiredBy: 24,
        Released: ["2026-11-03", "2026-09-18"]),
    new(Land, "功能强大的领地系统", ["type:mod", "land", "protection"], 152, 63908, "AGPL-3.0",
        ["0.26.1", "0.26.0", "0.25.0"], Variants: ["", "headless"], Depends: [Events],
        Released: ["2026-11-21", "2026-11-04", "2026-10-03"]),
    new(AntiCheat, "An anti-cheat for Bedrock Dedicated Server", ["type:mod", "anti-cheat"], 118,
        44170, "", ["0.18.0", "0.17.7"],
        Released: ["2026-11-03", "2026-11-03"]),
    new(Dimensions, "Adds custom dimensions to the game", ["type:mod", "library", "world"], 97,
        29654, "LGPL-3.0", ["0.16.0", "0.15.0"], RequiredBy: 6, Folder: "more-dimensions",
        Released: ["2026-11-18", "2026-10-12"]),
    new(Events, "An event library for LeviLamina", ["type:mod", "library", "event"], 74,
        103518, "LGPL-3.0", ["0.18.0", "0.17.2"], RequiredBy: 31,
        Released: ["2026-11-03", "2026-10-12"]),
    new(RemoteCall, "Lets mods call the functions that other mods export",
        ["type:mod", "library"], 61, 171206, "LGPL-3.0", ["0.23.0", "0.22.0"],
        RequiredBy: 45, Released: ["2026-11-03", "2026-09-18"]),
  ];

  /// The dependencies of a version of a mod: LeviLamina, and the mods it depends on, each by
  /// the minor version of its newest version or, for the oldest version of the mod, which is
  /// for the LeviLamina before, of its oldest one.
  public static Dictionary<string, string> DepsOf(CatalogueMod? mod, bool oldest) {
    Dictionary<string, string> deps = new() { [World.Loader] = oldest ? "26.51.*" : "26.60.*" };
    foreach (string id in mod?.Depends ?? []) {
      CatalogueMod dependency = Mods.First(m => m.Id == id);
      SemVersion version = SemVersion.Parse(
          oldest ? dependency.Versions[^1] : dependency.Versions[0]);
      deps[id] = $"{version.Major}.{version.Minor}.*";
    }

    return deps;
  }

  /// The text of the file of the catalogue at a URL.
  public static string File(string url) {
    if (url == ModCatalogClient.BaseUrl + "index.json") {
      return new JsonObject { ["mods"] = new JsonArray([.. Mods.Select(Entry)]) }
          .ToJsonString();
    }

    CatalogueMod? mod = Mods.FirstOrDefault(m => url == ModCatalogClient.DetailUrl(m.Id));
    return mod is null ? LoaderDetail() : Detail(mod);
  }

  private static JsonObject Deps(CatalogueMod mod, bool oldest = false) {
    JsonObject deps = [];
    foreach ((string id, string range) in DepsOf(mod, oldest)) {
      deps[id] = range;
    }

    return deps;
  }

  private static JsonNode Entry(CatalogueMod mod) =>
      new JsonObject {
        ["id"] = mod.Id,
        ["name"] = mod.Name,
        ["owner"] = mod.Owner,
        ["description"] = mod.Description,
        ["tags"] = new JsonArray([.. mod.Tags.Select(tag => JsonValue.Create(tag))]),
        ["side"] = new JsonArray("server"),
        ["platform"] = new JsonArray("win-x64"),
        ["games"] = new JsonObject { ["server"] = new JsonArray(World.GameVersion) },
        ["deps"] = Deps(mod),
        ["stars"] = mod.Stars,
        ["license"] = mod.License,
        ["downloads"] = mod.Downloads,
        ["updated"] = mod.Updated + "T00:00:00Z",
        ["created"] = "2024-03-01T00:00:00Z",
        ["url"] = $"https://levimc.org/mods/{mod.Id}/",
        ["requiredBy"] = mod.RequiredBy,
      };

  /// The file of a mod: each version but the oldest is for the LeviLamina of the
  /// screenshots, and the oldest for the one before it.
  private static string Detail(CatalogueMod mod) {
    JsonArray versions = [];
    for (int i = 0; i < mod.Versions.Length; i++) {
      JsonObject deps = Deps(mod, oldest: i == mod.Versions.Length - 1);
      JsonObject variants = [];
      foreach (string variant in mod.Variants ?? [""]) {
        variants[variant] = new JsonArray(new JsonObject {
          ["side"] = "server",
          ["platform"] = "win-x64",
          ["deps"] = deps.DeepClone(),
        });
      }

      versions.Add(new JsonObject {
        ["version"] = mod.Versions[i],
        ["prerelease"] = false,
        ["released"] = mod.Released[i] + "T00:00:00Z",
        ["variants"] = variants,
      });
    }

    return new JsonObject {
      ["id"] = mod.Id,
      ["license"] = mod.License,
      ["latest"] = new JsonObject {
        ["variant"] = (mod.Variants ?? [""])[0],
        ["version"] = mod.Versions[0],
      },
      ["versions"] = versions,
      ["readmes"] = new JsonArray(new JsonObject {
        ["lang"] = "en",
        ["text"] = $"# {mod.Name}\n\n{mod.Description}.\n\n## Install\n\n"
            + $"```\nlip install {mod.Id}\n```\n",
      }),
    }.ToJsonString();
  }

  /// The file of LeviLamina, which tells the new server wizard which games have one.
  private static string LoaderDetail() {
    JsonArray versions = [];
    foreach ((string loader, string game) in new[] {
      ("26.60.13", "1.26.60"), ("26.51.9", "1.26.51"), ("26.40.6", "1.26.40"),
      ("26.20.7", "1.26.20"), ("26.10.14", "1.26.10"),
    }) {
      versions.Add(new JsonObject {
        ["version"] = loader,
        ["variants"] = new JsonObject {
          [""] = new JsonArray(new JsonObject {
            ["side"] = "server",
            ["platform"] = "win-x64",
            ["deps"] = new JsonObject { [World.Game] = game },
          }),
        },
      });
    }

    return new JsonObject { ["id"] = World.Loader, ["versions"] = versions }.ToJsonString();
  }
}
