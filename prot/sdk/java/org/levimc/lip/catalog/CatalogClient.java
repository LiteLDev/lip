// The normative public API of the lip SDK for Java (sdk/java): every item of prot/lip-sdk.3.scd is declared here, and
// no public item outside it is part of the API (prot/lip-protocol.7.scd). Behaviour is defined by the pages of prot/.
// A stub: interfaces and abstract declarations are as they are; concrete methods and constructors throw
// UnsupportedOperationException. A class has no constructors but those declared here.
package org.levimc.lip.catalog;

import java.net.URI;
import java.util.List;
import java.util.Map;

import org.levimc.lip.Cancel;
import org.levimc.lip.LipException;
import org.levimc.lip.versions.GameVersion;

/** A client of the levimc.org catalogue (prot/lip-sdk.3.scd, "catalog"; prot/lip-catalog.7.scd). */
public final class CatalogClient {
    private CatalogClient() { throw new UnsupportedOperationException(); }

    public URI baseUrl() { throw new UnsupportedOperationException(); }

    public String side() { throw new UnsupportedOperationException(); }

    public String platform() { throw new UnsupportedOperationException(); }

    public int maxAge() { throw new UnsupportedOperationException(); }

    public CatalogIndex load(boolean refresh, Cancel cancel) throws LipException { throw new UnsupportedOperationException(); }

    public Detail detail(String id, Cancel cancel) throws LipException { throw new UnsupportedOperationException(); }

    public Map<String, Stats> stats(Cancel cancel) throws LipException { throw new UnsupportedOperationException(); }

    public List<String> versionList(String id, Cancel cancel) throws LipException { throw new UnsupportedOperationException(); }

    public List<GameVersion> gameVersions(String side, String platform, Cancel cancel) throws LipException { throw new UnsupportedOperationException(); }

    public LoaderList loaderList(Cancel cancel) throws LipException { throw new UnsupportedOperationException(); }
}
