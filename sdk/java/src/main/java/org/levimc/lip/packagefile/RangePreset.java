package org.levimc.lip.packagefile;

/**
 * The ranges that the editor offers for a dependency on a version that the user chose, each a range
 * (prot/lip-package.7.scd, "Terms").
 */
public enum RangePreset {
    /**
     * Every version from the one chosen up to the next minor version: its patch versions that are not lower than it,
     * as ~ means: ~1.4.2. What the editor recommends.
     */
    PATCH,

    /** Every version from the one chosen up to the next major version, as ^ means: ^1.4.2. */
    MINOR,

    /** The version chosen or any higher one: >=1.4.2. */
    AT_LEAST,

    /** The version chosen only: 1.4.2. */
    EXACT,

    /** Any version: *. */
    ANY,
}
