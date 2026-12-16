package org.levimc.lip.packagefile;

import com.google.gson.GsonBuilder;
import com.google.gson.JsonArray;
import com.google.gson.JsonElement;
import com.google.gson.JsonObject;

import java.nio.charset.StandardCharsets;
import java.util.ArrayList;
import java.util.Arrays;
import java.util.Collections;
import java.util.HashSet;
import java.util.List;
import java.util.Map;
import java.util.Set;
import java.util.regex.Pattern;

/**
 * The state file {@code .lip/state.json} of a workspace (prot/state.json.5.scd), and the names of the other files of
 * {@code .lip} (prot/lip-workspace.7.scd, prot/journal.5.scd). Immutable.
 * <p>
 * {@link #toJson} writes back the members of the file and of its packages that prot/state.json.5.scd does not
 * describe, after the described ones, as they were read.
 */
public final class StateFile {
    /** The directory of a workspace that holds what lip records about it. */
    public static final String LIP_DIRECTORY = ".lip";

    /** The state file, in {@link #LIP_DIRECTORY}. */
    public static final String FILE_NAME = "state.json";

    /** The file that the state file is written to first, then renamed (prot/state.json.5.scd). */
    public static final String STAGED_FILE_NAME = "state.json.tmp";

    /** The file whose lock is the workspace lock (prot/lip-workspace.7.scd). */
    public static final String MUTEX_FILE_NAME = "lock";

    /** The file that a running server of the workspace holds locked (prot/lip-workspace.7.scd). */
    public static final String SERVER_LOCK_FILE_NAME = "server.lock";

    /** The journal of an operation (prot/journal.5.scd). */
    public static final String JOURNAL_FILE_NAME = "journal";

    /** The directory of the saved copies of overridden files, by their SHA-256. */
    public static final String OVERRIDES_DIRECTORY = "overrides";

    /** The directory of the packages installed from local paths. */
    public static final String LOCAL_DIRECTORY = "local";

    /** The state file of lip before v0.40, in the workspace itself (prot/lip-compatibility.7.scd). */
    public static final String TOOTH_LOCK_FILE_NAME = "tooth_lock.json";

    /** The format that the state file records. */
    public static final int FORMAT = 4;

    private static final Pattern COMMIT = Pattern.compile("[0-9a-f]{40}");
    private static final Pattern SHA256 = Pattern.compile("[0-9a-f]{64}");
    private static final Set<String> FILE_MEMBERS = new HashSet<>(Arrays.asList("format", "side", "platform", "packages"));
    private static final Set<String> PACKAGE_MEMBERS = new HashSet<>(Arrays.asList(
            "manifest", "variant", "explicit", "ref", "commit", "files", "hooks_confirmed", "overrides"));

    /** "server" or "client". */
    public final String side;

    /** The platform of the environment, non-empty. */
    public final String platform;

    /** The installed packages, in installation order. */
    public final List<InstalledPackage> packages;

    /** The members of the file that prot/state.json.5.scd does not describe, as read. */
    private final JsonObject unknown;

    public StateFile(String side, String platform, List<InstalledPackage> packages) {
        this(side, platform, packages, null);
    }

    private StateFile(String side, String platform, List<InstalledPackage> packages, JsonObject unknown) {
        this.side = side;
        this.platform = platform;
        this.packages = Collections.unmodifiableList(new ArrayList<>(packages));
        this.unknown = unknown == null ? new JsonObject() : unknown.deepCopy();
    }

    /** This state file with other packages installed, keeping the members that are not described. */
    public StateFile with(List<InstalledPackage> packages) {
        return new StateFile(side, platform, packages, unknown);
    }

    /** An installed package (a member of {@code packages}). */
    public static final class InstalledPackage {
        /** Its package file as prot/lip-package.7.scd, "Resolution" read it; every member is kept. */
        public final JsonObject manifest;

        /** {@link #manifest} as {@link PackageFileParser#parse(JsonObject)} reads it. */
        public final PackageDocument document;

        public final String variant;

        public final boolean explicit;

        /** The source of the package; a local path as the file: URI of its absolute path. */
        public final String ref;

        /** 40 lowercase hexadecimal digits; null when it has none. */
        public final String commit;

        /** The files it owns, workspace-relative and '/'-separated. */
        public final List<String> files;

        /** The hooks hash whose hook commands the user let run; null when none. */
        public final String hooksConfirmed;

        /** The files of other packages that it overrode; empty when none. */
        public final List<FileOverride> overrides;

        private final JsonObject unknown;

        public InstalledPackage(JsonObject manifest, String variant, boolean explicit, String ref, String commit,
                                List<String> files, String hooksConfirmed, List<FileOverride> overrides) {
            this(manifest, variant, explicit, ref, commit, files, hooksConfirmed, overrides, null);
        }

