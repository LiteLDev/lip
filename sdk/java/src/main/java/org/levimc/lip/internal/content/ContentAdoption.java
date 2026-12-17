package org.levimc.lip.internal.content;

import com.google.gson.JsonElement;
import com.google.gson.JsonObject;

import org.levimc.lip.engine.BedrockLayout;
import org.levimc.lip.host.Reporter;
import org.levimc.lip.internal.BedrockHelper;
import org.levimc.lip.internal.SourceChecks;

import java.io.File;
import java.io.FileOutputStream;
import java.io.IOException;
import java.io.OutputStream;
import java.nio.file.Files;
import java.util.ArrayList;
import java.util.Collections;
import java.util.HashSet;
import java.util.LinkedHashMap;
import java.util.List;
import java.util.Locale;
import java.util.Map;
import java.util.Set;
import java.util.regex.Pattern;

/**
 * Internal content adoption scanner (lip-workspace(7), "Adoption").
 */
public final class ContentAdoption {
    private static final Pattern MOD_NAME = Pattern.compile("[A-Za-z0-9][A-Za-z0-9._-]*");

    public static final class Adoption {
        public final String source;
        public final List<String> files;

        public Adoption(String source, List<String> files) {
            this.source = source;
            this.files = Collections.unmodifiableList(new ArrayList<>(files));
        }
    }

    public static final class InstalledInfo {
        public final String id;
        public final List<String> files;
        public final List<String> worldSources;

        public InstalledInfo(String id, List<String> files, List<String> worldSources) {
            this.id = id;
            this.files = files;
            this.worldSources = worldSources;
        }
    }

    private ContentAdoption() {
    }

    public static List<Adoption> scan(File workspace, BedrockLayout layout, String side, String platform,
                                      List<InstalledInfo> installed, Reporter log) {
        Set<String> owned = new HashSet<>(), identities = new HashSet<>();
        for (InstalledInfo p : installed) {
            identities.add(key(p.id));
            for (String f : p.files) owned.add(key(f));
        }
        List<Adoption> out = new ArrayList<>();

        File mods = new File(workspace, "mods");
        for (String folder : subdirs(mods)) {
            File dir = new File(mods, folder);
            String rel = "mods/" + folder;
            List<String> files = prefixed(rel, SourceChecks.walkFiles(dir));
            if (files.isEmpty() || anyOwned(owned, files) || !MOD_NAME.matcher(folder).matches()) continue;
            JsonObject manifest = json(new File(dir, BedrockHelper.MANIFEST));
            JsonElement name = manifest == null ? null : manifest.get("name");
            if (name == null || !name.isJsonPrimitive() || !folder.equals(name.getAsString())) continue;
            if (identities.contains(key(ContentPackages.INTERNAL + "mcmod/" + folder))) continue;
            try {
                out.add(new Adoption(ContentPackages.landMod(workspace, dir, folder, side, platform).source, files));
            } catch (IOException | RuntimeException e) {
                log.warning("Not adopting the mod " + folder + ": " + e.getMessage());
            }
        }

        if (layout == null || layout.unavailableReason() != null) return out;
        Map<String, List<File>> packs = new LinkedHashMap<>();
        Map<String, List<String>> packFiles = new LinkedHashMap<>();
        for (String kind : new String[] {layout.behaviorPacks(), layout.resourcePacks()}) {
            if (kind == null) continue;
            for (String folder : subdirs(new File(workspace, kind))) {
                File dir = new File(new File(workspace, kind), folder);
                List<String> files = prefixed(kind + "/" + folder, SourceChecks.walkFiles(dir));
                if (files.isEmpty() || anyOwned(owned, files)) continue;
                BedrockHelper.Pack pack;
                try {
                    File m = new File(dir, BedrockHelper.MANIFEST);
                    pack = m.isFile() ? BedrockHelper.pack(Files.readAllBytes(m.toPath()), "") : null;
                } catch (IOException e) {
                    pack = null;
                }
                if (pack == null || identities.contains(key(ContentPackages.INTERNAL + "mcpack/" + pack.id))) continue;
                packs.computeIfAbsent(pack.id, k -> new ArrayList<>()).add(dir);
                packFiles.computeIfAbsent(pack.id, k -> new ArrayList<>()).addAll(files);
            }
        }
        for (Map.Entry<String, List<File>> p : packs.entrySet()) {
            try {
                File dir = p.getValue().get(0);
                File copy = zipped(workspace, dir, dir.getName() + ".mcpack");
                try {
                    out.add(new Adoption(ContentPackages.land(workspace, copy, dir.getName() + ".mcpack", side,
                            platform).source, packFiles.get(p.getKey())));
                } finally {
                    discard(copy);
                }
            } catch (IOException | RuntimeException e) {
                log.warning("Not adopting the pack " + p.getKey() + ": " + e.getMessage());
            }
        }

        if (layout.worlds() == null) return out;
        Set<String> slugs = new HashSet<>();
        File worlds = new File(workspace, layout.worlds());
        for (String folder : subdirs(worlds)) {
            File dir = new File(worlds, folder);
            if (!new File(dir, BedrockHelper.LEVEL_DAT).isFile()) continue;
            String levelName = levelName(dir);
            if (ownedWorld(installed, folder, levelName)) continue;
            String slug = ContentPackages.slug(levelName.isEmpty() ? folder : levelName);
            if (!slugs.add(slug) || identities.contains(key(ContentPackages.INTERNAL + "mcworld/" + slug))) continue;
            try {
                File copy = zipped(workspace, dir, (levelName.isEmpty() ? folder : levelName) + ".mcworld");
                try {
                    out.add(new Adoption(ContentPackages.land(workspace, copy, folder + ".mcworld", side,
                            platform).source, Collections.<String>emptyList()));
                } finally {
                    discard(copy);
                }
            } catch (IOException | RuntimeException e) {
                log.warning("Not adopting the world " + folder + ": " + e.getMessage());
            }
        }
        return out;
    }

