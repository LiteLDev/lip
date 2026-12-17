package org.levimc.lip.modorder;

import static org.junit.Assert.assertArrayEquals;
import static org.junit.Assert.assertEquals;
import static org.junit.Assert.assertFalse;
import static org.junit.Assert.assertNull;
import static org.junit.Assert.assertTrue;

import org.junit.Rule;
import org.junit.Test;
import org.junit.rules.TemporaryFolder;
import org.levimc.lip.packagefile.PackageFile;
import org.levimc.lip.packagefile.StateFile;

import java.io.File;
import java.nio.charset.StandardCharsets;
import java.nio.file.Files;
import java.util.Arrays;
import java.util.Collections;

public class ModOrderTest {
    @Rule
    public TemporaryFolder tmp = new TemporaryFolder();

    private static String pkg(String id, String deps, String folder) {
        String entry = "{\"side\":\"client\",\"platform\":\"win-x64\"" + (deps.isEmpty() ? "" : ",\"deps\":{" + deps + "}") + "}";
        return "{\"manifest\":{\"format\":4,\"id\":\"" + id + "\",\"version\":\"1.0.0\",\"variants\":{\"\":[" + entry
                + "]}},\"variant\":\"\",\"explicit\":true,\"ref\":\"" + id + "\",\"files\":[\"mods/" + folder
                + "/manifest.json\",\"mods/" + folder + "/x.dll\"]}";
    }

    private static String state(String... packages) {
        return "{\"format\":4,\"side\":\"client\",\"platform\":\"win-x64\",\"packages\":[" + String.join(",", packages) + "]}";
    }

    private StateFile parseState(String json) throws Exception {
        File dir = tmp.newFolder();
        File lip = new File(dir, ".lip");
        lip.mkdirs();
        Files.write(new File(lip, "state.json").toPath(), json.getBytes(StandardCharsets.UTF_8));
        return PackageFile.readState(dir);
    }

    @Test
    public void dependenciesFirstTiesByName() throws Exception {
        StateFile s = parseState(state(
                pkg("github.com/a/Zeta", "\"github.com/a/Core\":\"*\"", "Zeta"),
                pkg("github.com/a/Core", "", "Core"),
                pkg("github.com/a/Alpha", "\"github.com/a/Zeta\":\"^1.0.0\"", "Alpha")));
        assertEquals(Arrays.asList("beta", "Core", "Loose", "Zeta", "Alpha"),
                ModOrder.order(Arrays.asList("Alpha", "Core", "Loose", "Zeta", "beta"), s, null));
    }

    /** A fake dependency (an @ key) names no package; a short key is a LiteLDev id. */
    @Test
    public void fakeDependenciesAreIgnoredAndShortKeysExpanded() throws Exception {
        StateFile s = parseState(state(
                pkg("github.com/a/Alpha", "\"@modpack\":\"*\",\"Core\":\"*\"", "Alpha"),
                pkg("github.com/LiteLDev/Core", "", "Core")));
        assertEquals(Arrays.asList("Core", "Alpha"), ModOrder.order(Arrays.asList("Alpha", "Core"), s, null));
    }

    @Test
    public void withoutStateByName() {
        assertEquals(Arrays.asList("A", "b", "c"), ModOrder.order(Arrays.asList("b", "A", "c"), null, null));
    }

    @Test
    public void unreadableStateGivesNoDependencies() throws Exception {
        File dir = tmp.newFolder();
        new File(dir, "mods/b").mkdirs();
        new File(dir, "mods/a").mkdirs();
        new File(dir, ".lip").mkdirs();
        Files.write(new File(dir, ".lip/state.json").toPath(), "{not json".getBytes(StandardCharsets.UTF_8));
        assertEquals(Arrays.asList("a", "b"), ModOrder.compute(dir, null, null));
    }

