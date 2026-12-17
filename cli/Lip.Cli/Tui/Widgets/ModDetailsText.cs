using Lip.Cli.Tui.I18n;
using Lip.Cli.Tui.Pages.GetMods;

namespace Lip.Cli.Tui.Widgets;

/// The text of the details of a mod of Resources (ModDetails, ModDetailsDialog).
public static class ModDetailsText {
  public static string Details => L.T("Details", "详情", "詳細資料");
  public static string Author => L.T("Author", "作者", "作者");
  public static string Source => L.T("Source", "来源", "來源");

  /// The name of a source of Resources.
  public static string SourceName(CatalogSource source) =>
      source == CatalogSource.CurseForge ? "CurseForge" : "LeviMC";
  public static string Downloads => L.T("Downloads", "下载", "下載");

  /// How popular a mod is (CatalogPopularity), as levimc.org/mods names it.
  public static string Heat => L.T("Popularity", "热度", "熱度");
  public static string Id => L.T("Resource ID", "资源 ID", "資源 ID");
  public static string Latest => L.T("Latest", "最新版本", "最新版本");
  public static string Platform => L.T("Platform", "平台", "平台");
  public static string Game => L.T("Game", "游戏", "遊戲");
  public static string Category => L.T("Category", "类别", "類別");

  /// The category of a modpack (CatalogMod.Modpack), as the details of a mod say it.
  public static string Modpack => L.T("Modpack", "整合包", "整合包");
  /// The category "library" of a mod (CatalogMod.Kinds), unlike its tag "library" (Tag).
  public static string Library => L.T("Prerequisite library", "前置库", "前置庫");
  public static string Addon => L.T("Add-on", "附加包", "附加包");
  public static string World => L.T("World", "世界", "世界");
  public static string Tags => L.T("Tags", "标签", "標籤");
  public static string License => L.T("License", "许可证", "授權條款");
  public static string Depends => L.T("Depends", "依赖", "相依");
  public static string Updated => L.T("Updated", "最近更新", "最近更新");
  public static string None => L.T("None", "无", "無");

  /// The name of a featured tag of the catalogue, by its id; other for any other tag.
  public static string Tag(string id, string other) => id switch {
    "adventure" => L.T(other, "冒险", "冒險"),
    "cursed" => L.T(other, "奇奇怪怪", "奇奇怪怪"),
    "decoration" => L.T(other, "装饰", "裝飾"),
    "economy" => L.T(other, "经济", "經濟"),
    "equipment" => L.T(other, "装备", "裝備"),
    "food" => L.T(other, "食物", "食物"),
    "game-mechanics" => L.T(other, "游戏机制", "遊戲機制"),
    // The tag "library", not the category "library" (Library), which is a prerequisite library.
    "library" => L.T(other, "库", "庫"),
    "magic" => L.T(other, "魔法", "魔法"),
    "management" => L.T(other, "管理", "管理"),
    "minigame" => L.T(other, "小游戏", "小遊戲"),
    "mobs" => L.T(other, "生物", "生物"),
    "optimization" => L.T(other, "优化", "優化"),
    "social" => L.T(other, "社交", "社交"),
    "storage" => L.T(other, "存储", "儲存"),
    "technology" => L.T(other, "科技", "科技"),
    "transportation" => L.T(other, "交通运输", "交通運輸"),
    "utility" => L.T(other, "实用", "實用"),
    "worldgen" => L.T(other, "世界生成", "世界生成"),
    _ => other,
  };

  // What a mod offers besides its details.
  public static string Readme => L.T("README", "README", "README");
  public static string OpenInBrowser =>
      L.T("Open in browser", "在浏览器中打开", "在瀏覽器中開啟");

  /// Why the page of a mod cannot be opened.
  public static string NoPage =>
      L.T("This resource has no page.", "此资源没有页面。", "此資源沒有頁面。");
  public static string NoReadme => L.T("No README.", "没有 README。", "沒有 README。");
  public static string NoFile => L.T(
      "Cannot read the details of this resource.", "无法读取此资源的详情。", "無法讀取此資源的詳細資料。");
}
