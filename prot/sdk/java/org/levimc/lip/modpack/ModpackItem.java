// The normative public API of the lip SDK for Java (sdk/java): every item of prot/lip-sdk.3.scd is declared here, and
// no public item outside it is part of the API (prot/lip-protocol.7.scd). Behaviour is defined by the pages of prot/.
// A stub: interfaces and abstract declarations are as they are; concrete methods and constructors throw
// UnsupportedOperationException. A class has no constructors but those declared here.
package org.levimc.lip.modpack;

import java.util.List;

/** One exportable item in a {@link ModpackPlan} (prot/lip-sdk.3.scd, "modpack"). */
public final class ModpackItem {
    public ModpackItem(String id, Kind kind, String name, String detail, long size,
            List<String> files, boolean required, String owner) { throw new UnsupportedOperationException(); }

    public String id() { throw new UnsupportedOperationException(); }

    public Kind kind() { throw new UnsupportedOperationException(); }

    public String name() { throw new UnsupportedOperationException(); }

    public String detail() { throw new UnsupportedOperationException(); }

    public long size() { throw new UnsupportedOperationException(); }

    public List<String> files() { throw new UnsupportedOperationException(); }

    public boolean required() { throw new UnsupportedOperationException(); }

    public String owner() { throw new UnsupportedOperationException(); }
}