    private static boolean ownedWorld(List<InstalledInfo> installed, String folder, String levelName) {
        for (InstalledInfo p : installed) {
            if (ContentPackages.isContent(p.id)) continue;
            for (String src : p.worldSources) {
                if (BedrockHelper.worldName(levelName, src).equalsIgnoreCase(folder)) return true;
            }
        }
        return false;
    }

    private static File zipped(File workspace, File dir, String name) throws IOException {
        File tmpDir = new File(LocalSources.localDir(workspace), ".tmp-" + java.util.UUID.randomUUID());
        if (!tmpDir.isDirectory() && !tmpDir.mkdirs()) throw new IOException("cannot create " + tmpDir);
        File tmp = new File(tmpDir, LocalSources.sanitize(name).isEmpty() ? "content.zip" : LocalSources.sanitize(name));
        try (OutputStream out = new FileOutputStream(tmp)) {
            ContentPackages.zipFolder(dir, out, null);
        }
        return tmp;
    }

    private static void discard(File zipped) {
        SourceChecks.deleteRecursively(zipped.getParentFile());
    }

    private static List<String> prefixed(String dir, List<String> files) {
        List<String> out = new ArrayList<>();
        for (String f : files) out.add(dir + "/" + f);
        return out;
    }

    private static boolean anyOwned(Set<String> owned, List<String> files) {
        for (String f : files) if (owned.contains(key(f))) return true;
        return false;
    }

    private static JsonObject json(File f) {
        try {
            return f.isFile() ? BedrockHelper.lenientObject(Files.readAllBytes(f.toPath())) : null;
        } catch (IOException e) {
            return null;
        }
    }

    private static String levelName(File dir) {
        File f = new File(dir, BedrockHelper.LEVEL_NAME);
        if (!f.isFile()) return "";
        try (java.io.InputStream in = new java.io.FileInputStream(f)) {
            return BedrockHelper.firstLine(in).trim();
        } catch (IOException e) {
            return "";
        }
    }

    private static List<String> subdirs(File dir) {
        String[] names = dir.list();
        if (names == null) return Collections.emptyList();
        List<String> out = new ArrayList<>();
        for (String n : names) {
            File f = new File(dir, n);
            if (f.isDirectory() && !Files.isSymbolicLink(f.toPath()) && !n.startsWith(".")) out.add(n);
        }
        Collections.sort(out);
        return out;
    }

    private static String key(String s) {
        return s.toLowerCase(Locale.ROOT);
    }
}
