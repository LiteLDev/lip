package org.levimc.lip.packagefile;

/** What a check of a dependency found. */
public enum RemoteReason {
    /** The highest version in the range is the detail. */
    NEWEST_IN_RANGE,

    /** No version is in the range; the detail is the highest version, when there is one. */
    NO_VERSION_IN_RANGE,

    /** The package has no version, or no repository: it cannot be found. */
    NOT_FOUND,

    /** The package has no variant named by the detail. */
    NO_VARIANT,

    /** The check could not be made; the detail says why. */
    CANNOT_CHECK,
}
