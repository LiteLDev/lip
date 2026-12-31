package org.levimc.lip.engine;

import com.google.gson.JsonArray;
import com.google.gson.JsonElement;
import com.google.gson.JsonObject;
import com.google.gson.JsonParser;
import com.google.gson.JsonPrimitive;

import okhttp3.OkHttpClient;
import okhttp3.Protocol;
import okhttp3.Response;
import okhttp3.ResponseBody;

import org.levimc.lip.Cancel;
import org.levimc.lip.Conformance;
import org.levimc.lip.ErrorCodes;
import org.levimc.lip.LipException;
import org.levimc.lip.host.AdoptedContent;
import org.levimc.lip.host.ArchiveReader;
import org.levimc.lip.host.AssetFinalizeRequest;
import org.levimc.lip.host.AssetHandler;
import org.levimc.lip.host.AssetPlanRequest;
import org.levimc.lip.host.AssetPlanResult;
import org.levimc.lip.host.Confirmer;
import org.levimc.lip.host.FileWrite;
import org.levimc.lip.host.GameProvider;
import org.levimc.lip.host.HookConfirmation;
import org.levimc.lip.host.Host;
import org.levimc.lip.host.ProvidedPackage;
import org.levimc.lip.host.ProvidedVersion;
import org.levimc.lip.host.Reporter;
import org.levimc.lip.host.SourceProvider;
import org.levimc.lip.host.SourceQuery;
import org.levimc.lip.host.UnownedScanRequest;
import org.levimc.lip.versions.GameVersion;
import org.levimc.lip.versions.Versions;

import java.io.ByteArrayOutputStream;
import java.io.File;
import java.io.IOException;
import java.nio.charset.StandardCharsets;
import java.nio.file.Files;
import java.security.MessageDigest;
import java.util.ArrayList;
import java.util.Collections;
import java.util.LinkedHashMap;
import java.util.List;
import java.util.Map;
import java.util.StringJoiner;
import java.util.concurrent.CopyOnWriteArrayList;
import java.util.concurrent.atomic.AtomicInteger;
import java.util.zip.ZipEntry;
import java.util.zip.ZipOutputStream;

/**
 * A prepared workspace and host as tests/sdk/conformance/README.md describes them for engine/uninstall.json.
 * Packages are given in the fixture's form: {id, version, variant?, deps?, assets?, hook?}.
 */
final class PreparedWorkspace {
    static final String PLATFORM = "win-x64";
    static final String ASSETS = "https://assets.example/";
    static final String BUILDS = "https://levimc.org/api/v5/mc/bds/versions/index.json";

    final File root, ws;
    final String side, game;
    /** The game that the host reports; the state file records {@link #game}. */
    String reportedGame;
    final List<JsonObject> available = new ArrayList<>();
    final JsonArray installed = new JsonArray();
    final List<String> requests = new CopyOnWriteArrayList<>();
    final List<String> queried = new CopyOnWriteArrayList<>();
    final List<String> messages = new CopyOnWriteArrayList<>();
    final AtomicInteger planInstalls = new AtomicInteger();
    final AtomicInteger gameCalls = new AtomicInteger();
    boolean serveBuilds;

    PreparedWorkspace(File root, String side, String game) {
        this.root = root;
        this.ws = new File(root, "ws");
        this.side = side;
        this.game = game;
        this.reportedGame = game;
        ws.mkdirs();
    }

    String buildHint() {
        return side.equals("server") ? "windows" : "";
    }

    static String str(JsonObject o, String key, String otherwise) {
        JsonElement e = o.get(key);
        return e == null || e.isJsonNull() ? otherwise : e.getAsString();
    }

    static List<String> strings(JsonObject o, String key) {
        List<String> out = new ArrayList<>();
        if (o.has(key)) for (JsonElement e : o.getAsJsonArray(key)) out.add(e.getAsString());
        return out;
    }

    static String name(JsonObject p) {
        String id = p.get("id").getAsString();
        return id.substring(id.lastIndexOf('/') + 1);
    }

    static String identity(JsonObject p) {
        String v = str(p, "variant", "");
        return p.get("id").getAsString() + (v.isEmpty() ? "" : "#" + v);
    }

    static String dataFile(JsonObject p) {
        return "pkgs/" + name(p) + "/data";
    }

    private static JsonArray array(String... items) {
        JsonArray a = new JsonArray();
        for (String s : items) a.add(s);
        return a;
    }

    private static JsonArray place(String dest) {
        JsonObject o = new JsonObject();
        o.addProperty("src", "data");
        o.addProperty("dest", dest);
        JsonArray a = new JsonArray();
        a.add(o);
        return a;
    }

