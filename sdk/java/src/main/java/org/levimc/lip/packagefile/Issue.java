package org.levimc.lip.packagefile;

/** A problem that {@link Draft#check} finds: the key it is at, as {@link Draft#set} takes keys, and a message for people. */
public final class Issue {
    private final String key;
    private final String message;

    public Issue(String key, String message) {
        this.key = key;
        this.message = message;
    }

    /** "" for the file as a whole. */
    public String key() {
        return key;
    }

    public String message() {
        return message;
    }

    @java.lang.Override
    public boolean equals(Object o) {
        if (!(o instanceof Issue)) return false;
        Issue other = (Issue) o;
        return java.util.Objects.equals(key, other.key) && java.util.Objects.equals(message, other.message);
    }

    @java.lang.Override
    public int hashCode() {
        return java.util.Objects.hash(key, message);
    }

    @java.lang.Override
    public String toString() {
        return "Issue{" + "key=" + key + ", " + "message=" + message + "}";
    }
}
