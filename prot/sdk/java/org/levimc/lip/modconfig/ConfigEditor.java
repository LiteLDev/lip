// The normative public API of the lip SDK for Java (sdk/java): every item of prot/lip-sdk.3.scd is declared here, and
// no public item outside it is part of the API (prot/lip-protocol.7.scd). Behaviour is defined by the pages of prot/.
// A stub: interfaces and abstract declarations are as they are; concrete methods and constructors throw
// UnsupportedOperationException. A class has no constructors but those declared here.
package org.levimc.lip.modconfig;

import org.levimc.lip.LipException;

/** Interactive editor over a mod configuration value (prot/lip-sdk.3.scd, "modconfig"). Invalid edits throw {@link LipException} ({@code ERR_MODCFG_VALUE}). */
public final class ConfigEditor {
    private ConfigEditor() { throw new UnsupportedOperationException(); }

    public Node value() { throw new UnsupportedOperationException(); }

    public Report report() { throw new UnsupportedOperationException(); }

    public void set(String location, Node value) throws LipException { throw new UnsupportedOperationException(); }

    public void addMember(String location, String key) throws LipException { throw new UnsupportedOperationException(); }

    public void addElement(String location) throws LipException { throw new UnsupportedOperationException(); }

    public void remove(String location) throws LipException { throw new UnsupportedOperationException(); }

    public boolean isReadOnly(String location) { throw new UnsupportedOperationException(); }
}