    JsonObject manifest(JsonObject p) {
        JsonObject entry = new JsonObject();
        entry.addProperty("side", side);
        entry.addProperty("platform", PLATFORM);
        if (p.has("deps")) entry.add("deps", p.get("deps").deepCopy());
        JsonArray assets = new JsonArray();
        JsonObject self = new JsonObject();
        self.addProperty("type", "self");
        self.add("place", place(dataFile(p)));
        assets.add(self);
        for (String type : strings(p, "assets")) {
            JsonObject a = new JsonObject();
            a.addProperty("type", type);
            a.add("urls", array(ASSETS + name(p) + "-" + type + ".zip"));
            if (type.equals("zip")) a.add("place", place("pkgs/" + name(p) + "/zip"));
            assets.add(a);
        }
        entry.add("assets", assets);
        if (p.has("hook")) {
            JsonObject hooks = new JsonObject();
            hooks.add("post_install", array(p.get("hook").getAsString()));
            entry.add("hooks", hooks);
        }
        JsonArray entries = new JsonArray();
        entries.add(entry);
        JsonObject variants = new JsonObject();
        variants.add(str(p, "variant", ""), entries);
        JsonObject m = new JsonObject();
        m.addProperty("format", 4);
        m.add("id", p.get("id"));
        m.add("version", p.get("version"));
        m.add("variants", variants);
        return m;
    }

    /** TOML of a manifest: every member as an inline value. */
    static byte[] toml(JsonObject m) {
        StringBuilder b = new StringBuilder();
        for (Map.Entry<String, JsonElement> e : m.entrySet()) {
            b.append(new JsonPrimitive(e.getKey())).append(" = ").append(inline(e.getValue())).append('\n');
        }
        return b.toString().getBytes(StandardCharsets.UTF_8);
    }

    private static String inline(JsonElement v) {
        if (v.isJsonObject()) {
            StringJoiner j = new StringJoiner(", ", "{ ", " }");
            for (Map.Entry<String, JsonElement> e : v.getAsJsonObject().entrySet()) {
                j.add(new JsonPrimitive(e.getKey()) + " = " + inline(e.getValue()));
            }
            return j.toString();
        }
        if (v.isJsonArray()) {
            StringJoiner j = new StringJoiner(", ", "[", "]");
            for (JsonElement e : v.getAsJsonArray()) j.add(inline(e));
            return j.toString();
        }
        return v.toString();
    }

    private Map<String, byte[]> files(JsonObject p) {
        Map<String, byte[]> files = new LinkedHashMap<>();
        files.put("lip.toml", toml(manifest(p)));
        files.put("data", (identity(p) + "@" + p.get("version").getAsString()).getBytes(StandardCharsets.UTF_8));
        return files;
    }

    static byte[] zip(Map<String, byte[]> files) throws IOException {
        ByteArrayOutputStream b = new ByteArrayOutputStream();
        try (ZipOutputStream z = new ZipOutputStream(b)) {
            for (Map.Entry<String, byte[]> e : files.entrySet()) {
                z.putNextEntry(new ZipEntry(e.getKey()));
                z.write(e.getValue());
            }
        }
        return b.toByteArray();
    }

    static String sha256(byte[] data) throws Exception {
        StringBuilder b = new StringBuilder();
        for (byte x : MessageDigest.getInstance("SHA-256").digest(data)) b.append(String.format("%02x", x));
        return b.toString();
    }

    static void write(File f, byte[] data) throws IOException {
        f.getParentFile().mkdirs();
        Files.write(f.toPath(), data);
    }

    static String fileUri(File f) {
        String path = f.getAbsoluteFile().toURI().getRawPath();
        return "file://" + (path.startsWith("/") ? path : "/" + path);
    }

    /** Adds an installed package; returns its record, which the caller may still change before {@link #writeState}. */
    JsonObject add(JsonObject p) throws Exception {
        String ref;
        String source = p.get("source").getAsString();
        switch (source) {
            case "git":
                ref = str(p, "ref", identity(p));
                break;
            case "provided":
                ref = identity(p);
                break;
            case "url":
                ref = "https://files.example/" + name(p) + ".zip";
                break;
            case "local": {
                File dir = new File(root, "local/" + name(p));
                for (Map.Entry<String, byte[]> e : files(p).entrySet()) write(new File(dir, e.getKey()), e.getValue());
                ref = fileUri(dir).replaceAll("/$", "");
                break;
            }
            case "store": {
                byte[] z = zip(files(p));
                File f = new File(ws, ".lip/local/" + sha256(z));
                write(f, z);
                ref = fileUri(f);
                break;
            }
            default:
                throw new AssertionError("unknown source " + source);
        }
        JsonObject r = new JsonObject();
        r.add("manifest", manifest(p));
        r.addProperty("variant", str(p, "variant", ""));
        r.add("explicit", p.get("explicit"));
        r.addProperty("ref", ref);
        if (source.equals("git")) r.add("commit", p.get("commit"));
        r.add("files", array(dataFile(p)));
        write(new File(ws, dataFile(p)), "data".getBytes(StandardCharsets.UTF_8));
        installed.add(r);
        return r;
    }

    File stateFile() {
        return new File(ws, ".lip/state.json");
    }

