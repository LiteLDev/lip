using Lip.Sdk.Internal.Infrastructure;

namespace Lip.Sdk.Tests.Infrastructure;

public class ExclusiveFileTests {
  [Theory]
  [InlineData(0, true)]
  [InlineData(11, false)] // EAGAIN: another process holds the lock.
  [InlineData(13, true)]  // EACCES, EINVAL, ENOLCK, ENOSYS, EOPNOTSUPP: there is no such lock.
  [InlineData(22, true)]
  [InlineData(37, true)]
  [InlineData(38, true)]
  [InlineData(95, true)]
  public void TryLock_FailsOnlyForAnotherHolder(int error, bool expected) {
    Queue<int> errors = new([4, error]); // EINTR first, which is tried again.

    Assert.Equal(expected, ExclusiveFile.TryLock(errors.Dequeue));
    Assert.Empty(errors);
  }
}
