// The declarations of the lip SDK for Java. What they do is defined by protocol/lip-sdk.3.scd.
package org.levimc.lip;

/** What a host gives to a {@link Lip}; the configuration and every interface may be null. */
public final class Host {
    public Host(Environment environment, Profile profile) { throw new UnsupportedOperationException(); }

    public Host(Environment environment, Profile profile, Config config, GameProvider gameProvider,
            CommandRunner commandRunner, Reporter reporter, Confirmer confirmer, AssetHandler assetHandler,
            SourceProvider sourceProvider) { throw new UnsupportedOperationException(); }

    public Environment environment() { throw new UnsupportedOperationException(); }

    public Profile profile() { throw new UnsupportedOperationException(); }

    public Config config() { throw new UnsupportedOperationException(); }

    public GameProvider gameProvider() { throw new UnsupportedOperationException(); }

    public CommandRunner commandRunner() { throw new UnsupportedOperationException(); }

    public Reporter reporter() { throw new UnsupportedOperationException(); }

    public Confirmer confirmer() { throw new UnsupportedOperationException(); }

    public AssetHandler assetHandler() { throw new UnsupportedOperationException(); }

    public SourceProvider sourceProvider() { throw new UnsupportedOperationException(); }
}
