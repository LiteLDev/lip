// The normative public API of the lip SDK for Java (sdk/java): every item of protocol/lip-sdk.3.scd is declared here, and
// no public item outside it is part of the API (protocol/lip-protocol.7.scd). Behaviour is defined by the pages of protocol/.
// A stub: interfaces and abstract declarations are as they are; concrete methods and constructors throw
// UnsupportedOperationException. A class has no constructors but those declared here.
package org.levimc.lip.host;

import java.io.File;
import java.util.List;

import org.levimc.lip.Cancel;
import org.levimc.lip.LipException;

/**
 * Resolves third-party remote sources (such as CurseForge) and local content packages not natively recognized by the
 * core SDK (protocol/lip-sdk.3.scd, "Host interfaces").
 */
public interface SourceProvider {
    boolean handlesLocation(String location);

    List<ProvidedVersion> listVersions(SourceQuery query, Cancel cancel) throws LipException;

    ProvidedPackage readPackage(SourceQuery query, String version, Cancel cancel) throws LipException;

    ProvidedPackage readLocal(File path, String side, String platform, Cancel cancel) throws LipException;
}
