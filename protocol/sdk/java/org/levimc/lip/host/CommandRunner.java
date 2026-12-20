// The normative public API of the lip SDK for Java (sdk/java): every item of protocol/lip-sdk.3.scd is declared here, and
// no public item outside it is part of the API (protocol/lip-protocol.7.scd). Behaviour is defined by the pages of protocol/.
// A stub: interfaces and abstract declarations are as they are; concrete methods and constructors throw
// UnsupportedOperationException. A class has no constructors but those declared here.
package org.levimc.lip.host;

import java.io.File;
import java.util.Map;

import org.levimc.lip.Cancel;
import org.levimc.lip.LipException;

/** Runs hook commands in a workspace for the SDK (protocol/lip-sdk.3.scd, "Host interfaces"). */
public interface CommandRunner {
    int run(File directory, String command, Map<String, String> env, Reporter output, Cancel cancel)
            throws LipException;
}
