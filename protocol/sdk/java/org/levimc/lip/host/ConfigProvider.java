// The declarations of the lip SDK for Java. What they do is defined by protocol/lip-sdk.3.scd.
package org.levimc.lip.host;

import java.io.File;
import java.util.Map;

import org.levimc.lip.Cancel;
import org.levimc.lip.LipException;

/**
 * Stores the configuration for the SDK: of the user when {@code workspace} is null, otherwise of the workspace at that
 * absolute path. Must be safe to call from several threads.
 */
public interface ConfigProvider {
    /** The stored value of {@code key}, or null when it has none. */
    String get(File workspace, String key, Cancel cancel) throws LipException;

    /** The stored values by key. */
    Map<String, String> list(File workspace, Cancel cancel) throws LipException;

    void set(File workspace, String key, String value, Cancel cancel) throws LipException;

    /** Removes the value of {@code key}, and succeeds when it has none. */
    void delete(File workspace, String key, Cancel cancel) throws LipException;
}
