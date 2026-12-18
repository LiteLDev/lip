using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Lip.Cli.Modules.ServerFiles;
using Lip.Cli.Tui.I18n;
using Lip.Cli.Tui.Widgets;
using Lip.Sdk;

namespace Lip.Cli.Tui.Pages.GameConfig;

/// The rows of the sections of the game part of the Config page, and what Enter and Space do on them.
public sealed partial class GameConfigEditor {
  private const int AddRow = -1;
  private const string IgnoresLimitMember = "ignoresPlayerLimit";

  private IReadOnlyList<Hint> EntryHints {
    get {
      if (!CurrentList.HasCurrent) {
        return [];
      }

      if (ReadOnly) {
        return CurrentList.Current == AddRow ? [] : [CommonText.HintActions];
      }

      if (CurrentProperty is { } property && CurrentFile is PropertiesFile props) {
        Hint enter = props.IsChanged(property) ? CommonText.HintActions : CommonText.HintEdit;
        return property.Type.Type == "bool" ? [enter, CommonText.HintToggle] : [enter];
      }

      return [CurrentList.Current == AddRow ? CommonText.HintSelect : CommonText.HintActions];
    }
  }

  private int ValueWidth => Math.Max(1, _entryWidth - _nameWidth - 3);

  private PropertyEntry? CurrentProperty =>
      CurrentFile is PropertiesFile { Editable: true } properties
      && CurrentList.HasCurrent && CurrentList.Current < properties.Entries.Count
          ? properties.Entries[CurrentList.Current]
          : null;

  private void IfEditable(Action change) {
    if (ReadOnly) {
      Context.Toast(CommonText.StopServerFirst, ToastKind.Warning);
    } else {
      change();
    }
  }

  private MenuItem Item(string label, Action run) =>
      new(
          label, () => IfEditable(run), Enabled: !ReadOnly,
          Reason: ReadOnly ? CommonText.StopServerFirst : null);

  private bool Act(bool space) {
    if (!CurrentList.HasCurrent) {
      return false;
    }

    switch (CurrentFile) {
      case PropertiesFile { Editable: true } properties when CurrentProperty is { } property:
        if (space) {
          if (property.Type.Type != "bool") {
            return false;
          }

          IfEditable(() => Toggle(properties, property));
        } else if (properties.IsChanged(property) || ReadOnly) {
          Context.ShowMenu(
              property.Key,
              [
                Item(EditLabel(property), () => Edit(properties, property)),
                .. properties.IsChanged(property)
                    ? [Item(GameConfigText.Reset, () => properties.Reset(property))]
                    : (MenuItem[])[],
              ]);
        } else {
          Edit(properties, property);
        }

        return true;
      case PlayerListFile players when !space:
        if (CurrentList.Current == AddRow) {
          IfEditable(() => AddPlayer(players));
        } else if (CurrentList.Current < players.Players.Count) {
          ShowPlayerMenu(players, CurrentList.Current, players.Players[CurrentList.Current]);
        }

        return true;
      default:
        return false;
    }
  }

  #region Properties

  private static string EditLabel(PropertyEntry property) => property.Type.Type switch {
    "bool" => GameConfigText.Toggle,
    "enum" => GameConfigText.Choose,
    _ => GameConfigText.Edit,
  };

  private static void Toggle(PropertiesFile properties, PropertyEntry property) =>
      properties.Set(
          property,
          properties.ValueOf(property).Trim().Equals("true", StringComparison.OrdinalIgnoreCase)
              ? "false"
              : "true");

