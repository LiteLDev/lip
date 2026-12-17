package org.levimc.lip.config;

/** A configuration key with its value. */
public final class Setting {
    private final String key;

    public String key() {
        return key;
    }

    private final String value;

    /** What the file gives it, else its default; null when {@link #hasValue()} is false. */
    public String value() {
        return value;
    }

    private final boolean hasValue;

    /** False for a key without a default that the file gives no value. */
    public boolean hasValue() {
        return hasValue;
    }

    Setting(String key, String value) {
        this.key = key;
        this.value = value;
        this.hasValue = value != null;
    }
}
