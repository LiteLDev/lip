// The normative public API of the lip SDK for Java (sdk/java): the public types and members that carry out what the
// clients of the SDKs of lip need, with every public type that their signatures reach; a public type or member of
// the SDK that prot/sdk/java/ does not declare is not part of its API (prot/lip-protocol.7.scd). Its behaviour is
// defined by the other pages of prot/.
// A stub: interfaces and abstract declarations are as they are; the concrete methods and constructors of classes
// throw UnsupportedOperationException. A class has no constructors but those declared here (no implicit default one),
// and a final field is declared without its initialisation unless its value is part of the API.
package org.levimc.lip.content;

import java.io.File;
import java.util.List;

import org.levimc.lip.engine.BedrockLayout;
import org.levimc.lip.engine.Listener;
import org.levimc.lip.engine.PackageEngine;

/**
 * Adoption (prot/lip-workspace.7.scd, "Adoption"): the mods, packs and worlds of an instance that no package owns, placed by
 * hand or by an earlier launcher, become the content packages ({@code levimc.internal/...}) they are, recorded in the
 * state without changing any file of the instance; their archives are kept in the local store so that they can be
 * installed again. Content whose identity cannot be read is left alone, and each failure is logged and skipped.
 */
public final class ContentAdoption {
    private ContentAdoption() { throw new UnsupportedOperationException(); }

    /**
     * The content of {@code workspace} that no package of {@code state} owns, each landed as its content package in
     * the local store of {@code dataDir} for {@code platform}: mod folders whose manifest.json names them, the packs of
     * the layout (one per pack id), and its worlds that no package wrote.
     */
    public static List<PackageEngine.Adoption> scan(File dataDir, File workspace, BedrockLayout layout, PackageEngine.State state, String platform, Listener log) { throw new UnsupportedOperationException(); }
}
