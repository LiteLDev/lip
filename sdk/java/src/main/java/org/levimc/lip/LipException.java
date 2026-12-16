package org.levimc.lip;

/**
 * The checked failure of the SDK (prot/lip-sdk.3.scd, "Errors"): {@link #code()} is one of the {@code ERR_*} codes of
 * the code table, the same in every SDK, and the message an English detail for the log.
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

    /** The {@code ERR_*} code of the failure. */
    public final String code() {
        return code;
    }
}
