using System.Buffers.Binary;

namespace Lip.Cli.Internal;

/// The CRC-32 of ZIP archives, which ZipArchive does not check when it reads.
internal struct Crc32 {
  // Eight tables, to take eight bytes at a time.
  private static readonly uint[] s_table = Table();

  private uint _inverted;

  public readonly uint Value => _inverted;

  public void Append(ReadOnlySpan<byte> bytes) {
    uint[] t = s_table;
    uint crc = ~_inverted;
    while (bytes.Length >= 8) {
      uint low = BinaryPrimitives.ReadUInt32LittleEndian(bytes) ^ crc;
      uint high = BinaryPrimitives.ReadUInt32LittleEndian(bytes[4..]);
      crc = t[1792 + (low & 0xFF)] ^ t[1536 + ((low >> 8) & 0xFF)]
          ^ t[1280 + ((low >> 16) & 0xFF)] ^ t[1024 + (low >> 24)]
          ^ t[768 + (high & 0xFF)] ^ t[512 + ((high >> 8) & 0xFF)]
          ^ t[256 + ((high >> 16) & 0xFF)] ^ t[high >> 24];
      bytes = bytes[8..];
    }

    foreach (byte b in bytes) {
      crc = t[(crc ^ b) & 0xFF] ^ (crc >> 8);
    }

    _inverted = ~crc;
  }

  private static uint[] Table() {
    uint[] t = new uint[2048];
    for (uint i = 0; i < 256; i++) {
      uint c = i;
      for (int k = 0; k < 8; k++) {
        c = (c & 1) != 0 ? 0xEDB88320 ^ (c >> 1) : c >> 1;
      }

      t[i] = c;
    }

    for (int i = 256; i < t.Length; i++) {
      t[i] = t[t[i - 256] & 0xFF] ^ (t[i - 256] >> 8);
    }

    return t;
  }
}
