package org.levimc.lip.internal.engine;

import com.google.gson.GsonBuilder;
import com.google.gson.JsonArray;
import com.google.gson.JsonElement;
import com.google.gson.JsonObject;

import org.levimc.lip.internal.HostInternals;
import org.levimc.lip.internal.SourceChecks;
import org.levimc.lip.internal.toml.TextFormats;

import java.nio.charset.StandardCharsets;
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
 * The state file {@code .lip/state.json} (workspace 7.1, state.schema.json). Immutable.
 * <p>
 * Rewriting it keeps what this engine does not change (state.json(5), "Members"): {@code asset_data},
 * {@code overrides}, {@code hooks_confirmed}, and the members of the file and of its packages that state.json(5) does
 * not describe, which are written back after the described ones. Legacy top-level {@code worlds} is normalized on read
 * into {@code asset_data["mcworld"]} and never written back out.
 */
final class StateFile {
    static final String PATH = ".lip/state.json";
    private static final Pattern COMMIT = Pattern.compile("[0-9a-f]{40}");
    private static final Pattern SHA256 = Pattern.compile("[0-9a-f]{64}");
    private static final Set<String> FILE_MEMBERS = new HashSet<>(Arrays.asList("format", "side", "platform", "game", "packages"));
    private static final Set<String> PACKAGE_MEMBERS = new HashSet<>(Arrays.asList(
            "manifest", "variant", "explicit", "ref", "commit", "files", "asset_data", "worlds", "hooks_confirmed", "overrides"));

    final String side, platform;
    final Game game;
    /** Installed packages in installation order. */
    final List<Pkg> packages;
    /** The members of the file that state.json(5) does not describe, kept as read. */
    private final JsonObject unknown;

    /** One installed package. */
    static final class Pkg {
        final Manifest manifest;
        final String variant, ref, commit;
        final boolean explicit;
        /** Owned files, workspace-relative and '/'-separated. */
        final List<String> files;
        /** Opaque per-asset-type JSON objects persisted by host AssetHandlers; null when absent. */
        final Map<String, String> assetData;
        /** The hooks hash the user let run ({@code hooks_confirmed}, {@link Hooks}); null when none. */
        final String hooksConfirmed;
        /** The files of other packages that this package overrode; null when none. */
        final JsonArray overrides;
        /** The members of the package that state.json(5) does not describe, kept as read. */
        private final JsonObject unknown;

        Pkg(Manifest manifest, String variant, boolean explicit, String ref, String commit, List<String> files) {
            this(manifest, variant, explicit, ref, commit, files, null, null, null, null);
        }

        Pkg(Manifest manifest, String variant, boolean explicit, String ref, String commit, List<String> files,
            String hooksConfirmed) {
            this(manifest, variant, explicit, ref, commit, files, null, hooksConfirmed, null, null);
        }

        Pkg(Manifest manifest, String variant, boolean explicit, String ref, String commit, List<String> files,
            Map<String, String> assetData, String hooksConfirmed, JsonArray overrides) {
            this(manifest, variant, explicit, ref, commit, files, assetData, hooksConfirmed,
                    overrides == null || overrides.size() == 0 ? null : overrides, null);
        }

        private Pkg(Manifest manifest, String variant, boolean explicit, String ref, String commit, List<String> files,
                    Map<String, String> assetData, String hooksConfirmed, JsonArray overrides, JsonObject unknown) {
            this.manifest = manifest;
            this.variant = variant;
            this.explicit = explicit;
            this.ref = ref;
            this.commit = commit;
            this.files = Collections.unmodifiableList(new ArrayList<>(files));
            this.assetData = assetData == null || assetData.isEmpty() ? null
                    : Collections.unmodifiableMap(new LinkedHashMap<>(assetData));
            this.hooksConfirmed = hooksConfirmed;
            this.overrides = overrides == null ? null : overrides.deepCopy();
            this.unknown = unknown == null ? new JsonObject() : unknown.deepCopy();
        }

