package org.levimc.lip.engine;

import com.google.gson.JsonArray;
import com.google.gson.JsonElement;
import com.google.gson.JsonObject;
import com.google.gson.JsonParser;

import okhttp3.Interceptor;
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

import java.io.File;
import java.io.IOException;
import java.nio.charset.StandardCharsets;
import java.nio.file.Files;
import java.nio.file.Path;
import java.util.ArrayList;
import java.util.Collections;
import java.util.List;
import java.util.Map;
import java.util.TreeMap;
import java.util.concurrent.Callable;
import java.util.concurrent.CopyOnWriteArrayList;
import java.util.concurrent.CountDownLatch;
import java.util.concurrent.FutureTask;
import java.util.concurrent.TimeUnit;
import java.util.stream.Collectors;
import java.util.stream.Stream;

/**
 * A workspace and thread-safe host as tests/sdk/conformance/README.md describes them for engine/concurrency.json.
 * Packages are {name, version, deps?, asset?, dest?, missing?, badPlace?, hook?}; tests may add {@code type} (an
 * asset type) and {@code ranges} (dependency ranges by id).
 */
final class ConcurrentWorkspace {
    static final String ID = "provided.example/";
    static final String GAME = "1.26.60.6";
    static final OperationOptions RUN = new OperationOptions(false, false, false);
    static final long WAIT_SECONDS = 10;

    interface Gate {
        void pass(String asset, Interceptor.Chain chain) throws IOException;
    }

    interface Planner {
        AssetPlanResult plan(AssetPlanRequest request, Cancel cancel) throws LipException;
    }

    final PreparedWorkspace base;
    final File ws, cache;
    final List<JsonObject> available = new CopyOnWriteArrayList<>();
    final List<JsonObject> known = new CopyOnWriteArrayList<>();
    /** Every asset requested, in arrival order. */
    final List<String> downloads = new CopyOnWriteArrayList<>();
    /** Every call of Confirmer, AssetHandler and GameProvider.install. */
    final List<String> hostCalls = new CopyOnWriteArrayList<>();
    volatile Gate gate = (asset, chain) -> { };
    volatile Planner planner = (request, cancel) -> new AssetPlanResult(Collections.emptyList(), null);
    volatile ArchiveReader provided;
    volatile Runnable onHook = () -> { };
    volatile Runnable onQuery = () -> { };
    volatile boolean agreeToGame;
    final OkHttpClient transport;

    ConcurrentWorkspace(File root) throws IOException {
        this(root, new File(root, "cache"));
    }

    ConcurrentWorkspace(File root, File cache) throws IOException {
        base = new PreparedWorkspace(root, "server", GAME);
        ws = base.ws;
        this.cache = cache;
        base.writeState();
        new File(root, "config").mkdirs();
        byte[] builds = Files.readAllBytes(Conformance.file("server/bds-versions.json").toPath());
        transport = new OkHttpClient.Builder().addInterceptor(chain -> {
            String url = chain.request().url().toString();
            if (url.equals(PreparedWorkspace.BUILDS)) return respond(chain, 200, builds);
            if (!url.startsWith(PreparedWorkspace.ASSETS)) throw new IOException("offline: " + url);
            String asset = url.substring(PreparedWorkspace.ASSETS.length(), url.length() - ".zip".length());
            downloads.add(asset);
            gate.pass(asset, chain);
            for (JsonObject p : known) {
                if (asset(p).equals(asset) && flag(p, "missing")) return respond(chain, 404, new byte[0]);
            }
            return respond(chain, 200, PreparedWorkspace.zip(
                    Collections.singletonMap("data", asset.getBytes(StandardCharsets.UTF_8))));
        }).build();
    }

    private static Response respond(Interceptor.Chain chain, int code, byte[] body) {
        return new Response.Builder().request(chain.request()).protocol(Protocol.HTTP_1_1).code(code).message("x")
                .body(ResponseBody.create(body, null)).build();
    }

    static boolean flag(JsonObject o, String key) {
        return o.has(key) && o.get(key).getAsBoolean();
    }

    static String asset(JsonObject p) {
        return PreparedWorkspace.str(p, "asset", p.get("name").getAsString());
    }

    static String dest(JsonObject p) {
        return PreparedWorkspace.str(p, "dest", "pkgs/" + p.get("name").getAsString() + "/data");
    }

    static JsonObject pkg(String json) {
        return JsonParser.parseString(json).getAsJsonObject();
    }

