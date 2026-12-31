// The declarations of the lip SDK for Java. What they do is defined by protocol/lip-sdk.3.scd.
package org.levimc.lip.ids;

import java.util.List;

import org.levimc.lip.LipException;

/** Operations of the module {@code ids}. */
public final class Ids {
    private Ids() { throw new UnsupportedOperationException(); }

    public static boolean isValidId(String id) { throw new UnsupportedOperationException(); }

    public static boolean isValidVariant(String variant) { throw new UnsupportedOperationException(); }

    public static String packageKey(String id) { throw new UnsupportedOperationException(); }

    public static String identity(String id, String variant) { throw new UnsupportedOperationException(); }

    public static String displayId(String id) { throw new UnsupportedOperationException(); }

    public static PackageSpec parseSpec(String spec) { throw new UnsupportedOperationException(); }

    public static DependencyKey classifyDependency(String key, String value) throws LipException { throw new UnsupportedOperationException(); }

    public static DeepLink parseLink(String link) throws LipException { throw new UnsupportedOperationException(); }

    /** Fails with ERR_PKG_INVALID_ARGUMENT if the canonical link is invalid or changes the supplied fields. */
    public static String formatLink(DeepLink link) throws LipException { throw new UnsupportedOperationException(); }

    public static boolean isLink(String argument) { throw new UnsupportedOperationException(); }

    public static String linkFromArgs(List<String> arguments) { throw new UnsupportedOperationException(); }
}
