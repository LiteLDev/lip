package org.levimc.lip;

/**
 * The checked failure of the SDK (protocol/lip-sdk.3.scd, "Errors"): {@link #code()} is one of the constants in
 * {@link ErrorCodes}, and the message is an English detail for people (match the code, never the message).
 */
public class LipException extends Exception {
    private final String code;

    public LipException(String code, String message) {
        this(code, message, null);
    }

    public LipException(String code, String message, Throwable cause) {
        super(message, cause);
        this.code = code;
    }

    /** The stable {@code ERR_*} code of the failure. */
    public final String code() {
        return code;
    }
}
