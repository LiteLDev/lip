package org.levimc.lip;

import org.levimc.lip.internal.pkgfile.*;
import org.levimc.lip.internal.toml.TextFormats;

import com.google.gson.GsonBuilder;
import com.google.gson.JsonArray;
import com.google.gson.JsonElement;
import com.google.gson.JsonObject;

import java.io.File;
import java.io.IOException;
import java.nio.charset.StandardCharsets;
import java.nio.file.Files;
import java.util.ArrayList;
import java.util.Arrays;
import java.util.Collections;
import java.util.HashSet;
import java.util.LinkedHashMap;
import java.util.List;
import java.util.Map;
import java.util.Set;
import java.util.regex.Pattern;

/**
 * The state file {@code .lip/state.json} of a workspace (protocol/state.json.5.scd), and the names of the other files of
 * {@code .lip} (protocol/lip-workspace.7.scd, sdk/INTERNALS.md). Immutable.
 * <p>
 * Writing the file back writes the members of the file and of its packages that protocol/state.json.5.scd does not
 * describe, after the described ones, as they were read.
 */
public final class StateFile {
    /** The directory of a workspace that holds what lip records about it. */
    static final String LIP_DIRECTORY = ".lip";

    /** The state file, in {@link #LIP_DIRECTORY}. */
    static final String FILE_NAME = "state.json";

    /** The file that the state file is written to first, then renamed (protocol/state.json.5.scd). */
    static final String STAGED_FILE_NAME = "state.json.tmp";

    /** The file whose lock is the workspace lock (protocol/lip-workspace.7.scd). */
    static final String MUTEX_FILE_NAME = "lock";

    /** The file that a running server of the workspace holds locked (protocol/lip-workspace.7.scd). */
    static final String SERVER_LOCK_FILE_NAME = "server.lock";

    /** The journal of an operation (sdk/INTERNALS.md). */
    static final String JOURNAL_FILE_NAME = "journal";

    /** The directory of the saved copies of overridden files, by their SHA-256. */
    static final String OVERRIDES_DIRECTORY = "overrides";

    /** The directory of the packages installed from local paths. */
    static final String LOCAL_DIRECTORY = "local";

    /** The state file of lip before v0.40, in the workspace itself (protocol/lip-compatibility.7.scd). */
    static final String TOOTH_LOCK_FILE_NAME = "tooth_lock.json";

    /** The format that the state file records. */
    static final int FORMAT = 4;

    private static final Pattern COMMIT = Pattern.compile("[0-9a-f]{40}");
    private static final Pattern GAME_BUILD = Pattern.compile("[vV]?[0-9]+\\.[0-9]+\\.[0-9]+(\\.[0-9]+)?");
    private static final Pattern SHA256 = Pattern.compile("[0-9a-f]{64}");
    private static final Set<String> FILE_MEMBERS = new HashSet<>(Arrays.asList("format", "side", "platform", "game", "packages"));
    private static final Set<String> PACKAGE_MEMBERS = new HashSet<>(Arrays.asList(
            "manifest", "variant", "explicit", "ref", "commit", "files", "asset_data", "worlds", "hooks_confirmed", "overrides"));

    private final int format;
    private final String side;
    private final String platform;
    private final StateGame game;
    private final List<StatePackage> packages;
    private final JsonObject unknown;

    public StateFile(int format, String side, String platform, StateGame game, List<StatePackage> packages) {
        this(format, side, platform, game, packages, null);
    }

    StateFile(String side, String platform, StateGame game, List<StatePackage> packages) {
        this(FORMAT, side, platform, game, packages, null);
    }

    private StateFile(String side, String platform, StateGame game, List<StatePackage> packages, JsonObject unknown) {
        this(FORMAT, side, platform, game, packages, unknown);
    }

    private StateFile(int format, String side, String platform, StateGame game, List<StatePackage> packages, JsonObject unknown) {
        this.format = format;
        this.side = side;
        this.platform = platform;
        this.game = game;
        this.packages = packages == null ? Collections.<StatePackage>emptyList()
                : Collections.unmodifiableList(new ArrayList<>(packages));
        this.unknown = unknown == null ? new JsonObject() : unknown.deepCopy();
    }

    /** 4. */
    public int format() {
        return format;
    }

    /** "server" or "client". */
    public String side() {
        return side;
    }

    /** The platform of the environment. */
    public String platform() {
        return platform;
    }

    /** The game of the workspace; null when the file records none. */
    public StateGame game() {
        return game;
    }

    /** The installed packages, in installation order. */
    public List<StatePackage> packages() {
        return packages;
    }

    /** This state file with other packages installed, keeping the game and the members that are not described. */
    StateFile with(List<StatePackage> packages) {
        return new StateFile(side, platform, game, packages, unknown);
    }

