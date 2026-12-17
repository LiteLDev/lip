package org.levimc.lip.config;

import java.util.Objects;

/** A configuration key and its effective value (null when unset without a default). */
public final class Setting {
    private final String key;
    private final String value;

    public Setting(String key, String value) {
        this.key = key;
        this.value = value;
    }

    public String key() {
        return key;
    }

    public String value() {
        return value;
    }

    @Override
    public boolean equals(Object o) {
        if (!(o instanceof Setting)) return false;
        Setting s = (Setting) o;
        return Objects.equals(key, s.key) && Objects.equals(value, s.value);
    }

    @Override
    public int hashCode() {
        return Objects.hash(key, value);
    }

    @Override
    public String toString() {
        return key + "=" + value;
    }
}
