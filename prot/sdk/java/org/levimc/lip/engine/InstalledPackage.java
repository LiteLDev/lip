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

    /** The identity: the id, with {@code #variant} when the variant is not "". */
    public String identity() { throw new UnsupportedOperationException(); }

    /** The id of the package. */
    public String id() { throw new UnsupportedOperationException(); }

    /** The variant of the package; "" for the default one. */
    public String variant() { throw new UnsupportedOperationException(); }

    /** The installed version. */
    public String version() { throw new UnsupportedOperationException(); }

    /** Where it was installed from, as the state file records it ({@code ref}). */
    public String source() { throw new UnsupportedOperationException(); }

    /** The {@code ref} of prot/lip-sdk.3.scd: {@link #source()}. */
    public String ref() { throw new UnsupportedOperationException(); }

    /** The git commit it was installed from; null when it was not installed from a repository. */
    public String commit() { throw new UnsupportedOperationException(); }

    /** Whether it is explicitly installed. */
    public boolean explicit() { throw new UnsupportedOperationException(); }

    /** Whether its source is a remote repository (a GitHub id, curseforge.com/*, LeviLamina), not a file or URL. */
    public boolean remote() { throw new UnsupportedOperationException(); }

    /** The files of the workspace that it owns, relative to the workspace. */
    public List<String> files() { throw new UnsupportedOperationException(); }

    /** Its package file, as the state file records it. */
    public JsonObject manifest() { throw new UnsupportedOperationException(); }

    /** The {@code info.name} of its package file, or null. */
    public String name() { throw new UnsupportedOperationException(); }

    /** The {@code info.description} of its package file, or null. */
    public String description() { throw new UnsupportedOperationException(); }

    /** The {@code info.logo} of its package file (an https URL), or null. */
    public String logo() { throw new UnsupportedOperationException(); }

    /** The {@code info.tags} of its package file, empty when absent. */
    public List<String> tags() { throw new UnsupportedOperationException(); }

    /**
     * Whether its package file was read from a tooth.json, as the state file records it
     * ({@code x-levilauncher-read-from}, prot/state.json.5.scd, written with {@link Engine#legacyRoleVariants});
     * false when it records nothing.
     */
    public boolean fromToothJson() { throw new UnsupportedOperationException(); }

    /** The dependencies of its entry ("id" or "id#variant" to range). */
    public Map<String, String> deps() { throw new UnsupportedOperationException(); }

    /** The mod name, from the {@code mods/<name>/manifest.json} it owns; or null. */
    public String modName() { throw new UnsupportedOperationException(); }
}