        List<Override> overrides() {
            List<Override> out = new ArrayList<>();
            if (overrides == null) return out;
            for (JsonElement e : overrides) {
                JsonObject o = e.getAsJsonObject();
                JsonElement executable = o.get("executable");
                out.add(new Override(o.get("path").getAsString(), o.get("owner").getAsString(), o.get("backup").getAsString(),
                        executable != null && executable.getAsBoolean()));
            }
            return out;
        }

        String identity() {
            return variant.isEmpty() ? manifest.id : manifest.id + "#" + variant;
        }

        Pkg withManifest(Manifest m) {
            return new Pkg(m, variant, explicit, ref, commit, files, assetData, hooksConfirmed, overrides, unknown);
        }

        Pkg withOverrides(JsonArray o) {
            return new Pkg(manifest, variant, explicit, ref, commit, files, assetData, hooksConfirmed,
                    o == null || o.size() == 0 ? null : o, unknown);
        }

        Pkg kept(boolean explicit, String ref) {
            return new Pkg(manifest, variant, explicit, ref, commit, files, assetData, hooksConfirmed, overrides, unknown);
        }
    }

    static final class Game {
        private static final Pattern BUILD = Pattern.compile("[vV]?[0-9]+\\.[0-9]+\\.[0-9]+(\\.[0-9]+)?");
        final String build, buildHint;

        Game(String build, String buildHint) {
            this.build = build;
            this.buildHint = buildHint == null ? "" : buildHint;
        }

        static boolean isBuild(String build) {
            return build != null && BUILD.matcher(build).matches();
        }
    }

    static final class Override {
        final String path;
        final String owner;
        final String backup;
        final boolean executable;

        Override(String path, String owner, String backup, boolean executable) {
            this.path = path;
            this.owner = owner;
            this.backup = backup;
            this.executable = executable;
        }

        JsonObject toJson() {
            JsonObject o = new JsonObject();
            o.addProperty("path", path);
            o.addProperty("owner", owner);
            o.addProperty("backup", backup);
            if (executable) o.addProperty("executable", true);
            return o;
        }
    }

    StateFile(String side, String platform, List<Pkg> packages) {
        this(side, platform, null, packages, null);
    }

    private StateFile(String side, String platform, Game game, List<Pkg> packages, JsonObject unknown) {
        this.side = side;
        this.platform = platform;
        this.game = game;
        this.packages = Collections.unmodifiableList(new ArrayList<>(packages));
        this.unknown = unknown == null ? new JsonObject() : unknown.deepCopy();
    }

    StateFile with(List<Pkg> packages) {
        return new StateFile(side, platform, game, packages, unknown);
    }

    StateFile with(Game game) {
        return new StateFile(side, platform, game, packages, unknown);
    }

    static StateFile parse(byte[] data) throws PackageException {
        return parse(data, HostInternals.DEFAULT_APP_NAME);
    }

