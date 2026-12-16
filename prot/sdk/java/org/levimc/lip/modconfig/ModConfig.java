// The normative public API of the lip SDK for Java (sdk/java): the public types and members that carry out what the
// clients of the SDKs of lip need, with every public type that their signatures reach; a public type or member of
// the SDK that prot/sdk/java/ does not declare is not part of its API (prot/lip-protocol.7.scd). Its behaviour is
// defined by the other pages of prot/.
// A stub: interfaces and abstract declarations are as they are; the concrete methods and constructors of classes
// throw UnsupportedOperationException. A class has no constructors but those declared here (no implicit default one),
// and a final field is declared without its initialisation unless its value is part of the API.
package org.levimc.lip.modconfig;

import java.io.File;
import java.util.List;

import com.google.gson.JsonElement;

import org.levimc.lip.Cancel;
import org.levimc.lip.LipException;

/**
 * The operations of the module modconfig (prot/lip-sdk.3.scd, "modconfig"): the configuration files of mods (prot/lip-tui.1.scd,
 * "Configuration", "Schemas"). A failure has one of the codes {@code ERR_MODCFG_*} ({@link ConfigException}), or
 * {@code ERR_PKG_TASK_CANCELLED} when {@code cancel} fired.
 */
public final class ModConfig {
    private ModConfig() { throw new UnsupportedOperationException(); }

    /** The configuration files of the mod directory {@code modDirectory}, as relative paths. */
    public static List<String> files(File modDirectory) { throw new UnsupportedOperationException(); }

    /** Reads the configuration file {@code file} (a relative path) of the mod of {@code source}, with its schema. */
    public static ReadResult read(SchemaSource source, String file, Cancel cancel) throws LipException { throw new UnsupportedOperationException(); }

    /**
     * Checks the change of the value at {@code location} (a JSON Pointer) of {@code file} from {@code before} to
     * {@code after} against the schema that the file names now: the change is not taken when it gives an error at the
     * location or below it that {@code before} does not give.
     */
    public static CheckResult check(SchemaSource source, String file, JsonElement before, JsonElement after,
            String location, Cancel cancel) throws LipException { throw new UnsupportedOperationException(); }

    /** Writes {@code value} to {@code file}, keeping its format and, for TOML, its comments. */
    public static void save(SchemaSource source, String file, JsonElement value, Cancel cancel) throws LipException { throw new UnsupportedOperationException(); }
}
