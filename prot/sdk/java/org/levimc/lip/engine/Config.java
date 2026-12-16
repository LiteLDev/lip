// The normative public API of the lip SDK for Java (sdk/java): the public types and members that carry out what the
// clients of the SDKs of lip need, with every public type that their signatures reach; a public type or member of
// the SDK that prot/sdk/java/ does not declare is not part of its API (prot/lip-protocol.7.scd). Its behaviour is
// defined by the other pages of prot/.
// A stub: interfaces and abstract declarations are as they are; the concrete methods and constructors of classes
// throw UnsupportedOperationException. A class has no constructors but those declared here (no implicit default one),
// and a final field is declared without its initialisation unless its value is part of the API.
package org.levimc.lip.engine;

import java.io.File;

/**
 * Userspace (userspace 1-3): the config directory with {@code config.toml} (read and written through
 * {@code ConfigStore} only; this engine reads its key {@code github_proxy}) and the cache directory.
 * On Android both are directories of the app given by it.
 */
public final class Config {
    public Config(File configDir, File cacheDir) { throw new UnsupportedOperationException(); }

    public File cacheDir() { throw new UnsupportedOperationException(); }

    /** Deletes the whole cache directory (cli 5.9). */
    public void cacheClean() throws PackageException { throw new UnsupportedOperationException(); }

    /** Bytes of the regular files in the cache directory. */
    public long cacheSize() { throw new UnsupportedOperationException(); }
}
