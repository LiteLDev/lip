// The declarations of the lip SDK for Java. What they do is defined by protocol/lip-sdk.3.scd.
package org.levimc.lip;

import java.io.File;
import java.util.Map;

/** Runs hook commands in a workspace for the SDK. */
public interface CommandRunner {
    int run(File directory, String command, Map<String, String> env, Reporter output, Cancel cancel)
            throws LipException;
}
