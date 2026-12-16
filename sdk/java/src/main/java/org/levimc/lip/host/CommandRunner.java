package org.levimc.lip.host;

import java.io.File;
import java.io.IOException;
import java.util.Map;
import java.util.function.Consumer;

import org.levimc.lip.engine.Cancel;

/**
 * Runs the commands of packages, such as hook commands (lip-sdk(3), "Host interfaces"). The host decides how: with
 * {@code sh}, Wine or {@code cmd}; the SDK starts no process by itself.
 */
public interface CommandRunner {
    /**
     * Runs {@code command} in the directory {@code dir}, with the environment of the host and the variables of
     * {@code env} added, and returns its exit code. Each line that it writes to its standard output or standard error
     * is passed to {@code output} (which may be null) without its line break. When {@code cancel} fires, the command
     * is stopped, with its descendants, and InterruptedIOException is thrown. IOException: it could not be started.
     */
    int run(File dir, String command, Map<String, String> env, Consumer<String> output, Cancel cancel) throws IOException;
}