    /** Reads a state file for the host {@code appName}, which a failure names. */
    static StateFile parse(byte[] data, String appName) throws PackageException {
        boolean otherFormat = false;
        try {
            JsonElement v = TextFormats.parseJson(data);
            if (!v.isJsonObject()) throw new IllegalArgumentException("not an object");
            JsonObject o = v.getAsJsonObject();
            JsonElement format = o.get("format");
            if (!Manifest.isNumber(format, 4)) {
                otherFormat = format != null && format.isJsonPrimitive() && format.getAsJsonPrimitive().isNumber()
                        && format.getAsBigDecimal().stripTrailingZeros().scale() <= 0;
                throw new IllegalArgumentException("'format' is not 4");
            }
            if (Manifest.usesOldKeys(o)) {
                otherFormat = true;
                throw new IllegalArgumentException("The file " + Manifest.OLD_KEYS_REASON + ".");
            }
            String side = Manifest.string(o, "side", false), platform = Manifest.string(o, "platform", false);
            if (!Manifest.SIDE_CLIENT.equals(side) && !Manifest.SIDE_SERVER.equals(side)) {
                throw new IllegalArgumentException("\"side\" is \"" + (side == null ? "" : side) + "\", but it must be \"server\" or \"client\".");
            }
            if (platform == null || platform.isEmpty()) {
                throw new IllegalArgumentException("\"platform\" is missing or empty, but it must be a runtime identifier such as \"win-x64\".");
            }
            JsonArray packages = Manifest.array(o, "packages");
            if (packages == null) throw new IllegalArgumentException("'packages' is missing");
            Game game = null;
            JsonObject g = Manifest.object(o, "game");
            if (g != null) {
                String build = Manifest.string(g, "build", true), hint = Manifest.string(g, "build_hint", false);
                if (!Game.isBuild(build)) throw new IllegalArgumentException("game.build '" + build + "'");
                if (hint != null && !hint.isEmpty() && !hint.equals("windows") && !hint.equals("linux")) {
                    throw new IllegalArgumentException("game.build_hint '" + hint + "'");
                }
                game = new Game(build, hint);
            }
            List<Pkg> pkgs = new ArrayList<>();
            for (JsonElement e : packages) {
                if (!e.isJsonObject()) throw new IllegalArgumentException("a package is not an object");
                JsonObject p = e.getAsJsonObject();
                JsonObject manifest = Manifest.object(p, "manifest");
                JsonElement explicit = p.get("explicit");
                if (manifest == null || explicit == null || !explicit.isJsonPrimitive() || !explicit.getAsJsonPrimitive().isBoolean()) {
                    throw new IllegalArgumentException("a package lacks manifest or explicit");
                }
                String commit = Manifest.string(p, "commit", false);
                if (commit != null && !COMMIT.matcher(commit).matches()) throw new IllegalArgumentException("commit '" + commit + "'");
                List<String> files = Manifest.strings(p, "files");
                if (files == null) throw new IllegalArgumentException("a package lacks files");
                Map<String, String> assetData = parseAssetData(p);
                String hooks = Manifest.string(p, "hooks_confirmed", false);
                if (hooks != null && !Hooks.isHash(hooks)) throw new IllegalArgumentException("hooks_confirmed '" + hooks + "'");
                JsonArray overrides = overrides(p);
                String variant = Manifest.string(p, "variant", true), id = Manifest.string(manifest, "id", false);
                if (id != null && SourceChecks.isGame(id)) {
                    String build = Virtual.build(Manifest.string(manifest, "version", false));
                    if (game == null && build != null) game = new Game(build, variant);
                    continue;
                }
                Manifest m = Manifest.of(manifest);
                pkgs.add(new Pkg(m, variant, explicit.getAsBoolean(),
                        Manifest.string(p, "ref", true), commit, files, assetData, hooks, overrides, unknown(p, PACKAGE_MEMBERS)));
            }
            return new StateFile(side, platform, game, pkgs, unknown(o, FILE_MEMBERS));
        } catch (IllegalArgumentException | PackageException e) {
            throw new PackageException(PackageException.Kind.INVALID_WORKSPACE, null, otherFormat
                    ? "The state file '" + PATH + "' was written by a different version of lip, so this "
                            + appName + " cannot tell which packages are installed."
                    : "The state file '" + PATH + "' is invalid, so " + appName + " cannot tell which packages are installed. If you edited"
                            + " it by hand, undo the change; if you have a copy of the file, restore it.", e);
        }
    }

