// The normative public API of the lip SDK for Java (sdk/java): the public types and members that carry out what the
// clients of the SDKs of lip need, with every public type that their signatures reach; a public type or member of
// the SDK that prot/sdk/java/ does not declare is not part of its API (prot/lip-protocol.7.scd). Its behaviour is
// defined by the other pages of prot/.
// A stub: interfaces and abstract declarations are as they are; the concrete methods and constructors of classes
// throw UnsupportedOperationException. A class has no constructors but those declared here (no implicit default one),
// and a final field is declared without its initialisation unless its value is part of the API.
package org.levimc.lip.packagefile;

import java.util.List;

/** An installed package of a state file (a member of {@code packages}, prot/state.json.5.scd). Immutable. */
public final class StatePackage {
    private StatePackage() { throw new UnsupportedOperationException(); }

    /** Its package file as prot/lip-package.7.scd, "Resolution" read it; every member is kept. */
    public PackageFileDocument manifest() { throw new UnsupportedOperationException(); }

    /** The variant of its source. */
    public String variant() { throw new UnsupportedOperationException(); }

    /** Whether a request named it. */
    public boolean explicit() { throw new UnsupportedOperationException(); }

    /** Its source; a local path as the file: URI of its absolute path. */
    public String ref() { throw new UnsupportedOperationException(); }

    /** 40 lowercase hexadecimal digits; null when it has none. */
    public String commit() { throw new UnsupportedOperationException(); }

    /** The files it owns, workspace-relative and '/'-separated. */
    public List<String> files() { throw new UnsupportedOperationException(); }

    /** The hooks hash whose hook commands the user let run; null when none. */
    public String hooksConfirmed() { throw new UnsupportedOperationException(); }

    /** The files of other packages that it overrode; empty when none. */
    public List<Override> overrides() { throw new UnsupportedOperationException(); }
}