        private InstalledPackage(JsonObject manifest, String variant, boolean explicit, String ref, String commit,
                                 List<String> files, String hooksConfirmed, List<FileOverride> overrides,
                                 JsonObject unknown) {
            this.manifest = manifest.deepCopy();
            this.document = PackageFileParser.parse(this.manifest);
            this.variant = variant;
            this.explicit = explicit;
            this.ref = ref;
            this.commit = commit;
            this.files = Collections.unmodifiableList(new ArrayList<>(files));
            this.hooksConfirmed = hooksConfirmed;
            this.overrides = overrides == null ? Collections.emptyList()
                    : Collections.unmodifiableList(new ArrayList<>(overrides));
            this.unknown = unknown == null ? new JsonObject() : unknown.deepCopy();
        }

        /** The identity: the id, then '#' and the variant when it is not "". */
        public String identity() {
            return variant.isEmpty() ? document.id : document.id + "#" + variant;
        }

        /**
         * This package as an operation that keeps it installed records it: requested explicitly or not, from the
         * source {@code ref}; everything else, the members not described included, is kept.
         */
        public InstalledPackage kept(boolean explicit, String ref) {
            return new InstalledPackage(manifest, variant, explicit, ref, commit, files, hooksConfirmed, overrides,
                    unknown);
        }
    }

    /** A file of another installed package that a package overrode (a member of {@code overrides}). */
    public static final class FileOverride {
        /** The path of the file, workspace-relative and '/'-separated. */
        public final String path;

        /** The identity of the package whose file it was. */
        public final String owner;

        /** The SHA-256 of the saved copy in {@code .lip/overrides/<backup>}. */
        public final String backup;

        /** Whether the saved copy had mode 0755 off Windows. */
        public final boolean executable;

        public FileOverride(String path, String owner, String backup, boolean executable) {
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

    /** Reads a state file; throws {@link StateFormatException} when it is not valid. */
    public static StateFile parse(byte[] data) {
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
            List<InstalledPackage> out = new ArrayList<>();
            for (JsonElement e : packages) {
                if (!e.isJsonObject()) throw new IllegalArgumentException("A package is not an object.");
                out.add(installedPackage(e.getAsJsonObject()));
            }
            return new StateFile(side, platform, out, unknown(o, FILE_MEMBERS));
        } catch (IllegalArgumentException e) {
            throw new StateFormatException(e.getMessage(), otherFormat, e);
        }
    }

    private static InstalledPackage installedPackage(JsonObject p) {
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
        String hooks = Json.string(p, "hooks_confirmed", false);
        if (hooks != null && !SHA256.matcher(hooks).matches()) {
            throw new IllegalArgumentException("\"hooks_confirmed\" is \"" + hooks + "\".");
        }
        List<FileOverride> overrides = new ArrayList<>();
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
                overrides.add(new FileOverride(Json.string(o, "path", true), Json.string(o, "owner", true), backup,
                        executable != null && executable.getAsBoolean()));
            }
        }
        return new InstalledPackage(manifest, Json.string(p, "variant", true), explicit.getAsBoolean(),
                Json.string(p, "ref", true), commit, files, hooks, overrides, unknown(p, PACKAGE_MEMBERS));
    }

    private static JsonObject unknown(JsonObject o, Set<String> described) {
        JsonObject out = new JsonObject();
        for (Map.Entry<String, JsonElement> e : o.entrySet()) {
            if (!described.contains(e.getKey())) out.add(e.getKey(), e.getValue());
        }
        return out;
    }

    /** The state file as JSON (UTF-8, indented). */
    public byte[] toJson() {
        JsonObject o = new JsonObject();
        o.addProperty("format", FORMAT);
        o.addProperty("side", side);
        o.addProperty("platform", platform);
        JsonArray packages = new JsonArray();
        for (InstalledPackage p : this.packages) {
            JsonObject j = new JsonObject();
            j.add("manifest", p.manifest.deepCopy());
            j.addProperty("variant", p.variant);
            j.addProperty("explicit", p.explicit);
            j.addProperty("ref", p.ref);
            if (p.commit != null) j.addProperty("commit", p.commit);
            JsonArray files = new JsonArray();
            for (String f : p.files) files.add(f);
            j.add("files", files);
            if (p.hooksConfirmed != null) j.addProperty("hooks_confirmed", p.hooksConfirmed);
            if (!p.overrides.isEmpty()) {
                JsonArray overrides = new JsonArray();
                for (FileOverride f : p.overrides) overrides.add(f.toJson());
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
