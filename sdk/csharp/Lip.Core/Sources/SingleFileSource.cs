namespace Lip.Core.Sources;

/// An archive of one file held in memory, e.g. the lip.toml of a local package file
/// (protocol/lip-package.md, "Local paths").
public class SingleFileSource(string key, byte[] content) : ISource {
  private readonly string _key = key;
  private readonly byte[] _content = content;

  public IEnumerable<string> Keys => [_key];

  public Task<Stream> OpenRead(string key) => key == _key
      ? Task.FromResult<Stream>(new MemoryStream(_content, writable: false))
      : throw new FileNotFoundException($"The archive has no file '{key}'; it holds only {_key}.");
}
