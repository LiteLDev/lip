using Lip.Cli.Tui.I18n;

namespace Lip.Cli.Tui.Pages.Tools;

/// The text of the Tools page.
public static class ToolsText {
  public static string Title => L.T("Develop Tools", "开发工具", "開發工具");

  // The actions: what the list shows, with … when the action asks first.
  public static string Init => L.T("Create lip.toml", "创建 lip.toml", "建立 lip.toml");
  public static string Migrate => L.T("Migrate tooth.json", "迁移 tooth.json", "移轉 tooth.json");
  public static string Export => L.T("Export modpack…", "导出整合包…", "匯出整合包…");

  // One sentence about the selected action, for the details area.
  public static string InitAbout =>
      L.T(
          "Writes a lip.toml for a new package in the workspace.",
          "在工作区中为新包创建 lip.toml。",
          "在工作區中為新套件建立 lip.toml。");
  public static string MigrateAbout =>
      L.T(
          "Converts the tooth.json in the workspace to a lip.toml.",
          "将工作区中的 tooth.json 转换为 lip.toml。",
          "將工作區中的 tooth.json 轉換為 lip.toml。");
  public static string ExportAbout =>
      L.T(
          "Saves the server, its mods and worlds as a .mcmodpack modpack that lip installs.",
          "将服务器及其模组和世界保存为可由 lip 安装的 .mcmodpack 整合包。",
          "將伺服器及其模組和世界儲存為可由 lip 安裝的 .mcmodpack 整合包。");

  // Why an action cannot be done in the selected workspace.
  public static string Exists(string file) =>
      L.T($"{file} already exists here.", $"这里已有 {file}。", $"這裡已有 {file}。");
  public static string NoFile(string file) =>
      L.T($"There is no {file} here.", $"这里没有 {file}。", $"這裡沒有 {file}。");
  public static string NoServer =>
      L.T(
          "This workspace has no server yet.",
          "这个工作区还没有服务器。",
          "這個工作區還沒有伺服器。");

  // The results.
  public static string Created(string file) =>
      L.T($"Created {file}.", $"已创建 {file}。", $"已建立 {file}。");
  public static string Migrated =>
      L.T(
          "Migrated tooth.json to lip.toml.",
          "已将 tooth.json 迁移为 lip.toml。",
          "已將 tooth.json 移轉為 lip.toml。");

  // Exporting a modpack: what it is called, what it shares, and where it is saved.
  public static string ExportTitle => L.T("Export modpack", "导出整合包", "匯出整合包");
  public static string SaveTitle => L.T("Save modpack", "保存整合包", "儲存整合包");
  public static string Name => L.T("Name", "名称", "名稱");
  public static string Version => L.T("Version", "版本", "版本");
  public static string NoWorlds => L.T("Leave out worlds", "不含世界", "不含世界");
  public static string Shares => L.T("Shared", "将导出", "將匯出");
  public static string SaveAs => L.T("Save as…", "另存为…", "另存新檔…");
  public static string Pinned => L.T("Packages by version", "按版本依赖的包", "依版本相依的套件");
  public static string Packs => L.T("Packs", "资源包与行为包", "資源包與行為包");
  public static string Addons => L.T("Add-ons", "附加包", "附加包");
  public static string Worlds => L.T("Worlds", "世界", "世界");
  public static string ModFolders => L.T("Mod folders", "模组文件夹", "模組資料夾");
  public static string OtherFiles => L.T("Other files", "其他文件", "其他檔案");
  public static string ConfigFiles => L.T("Configuration files", "配置文件", "設定檔");
  public static string Group(string title, int count) => $"{title} ({count})";
  public static string Files(int count) =>
      L.T(count == 1 ? "1 file" : $"{count} files", $"{count} 个文件", $"{count} 個檔案");
  public static string NotAVersion =>
      L.T(
          "Write the version as 1.0.0 is written.",
          "请按 1.0.0 的格式填写版本。",
          "請依 1.0.0 的格式填寫版本。");
  public static string Replace(string file) =>
      L.T($"{file} already exists. Overwrite it?", $"{file} 已存在。要覆盖吗？", $"{file} 已存在。要覆寫嗎？");
  public static string Exported(string file) =>
      L.T($"Exported the modpack to {file}.", $"已将整合包导出到 {file}。", $"已將整合包匯出至 {file}。");

  // The status area.
  public static string Found => L.T("Found", "已存在", "已存在");
  public static string Missing => L.T("None", "不存在", "不存在");
}
