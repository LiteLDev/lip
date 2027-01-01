package org.levimc.lip.internal.engine;

import org.levimc.lip.Cancel;
import org.levimc.lip.LipException;
import org.levimc.lip.OperationOptions;
import org.levimc.lip.Reporter;
import org.levimc.lip.internal.HostInternals;
import org.levimc.lip.internal.SourceChecks;

import static org.junit.Assert.assertEquals;
import static org.junit.Assert.assertFalse;
import static org.junit.Assert.assertTrue;
import static org.junit.Assert.fail;

import org.junit.Rule;
import org.junit.Test;
import org.junit.rules.TemporaryFolder;

import java.io.File;
import java.io.IOException;
import java.nio.charset.StandardCharsets;
import java.nio.file.Files;
import java.util.Arrays;
import java.util.Collections;
import java.util.List;
import java.util.concurrent.atomic.AtomicInteger;

import okhttp3.OkHttpClient;

/**
 * Virtual game dependencies (github.com/LiteLDev/minecraft and github.com/LiteLDev/bds), bare names in deps,
 * internal packages (levimc.internal/...) that resolve only from the workspace, and journal path safety.
 */
public class InternalPackagesTest {
    private static final String PLATFORM = "android-arm64";
    @Rule
    public TemporaryFolder tmp = new TemporaryFolder();
    private final AtomicInteger requests = new AtomicInteger();
    private final Reporter quiet = HostInternals.NOOP_REPORTER;

    private Engine engine(File ws) throws IOException {
        OkHttpClient offline = new OkHttpClient.Builder().addInterceptor(chain -> {
            if (!chain.request().url().toString().contains("/api/v5/mc/")) requests.incrementAndGet();
            throw new IOException("no network in this test: " + chain.request().url());
        }).build();
        return TestGame.on(new Engine(ws, new Cache(new File(tmp.getRoot(), "cache")), offline, PLATFORM, null),
                "1.21.132.01");
    }

    private String pkg(String dir, String id, String version, String entry, Object... files) throws Exception {
        File d = new File(tmp.getRoot(), dir);
        d.mkdirs();
        Files.write(new File(d, "lip.toml").toPath(), TestHttps.toml(id, version, entry).getBytes(StandardCharsets.UTF_8));
        for (int i = 0; i < files.length; i += 2) {
            File f = new File(d, (String) files[i]);
            f.getParentFile().mkdirs();
            Object c = files[i + 1];
            Files.write(f.toPath(), c instanceof byte[] ? (byte[]) c : ((String) c).getBytes(StandardCharsets.UTF_8));
        }
        return d.getPath();
    }

    private void install(Engine e, String source) throws LipException {
        e.reporter(quiet).installWithPlan(Collections.singletonList(source), new OperationOptions(false, false, false), new Cancel());
    }

    @Test
    public void bareDependencyKeysAreRepositoriesOfLiteLDev() throws Exception {
        assertEquals("github.com/LiteLDev/LeviLamina", Source.expandBare("LeviLamina"));
        assertEquals("github.com/LiteLDev/bds#x@1.0.0", Source.expandBare("bds#x@1.0.0"));
        assertEquals("github.com/a/b", Source.expandBare("github.com/a/b"));
        assertEquals("@modpack", Source.expandBare("@modpack"));
        assertEquals("C:\\packages\\a.zip", Source.expandBare("C:\\packages\\a.zip"));
        Manifest m = Manifest.parseToml(TestHttps.toml("example.com/p", "1.0.0",
                "deps = { \"LeviLamina#client\" = \"1.4.0\", minecraft = \"1.21.132\", \"github.com/a/b\" = \"*\" }")
                .getBytes(StandardCharsets.UTF_8));
        Manifest.Entry e = m.entry("", "client", PLATFORM);
        assertEquals(Arrays.asList("github.com/LiteLDev/LeviLamina#client", "github.com/LiteLDev/minecraft", "github.com/a/b"),
                new java.util.ArrayList<>(e.deps.keySet()));
        assertTrue(m.json.toString().contains("\"LeviLamina#client\""));
    }

    @Test
    public void theServerIsAnAliasOfTheGameAndNeverFetched() throws Exception {
        assertTrue(SourceChecks.isBds("GitHub.com/LiteLDev/BDS#x"));
        assertFalse(SourceChecks.isBds("github.com/LiteLDev/minecraft"));
        assertTrue(SourceChecks.isGameDependencyKey("github.com/LiteLDev/bds"));
        File ws = tmp.newFolder("ws");
        install(engine(ws), pkg("ok", "example.com/ok", "1.0.0", "deps = { bds = \"1.21.132\" }"));
        String p = pkg("p", "example.com/p", "1.0.0", "deps = { \"bds\" = \"1.21.0\" }");
        try {
            install(engine(ws), p);
            fail("installed a package that needs another game");
        } catch (PackageException e) {
            assertEquals(PackageException.Kind.GAME_VERSION_UNSUPPORTED, e.kind);
            assertTrue(e.getMessage(), e.getMessage().contains("satisfies 1.21.0"));
        }
        assertEquals(0, requests.get());
    }