  private void Edit(PropertiesFile properties, PropertyEntry property) {
    PropertyType type = property.Type;
    string current = properties.ValueOf(property);
    switch (type.Type) {
      case "bool":
        Toggle(properties, property);
        break;
      case "enum":
        Context.Show(new ChoiceDialog(
            property.Key,
            [.. type.Values.Select(choice => new ChoiceItem(choice))],
            chosen => properties.Set(property, type.Values[chosen]),
            selected: Math.Max(0, type.Values.ToList().IndexOf(current))));
        break;
      default:
        (long? min, long? max) = type.Type == "int" ? BoundsOf(property.Comment) : (null, null);
        string label = (min, max) switch {
          (long lo, long hi) => GameConfigText.ValueBetween(lo, hi),
          (long lo, null) => GameConfigText.ValueAtLeast(lo),
          (null, long hi) => GameConfigText.ValueAtMost(hi),
          _ => GameConfigText.Value,
        };
        Context.Show(new PromptDialog(
            property.Key,
            [new PromptField(label, current)],
            values => {
              if (values[0] != current.Trim()) {
                try {
                  properties.Set(property, values[0]);
                }
                catch (LipException ex) {
                  Context.Toast(ex.Message, ToastKind.Bad);
                }
              }
            },
            validate: values => Invalid(type, min, max, values[0])));
        break;
    }
  }

  private static (long? Min, long? Max) BoundsOf(IReadOnlyList<string> comment) {
    string? allowed = comment
        .Select(line => Regex.Match(line, @"^Allowed values:(.*)$", RegexOptions.IgnoreCase))
        .FirstOrDefault(match => match.Success)?.Groups[1].Value.Trim();
    if (allowed is null) {
      return (null, null);
    }

    Match range = Regex.Match(
        allowed,
        @"^(?:Integers in the range\s*)?\[?\s*(-?\d+)\s*(?:,|-)\s*(-?\d+)\s*\]?\.?$",
        RegexOptions.IgnoreCase);
    if (range.Success) {
      return (ParseLong(range.Groups[1].Value), ParseLong(range.Groups[2].Value));
    }

    bool zero = Regex.IsMatch(allowed, @"\bnon-negative\b", RegexOptions.IgnoreCase)
        || comment.Any(l => Regex.IsMatch(l, @"\b(?:or|set to)\s+0\b", RegexOptions.IgnoreCase));
    Match least = Regex.Match(
        allowed,
        @"\bat least\s+(-?\d+)\b|(-?\d+)\s+or\s+(?:greater|more|higher|above)\b",
        RegexOptions.IgnoreCase);
    long? min = least.Success
        ? ParseLong(least.Groups[1].Success ? least.Groups[1].Value : least.Groups[2].Value)
        : zero ? 0
        : Regex.IsMatch(allowed, @"(?<!non-)\bpositive\b", RegexOptions.IgnoreCase) ? 1
        : null;
    Match most = Regex.Match(
        allowed,
        @"\b(?:no (?:greater|more|higher) than|at most)\s+(-?\d+)\b",
        RegexOptions.IgnoreCase);
    long? max = most.Success ? ParseLong(most.Groups[1].Value) : null;
    return (min, max);
  }

  private static long? ParseLong(string text) =>
      long.TryParse(
          text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out long number)
          ? number
          : null;

  private static string? Invalid(PropertyType type, long? min, long? max, string value) {
    if (value.Contains('\n') || value.Contains('\r')) {
      return GameConfigText.NotOneLine;
    }

    if (type.Type == "int") {
      if (!System.Numerics.BigInteger.TryParse(
          value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture,
          out System.Numerics.BigInteger number)) {
        return GameConfigText.NotAnInteger;
      }

      if (min is long lo && max is long hi && (number < lo || number > hi)) {
        return GameConfigText.NotBetween(lo, hi);
      }

      if (min is long m && number < m) {
        return GameConfigText.NotAtLeast(m);
      }

      if (max is long x && number > x) {
        return GameConfigText.NotAtMost(x);
      }
    }

    return null;
  }

