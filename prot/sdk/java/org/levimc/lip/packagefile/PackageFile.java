// The normative public API of the lip SDK for Java (sdk/java): every item of prot/lip-sdk.3.scd is declared here, and
// no public item outside it is part of the API (prot/lip-protocol.7.scd). Behaviour is defined by the pages of prot/.
// A stub: interfaces and abstract declarations are as they are; concrete methods and constructors throw
// UnsupportedOperationException. A class has no constructors but those declared here.
package org.levimc.lip.packagefile;

import java.io.File;

import org.levimc.lip.Cancel;
import org.levimc.lip.LipException;

/** Operations and constants of the module {@code packagefile} (prot/lip-sdk.3.scd, "packagefile"). */
public final class PackageFile {
    private PackageFile() { throw new UnsupportedOperationException(); }

    public static final String STATE_FILE_NAME = ".lip/state.json";
    public static final String JOURNAL_FILE_NAME = ".lip/journal";
    public static final String LOCK_FILE_NAME = ".lip/lock";

    public static PackageFileDocument parse(byte[] text) throws LipException { throw new UnsupportedOperationException(); }

    public static StateFile readState(File workspace) throws LipException { throw new UnsupportedOperationException(); }

    public static PackageFileDocument init(File directory, InitOptions options, Cancel cancel) throws LipException { throw new UnsupportedOperationException(); }

    public static PackageFileDocument migrate(File directory, Asker answer, Cancel cancel) throws LipException { throw new UnsupportedOperationException(); }

    public static Draft draft(byte[] text) throws LipException { throw new UnsupportedOperationException(); }
}