    @Test
    public void contentPackagesResolveFromTheWorkspaceOnly() throws Exception {
        File ws = tmp.newFolder("ws");
        String internal = "levimc.internal/custom/item1";
        String modpack = pkg("modpack", "modpack.local/m", "1.0.0",
                "deps = { \"@modpack\" = \"*\", \"" + internal + "\" = \"1.0.0\" }\nassets = [{ type = \"self\", place = [{ src = \"a.txt\", dest = \"a.txt\" }] }]",
                "a.txt", "a");
        try {
            install(engine(ws), modpack);
            fail("installed a modpack whose content is not installed");
        } catch (PackageException e) {
            assertEquals(PackageException.Kind.UNSATISFIABLE, e.kind);
            assertTrue(e.getMessage(), e.getMessage().contains("never downloaded"));
        }
        try {
            install(engine(ws), internal);
            fail("installed a content package by its id");
        } catch (PackageException e) {
            assertEquals(PackageException.Kind.NO_PACKAGE_FOUND, e.kind);
        }
        assertEquals(0, requests.get());

        String content = pkg("content", internal, "1.0.0",
                "assets = [{ type = \"self\", place = [{ src = \"item.txt\", dest = \"custom/item.txt\" }] }]",
                "item.txt", "hello");
        install(engine(ws), content);
        install(engine(ws), modpack);
        assertTrue(new File(ws, "custom/item.txt").isFile());
        assertTrue(new File(ws, "a.txt").isFile());
        assertEquals(0, requests.get());
    }

    @Test
    public void anotherArchiveOfTheSameVersionIsInstalledAgain() throws Exception {
        File ws = tmp.newFolder("ws");
        String id = "levimc.internal/custom/cool";
        String entry = "assets = [{ type = \"self\", place = [{ src = \"lib.so\", dest = \"custom/Cool/lib.so\" }] }]";
        String first = pkg("first", id, "0.0.0", entry, "lib.so", "one");
        String second = pkg("second", id, "0.0.0", entry, "lib.so", "two");
        install(engine(ws), first);
        Engine e = engine(ws);
        e.reporter(quiet).update(Collections.singletonList(second), new OperationOptions(false, false, false), new Cancel());
        assertEquals("two", new String(Files.readAllBytes(new File(ws, "custom/Cool/lib.so").toPath()), StandardCharsets.UTF_8));
        List<InstalledRecord> state = engine(ws).state().packages();
        assertEquals(1, state.size());
        assertEquals(Source.fileUri(second), state.get(0).source());
    }

    @Test
    public void journalSafeOnlyAllowsWorkspaceRelativePaths() {
        assertTrue(Journal.isSafe("a/b/c.txt"));
        assertTrue(Journal.isSafe("file.txt"));
        assertFalse(Journal.isSafe("../victim.txt"));
        assertFalse(Journal.isSafe("a/../../x"));
        assertFalse(Journal.isSafe(".."));
        assertFalse(Journal.isSafe("/abs"));
        assertFalse(Journal.isSafe("a\\b"));
        assertFalse(Journal.isSafe("a\0b"));
    }

    @Test
    public void recoveryIgnoresRecordsOutsideWorkspace() throws Exception {
        File ws = tmp.newFolder("instances", "ws");
        File inside = new File(ws, "sub/ok.txt");
        inside.getParentFile().mkdirs();
        File victim = new File(tmp.getRoot(), "instances/victim.txt");
        File escaped = new File(tmp.getRoot(), "escaped.txt");
        for (File f : new File[] {inside, victim, escaped}) Files.write(f.toPath(), "x".getBytes(StandardCharsets.UTF_8));
        File lip = new File(ws, ".lip");
        lip.mkdirs();
        String journal = "{\"op\":\"Begin\",\"path\":\"\"}\n"
                + "{\"op\":\"CreateFile\",\"path\":\"../victim.txt\"}\n"
                + "{\"op\":\"CreateFile\",\"path\":\"../../escaped.txt\"}\n"
                + "{\"op\":\"CreateFile\",\"path\":\"sub/ok.txt\"}\n";
        Files.write(new File(lip, "journal").toPath(), journal.getBytes(StandardCharsets.UTF_8));
        Engine e = new Engine(ws, new Cache(new File(tmp.getRoot(), "cache")),
                new OkHttpClient(), PLATFORM, null);
        assertTrue(e.reporter(quiet).recoverWithResult(new Cancel()));
        assertTrue(victim.isFile());
        assertTrue(escaped.isFile());
        assertFalse(inside.exists());
        assertFalse(Engine.hasJournal(ws));
    }
}
