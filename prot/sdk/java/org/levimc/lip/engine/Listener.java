// The normative public API of the lip SDK for Java (sdk/java): the public types and members that carry out what the
// clients of the SDKs of lip need, with every public type that their signatures reach; a public type or member of
// the SDK that prot/sdk/java/ does not declare is not part of its API (prot/lip-protocol.7.scd). Its behaviour is
// defined by the other pages of prot/.
// A stub: interfaces and abstract declarations are as they are; the concrete methods and constructors of classes
// throw UnsupportedOperationException. A class has no constructors but those declared here (no implicit default one),
// and a final field is declared without its initialisation unless its value is part of the API.
package org.levimc.lip.engine;

import java.util.List;

/** Receives the log and the progress of an operation; called on the operation's thread. */
public interface Listener {
    enum Level {
        INFO,
        WARN,
        ERROR;
    }

    enum Stage {
        RESOLVE,
        GIT_FETCH,
        DOWNLOAD,
        EXTRACT,
        PLACE,
        SCRIPTS,
        REMOVE;
    }

    Listener NONE = new Listener() {
        @Override
        public void log(Level level, String message) {
        }

        @Override
        public void progress(String id, Stage stage, String pkg, long current, long total, boolean bytes) {
        }
    };

    void log(Level level, String message);

    /**
     * Progress of the bar {@code id}: {@code current} of {@code total} ({@code total < 0}: unknown;
     * {@code current == total}: done), in bytes when {@code bytes}. {@code pkg} names the package or source.
     */
    void progress(String id, Stage stage, String pkg, long current, long total, boolean bytes);

    /**
     * Asks the user, once for all of {@code packages}, whether to run their hook commands (prot/lip-workspace.7.scd,
     * "Confirming hook commands"); called before the operation changes anything. Without a user to ask, the answer
     * is yes, as lip's without a terminal.
     */
    default boolean confirmHooks(List<Hooks.Request> packages) { throw new UnsupportedOperationException(); }
}
