package org.levimc.lip;

import java.io.InputStream;


/** Optional {@link ArchiveReader} that gives the content of a file as a stream of the bytes {@link #open} returns; the caller closes it (protocol/lip-sdk.3.scd, "Host interfaces"). */
public interface StreamArchiveReader extends ArchiveReader {
    InputStream openStream(String file, Cancel cancel) throws LipException;
}
