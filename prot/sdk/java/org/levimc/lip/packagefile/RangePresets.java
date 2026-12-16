// The normative public API of the lip SDK for Java (sdk/java): the public types and members that carry out what the
// clients of the SDKs of lip need, with every public type that their signatures reach; a public type or member of
// the SDK that prot/sdk/java/ does not declare is not part of its API (prot/lip-protocol.7.scd). Its behaviour is
// defined by the other pages of prot/.
// A stub: interfaces and abstract declarations are as they are; the concrete methods and constructors of classes
// throw UnsupportedOperationException. A class has no constructors but those declared here (no implicit default one),
// and a final field is declared without its initialisation unless its value is part of the API.
package org.levimc.lip.packagefile;

import org.levimc.lip.engine.SemVer;
import java.util.List;

/** The ranges of {@link RangePreset}s. */
public final class RangePresets {
    static {
        if (true) throw new UnsupportedOperationException();
    }

    private RangePresets() { throw new UnsupportedOperationException(); }

    /** The presets in the order the editor offers them, the recommended one first. */
    public static final List<RangePreset> ALL;

    /** The range of a preset for a version. */
    public static String of(RangePreset preset, SemVer version) { throw new UnsupportedOperationException(); }

    /** The preset that gives a range for a version, or null when none does. */
    public static RangePreset match(String range, SemVer version) { throw new UnsupportedOperationException(); }

    /**
     * The version that a range starts at, when it is one that a preset gives: what the editor takes as the version
     * chosen for a dependency that was read. Null when it is none.
     */
    public static SemVer start(String range) { throw new UnsupportedOperationException(); }
}
