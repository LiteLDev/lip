package org.levimc.lip.packagefile;

/** A file of another package that an installed package overrode (protocol/state.json.5.scd, {@code overrides}). */
public final class Override {
    private final String path;
    private final String owner;
    private final String backup;
    private final boolean executable;

    public Override(String path, String owner, String backup, boolean executable) {
        this.path = path;
        this.owner = owner;
        this.backup = backup;
        this.executable = executable;
    }

    /** Workspace-relative and '/'-separated. */
    public String path() {
        return path;
    }

    /** The identity of the package whose file it was. */
    public String owner() {
        return owner;
    }

    /** The SHA-256 of the saved copy in {@code .lip/overrides/<backup>}. */
    public String backup() {
        return backup;
    }

    /** Whether the saved copy had mode 0755 off Windows. */
    public boolean executable() {
        return executable;
    }

    @java.lang.Override
    public boolean equals(Object o) {
        if (!(o instanceof Override)) return false;
        Override other = (Override) o;
        return java.util.Objects.equals(path, other.path) && java.util.Objects.equals(owner, other.owner) && java.util.Objects.equals(backup, other.backup) && java.util.Objects.equals(executable, other.executable);
    }

    @java.lang.Override
    public int hashCode() {
        return java.util.Objects.hash(path, owner, backup, executable);
    }

    @java.lang.Override
    public String toString() {
        return "Override{" + "path=" + path + ", " + "owner=" + owner + ", " + "backup=" + backup + ", " + "executable=" + executable + "}";
    }
}
