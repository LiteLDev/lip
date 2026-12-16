// The normative public API of the lip SDK for Java (sdk/java): the public types and members that carry out what the
// clients of the SDKs of lip need, with every public type that their signatures reach; a public type or member of
// the SDK that prot/sdk/java/ does not declare is not part of its API (prot/lip-protocol.7.scd). Its behaviour is
// defined by the other pages of prot/.
// A stub: interfaces and abstract declarations are as they are; the concrete methods and constructors of classes
// throw UnsupportedOperationException. A class has no constructors but those declared here (no implicit default one),
// and a final field is declared without its initialisation unless its value is part of the API.
package org.levimc.lip.engine;

import com.google.gson.JsonObject;

import java.util.List;
import java.util.Map;

/** One installed package. */
public final class InstalledPackage {
    private InstalledPackage() { throw new UnsupportedOperationException(); }

    public final String identity;

    public final String id;

    public final String variant;

    public final String version;

    public final String source;

    /** The {@code ref} of prot/lip-sdk.3.scd: {@link #source}. */
    public final String ref;

    public final String commit;

    public final boolean explicit;

    /** Whether its source is a remote repository (a GitHub id, curseforge.com/*, LeviLamina), not a file or URL. */
    public final boolean remote;

    public final List<String> files;

    public final JsonObject manifest;

    /** The {@code info.name} of its package file, or null. */
    public final String name;

    /** The {@code info.description} of its package file, or null. */
    public final String description;

    /** The {@code info.logo} of its package file (an https URL), or null. */
    public final String logo;

    /** The {@code info.tags} of its package file, empty when absent. */
    public final List<String> tags;

    /**
     * Whether its package file was read from a tooth.json, as the state file records it
     * ({@code x-levilauncher-read-from}, prot/state.json.5.scd, written with {@link Engine#legacyRoleVariants});
     * false when it records nothing.
     */
    public final boolean fromToothJson;

    /** The dependencies of its entry ("id" or "id#variant" to range). */
    public Map<String, String> deps() { throw new UnsupportedOperationException(); }

    /** The mod name, from the {@code mods/<name>/manifest.json} it owns; or null. */
    public String modName() { throw new UnsupportedOperationException(); }
}
