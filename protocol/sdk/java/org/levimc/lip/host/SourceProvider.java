// The declarations of the lip SDK for Java. What they do is defined by protocol/lip-sdk.3.scd.
package org.levimc.lip.host;

import java.io.File;
import java.util.List;

import org.levimc.lip.Cancel;
import org.levimc.lip.LipException;

/**
 * Resolves third-party remote sources (such as CurseForge) and local content packages not natively recognized by the
 * core SDK.
 */
public interface SourceProvider {
    boolean handlesLocation(String location);

    List<ProvidedVersion> listVersions(SourceQuery query, Cancel cancel) throws LipException;

    ProvidedPackage readPackage(SourceQuery query, String version, Cancel cancel) throws LipException;

    ProvidedPackage readLocal(File path, String side, String platform, Cancel cancel) throws LipException;
}