  private StyledLine RenderProperty(int index) {
    if (_files?[PropertiesSection] is not PropertiesFile { Editable: true } properties
        || index >= properties.Entries.Count) {
      return new StyledLine();
    }

    PropertyEntry property = properties.Entries[index];
    string value = properties.ValueOf(property);
    bool changed = properties.IsChanged(property);
    StyledLine line = new(changed ? ChangedMark + " " : "  ", Theme.Accent);
    line.Add(Pad(property.Key, _nameWidth) + " ");
    (string text, Style style) = (property.Type.Type, value) switch {
      ("bool", "true") => ("[x]", Theme.Good),
      ("bool", "false") => ("[ ]", default),
      (_, { Length: 0 }) => (GameConfigText.EmptyValue, Theme.Muted),
      _ => (value, default(Style)),
    };
    return line.Add(TextWidth.Fit(text, ValueWidth), changed ? Theme.Accent : style);
  }

  #endregion

  #region Players

  private static bool IgnoresLimit(JsonNode? player) =>
      player is JsonObject o && o[IgnoresLimitMember]?.GetValueKind() == JsonValueKind.True;

  private static string PlayerLabel(PlayerListFile file, JsonNode? player) =>
      player is not JsonObject ? (player?.ToJsonString() ?? "")
          : PlayerListFile.Text(player, IsAllowlist(file) ? "name" : "xuid");

  private static bool IsAllowlist(PlayerListFile file) =>
      file.Name == PlayerListFile.AllowlistFileName;

  private void AddPlayer(PlayerListFile file) {
    if (IsAllowlist(file)) {
      Context.Show(new PromptDialog(
          GameConfigText.AddPlayerTitle,
          [
            new PromptField(GameConfigText.PlayerName, "", GameConfigText.PlayerNameExample),
            new PromptField(GameConfigText.XuidOptional, "", GameConfigText.XuidExample),
          ],
          values => {
            file.AddPlayer(new Player(values[0], values[1].Length > 0 ? values[1] : null, null));
            PlayersChanged(file, file.Players.Count - 1);
          },
          validate: values =>
              values[0].Length == 0 ? CommonText.Required
                  : file.Players.Any(p => PlayerListFile.Text(p, "name").Equals(
                      values[0], StringComparison.OrdinalIgnoreCase))
                      ? GameConfigText.AlreadyListed
                  : !values[1].All(char.IsAsciiDigit) ? GameConfigText.NotAXuid
                  : null));
      return;
    }

    Context.Show(new PromptDialog(
        GameConfigText.AddPlayerTitle,
        [new PromptField(GameConfigText.Xuid, "", GameConfigText.XuidExample)],
        values => ChoosePermission(
            values[0],
            PlayerListFile.Text(
                file.Players.FirstOrDefault(p => PlayerListFile.Text(p, "xuid") == values[0]),
                "permission"),
            permission => {
              file.AddPlayer(new Player("", values[0], permission));
              PlayersChanged(
                  file,
                  file.Players.ToList().FindIndex(
                      p => PlayerListFile.Text(p, "xuid") == values[0]));
            }),
        validate: values =>
            values[0].Length == 0 ? CommonText.Required
                : !values[0].All(char.IsAsciiDigit) ? GameConfigText.NotAXuid
                : null));
  }

  private void ShowPlayerMenu(PlayerListFile file, int index, JsonNode? player) {
    List<MenuItem> items = [];
    string label = PlayerLabel(file, player);
    if (player is JsonObject entry && IsAllowlist(file)) {
      items.Add(Item(
          IgnoresLimit(entry) ? GameConfigText.ApplyLimit : GameConfigText.IgnoreLimit,
          () => file.ToggleIgnoresLimit(index)));
    } else if (player is JsonObject listed) {
      string xuid = PlayerListFile.Text(listed, "xuid");
      items.Add(Item(
          GameConfigText.ChangePermission,
          () => ChoosePermission(
              label, PlayerListFile.Text(listed, "permission"),
              permission => file.AddPlayer(new Player("", xuid, permission)))));
    }

    items.Add(Item(GameConfigText.Remove, () => {
      if (label.Length > 0) {
        file.RemovePlayer(label);
      }

      PlayersChanged(file, null);
    }));
    Context.ShowMenu(label, [.. items]);
  }

