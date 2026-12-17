// The normative public API of the lip SDK for Java (sdk/java): the public types and members that carry out what the
// clients of the SDKs of lip need, with every public type that their signatures reach; a public type or member of
// the SDK that prot/sdk/java/ does not declare is not part of its API (prot/lip-protocol.7.scd). Its behaviour is
// defined by the other pages of prot/.
// A stub: interfaces and abstract declarations are as they are; the concrete methods and constructors of classes
// throw UnsupportedOperationException. A class has no constructors but those declared here (no implicit default one),
// and a final field is declared without its initialisation unless its value is part of the API.
package org.levimc.lip.host;

/** Where the SDK reports what it does (lip-sdk(3), "Host interfaces"): messages to the user and progress. */
public interface Reporter {
    /** A Reporter that drops everything. */
    Reporter NONE = null;

    void info(String message);

    void success(String message);

    void warning(String message);

    void error(String message);

    void progress(Progress progress);
}
