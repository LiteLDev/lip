package org.levimc.lip.modconfig;

/** One error of the validation of a value. */
public final class Issue {
    private final String key;

    /** The keyword and the place in the schema that gave the error. */
    public String key() {
        return key;
    }

    private final String message;

    public String message() {
        return message;
    }

    public Issue(String key, String message) {
        this.key = key;
        this.message = message;
    }
}
