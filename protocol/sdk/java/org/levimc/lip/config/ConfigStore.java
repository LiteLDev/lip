// The declarations of the lip SDK for Java. What they do is defined by protocol/lip-sdk.3.scd.
package org.levimc.lip.config;

import java.util.List;

import org.levimc.lip.Cancel;
import org.levimc.lip.LipException;

/** Reads and changes the configuration of the two scopes, which the host stores. */
public final class ConfigStore {
    private ConfigStore() { throw new UnsupportedOperationException(); }

    public String get(Scope scope, String key, Cancel cancel) throws LipException { throw new UnsupportedOperationException(); }

    public List<Setting> list(Scope scope, Cancel cancel) throws LipException { throw new UnsupportedOperationException(); }

    public void set(Scope scope, String key, String value, Cancel cancel) throws LipException { throw new UnsupportedOperationException(); }

    public void delete(Scope scope, String key, Cancel cancel) throws LipException { throw new UnsupportedOperationException(); }
}
