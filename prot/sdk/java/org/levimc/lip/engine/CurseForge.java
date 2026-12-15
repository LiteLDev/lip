// The normative public API of the lip SDK for Java (sdk/java): the public types and members that carry out what the
// clients of the SDKs of lip need, with every public type that their signatures reach; a public type or member of
// the SDK that prot/sdk/java/ does not declare is not part of its API (prot/lip-protocol.7.scd). Its behaviour is
// defined by the other pages of prot/.
// A stub: interfaces and abstract declarations are as they are; the concrete methods and constructors of classes
// throw UnsupportedOperationException. A class has no constructors but those declared here (no implicit default one),
// and a final field is declared without its initialisation unless its value is part of the API.
package org.levimc.lip.engine;

import java.io.IOException;

/**
 * The packages of a source {@code curseforge.com/<project>}, which the engine defines itself from the files of that
 * project of CurseForge instead of reading them from a repository (prot/lip-package.7.scd, "CurseForge"), for the client
 * workspaces of LeviLauncher (a port of the desktop's {@code engine/curseforge.go}):
 * <ul>
 * <li>one package per installable file (an available .mcaddon, .mcpack or .mcworld with an https:// download URL), of
 * the version {@code <file id>.0.0}, {@code -beta} or {@code -alpha} by its release type;</li>
 * <li>its entry is for the side "client" and the platform of the workspace, has the file as its asset, and depends on
 * {@code curseforge.com/<modId>} ("*") for each required dependency of the file;</li>
 * <li>a behavior pack and a resource pack released together as two files ({@code fileGroups}) are one package: the
 * package of either file has both files as assets and the dependencies of both;</li>
 * <li>the protocol makes the package depend on the server with the game lines of the file. A client workspace has no
 * server, so instead a file whose game lines all miss the game of the instance is no package of it: a dependency on a
 * project installs its newest file for the game of the instance.</li>
 * </ul>
 * These packages are in no repository and have no commit; they are installed, updated and uninstalled like others.
 */
public final class CurseForge {
    private CurseForge() { throw new UnsupportedOperationException(); }

    /** Reads a URL of the CurseForge API (with its API key); an IOException when it cannot. */
    public interface Reader {
        byte[] get(String url) throws IOException;
    }

    public static final String API = "https://api.curseforge.com/v1";

    /** Whether a remote repository location names the packages of a CurseForge project. */
    public static boolean is(String location) { throw new UnsupportedOperationException(); }

    /** The package id of a CurseForge project. */
    public static String id(long projectId) { throw new UnsupportedOperationException(); }

    /** The version of the package of the file {@code fileId}, whose release type (1 release, 2 beta, 3 alpha) is given. */
    public static String fileVersion(long fileId, long releaseType) { throw new UnsupportedOperationException(); }
}
