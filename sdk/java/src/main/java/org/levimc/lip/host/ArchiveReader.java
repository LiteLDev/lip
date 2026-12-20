package org.levimc.lip.host;

import java.io.Closeable;
import java.util.List;

import org.levimc.lip.Cancel;
import org.levimc.lip.LipException;

/** Read-only archive interface exchanged between the SDK and host interfaces (protocol/lip-sdk.3.scd, "host"). */
public interface ArchiveReader extends Closeable {
    List<String> files();

    byte[] open(String file, Cancel cancel) throws LipException;
}
