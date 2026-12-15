using Lip.Cli.Tui.I18n;
using Lip.Cli.Tui.Widgets;

namespace Lip.Cli.Tui.Pages.Mods;

/// The text of the Mods page.
public static class ModsText {
  public static string Title => L.T("Mods", "模组", "模組");

  // The action rows, each with the one sentence of the details area.
  public static string InstallFromSource =>
      L.T("Install from source…", "从来源安装…", "從來源安裝…");
  public static string InstallFromSourceDetail =>
      L.T(
          "A repository, an https:// URL of a .zip file, or a local .zip file, .toml file or folder.",
          "可以是仓库、.zip 文件的 https:// 网址，或本地的 .zip 文件、.toml 文件或文件夹。",
          "可以是儲存庫、.zip 檔案的 https:// 網址，或本機的 .zip 檔案、.toml 檔案或資料夾。");
  public static string UpdateAll => L.T("Update all", "全部更新", "全部更新");
  public static string UpdateAllDetail =>
      L.T(
          "Updates every mod that you installed.",
          "更新你安装的所有模组。",
          "更新你安裝的所有模組。");
  public static string GetModsDetail =>
      L.T(
          "Find mods and more in Resources.",
          "在资源中查找模组等内容。",
          "在資源中尋找模組等內容。");
  public static string SetUpServerDetail =>
      L.T(
          "This workspace has no server yet.",
          "这个工作区还没有服务器。",
          "這個工作區還沒有伺服器。");

  /// The line of the page while the server of the workspace runs.
  public static string ServerRuns =>
      L.T(
          "The server is running. Stop it to change mods.",
          "服务器运行中，停止后才能更改模组。",
          "伺服器執行中，停止後才能變更模組。");

  // The list.
  public static string Installed(int count) =>
      L.T($"Installed ({count})", $"已安装（{count}）", $"已安裝（{count}）");
  public static string Checked(int count) =>
      L.T($"{count} checked", $"已勾选 {count} 个", $"已勾選 {count} 個");
  public static string Version => L.T("Version", "版本", "版本");

  // What a package is, in the details area.
  public static string ExplicitDetail =>
      L.T("Installed by you.", "由你安装。", "由你安裝。");
  public static string DependencyDetail =>
      L.T(
          "Installed because another mod needs it.",
          "因其他模组需要而安装。",
          "因其他模組需要而安裝。");

  // The action menu of a row.
  public static string Details => ModDetailsText.Details;
  public static string DetailsOf(string name) =>
      L.T($"Details of {name}", $"{name} 的详情", $"{name} 的詳細資料");
  public static string UpdateToNeedsRepository =>
      L.T(
          "Only a mod from a repository has versions.",
          "只有来自仓库的模组才有版本可选。",
          "只有來自儲存庫的模組才有版本可選。");
  public static string Update => L.T("Update", "更新", "更新");
  public static string UpdateTo => L.T("Update to version…", "更新到指定版本…", "更新到指定版本…");
  public static string Uninstall => L.T("Uninstall", "卸载", "解除安裝");
  public static string UpdateChecked(int count) =>
      L.T(
          count == 1 ? "Update 1 mod" : $"Update {count} mods",
          $"更新 {count} 个模组", $"更新 {count} 個模組");
  public static string UninstallChecked(int count) =>
      L.T(
          count == 1 ? "Uninstall 1 mod" : $"Uninstall {count} mods",
          $"卸载 {count} 个模组", $"解除安裝 {count} 個模組");
  public static string UncheckAll => L.T("Uncheck all", "取消全部勾选", "取消全部勾選");

  // The details of a package, from Resources.
  public static string ReadingCatalogue =>
      L.T("Reading Resources…", "正在读取资源…", "正在讀取資源…");
  public static string NotInCatalogue =>
      L.T(
          "Resources has no entry for this mod.",
          "资源中没有这个模组的信息。",
          "資源中沒有這個模組的資訊。");
  public static string CatalogueUnreadable =>
      L.T("Cannot read Resources.", "无法读取资源。", "無法讀取資源。");

  // The ways to name what to install.
  public static string Browse => L.T("Browse…", "浏览…", "瀏覽…");
  public static string BrowseDetail =>
      L.T(
          "Choose a local package, a .mcpack, .mcaddon or .mcworld file, or a folder.",
          "选择本地的包、.mcpack、.mcaddon 或 .mcworld 文件，或文件夹。",
          "選擇本機的套件、.mcpack、.mcaddon 或 .mcworld 檔案，或資料夾。");
  public static string TypeSource => L.T("Type a source…", "输入来源…", "輸入來源…");
  public static string TypeSourceDetail =>
      L.T(
          "A repository, a URL or a path; separate several with spaces.",
          "仓库、网址或路径；多个来源用空格分隔。",
          "儲存庫、網址或路徑；多個來源以空格分隔。");
  public static string InstallLocal => L.T("Local package", "本地包", "本機套件");
  public static string IsWorkspace =>
      L.T("This is the workspace itself.", "这是工作区本身。", "這是工作區本身。");

  // The prompts.
  public static string InstallTitle => L.T("Install from source", "从来源安装", "從來源安裝");
  public static string Source => L.T("Source", "来源", "來源");
  public static string SourcePlaceholder => "github.com/owner/repo@1.2.3";
  public static string UpdateToTitle => L.T("Update to version", "更新到指定版本", "更新到指定版本");
  public static string RefPlaceholder => "1.2.3";
  public static string RefInvalid =>
      L.T(
          "Give a version, branch:<name>, tag:<name> or rev:<commit>.",
          "请填写版本号、branch:<名称>、tag:<名称> 或 rev:<提交>。",
          "請填寫版本號、branch:<名稱>、tag:<名稱> 或 rev:<提交>。");

  // The titles of the operations.
  public static string InstallOperation(string packages) =>
      L.T($"Install {packages}", $"安装 {packages}", $"安裝 {packages}");
  public static string UpdateOperation(string packages) =>
      L.T($"Update {packages}", $"更新 {packages}", $"更新 {packages}");
  public static string UninstallOperation(string packages) =>
      L.T($"Uninstall {packages}", $"卸载 {packages}", $"解除安裝 {packages}");
}