    void offer(JsonObject p) {
        known.add(p);
        available.add(p);
    }

    void offer(String json) {
        offer(pkg(json));
    }

    private static JsonArray array(String s) {
        JsonArray a = new JsonArray();
        a.add(s);
        return a;
    }

    static JsonObject manifest(JsonObject p) {
        JsonObject entry = new JsonObject();
        entry.addProperty("side", "server");
        entry.addProperty("platform", PreparedWorkspace.PLATFORM);
        JsonObject deps = new JsonObject();
        for (String d : PreparedWorkspace.strings(p, "deps")) deps.addProperty(ID + d, "*");
        if (p.has("ranges")) for (Map.Entry<String, JsonElement> e : p.getAsJsonObject("ranges").entrySet()) deps.add(e.getKey(), e.getValue());
        if (deps.size() > 0) entry.add("deps", deps);
        String type = PreparedWorkspace.str(p, "type", "zip");
        JsonObject a = new JsonObject();
        a.addProperty("type", type);
        if (!type.equals("self")) a.add("urls", array(PreparedWorkspace.ASSETS + asset(p) + ".zip"));
        if (type.equals("zip") || type.equals("self")) {
            JsonObject place = new JsonObject();
            place.addProperty("src", flag(p, "badPlace") ? "absent" : "data");
            place.addProperty("dest", dest(p));
            JsonArray places = new JsonArray();
            places.add(place);
            a.add("place", places);
        }
        JsonArray assets = new JsonArray();
        assets.add(a);
        entry.add("assets", assets);
        if (p.has("hook")) {
            JsonObject hooks = new JsonObject();
            hooks.add("post_install", array(p.get("hook").getAsString()));
            entry.add("hooks", hooks);
        }
        JsonArray entries = new JsonArray();
        entries.add(entry);
        JsonObject variants = new JsonObject();
        variants.add("", entries);
        JsonObject m = new JsonObject();
        m.addProperty("format", 4);
        m.addProperty("id", ID + p.get("name").getAsString());
        m.add("version", p.get("version"));
        m.add("variants", variants);
        return m;
    }

    private final SourceProvider provider = new SourceProvider() {
        @Override public boolean handlesLocation(String location) { return location.startsWith(ID); }

        @Override public List<ProvidedVersion> listVersions(SourceQuery query, Cancel cancel) {
            onQuery.run();
            List<ProvidedVersion> out = new ArrayList<>();
            for (JsonObject p : available) {
                if ((ID + p.get("name").getAsString()).equals(query.location())) {
                    out.add(new ProvidedVersion(p.get("version").getAsString()));
                }
            }
            return out;
        }

        @Override public ProvidedPackage readPackage(SourceQuery query, String version, Cancel cancel) throws LipException {
            for (JsonObject p : available) {
                if ((ID + p.get("name").getAsString()).equals(query.location()) && p.get("version").getAsString().equals(version)) {
                    return new ProvidedPackage(PreparedWorkspace.toml(manifest(p)), provided, false, null, null);
                }
            }
            throw new LipException(ErrorCodes.ERR_PKG_NOT_FOUND, query.location() + "@" + version);
        }

        @Override public ProvidedPackage readLocal(File path, String side, String platform, Cancel cancel) { return null; }
    };

    private final AssetHandler assets = new AssetHandler() {
        @Override public boolean handles(String assetType) {
            hostCalls.add("handles");
            return assetType.equals("mcpack");
        }
        @Override public AssetPlanResult planInstall(AssetPlanRequest request, Cancel cancel) throws LipException {
            hostCalls.add("planInstall");
            return planner.plan(request, cancel);
        }
        @Override public List<FileWrite> finalizeAssets(AssetFinalizeRequest request, Cancel cancel) {
            hostCalls.add("finalizeAssets");
            return Collections.emptyList();
        }
        @Override public List<AdoptedContent> scanUnowned(UnownedScanRequest request, Cancel cancel) {
            hostCalls.add("scanUnowned");
            return Collections.emptyList();
        }
    };

    private final Confirmer confirmer = new Confirmer() {
        @Override public boolean confirmHooks(List<HookConfirmation> packages, Cancel cancel) {
            hostCalls.add("confirmHooks");
            return true;
        }
        @Override public boolean confirmGame(GameVersion current, GameVersion wanted, Cancel cancel) {
            hostCalls.add("confirmGame");
            return agreeToGame;
        }
    };

