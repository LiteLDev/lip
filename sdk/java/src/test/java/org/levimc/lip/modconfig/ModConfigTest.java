package org.levimc.lip.modconfig;

import static org.junit.Assert.assertEquals;
import static org.junit.Assert.assertNotNull;
import static org.junit.Assert.assertNull;
import static org.junit.Assert.assertTrue;
import static org.junit.Assert.fail;

import java.io.File;
import java.util.ArrayList;
import java.util.Arrays;
import java.util.Collections;
import java.util.List;


import org.junit.Rule;
import org.junit.Test;
import org.junit.rules.TemporaryFolder;
import org.levimc.lip.Cancel;
import org.levimc.lip.LipException;
import org.levimc.lip.host.Host;
import org.levimc.lip.host.TestEnvironment;

/** The operations of the module modconfig (lip-sdk(3), "modconfig"). */
public class ModConfigTest {
    @Rule
    public TemporaryFolder tmp = new TemporaryFolder();

    @Test
    public void readsChecksAndSavesWithASchemaSourceOfTheHost() throws Exception {
        ModDirFixture f = new ModDirFixture(tmp.getRoot());
        f.write("config/demo.schema.json", ModDirFixture.SAMPLE_SCHEMA);
        f.write("config/demo.json", "{\"port\": 80, \"name\": \"ab\"}");
        File cache = tmp.newFolder("cache");
        Host host = new Host(null, null, null, null,
                new TestEnvironment("UTC", Collections.<String>emptyList()).dirs(null, cache));
        SchemaSource source = new SchemaSource(f.mod, host);
        assertEquals(f.mod, source.modDirectory());
        assertEquals(host, source.host());
        assertTrue(ModConfig.files(f.mod).contains("config/demo.json"));

        ReadResult r = ModConfig.read(source, "config/demo.json", null);
        assertEquals("json", r.format());
        assertNull(r.schemaError());
        assertEquals("demo.schema.json", r.schemaRef());
        Node before = r.value();
        assertEquals(Node.OBJECT, before.type());
        assertEquals(Arrays.asList("port", "name"), before.keys());
        assertEquals(new Node(Node.NUMBER, "80", false, null, null), before.children().get(0));
        List<Node> members = new ArrayList<>(before.children());
        members.set(0, new Node(Node.NUMBER, "70000", false, null, null));
        Node after = new Node(Node.OBJECT, null, false, before.keys(), members);
        CheckResult bad = ModConfig.check(source, "config/demo.json", before, after, "/port", null);
        assertNotNull(bad.reason());
        members.set(0, new Node(Node.NUMBER, "81", false, null, null));
        ModConfig.save(source, "config/demo.json", new Node(Node.OBJECT, null, false, before.keys(), members), null);
        assertTrue(f.read("config/demo.json").contains("81"));
        try {
            ModConfig.save(source, "config/demo.json",
                    new Node(Node.OBJECT, null, false, Arrays.asList("a", "a"), members), null);
            fail();
        } catch (LipException e) {
            assertEquals("ERR_MODCFG_VALUE", e.code());
        }

        Cancel cancel = new Cancel();
        cancel.cancel();
        try {
            ModConfig.read(source, "config/demo.json", cancel);
            fail();
        } catch (LipException e) {
            assertEquals("ERR_PKG_TASK_CANCELLED", e.code());
        }
        try {
            ModConfig.read(source, "../outside.json", null);
            fail();
        } catch (ConfigException e) {
            assertEquals(ConfigException.PATH, e.code());
        }
    }
}
