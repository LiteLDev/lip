// The normative public API of the lip SDK for Java (sdk/java): the public types and members that carry out what the
// clients of the SDKs of lip need, with every public type that their signatures reach; a public type or member of
// the SDK that prot/sdk/java/ does not declare is not part of its API (prot/lip-protocol.7.scd). Its behaviour is
// defined by the other pages of prot/.
// A stub: interfaces and abstract declarations are as they are; the concrete methods and constructors of classes
// throw UnsupportedOperationException. A class has no constructors but those declared here (no implicit default one),
// and a final field is declared without its initialisation unless its value is part of the API.
package org.levimc.lip.config;

import java.util.List;
import java.util.function.Function;

import org.levimc.lip.host.Environment;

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

    /**
     * The locales of the user on systems other than Windows: each value of {@code LC_ALL}, {@code LC_MESSAGES} and
     * {@code LANG} that is not empty, in that order, read with {@code getenv} (such as {@link Environment#getenv});
     * empty when {@code getenv} is null. A host that computes {@link Environment#locales} may use it.
     */
    public static List<String> localesFromEnv(Function<String, String> getenv) { throw new UnsupportedOperationException(); }

    /**
     * Whether the user of the host is in mainland China: {@link #isMainlandChina(String, List)} of the time zone and
     * the locales that {@code env} gives. The SDK reads neither from the system.
     */
    public static boolean isMainlandChina(Environment env) { throw new UnsupportedOperationException(); }
}
