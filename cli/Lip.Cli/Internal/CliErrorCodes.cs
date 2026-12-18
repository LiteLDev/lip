namespace Lip.Cli.Internal;

/// App-side error codes for CLI modules (Catalogue, ModConfig) that live outside Core Lip.Sdk.
internal static class CliErrorCodes {
  public const string PkgIndexTimeout = "ERR_PKG_INDEX_TIMEOUT";
  public const string PkgIndexUnavailable = "ERR_PKG_INDEX_UNAVAILABLE";
  public const string ModConfigPath = "ERR_MODCFG_PATH";
  public const string ModConfigRead = "ERR_MODCFG_READ";
  public const string ModConfigParse = "ERR_MODCFG_PARSE";
  public const string ModConfigValue = "ERR_MODCFG_VALUE";
  public const string ModConfigWrite = "ERR_MODCFG_WRITE";
}
