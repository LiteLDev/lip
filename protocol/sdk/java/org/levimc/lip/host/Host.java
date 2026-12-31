// The normative public API of the lip SDK for Java (sdk/java): every item of protocol/lip-sdk.3.scd is declared here, and
// no public item outside it is part of the API (protocol/lip-protocol.7.scd). Behaviour is defined by the pages of protocol/.
// A stub: interfaces and abstract declarations are as they are; concrete methods and constructors throw
// UnsupportedOperationException. A class has no constructors but those declared here.
package org.levimc.lip.host;

/** Bundle of host interfaces passed explicitly to SDK operations (protocol/lip-sdk.3.scd, "host"). */
public final class Host {
    public Host(GameProvider gameProvider, CommandRunner commandRunner, Reporter reporter,
            Confirmer confirmer, Environment environment) { throw new UnsupportedOperationException(); }

    public Host(GameProvider gameProvider, CommandRunner commandRunner, Reporter reporter,
            Confirmer confirmer, AssetHandler assetHandler, SourceProvider sourceProvider,
            Environment environment) { throw new UnsupportedOperationException(); }

    public Host(GameProvider gameProvider, CommandRunner commandRunner, Reporter reporter,
            Confirmer confirmer, AssetHandler assetHandler, SourceProvider sourceProvider,
            ConfigProvider configProvider, Environment environment) { throw new UnsupportedOperationException(); }

    public GameProvider gameProvider() { throw new UnsupportedOperationException(); }

    public CommandRunner commandRunner() { throw new UnsupportedOperationException(); }

    public Reporter reporter() { throw new UnsupportedOperationException(); }

    public Confirmer confirmer() { throw new UnsupportedOperationException(); }

    public AssetHandler assetHandler() { throw new UnsupportedOperationException(); }

    public SourceProvider sourceProvider() { throw new UnsupportedOperationException(); }

    /** Null when the host stores no configuration. */
    public ConfigProvider configProvider() { throw new UnsupportedOperationException(); }

    public Environment environment() { throw new UnsupportedOperationException(); }
}
