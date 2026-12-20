namespace Lip.Sdk.Host;

/// Receives user-facing messages and progress records from the SDK (protocol/lip-sdk.3.scd, "Host
/// interfaces"). Must be safe to call from several threads.
public interface IReporter {
  void Info(string message);

  void Success(string message);

  void Warning(string message);

  void Error(string message);

  void Progress(Progress record);
}
