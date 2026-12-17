package org.levimc.lip.sources;

import java.io.Closeable;
import java.util.List;

import org.levimc.lip.Cancel;
import org.levimc.lip.LipException;

/** Directory archive or ZIP archive source (prot/lip-sdk.3.scd, "sources"). */
public interface ArchiveSource extends Closeable {
    List<String> files();

    byte[] open(String file, Cancel cancel) throws LipException;
}
