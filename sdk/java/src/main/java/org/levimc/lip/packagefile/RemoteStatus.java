package org.levimc.lip.packagefile;

/** How a check that reads the network came out. */
public enum RemoteStatus {
    VALID,
    INVALID,

    /** The check could not be made, such as when the network cannot be reached. */
    UNKNOWN,
}