    /** Reads the state file {@code file}; null when there is none. */
    static StateFile read(File file) throws LipException {
        if (!file.exists()) return null;
        try {
            return parse(Files.readAllBytes(file.toPath()));
        } catch (IOException | IllegalArgumentException e) {
            throw new LipException(ErrorCodes.ERR_PKG_INVALID_STATE, "Cannot read " + file + ": " + e.getMessage(), e);
        }
    }

    /** Reads a state file; throws {@link StateFormatException} when it is not valid. */
    static StateFile parse(byte[] data) {
        boolean otherFormat = false;
        try {
            JsonElement v = TextFormats.parseJson(data);
            if (!v.isJsonObject()) throw new IllegalArgumentException("The file is not a JSON object.");
            JsonObject o = v.getAsJsonObject();
            JsonElement format = o.get("format");
            if (!Json.isNumber(format, FORMAT)) {
                // Another integer is another format; a missing or non-integer one is a broken file.
                otherFormat = format != null && format.isJsonPrimitive() && format.getAsJsonPrimitive().isNumber()
                        && format.getAsBigDecimal().stripTrailingZeros().scale() <= 0;
                throw new IllegalArgumentException("\"format\" is not 4.");
            }
            if (PackageFileParser.usesOldKeys(o)) {
                otherFormat = true;
                throw new IllegalArgumentException("The file " + PackageFileParser.OLD_KEYS_REASON + ".");
            }
            String side = Json.string(o, "side", false), platform = Json.string(o, "platform", false);
            if (!PackageFileParser.SIDE_CLIENT.equals(side) && !PackageFileParser.SIDE_SERVER.equals(side)) {
                throw new IllegalArgumentException("\"side\" is \"" + (side == null ? "" : side)
                        + "\", but it must be \"server\" or \"client\".");
            }
            if (platform == null || platform.isEmpty()) {
                throw new IllegalArgumentException("\"platform\" is missing or empty.");
            }
            JsonArray packages = Json.array(o, "packages");
            if (packages == null) throw new IllegalArgumentException("\"packages\" is missing.");
            StateGame game = game(o);
            List<StatePackage> out = new ArrayList<>();
            for (JsonElement e : packages) {
                if (!e.isJsonObject()) throw new IllegalArgumentException("A package is not an object.");
                out.add(installedPackage(e.getAsJsonObject()));
            }
            return new StateFile(side, platform, game, out, unknown(o, FILE_MEMBERS));
        } catch (IllegalArgumentException e) {
            throw new StateFormatException(e.getMessage(), otherFormat, e);
        }
    }

    /** The {@code game} of the file; null when it has none. */
    private static StateGame game(JsonObject o) {
        JsonObject g = Json.object(o, "game");
        if (g == null) return null;
        String build = Json.string(g, "build", true);
        if (!GAME_BUILD.matcher(build).matches()) throw new IllegalArgumentException("\"build\" is \"" + build + "\".");
        String hint = Json.string(g, "build_hint", false);
        if (hint == null) hint = "";
        if (!hint.isEmpty() && !hint.equals("windows") && !hint.equals("linux")) {
            throw new IllegalArgumentException("\"build_hint\" is \"" + hint + "\".");
        }
        return new StateGame(build, hint);
    }

    private static StatePackage installedPackage(JsonObject p) {
        JsonObject manifest = Json.object(p, "manifest");
        JsonElement explicit = p.get("explicit");
        if (manifest == null || explicit == null || !explicit.isJsonPrimitive()
                || !explicit.getAsJsonPrimitive().isBoolean()) {
            throw new IllegalArgumentException("A package lacks \"manifest\" or \"explicit\".");
        }
        String commit = Json.string(p, "commit", false);
        if (commit != null && !COMMIT.matcher(commit).matches()) {
            throw new IllegalArgumentException("\"commit\" is \"" + commit + "\".");
        }
        List<String> files = Json.strings(p, "files");
        if (files == null) throw new IllegalArgumentException("A package lacks \"files\".");
        Map<String, String> assetData = parseAssetData(p);
        String hooks = Json.string(p, "hooks_confirmed", false);
        if (hooks != null && !SHA256.matcher(hooks).matches()) {
            throw new IllegalArgumentException("\"hooks_confirmed\" is \"" + hooks + "\".");
        }
        List<OverriddenFile> overrides = new ArrayList<>();
        JsonArray array = Json.array(p, "overrides");
        if (array != null) {
            for (JsonElement e : array) {
                if (!e.isJsonObject()) throw new IllegalArgumentException("An override is not an object.");
                JsonObject o = e.getAsJsonObject();
                String backup = Json.string(o, "backup", true);
                if (!SHA256.matcher(backup).matches()) {
                    throw new IllegalArgumentException("\"backup\" is \"" + backup + "\".");
                }
                JsonElement executable = o.get("executable");
                if (executable != null && !(executable.isJsonPrimitive() && executable.getAsJsonPrimitive().isBoolean())) {
                    throw new IllegalArgumentException("\"executable\" of an override is not a boolean.");
                }
                overrides.add(new OverriddenFile(Json.string(o, "path", true), Json.string(o, "owner", true), backup,
                        executable != null && executable.getAsBoolean()));
            }
        }
        return new StatePackage(new PackageFile(PackageFileParser.parse(manifest)),
                Json.string(p, "variant", true), explicit.getAsBoolean(),
                Json.string(p, "ref", true), commit, files, assetData, hooks, overrides, unknown(p, PACKAGE_MEMBERS));
    }

