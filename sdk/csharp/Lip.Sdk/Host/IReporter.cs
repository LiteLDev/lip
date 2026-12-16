namespace Lip.Sdk.Host;

/// Tells the user what the SDK does (prot/lip-sdk.3.scd, "Host interfaces", Reporter).
public interface IReporter {
  void Info(string message);

  void Success(string message);

  void Warning(string message);

  void Error(string message);

  /// The progress of a task of the SDK.
  void Progress(Progress progress);
}
