// The normative public API of the lip SDK for Java (sdk/java): every item of protocol/lip-sdk.3.scd is declared here, and
// no public item outside it is part of the API (protocol/lip-protocol.7.scd). Behaviour is defined by the pages of protocol/.
// A stub: interfaces and abstract declarations are as they are; concrete methods and constructors throw
// UnsupportedOperationException. A class has no constructors but those declared here.
package org.levimc.lip;

/**
 * The checked failure of the SDK (protocol/lip-sdk.3.scd, "Errors"): {@link #code()} is one of the constants in
 * {@link ErrorCodes}, and the message is an English detail for people (match the code, never the message).
 */
public class LipException extends Exception {
    public LipException(String code, String message) { throw new UnsupportedOperationException(); }

    public LipException(String code, String message, Throwable cause) { throw new UnsupportedOperationException(); }

    /** The stable {@code ERR_*} code of the failure. */
    public final String code() { throw new UnsupportedOperationException(); }
}