    private static Map<String, String> parseAssetData(JsonObject p) {
        Map<String, String> out = null;
        JsonElement ad = p.get("asset_data");
        if (ad != null) {
            if (!ad.isJsonObject()) throw new IllegalArgumentException("\"asset_data\" is not an object.");
            out = new LinkedHashMap<>();
            for (Map.Entry<String, JsonElement> e : ad.getAsJsonObject().entrySet()) {
                if (!e.getValue().isJsonObject()) {
                    throw new IllegalArgumentException("\"asset_data\"[\"" + e.getKey() + "\"] is not an object.");
                }
                out.put(e.getKey(), e.getValue().toString());
            }
        }
        List<String> worlds = Json.strings(p, "worlds");
        if (worlds != null && !worlds.isEmpty() && (out == null || !out.containsKey("mcworld"))) {
            if (out == null) out = new LinkedHashMap<>();
            JsonObject mcworld = new JsonObject();
            JsonArray arr = new JsonArray();
            for (String w : worlds) arr.add(w);
            mcworld.add("worlds", arr);
            out.put("mcworld", mcworld.toString());
        }
        return out == null || out.isEmpty() ? null : out;
    }

    private static JsonObject unknown(JsonObject o, Set<String> described) {
        JsonObject out = new JsonObject();
        for (Map.Entry<String, JsonElement> e : o.entrySet()) {
            if (!described.contains(e.getKey())) out.add(e.getKey(), e.getValue());
        }
        return out;
    }

    /** The state file as JSON (UTF-8, indented). */
    byte[] toJson() {
        JsonObject o = new JsonObject();
        o.addProperty("format", FORMAT);
        o.addProperty("side", side);
        o.addProperty("platform", platform);
        JsonArray packages = new JsonArray();
        if (game != null) {
            JsonObject g = new JsonObject();
            g.addProperty("build", game.build());
            if (!game.buildHint().isEmpty()) g.addProperty("build_hint", game.buildHint());
            o.add("game", g);
        }
        for (StatePackage p : this.packages) {
            JsonObject j = new JsonObject();
            j.add("manifest", p.manifest().document().json.deepCopy());
            j.addProperty("variant", p.variant());
            j.addProperty("explicit", p.explicit());
            j.addProperty("ref", p.ref());
            if (p.commit() != null) j.addProperty("commit", p.commit());
            JsonArray files = new JsonArray();
            for (String f : p.files()) files.add(f);
            j.add("files", files);
            Map<String, String> ad = p.assetData();
            if (ad != null && !ad.isEmpty()) {
                JsonObject adObj = new JsonObject();
                for (Map.Entry<String, String> e : ad.entrySet()) {
                    JsonElement parsed = TextFormats.parseJson(e.getValue().getBytes(StandardCharsets.UTF_8));
                    if (!parsed.isJsonObject()) {
                        throw new IllegalArgumentException("asset_data[\"" + e.getKey() + "\"] is not a JSON object");
                    }
                    adObj.add(e.getKey(), parsed);
                }
                j.add("asset_data", adObj);
            }
            if (p.hooksConfirmed() != null) j.addProperty("hooks_confirmed", p.hooksConfirmed());
            if (!p.overrides().isEmpty()) {
                JsonArray overrides = new JsonArray();
                for (OverriddenFile f : p.overrides()) {
                    JsonObject member = new JsonObject();
                    member.addProperty("path", f.path());
                    member.addProperty("owner", f.owner());
                    member.addProperty("backup", f.backup());
                    if (f.executable()) member.addProperty("executable", true);
                    overrides.add(member);
                }
                j.add("overrides", overrides);
            }
            for (Map.Entry<String, JsonElement> e : p.unknown.entrySet()) j.add(e.getKey(), e.getValue().deepCopy());
            packages.add(j);
        }
        o.add("packages", packages);
        for (Map.Entry<String, JsonElement> e : unknown.entrySet()) o.add(e.getKey(), e.getValue().deepCopy());
        return new GsonBuilder().setPrettyPrinting().disableHtmlEscaping().create().toJson(o)
                .getBytes(StandardCharsets.UTF_8);
    }
}
