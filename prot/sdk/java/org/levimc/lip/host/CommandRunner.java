// The normative public API of the lip SDK for Java (sdk/java): the public types and members that carry out what the
// clients of the SDKs of lip need, with every public type that their signatures reach; a public type or member of
// the SDK that prot/sdk/java/ does not declare is not part of its API (prot/lip-protocol.7.scd). Its behaviour is
// defined by the other pages of prot/.
// A stub: interfaces and abstract declarations are as they are; the concrete methods and constructors of classes
// throw UnsupportedOperationException. A class has no constructors but those declared here (no implicit default one),
// and a final field is declared without its initialisation unless its value is part of the API.
package org.levimc.lip.host;

import java.io.File;
import java.util.Map;

import org.levimc.lip.Cancel;
import org.levimc.lip.LipException;

/**
 * Runs the commands of packages, such as hook commands (prot/lip-sdk.3.scd, "Host interfaces"; prot/lip-workspace.7.scd, "Running
 * programs"). The host decides how: with {@code sh}, Wine or {@code cmd}; the SDK starts no process by itself.
 */
public interface CommandRunner {
    /**
     * Runs {@code command} in {@code directory}, with the environment of the host and the variables of {@code env}
     * added, and returns its exit code. What it writes goes to {@code output} ({@link Reporter#info}, one line per
     * call). When {@code cancel} fires, the command is stopped, with its descendants, and it fails with
     * {@code ERR_PKG_TASK_CANCELLED}; a command that cannot be started fails as well.
     */
    int run(File directory, String command, Map<String, String> env, Reporter output, Cancel cancel)
            throws LipException;
}