    @Test
    public void write() throws Exception {
        File dir = tmp.newFolder();
        for (String m : new String[] {"B", "A", ".hidden"}) assertTrue(new File(dir, "mods/" + m).mkdirs());
        assertTrue(new File(dir, "mods/file.txt").createNewFile());
        ModOrder.write(dir, null, null);
        File file = new File(dir, "mods/" + ModOrder.FILE_NAME);
        assertEquals("{\n  \"format_version\": 1,\n  \"order\": [\n    \"A\",\n    \"B\"\n  ]\n}\n",
                new String(Files.readAllBytes(file.toPath()), StandardCharsets.UTF_8));
        // An unchanged order leaves the file alone.
        long modified = file.lastModified() - 10_000;
        assertTrue(file.setLastModified(modified));
        ModOrder.write(dir, null, null);
        assertEquals(modified, file.lastModified());
        // A preferred order is kept where no dependency rules it out, and a reader loads in the order written.
        ModOrder.write(dir, Collections.singletonList("B"), null);
        assertEquals(Arrays.asList("B", "A"), ModOrder.load(dir, null));
        assertFalse(new File(dir, "mods/" + ModOrder.FILE_NAME + ".tmp").exists());

        // No mods directory: nothing is written.
        File empty = tmp.newFolder();
        ModOrder.write(empty, null, null);
        assertFalse(new File(empty, "mods").exists());
        assertNull(ModOrder.load(empty, null));
        assertNull(ModOrder.compute(empty, null, null));
    }

    @Test
    public void loadOrderIgnoresCaseAndTakesEachDirectoryOnce() {
        byte[] file = "{\"order\":[\"b\",\"B\",1,\"x\",\"a\"]}".getBytes(StandardCharsets.UTF_8);
        assertEquals(Arrays.asList("B", "a", "c"), ModOrder.loadOrder(Arrays.asList("c", "a", "B"), file));
        assertEquals(Arrays.asList("B", "a", "c"), ModOrder.loadOrder(Arrays.asList("c", "a", "B"), null));
    }

    @Test
    public void legacyOrderFromAMigratedConfig() throws Exception {
        File mods = tmp.newFolder();
        Files.write(new File(mods, ModOrder.LEGACY_MIGRATED_CONFIG_FILE_NAME).toPath(), ("[{\"name\":\"BedrockTools\",\"enabled\":true,\"order\":2},"
                + "{\"name\":\"Catalyst\",\"enabled\":false,\"order\":0},{\"name\":\"LeviRec\",\"order\":1},"
                + "{\"name\":\"Ignore\",\"order\":\"invalid\"}]").getBytes(StandardCharsets.UTF_8));
        assertEquals(Arrays.asList("Catalyst", "LeviRec", "BedrockTools"), ModOrder.legacyPreferred(mods));
    }

    @Test
    public void legacyNegativeOrdersTruncateTowardZero() {
        byte[] config = "[{\"name\":\"a\",\"order\":0.9},{\"name\":\"b\",\"order\":-0.5},{\"name\":\"c\",\"order\":-1.5}]"
                .getBytes(StandardCharsets.UTF_8);
        assertEquals(Arrays.asList("c", "a", "b"),
                ModOrder.legacyPreferredFrom(Collections.singletonMap(ModOrder.LEGACY_CONFIG_FILE_NAME, config)));
        assertTrue(ModOrder.legacyPreferred(tmp.getRoot()).isEmpty());
    }

    @Test
    public void contentIsIndentedJson() {
        assertArrayEquals("{\n  \"format_version\": 1,\n  \"order\": []\n}\n".getBytes(StandardCharsets.UTF_8),
                ModOrder.content(Collections.<String>emptyList()));
    }

    @Test
    public void aCancelledOperationFails() throws Exception {
        File dir = tmp.newFolder("cancelled");
        new File(dir, "mods/a").mkdirs();
        org.levimc.lip.Cancel cancel = new org.levimc.lip.Cancel();
        cancel.cancel();
        try {
            ModOrder.write(dir, null, cancel);
            org.junit.Assert.fail();
        } catch (org.levimc.lip.LipException e) {
            assertEquals("ERR_PKG_TASK_CANCELLED", e.code());
        }
        assertFalse(new File(dir, "mods/" + ModOrder.FILE_NAME).exists());
    }
}
