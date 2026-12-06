using Lip.Cli.Tui.I18n;

namespace Lip.Cli.Tui.Pages.Config;

/// The text of the Config page. The text of its game part is in GameConfigText, and that of
/// its mod part in ModConfigText.
public static class ConfigText {
  // Settings is 設定 in Traditional Chinese: the configuration files are 組態.
  public static string Title => L.T("Config", "配置", "組態");

  // The headings of the groups of the list.
  public static string Game => L.T("Game", "游戏", "遊戲");
  public static string Mods => L.T("Mods", "模组", "模組");
}
