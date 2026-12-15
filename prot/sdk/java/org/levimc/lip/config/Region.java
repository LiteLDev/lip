// The normative public API of the lip SDK for Java (sdk/java): the public types and members that carry out what the
// clients of the SDKs of lip need, with every public type that their signatures reach; a public type or member of
// the SDK that prot/sdk/java/ does not declare is not part of its API (prot/lip-protocol.7.scd). Its behaviour is
// defined by the other pages of prot/.
// A stub: interfaces and abstract declarations are as they are; the concrete methods and constructors of classes
// throw UnsupportedOperationException. A class has no constructors but those declared here (no implicit default one),
// and a final field is declared without its initialisation unless its value is part of the API.
package org.levimc.lip.config;

import java.util.List;

/**
 * Whether the user is in mainland China (prot/config.toml.5.scd, "Region"), which decides the automatic GitHub proxy
 * ({@link GithubProxy#effective}). lip, LeviLauncher and LeviLauncher for Android decide the same way.
 */
public final class Region {
    private Region() { throw new UnsupportedOperationException(); }

    /**
     * Whether the user is in mainland China: the time zone is one of mainland China
     * ({@code isMainlandChinaTimeZone}), or one of the locales says so ({@code localeSaysMainlandChina}). The
     * arguments are compared as they are; a caller that reads them from a file trims them first.
     */
    public static boolean isMainlandChina(String timeZone, List<String> locales) { throw new UnsupportedOperationException(); }

    /** The id of the default time zone of this JVM, such as {@code Asia/Shanghai}. */
    public static String systemTimeZone() { throw new UnsupportedOperationException(); }

    /**
     * The locales of the user as this JVM knows them: the BCP 47 tags of its default display and format locales
     * (which an Android app follows; on Windows, the display language and the format locale), then
     * {@code localesFromEnv} of this process (which have no effect on Android, where they are unset).
     */
    public static List<String> systemLocales() { throw new UnsupportedOperationException(); }

    /** Whether the user of this process is in mainland China: {@link #isMainlandChina} of the system's. */
    public static boolean inMainlandChina() { throw new UnsupportedOperationException(); }
}
