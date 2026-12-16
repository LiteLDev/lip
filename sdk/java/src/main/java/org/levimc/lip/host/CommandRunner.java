package org.levimc.lip.host;

import java.io.File;
import java.util.Map;

import org.levimc.lip.Cancel;
import org.levimc.lip.LipException;

/**
 * Runs the commands of packages, such as hook commands (lip-sdk(3), "Host interfaces"; lip-workspace(7), "Running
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