  private void ChoosePermission(string title, string current, Action<string> chosen) {
    IReadOnlyList<string> permissions = PlayerListFile.PermissionLevels;
    Context.Show(new ChoiceDialog(
        title.Length > 0 ? title : GameConfigText.Permission,
        [
          .. permissions.Select(permission => new ChoiceItem(permission, permission switch {
            "operator" => GameConfigText.OperatorDetail,
            "member" => GameConfigText.MemberDetail,
            _ => GameConfigText.VisitorDetail,
          })),
        ],
        index => chosen(permissions[index]),
        selected: permissions.Contains(current)
            ? permissions.ToList().IndexOf(current)
            : permissions.ToList().IndexOf("member")));
  }

  private void PlayersChanged(PlayerListFile file, int? index) {
    RefreshEntries();
    if (index is { } player && _files is { } files) {
      _lists[Array.IndexOf(files, file)].Select(row => row == player);
    }
  }

  private StyledLine RenderPlayer(int section, int index) {
    if (index == AddRow) {
      return new StyledLine(
          "+ " + GameConfigText.AddPlayer, ReadOnly ? Theme.Muted : Theme.Accent);
    }

    if (_files?[section] is not PlayerListFile file || index >= file.Players.Count) {
      return new StyledLine();
    }

    JsonNode? player = file.Players[index];
    if (player is not JsonObject) {
      return new StyledLine("  " + PlayerLabel(file, player), Theme.Muted);
    }

    StyledLine line = new("  " + Pad(PlayerLabel(file, player), _nameWidth) + " ");
    if (!IsAllowlist(file)) {
      return line.Add(PlayerListFile.Text(player, "permission"));
    }

    line.Add(PlayerListFile.Text(player, "xuid"), Theme.Muted);
    return IgnoresLimit(player)
        ? line.Add("  " + GameConfigText.IgnoresLimit, Theme.Tag)
        : line;
  }

  #endregion

  private static int NameWidth(GameFile file, int width) {
    IEnumerable<string> names = file switch {
      PropertiesFile { Editable: true } properties => properties.Entries.Select(p => p.Key),
      PlayerListFile players =>
          players.Players.Where(p => p is JsonObject).Select(p => PlayerLabel(players, p)),
      _ => [],
    };
    return Math.Clamp(
        names.Select(TextWidth.Of).DefaultIfEmpty(0).Max(), 1,
        Math.Clamp(width - 3 - 14, 1, 40));
  }

  private List<StyledLine> Details(GameFile file, int width) {
    List<StyledLine> lines = [];
    void Add(string text, Style style) =>
        lines.AddRange(TextWidth.Wrap(text, width).Select(line => new StyledLine(line, style)));

    if (CurrentProperty is { } property && file is PropertiesFile properties) {
      string value = properties.ValueOf(property);
      if (TextWidth.Of(property.Key) > _nameWidth) {
        Add(property.Key, Theme.Strong);
      }

      if (TextWidth.Of(value) > ValueWidth) {
        Add(value, default);
      }

      if (properties.IsChanged(property)) {
        Add(
            GameConfigText.Original(
                property.Original.Length == 0 ? GameConfigText.EmptyValue : property.Original),
            Theme.Accent);
      }

      foreach (string comment in property.Comment.Where(comment => comment.Length > 0)) {
        Add(comment, Theme.Muted);
      }
    } else if (file is PlayerListFile players && CurrentList.HasCurrent
        && CurrentList.Current == AddRow) {
      if (ReadOnly) {
        Add(CommonText.StopServerFirst, Theme.Warning);
      }

      Add(
          IsAllowlist(players) ? GameConfigText.AllowlistDetail : GameConfigText.PermissionsDetail,
          Theme.Muted);
    }

    return lines;
  }
}
