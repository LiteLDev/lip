// The declarations of the lip SDK for Java. What they do is defined by protocol/lip-sdk.3.scd.
package org.levimc.lip.packagefile;

import java.io.File;

import org.levimc.lip.Cancel;
import org.levimc.lip.LipException;

/** Operations and constants of the module {@code packagefile}. */
public final class PackageFile {
    private PackageFile() { throw new UnsupportedOperationException(); }

    public static final String STATE_FILE_NAME = ".lip/state.json";
    public static final String JOURNAL_FILE_NAME = ".lip/journal";
    public static final String LOCK_FILE_NAME = ".lip/lock";

    public static PackageFileDocument parse(byte[] text) throws LipException { throw new UnsupportedOperationException(); }

    public static StateFile readState(File workspace) throws LipException { throw new UnsupportedOperationException(); }

    public static PackageFileDocument init(File directory, InitOptions options, Cancel cancel) throws LipException { throw new UnsupportedOperationException(); }

    public static PackageFileDocument migrate(File directory, Asker answer, Cancel cancel) throws LipException { throw new UnsupportedOperationException(); }
}
