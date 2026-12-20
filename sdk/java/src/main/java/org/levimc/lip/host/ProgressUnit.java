package org.levimc.lip.host;

/** Unit counted by a {@link Progress} record (protocol/lip-sdk.3.scd, "Progress"). */
public enum ProgressUnit {
    PACKAGES,
    OBJECTS,
    BLOBS,
    BYTES,
    FILES,
    COMMANDS;
}
