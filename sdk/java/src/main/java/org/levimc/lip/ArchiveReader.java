package org.levimc.lip;

import java.io.Closeable;
import java.util.List;


/** Read-only archive interface exchanged between the SDK and host interfaces (protocol/lip-sdk.3.scd, "Host interfaces"). */
public interface ArchiveReader extends Closeable {
    List<String> files();

    byte[] open(String file, Cancel cancel) throws LipException;
}
