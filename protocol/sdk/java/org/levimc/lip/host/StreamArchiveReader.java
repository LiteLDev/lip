// The declarations of the lip SDK for Java. What they do is defined by protocol/lip-sdk.3.scd.
package org.levimc.lip.host;

import java.io.InputStream;

import org.levimc.lip.Cancel;
import org.levimc.lip.LipException;

/**
 * Optional {@link ArchiveReader} that gives the content of a file as a stream of the bytes {@link #open} returns; the
 * caller closes it.
 */
public interface StreamArchiveReader extends ArchiveReader {
    InputStream openStream(String file, Cancel cancel) throws LipException;
}
