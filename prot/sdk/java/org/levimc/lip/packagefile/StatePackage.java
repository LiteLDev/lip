// The normative public API of the lip SDK for Java (sdk/java): every item of prot/lip-sdk.3.scd is declared here, and
// no public item outside it is part of the API (prot/lip-protocol.7.scd). Behaviour is defined by the pages of prot/.
// A stub: interfaces and abstract declarations are as they are; concrete methods and constructors throw
// UnsupportedOperationException. A class has no constructors but those declared here.
package org.levimc.lip.packagefile;

import java.util.List;

/** An installed package in a state file (prot/state.json.5.scd). */
public final class StatePackage {
    public StatePackage(PackageFileDocument manifest, String variant, boolean explicit, String ref,
            String commit, List<String> files, String hooksConfirmed, List<Override> overrides) { throw new UnsupportedOperationException(); }

    public StatePackage(PackageFileDocument manifest, String variant, boolean explicit, String ref,
            String commit, List<String> files, List<String> worlds, String hooksConfirmed, List<Override> overrides) { throw new UnsupportedOperationException(); }

    public PackageFileDocument manifest() { throw new UnsupportedOperationException(); }

    public String variant() { throw new UnsupportedOperationException(); }

    public boolean explicit() { throw new UnsupportedOperationException(); }

    public String ref() { throw new UnsupportedOperationException(); }

    public String commit() { throw new UnsupportedOperationException(); }

    public List<String> files() { throw new UnsupportedOperationException(); }

    public List<String> worlds() { throw new UnsupportedOperationException(); }

    public String hooksConfirmed() { throw new UnsupportedOperationException(); }

    public List<Override> overrides() { throw new UnsupportedOperationException(); }
}