    private static Map<String, String> parseAssetData(JsonObject p) {
        Map<String, String> out = null;
        JsonElement ad = p.get("asset_data");
        if (ad != null) {
            if (!ad.isJsonObject()) throw new IllegalArgumentException("'asset_data' is not an object");
            out = new LinkedHashMap<>();
            for (Map.Entry<String, JsonElement> e : ad.getAsJsonObject().entrySet()) {
                if (!e.getValue().isJsonObject()) {
                    throw new IllegalArgumentException("'asset_data'['" + e.getKey() + "'] is not an object");
                }
                out.put(e.getKey(), e.getValue().toString());
            }
        }
        List<String> worlds = Manifest.strings(p, "worlds");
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

    private static JsonArray overrides(JsonObject p) {
        JsonElement v = p.get("overrides");
        if (v == null) return null;
        if (!v.isJsonArray()) throw new IllegalArgumentException("'overrides' is not an array");
        for (JsonElement e : v.getAsJsonArray()) {
            if (!e.isJsonObject()) throw new IllegalArgumentException("an override is not an object");
            JsonObject o = e.getAsJsonObject();
            Manifest.string(o, "path", true);
            Manifest.string(o, "owner", true);
            String backup = Manifest.string(o, "backup", true);
            if (!SHA256.matcher(backup).matches()) throw new IllegalArgumentException("backup '" + backup + "'");
            JsonElement executable = o.get("executable");
            if (executable != null && !(executable.isJsonPrimitive() && executable.getAsJsonPrimitive().isBoolean())) {
                throw new IllegalArgumentException("'executable' of an override is not a boolean");
            }
        }
        return v.getAsJsonArray();
    }

    private static JsonObject unknown(JsonObject o, Set<String> described) {
        JsonObject out = new JsonObject();
        for (Map.Entry<String, JsonElement> e : o.entrySet()) if (!described.contains(e.getKey())) out.add(e.getKey(), e.getValue());
        return out;
    }

    /** The state file as JSON (UTF-8, indented). Emits {@code asset_data} only, never top-level {@code worlds}. */
    byte[] toJson() {
        JsonObject o = new JsonObject();
        o.addProperty("format", 4);
        o.addProperty("side", side);
        o.addProperty("platform", platform);
        if (game != null) {
            JsonObject g = new JsonObject();
            g.addProperty("build", game.build);
            g.addProperty("build_hint", game.buildHint);
            o.add("game", g);
        }
        JsonArray packages = new JsonArray();
        for (Pkg p : this.packages) {
            JsonObject j = new JsonObject();
            j.add("manifest", p.manifest.json);
            j.addProperty("variant", p.variant);
            j.addProperty("explicit", p.explicit);
            j.addProperty("ref", p.ref);
            if (p.commit != null) j.addProperty("commit", p.commit);
            JsonArray files = new JsonArray();
            for (String f : p.files) files.add(f);
            j.add("files", files);
            if (p.assetData != null && !p.assetData.isEmpty()) {
                JsonObject adObj = new JsonObject();
                for (Map.Entry<String, String> e : p.assetData.entrySet()) {
                    JsonElement parsed = TextFormats.parseJson(e.getValue().getBytes(StandardCharsets.UTF_8));
                    if (!parsed.isJsonObject()) {
                        throw new IllegalArgumentException("asset_data['" + e.getKey() + "'] is not a JSON object");
                    }
                    adObj.add(e.getKey(), parsed);
                }
                j.add("asset_data", adObj);
            }
            if (p.hooksConfirmed != null) j.addProperty("hooks_confirmed", p.hooksConfirmed);
            if (p.overrides != null) j.add("overrides", p.overrides.deepCopy());
            for (Map.Entry<String, JsonElement> e : p.unknown.entrySet()) j.add(e.getKey(), e.getValue().deepCopy());
            packages.add(j);
        }
        o.add("packages", packages);
        for (Map.Entry<String, JsonElement> e : unknown.entrySet()) o.add(e.getKey(), e.getValue().deepCopy());
        return new GsonBuilder().setPrettyPrinting().disableHtmlEscaping().create().toJson(o).getBytes(StandardCharsets.UTF_8);
    }
}
