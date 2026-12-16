package org.levimc.lip.packagefile;

/** What is wrong with a value of a {@link PackageDraft} (prot/lip.toml.5.scd); the interface says it in its language. */
public enum DraftProblemKind {
    /** The value is required and empty. */
    REQUIRED,
    /** The package id is not a Go module path; the detail says why. */
    NOT_MODULE_PATH,
    /** The version is not a SemVer version. */
    NOT_VERSION,
    /** The version starts with "v", which a version does not; the detail is the version without it. */
    LEADING_V,
    /** The logo does not start with "https://". */
    NOT_HTTPS,
    /** The name of a variant is not "" and does not match ^[a-z0-9_]+(/[a-z0-9_]+)?$. */
    NOT_VARIANT,
    /** Another variant has the same name. */
    DUPLICATE_VARIANT,
    /** The side is not "server" or "client". */
    NOT_SIDE,
    /** The platform is not a runtime identifier. */
    NOT_PLATFORM,
    /** The platform is "server" or "client": the keys of lip before v0.40. */
    OLD_PLATFORM,
    /** Another entry of the variant has the same side and platform. */
    DUPLICATE_ENVIRONMENT,
    /** The key of a dependency is not "&lt;package id&gt;" or "&lt;package id&gt;#&lt;variant&gt;"; the detail says why. */
    NOT_DEPENDENCY_KEY,
    /** Another dependency of the entry names the same package. */
    DUPLICATE_DEPENDENCY,
    /**
     * The key starts with "@" but is not a defined fake dependency ("@modpack" or "@library"): lip ignores it. A notice,
     * not a problem: {@link PackageDraftChecks#hasProblems} does not count it.
     */
    IGNORED_FAKE_DEPENDENCY,
    /** The value of a defined fake dependency ("@modpack" or "@library") is not "*". */
    NOT_FAKE_DEPENDENCY_RANGE,
    /** The range is not a range. */
    NOT_RANGE,
    /** The type of an asset is not one of {@link AssetDraft#TYPES}. */
    NOT_ASSET_TYPE,
    /** An asset of a type other than "self" has no URL. */
    URLS_REQUIRED,
    /** A URL does not start with "https://". */
    NOT_HTTPS_URL,
    /** An asset of a type other than "self" and "zip" has place. */
    PLACE_NOT_ALLOWED,
    /** The entry has another asset of type "mcmod". */
    SECOND_MCMOD,
    /** A src or a dest is not a path; the detail is the rule it breaks. */
    NOT_PATH,
    /** A glob is not valid; the detail says why. */
    NOT_GLOB,
    /** The dest must be "" or end with "/", for a glob or a directory src. */
    DEST_MUST_BE_DIRECTORY,
    /** The dest must name a file, for a file src. */
    DEST_MUST_BE_FILE,
    /** The variant has no entry. */
    NO_ENTRIES,
    /** The package file has no variant. */
    NO_VARIANTS
}
