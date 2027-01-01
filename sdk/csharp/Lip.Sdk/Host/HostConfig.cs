namespace Lip.Sdk;

/// The settings of the user that the SDK follows (protocol/lip-sdk.3.scd, "Host"): GithubProxy is a
/// github_proxy value, "" being direct; with IgnoreScripts no hook command runs.
public sealed record HostConfig(string GithubProxy = "", bool IgnoreScripts = false);
