package org.levimc.lip.host;

/** Stage of a {@link Progress} record (protocol/lip-sdk.3.scd, "Progress"). */
public enum ProgressStage {
    TASK,
    RESOLVE,
    GIT_FETCH,
    DOWNLOAD,
    EXTRACT,
    PLACE,
    SCRIPTS,
    REMOVE,
    CACHE_CLEAN;
}
