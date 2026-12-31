// The normative public API of the lip SDK for Java (sdk/java): every item of protocol/lip-sdk.3.scd is declared here, and
// no public item outside it is part of the API (protocol/lip-protocol.7.scd). Behaviour is defined by the pages of protocol/.
// A stub: interfaces and abstract declarations are as they are; concrete methods and constructors throw
// UnsupportedOperationException. A class has no constructors but those declared here.
package org.levimc.lip.config;

import java.util.List;

import org.levimc.lip.Cancel;
import org.levimc.lip.LipException;

/**
 * Reads and changes the configuration of the two scopes, which the host stores (protocol/lip-config.1.scd;
 * protocol/config.toml.5.scd; protocol/lip-sdk.3.scd, "Host interfaces", ConfigProvider).
 */
public final class ConfigStore {
    private ConfigStore() { throw new UnsupportedOperationException(); }

    public String get(Scope scope, String key, Cancel cancel) throws LipException { throw new UnsupportedOperationException(); }

    public List<Setting> list(Scope scope, Cancel cancel) throws LipException { throw new UnsupportedOperationException(); }

    public void set(Scope scope, String key, String value, Cancel cancel) throws LipException { throw new UnsupportedOperationException(); }

    public void delete(Scope scope, String key, Cancel cancel) throws LipException { throw new UnsupportedOperationException(); }
}
