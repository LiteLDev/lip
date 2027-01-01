// The declarations of the lip SDK for Java. What they do is defined by protocol/lip-sdk.3.scd.
package org.levimc.lip.host;

/** What a host gives to SDK operations. */
public final class Host {
    public Host(GameProvider gameProvider, CommandRunner commandRunner, Reporter reporter,
            Confirmer confirmer, Environment environment) { throw new UnsupportedOperationException(); }

    public Host(GameProvider gameProvider, CommandRunner commandRunner, Reporter reporter,
            Confirmer confirmer, AssetHandler assetHandler, SourceProvider sourceProvider,
            Environment environment) { throw new UnsupportedOperationException(); }

    public Host(GameProvider gameProvider, CommandRunner commandRunner, Reporter reporter,
            Confirmer confirmer, AssetHandler assetHandler, SourceProvider sourceProvider,
            HostConfig config, Environment environment) { throw new UnsupportedOperationException(); }

    public GameProvider gameProvider() { throw new UnsupportedOperationException(); }

    public CommandRunner commandRunner() { throw new UnsupportedOperationException(); }

    public Reporter reporter() { throw new UnsupportedOperationException(); }

    public Confirmer confirmer() { throw new UnsupportedOperationException(); }

    public AssetHandler assetHandler() { throw new UnsupportedOperationException(); }

    public SourceProvider sourceProvider() { throw new UnsupportedOperationException(); }

    /** Null for the defaults. */
    public HostConfig config() { throw new UnsupportedOperationException(); }

    public Environment environment() { throw new UnsupportedOperationException(); }
}
