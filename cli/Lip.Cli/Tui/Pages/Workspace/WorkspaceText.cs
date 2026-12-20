using Lip.Cli.Tui.I18n;

namespace Lip.Cli.Tui.Pages.Workspace;

/// The text of the Workspace page.
public static class WorkspaceText {
  public static string Title => L.T("Workspace", "工作区", "工作區");

  // The panes.
  public static string List => L.T("Workspace list", "工作区列表", "工作區清單");
  public static string Details => L.T("Details", "详情", "詳細資訊");

  // The information about a workspace.
  public static string Path => L.T("Path", "路径", "路徑");
  public static string Game => L.T("Game", "游戏", "遊戲");
  public static string Loader => L.T("Loader", "加载器", "載入器");
  public static string Mods => L.T("Mods", "模组", "模組");
  public static string Dependencies => L.T("Dependencies", "依赖", "相依套件");
  public static string Server => L.T("Server", "服务器", "伺服器");
  public static string AutoRestart => L.T("Auto restart", "自动重启", "自動重新啟動");
  public static string World => L.T("World", "世界", "世界");
  public static string GameMode => L.T("Game mode", "游戏模式", "遊戲模式");
  public static string Port => L.T("Port", "端口", "連接埠");
  public static string Manifest => "lip.toml";
  public static string NotInstalled => L.T("Not installed", "未安装", "未安裝");
  public static string None => L.T("None", "无", "無");
  public static string On => L.T("On", "开启", "開啟");
  public static string Off => L.T("Off", "关闭", "關閉");
  public static string Present => L.T("Present", "存在", "存在");
  public static string Absent => L.T("Absent", "不存在", "不存在");

  public static string NotSetUp =>
      L.T(
          "No server yet: the Server page sets one up.",
          "尚无服务器：可在服务器页安装。",
          "尚無伺服器：可在伺服器頁安裝。");

  public static string Unreadable => L.T("Cannot be read", "无法读取", "無法讀取");

  // GitHub reachability (protocol/lip-tui.1.scd, "GitHub reachability").
  public static string GithubTitle => L.T("GitHub unreachable", "无法连接 GitHub", "無法連線 GitHub");
  public static string GithubQuestion =>
      L.T("How should lip reach GitHub?", "lip 应如何连接 GitHub？", "lip 要如何連線 GitHub？");
  public static string GithubProxy => L.T("Use a proxy", "使用代理", "使用代理伺服器");

  public static string GithubProxyDetail =>
      L.T(
          "Enter the URL of a GitHub proxy; lip tests it first.",
          "输入 GitHub 代理的网址，lip 会先测试。",
          "輸入 GitHub 代理伺服器的網址，lip 會先測試。");

  public static string GithubDirectDetail =>
      L.T(
          "Keep connecting directly, and do not ask again.",
          "保持直接连接，不再询问。",
          "維持直接連線，不再詢問。");

  public static string GithubLaterDetail =>
      L.T(
          "Change nothing, and ask again next time.",
          "不做更改，下次启动时再问。",
          "不做變更，下次啟動時再問。");

  public static string GithubDirectSaved =>
      L.T("Direct connection saved.", "已设为直接连接。", "已設為直接連線。");
}
