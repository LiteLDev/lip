// The declarations of the lip SDK for Java. What they do is defined by protocol/lip-sdk.3.scd.
package org.levimc.lip;

import java.io.Closeable;
import java.util.List;

/** Read-only archive interface exchanged between the SDK and host interfaces. */
public interface ArchiveReader extends Closeable {
    List<String> files();

    byte[] open(String file, Cancel cancel) throws LipException;
}
