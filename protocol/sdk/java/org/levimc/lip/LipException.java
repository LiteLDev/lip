// The declarations of the lip SDK for Java. What they do is defined by protocol/lip-sdk.3.scd.
package org.levimc.lip;

/**
 * The checked failure of the SDK: {@link #code()} is one of the constants in {@link ErrorCodes}, and the message is an
 * English detail for people (match the code, never the message).
 */
public class LipException extends Exception {
    public LipException(String code, String message) { throw new UnsupportedOperationException(); }

    public LipException(String code, String message, Throwable cause) { throw new UnsupportedOperationException(); }

    /** The stable {@code ERR_*} code of the failure. */
    public final String code() { throw new UnsupportedOperationException(); }
}
