package org.levimc.lip.internal.pkgfile;

/** A state file that is not valid (protocol/state.json.5.scd); the message says why. */
public class StateFormatException extends IllegalArgumentException {
    private static final long serialVersionUID = 1L;

    /** Whether the file is of another format, such as one that lip before v0.40 wrote, rather than broken. */
    public final boolean otherFormat;

    public StateFormatException(String message, boolean otherFormat, Throwable cause) {
        super(message, cause);
        this.otherFormat = otherFormat;
    }
}
