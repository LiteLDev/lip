// The normative public API of the lip SDK for Java (sdk/java): the public types and members that carry out what the
// clients of the SDKs of lip need, with every public type that their signatures reach; a public type or member of
// the SDK that prot/sdk/java/ does not declare is not part of its API (prot/lip-protocol.7.scd). Its behaviour is
// defined by the other pages of prot/.
// A stub: interfaces and abstract declarations are as they are; the concrete methods and constructors of classes
// throw UnsupportedOperationException. A class has no constructors but those declared here (no implicit default one),
// and a final field is declared without its initialisation unless its value is part of the API.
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
    NO_VARIANTS;
}
