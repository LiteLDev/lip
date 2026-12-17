// The normative public API of the lip SDK for Java (sdk/java): the public types and members that carry out what the
// clients of the SDKs of lip need, with every public type that their signatures reach; a public type or member of
// the SDK that prot/sdk/java/ does not declare is not part of its API (prot/lip-protocol.7.scd). Its behaviour is
// defined by the other pages of prot/.
// A stub: interfaces and abstract declarations are as they are; the concrete methods and constructors of classes
// throw UnsupportedOperationException. A class has no constructors but those declared here (no implicit default one),
// and a final field is declared without its initialisation unless its value is part of the API.
package org.levimc.lip.engine;

import java.io.File;

import org.levimc.lip.Cancel;
import org.levimc.lip.host.Host;

/**
 * The operations of the module engine (prot/lip-sdk.3.scd, "engine"; "Module names"): opening an {@link Engine} on a
 * workspace, and reading a local path.
 */
public final class EngineFactory {
    private EngineFactory() { throw new UnsupportedOperationException(); }

    /**
     * An engine for the workspace {@code workspace} in the environment of {@code options}, with the interfaces of
     * {@code host} (prot/lip-sdk.3.scd, {@code engine.open}). Its configuration and cache directories are those of
     * {@code Environment.configDir()} and {@code Environment.cacheDir()} of {@code host}. It sends every HTTP request
     * through {@code Environment.transport()}, with the User-Agent {@code Environment.userAgent()}, or
     * {@code git/2.0 (<appName>)} for git (prot/lip-sdk.3.scd, "Host interfaces"). A non-empty
     * {@code Environment.appName()} sets the app name of the whole process ({@code Host.setAppName}): the messages of
     * every engine and module of the SDK use it from then on, not only those of this engine.
     * {@link IllegalArgumentException} when {@code options} sets no platform or an unknown side.
     */
    public static Engine open(File workspace, EngineOptions options, Host host) { throw new UnsupportedOperationException(); }

    /**
     * Reads the local path {@code path} (prot/lip-package.7.scd, "Local paths", "Content packages";
     * prot/lip-sdk.3.scd, {@code engine.readLocal}): a LeviMC package, or content as its content package with an entry
     * for (side, platform). {@code LOCAL_NOT_FOUND} when it names nothing, {@code LOCAL_NOT_A_PACKAGE} when it names no
     * package, {@code INVALID_PACKAGE} when its package file is not valid.
     */
    public static LocalPackage readLocal(File path, String side, String platform, Cancel cancel) throws PackageException { throw new UnsupportedOperationException(); }
}