    private final GameProvider games = new GameProvider() {
        @Override public GameVersion installed(File workspace, Cancel cancel) {
            GameVersion g = Versions.parseGame(GAME);
            return new GameVersion(g.build(), g.release(), g.patch(), "windows", false);
        }
        @Override public void install(File workspace, GameVersion wanted, String buildHint, Reporter progress, Cancel cancel) {
            hostCalls.add("installGame");
        }
    };

    Engine open(boolean concurrent) throws LipException {
        return open(concurrent, TestReporter.to(new CopyOnWriteArrayList<>()));
    }

    Engine open(boolean concurrent, Reporter reporter) throws LipException {
        Host host = new Host(games, (dir, command, env, output, cancel) -> {
            onHook.run();
            return command.equals("fail") ? 1 : 0;
        }, reporter, confirmer, assets, provider,
                new TestHostEnvironment(new File(base.root, "config"), cache, transport));
        return EngineFactory.open(ws, new EngineOptions("server", PreparedWorkspace.PLATFORM, null, false,
                Collections.<String>emptyList(), concurrent), host);
    }

    static List<String> ids(List<String> names) {
        List<String> out = new ArrayList<>();
        for (String n : names) out.add(ID + n);
        return out;
    }

    /** Runs one call; returns "ok" or its error code. */
    static String call(Engine e, String op, List<String> names, Cancel cancel) {
        try {
            switch (op) {
                case "install": e.install(ids(names), RUN, cancel); break;
                case "update": e.update(ids(names), RUN, cancel); break;
                case "uninstall": e.uninstall(ids(names), RUN, cancel); break;
                case "setup": e.setup(new SetupRequest(GAME, "windows", false, null, ids(names)), RUN, cancel); break;
                case "adopt": e.adopt(cancel); break;
                case "recover": e.recover(cancel); break;
                case "releaseLocalOwner": e.releaseLocalOwner("pkgs/none", cancel); break;
                default: throw new AssertionError("unknown operation " + op);
            }
            return "ok";
        } catch (LipException ex) {
            return ex.code();
        }
    }

    static String call(Engine e, String op, String... names) {
        return call(e, op, java.util.Arrays.asList(names), new Cancel());
    }

    static <T> FutureTask<T> start(Callable<T> body) {
        FutureTask<T> f = new FutureTask<>(body);
        Thread t = new Thread(f, "test-call");
        t.setDaemon(true);
        t.start();
        return f;
    }

    static <T> T await(FutureTask<T> f) throws Exception {
        return f.get(WAIT_SECONDS * 3, TimeUnit.SECONDS);
    }

    static boolean await(CountDownLatch l) throws InterruptedException {
        return l.await(WAIT_SECONDS, TimeUnit.SECONDS);
    }

    /** Waits in a transport for {@code l}, giving up when the request is cancelled. */
    static void hold(CountDownLatch l, Interceptor.Chain chain) throws IOException {
        long end = System.nanoTime() + TimeUnit.SECONDS.toNanos(WAIT_SECONDS * 2);
        try {
            while (!l.await(5, TimeUnit.MILLISECONDS)) {
                if (chain.call().isCanceled()) throw new IOException("Canceled");
                if (System.nanoTime() > end) throw new IOException("held too long");
            }
        } catch (InterruptedException e) {
            throw new IOException(e);
        }
    }

    /** The installed packages as sorted {@code <name>@<version>}. */
    List<String> installed() throws LipException {
        List<String> out = new ArrayList<>();
        try (Engine e = open(false)) {
            for (InstalledPackage p : e.packages(new Cancel())) out.add(p.identity().substring(ID.length()) + "@" + p.version());
        }
        Collections.sort(out);
        return out;
    }

    /** Every file below {@code dir} with its content. */
    Map<String, String> files(File dir) throws IOException {
        Map<String, String> out = new TreeMap<>();
        if (!dir.exists()) return out;
        Path root = ws.toPath();
        List<Path> all;
        try (Stream<Path> s = Files.walk(dir.toPath())) {
            all = s.collect(Collectors.toList());
        }
        for (Path p : all) {
            String rel = root.relativize(p).toString().replace(File.separatorChar, '/');
            out.put(rel, Files.isDirectory(p) ? "<dir>" : new String(Files.readAllBytes(p), StandardCharsets.UTF_8));
        }
        return out;
    }

    boolean journal() {
        return new File(ws, ".lip/journal").exists();
    }
}