    void writeState() throws IOException {
        JsonObject s = new JsonObject();
        s.addProperty("format", 4);
        s.addProperty("side", side);
        s.addProperty("platform", PLATFORM);
        if (game != null) {
            JsonObject g = new JsonObject();
            g.addProperty("build", game);
            g.addProperty("build_hint", buildHint());
            s.add("game", g);
        }
        s.add("packages", installed);
        write(stateFile(), s.toString().getBytes(StandardCharsets.UTF_8));
    }

    JsonObject state() throws IOException {
        return JsonParser.parseString(new String(Files.readAllBytes(stateFile().toPath()), StandardCharsets.UTF_8))
                .getAsJsonObject();
    }

    private OkHttpClient transport() {
        return new OkHttpClient.Builder().addInterceptor(chain -> {
            String url = chain.request().url().toString();
            requests.add(url);
            byte[] body;
            if (url.startsWith(ASSETS)) {
                body = zip(Collections.singletonMap("data", "asset".getBytes(StandardCharsets.UTF_8)));
            } else if (serveBuilds && url.equals(BUILDS)) {
                body = Files.readAllBytes(Conformance.file("server/bds-versions.json").toPath());
            } else {
                throw new IOException("offline: " + url);
            }
            return new Response.Builder().request(chain.request()).protocol(Protocol.HTTP_1_1).code(200).message("OK")
                    .body(ResponseBody.create(body, null)).build();
        }).build();
    }

    private final SourceProvider provider = new SourceProvider() {
        @Override
        public boolean handlesLocation(String location) {
            return location.startsWith("provided.example/");
        }

        @Override
        public List<ProvidedVersion> listVersions(SourceQuery query, Cancel cancel) throws LipException {
            queried.add(query.location());
            List<ProvidedVersion> out = new ArrayList<>();
            for (JsonObject p : available) {
                if (p.get("id").getAsString().equals(query.location())) out.add(new ProvidedVersion(p.get("version").getAsString()));
            }
            if (out.isEmpty()) throw new LipException(ErrorCodes.ERR_PKG_NOT_FOUND, query.location());
            return out;
        }

        @Override
        public ProvidedPackage readPackage(SourceQuery query, String version, Cancel cancel) throws LipException {
            queried.add(query.location());
            for (JsonObject p : available) {
                if (p.get("id").getAsString().equals(query.location()) && p.get("version").getAsString().equals(version)) {
                    Map<String, byte[]> files = files(p);
                    ArchiveReader reader = new ArchiveReader() {
                        @Override public List<String> files() { return new ArrayList<>(files.keySet()); }
                        @Override public byte[] open(String file, Cancel c) throws LipException {
                            byte[] b = files.get(file);
                            if (b == null) throw new LipException(ErrorCodes.ERR_PKG_NOT_FOUND, file);
                            return b;
                        }
                        @Override public void close() { }
                    };
                    return new ProvidedPackage(files.get("lip.toml"), reader, false, null, null);
                }
            }
            throw new LipException(ErrorCodes.ERR_PKG_NOT_FOUND, query.location() + "@" + version);
        }

        @Override
        public ProvidedPackage readLocal(File path, String side, String platform, Cancel cancel) {
            return null;
        }
    };

    private final AssetHandler assets = new AssetHandler() {
        @Override public boolean handles(String assetType) { return assetType.equals("mcpack"); }
        @Override public AssetPlanResult planInstall(AssetPlanRequest request, Cancel cancel) {
            planInstalls.incrementAndGet();
            return new AssetPlanResult(Collections.emptyList(), null);
        }
        @Override public List<FileWrite> finalizeAssets(AssetFinalizeRequest request, Cancel cancel) {
            return Collections.emptyList();
        }
        @Override public List<AdoptedContent> scanUnowned(UnownedScanRequest request, Cancel cancel) {
            return Collections.emptyList();
        }
    };

    private final Confirmer confirmer = new Confirmer() {
        @Override public boolean confirmHooks(List<HookConfirmation> packages, Cancel cancel) { return true; }
        @Override public boolean confirmGame(GameVersion current, GameVersion wanted, Cancel cancel) {
            gameCalls.incrementAndGet();
            return false;
        }
    };

    private final GameProvider games = new GameProvider() {
        @Override public GameVersion installed(File workspace, Cancel cancel) {
            if (reportedGame == null) return null;
            GameVersion g = Versions.parseGame(reportedGame);
            return new GameVersion(g.build(), g.release(), g.patch(), buildHint(), false);
        }
        @Override public void install(File workspace, GameVersion wanted, String buildHint, Reporter progress, Cancel cancel) {
            gameCalls.incrementAndGet();
        }
    };

    Engine open(boolean legacyRoleVariants) throws LipException {
        File config = new File(root, "config");
        config.mkdirs();
        Host host = new Host(games, (dir, command, env, output, cancel) -> 0, TestReporter.to(messages), confirmer, assets,
                provider, new TestHostEnvironment(config, new File(root, "cache"), transport()));
        return EngineFactory.open(ws, new EngineOptions(side, PLATFORM, null, legacyRoleVariants), host);
    }
}
