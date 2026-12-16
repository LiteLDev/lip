// The normative public API of the lip SDK for Java (sdk/java): the public types and members that carry out what the
// clients of the SDKs of lip need, with every public type that their signatures reach; a public type or member of
// the SDK that prot/sdk/java/ does not declare is not part of its API (prot/lip-protocol.7.scd). Its behaviour is
// defined by the other pages of prot/.
// A stub: interfaces and abstract declarations are as they are; the concrete methods and constructors of classes
// throw UnsupportedOperationException. A class has no constructors but those declared here (no implicit default one),
// and a final field is declared without its initialisation unless its value is part of the API.
package org.levimc.lip;

/**
 * The checked failure of the SDK (prot/lip-sdk.3.scd, "Errors"): {@link #code()} is one of the {@code ERR_*} codes of
 * the code table, the same in every SDK, and the message an English detail for the log.
 */
public class LipException extends Exception {
    public LipException(String code, String message) { throw new UnsupportedOperationException(); }

    public LipException(String code, String message, Throwable cause) { throw new UnsupportedOperationException(); }

    /** The {@code ERR_*} code of the failure. */
    public final String code() { throw new UnsupportedOperationException(); }
}
