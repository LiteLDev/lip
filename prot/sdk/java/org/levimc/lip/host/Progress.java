// The normative public API of the lip SDK for Java (sdk/java): the public types and members that carry out what the
// clients of the SDKs of lip need, with every public type that their signatures reach; a public type or member of
// the SDK that prot/sdk/java/ does not declare is not part of its API (prot/lip-protocol.7.scd). Its behaviour is
// defined by the other pages of prot/.
// A stub: interfaces and abstract declarations are as they are; the concrete methods and constructors of classes
// throw UnsupportedOperationException. A class has no constructors but those declared here (no implicit default one),
// and a final field is declared without its initialisation unless its value is part of the API.
package org.levimc.lip.host;

/**
 * The progress of one bar of an operation (lip-sdk(3), "Progress"): {@code current} of {@code total} {@link Unit}s of
 * the {@link Stage} of the package {@code pkg}, where a {@code total} of 0 is unknown.
 */
public final class Progress {
    /** What an operation is doing. */
    public enum Stage {
        TASK, RESOLVE, GIT_FETCH, DOWNLOAD, EXTRACT, PLACE, SCRIPTS, REMOVE, CACHE_CLEAN;

        /** Its name in lip-sdk(3), such as {@code git_fetch}. */
        public String value() { throw new UnsupportedOperationException(); }
    }

    /** What {@code current} and {@code total} count. */
    public enum Unit {
        PACKAGES, OBJECTS, BLOBS, BYTES, FILES, COMMANDS;

        /** Its name in lip-sdk(3), such as {@code bytes}. */
        public String value() { throw new UnsupportedOperationException(); }
    }

    /** The bar: the same id for every report of one piece of work. */
    public final String id;

    public final Stage stage;

    /** The package or source the bar is about; "" for none. */
    public final String pkg;

    public final Unit unit;

    public final long current;

    /** 0 when unknown. */
    public final long total;

    /** Whether the bar is finished. */
    public final boolean done;

    public Progress(String id, Stage stage, String pkg, Unit unit, long current, long total, boolean done) { throw new UnsupportedOperationException(); }
}
