// The normative public API of the lip SDK for Java (sdk/java): every item of prot/lip-sdk.3.scd is declared here, and
// no public item outside it is part of the API (prot/lip-protocol.7.scd). Behaviour is defined by the pages of prot/.
// A stub: interfaces and abstract declarations are as they are; concrete methods and constructors throw
// UnsupportedOperationException. A class has no constructors but those declared here.
package org.levimc.lip.engine;

import java.util.List;

/** An installed package from the state file (prot/lip-sdk.3.scd, "engine"). */
public final class InstalledPackage {
    public InstalledPackage(String identity, String id, String variant, String version, String name,
            String description, String logo, List<String> tags, boolean explicit, String ref,
            List<String> files) { throw new UnsupportedOperationException(); }

    public InstalledPackage(String identity, String id, String variant, String version, String name,
            String description, String logo, List<String> tags, boolean explicit, String ref,
            List<String> files, List<String> worlds) { throw new UnsupportedOperationException(); }

    public String identity() { throw new UnsupportedOperationException(); }

    public String id() { throw new UnsupportedOperationException(); }

    public String variant() { throw new UnsupportedOperationException(); }

    public String version() { throw new UnsupportedOperationException(); }

    public String name() { throw new UnsupportedOperationException(); }

    public String description() { throw new UnsupportedOperationException(); }

    public String logo() { throw new UnsupportedOperationException(); }

    public List<String> tags() { throw new UnsupportedOperationException(); }

    public boolean explicit() { throw new UnsupportedOperationException(); }

    public String ref() { throw new UnsupportedOperationException(); }

    public List<String> files() { throw new UnsupportedOperationException(); }

    public List<String> worlds() { throw new UnsupportedOperationException(); }
}
