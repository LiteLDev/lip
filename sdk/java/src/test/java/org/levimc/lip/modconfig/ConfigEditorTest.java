package org.levimc.lip.modconfig;

import static org.junit.Assert.assertEquals;
import static org.junit.Assert.assertFalse;
import static org.junit.Assert.assertNotNull;
import static org.junit.Assert.assertTrue;

import com.google.gson.JsonNull;
import com.google.gson.JsonObject;
import com.google.gson.JsonPrimitive;

import org.junit.Rule;
import org.junit.Test;
import org.junit.rules.TemporaryFolder;

import java.util.Arrays;
import java.util.Collections;
import java.util.List;

public class ConfigEditorTest {
    @Rule
    public TemporaryFolder tmp = new TemporaryFolder();

    private ConfigEditor open(String rel, String text, String schema) throws Exception {
        ModDirFixture f = new ModDirFixture(tmp.newFolder());
        f.write(rel, text);
        if (schema != null) f.write("config/demo.schema.json", schema);
        ModConfigService service = f.service();
        return new ConfigEditor(service, rel, service.read(rel));
    }

    private static com.google.gson.JsonElement json(Node n) throws ConfigException {
        return n.toJson();
    }

    private static List<String> path(String... tokens) {
        return Arrays.asList(tokens);
    }

    @Test
    public void aValidEditIsTakenAndMakesTheFileDirty() throws Exception {
        ConfigEditor e = open("config/demo.json", "{\"port\": 80, \"name\": \"ab\"}", ModDirFixture.SAMPLE_SCHEMA);
        assertFalse(e.isDirty());
        ConfigEditor.Outcome o = e.set(path("port"), Node.of(JsonValues.number("8080")));
        assertTrue(o.taken());
        assertTrue(e.isDirty());
        assertEquals(8080, json(e.get(path("port"))).getAsInt());
    }

    @Test
    public void anEditThatAddsAnErrorIsRefusedWithItsReason() throws Exception {
        ConfigEditor e = open("config/demo.json", "{\"port\": 80, \"name\": \"ab\"}", ModDirFixture.SAMPLE_SCHEMA);
        ConfigEditor.Outcome o = e.set(path("port"), Node.of(JsonValues.number("70000")));
        assertFalse(o.taken());
        assertEquals(ConfigEditor.Problem.SCHEMA, o.problem());
        assertTrue(o.reason(), o.reason().contains("70000"));
        assertEquals(80, json(e.get(path("port"))).getAsInt());
        assertFalse(e.isDirty());
    }

    @Test
    public void existingErrorsDoNotStopEdits() throws Exception {
        ConfigEditor e = open("config/demo.json", "{\"port\": 0, \"name\": \"a\"}", ModDirFixture.SAMPLE_SCHEMA);
        assertFalse(e.report().at("/port").isEmpty());
        assertTrue(e.set(path("port"), Node.of(JsonValues.number("-5"))).taken());
        assertTrue(e.set(path("name"), Node.of(new JsonPrimitive("b"))).taken());
        // Fixing it clears the error.
        assertTrue(e.set(path("port"), Node.of(JsonValues.number("80"))).taken());
        assertTrue(e.report().at("/port").isEmpty());
    }

    @Test
    public void addingAndRemovingMembersAndElements() throws Exception {
        ConfigEditor e = open("config/demo.json", "{\"port\": 80, \"tags\": [\"a\"]}", ModDirFixture.SAMPLE_SCHEMA);
        assertTrue(e.addElement(path("tags"), Node.of(new JsonPrimitive("b"))).taken());
        assertEquals(2, json(e.get(path("tags"))).getAsJsonArray().size());
        // A number is not a tag: a new error at the array, which is where the change is judged.
        ConfigEditor.Outcome o = e.addElement(path("tags"), Node.of(JsonValues.number("1")));
        assertFalse(o.taken());
        assertTrue(e.remove(path("tags", "0")).taken());
        assertEquals("b", json(e.get(path("tags", "0"))).getAsString());
        // "port" is required.
        o = e.remove(path("port"));
        assertFalse(o.taken());
        assertEquals(ConfigEditor.Problem.SCHEMA, o.problem());
        assertTrue(e.addMember(path(), "extra", Node.of(new JsonPrimitive(true))).taken());
        assertEquals(ConfigEditor.Problem.EXISTS, e.addMember(path(), "extra", Node.of(new JsonPrimitive(false))).problem());
        assertEquals(ConfigEditor.Problem.EMPTY_NAME, e.addMember(path(), "", Node.of(new JsonPrimitive(false))).problem());
        assertTrue(e.remove(path("extra")).taken());
    }

    @Test
    public void tomlTakesNoNull() throws Exception {
        ConfigEditor e = open("config/demo.toml", "a = 1\n", null);
        ConfigEditor.Outcome o = e.set(path("a"), Node.of(JsonNull.INSTANCE));
        assertFalse(o.taken());
        assertEquals(ConfigEditor.Problem.TOML_NULL, o.problem());
        assertTrue(e.isToml());
        assertTrue(e.addMember(path(), "b", Node.of(new JsonPrimitive("x"))).taken());
        assertFalse(e.addMember(path(), "c", Node.of(JsonNull.INSTANCE)).taken());
    }

    @Test
    public void jsonTakesNull() throws Exception {
        ConfigEditor e = open("config/demo.json", "{\"a\": 1}", null);
        assertTrue(e.set(path("a"), Node.of(JsonNull.INSTANCE)).taken());
    }

    @Test
    public void theSchemaMemberIsReadOnly() throws Exception {
        ConfigEditor e = open("config/demo.json", "{\"$schema\": \"demo.schema.json\", \"port\": 80}", ModDirFixture.SAMPLE_SCHEMA);
        assertTrue(e.isReadOnly(path("$schema")));
        assertEquals(ConfigEditor.Problem.READ_ONLY, e.set(path("$schema"), Node.of(new JsonPrimitive("x"))).problem());
        assertEquals(ConfigEditor.Problem.READ_ONLY, e.remove(path("$schema")).problem());
        assertFalse(e.isReadOnly(path("port")));
        // A file whose schema is only next to it has no such member.
        e = open("config/demo.json", "{\"port\": 80}", ModDirFixture.SAMPLE_SCHEMA);
        assertFalse(e.isReadOnly(path("$schema")));
    }

    @Test
    public void theTomlSchemaKeyIsReadOnlyButTheDirectiveIsNoMember() throws Exception {
        ConfigEditor e = open("config/demo.toml", "\"$schema\" = \"x.json\"\na = 1\n", null);
        assertTrue(e.isReadOnly(path("$schema")));
        e = open("config/demo.toml", "#:schema x.json\na = 1\n", null);
        assertFalse(e.isReadOnly(path("$schema")));
    }

    @Test
    public void saveWritesWhatWasEditedAndClearsDirty() throws Exception {
        ModDirFixture f = new ModDirFixture(tmp.newFolder());
        f.write("config/demo.toml", "# c\na = 1 # one\n[t]\nb = [1]\n");
        ModConfigService service = f.service();
        ConfigEditor e = new ConfigEditor(service, "config/demo.toml", service.read("config/demo.toml"));
        assertTrue(e.set(path("a"), Node.of(JsonValues.number("2"))).taken());
        assertTrue(e.addElement(path("t", "b"), Node.of(JsonValues.number("2"))).taken());
        e.save();
        assertFalse(e.isDirty());
        assertEquals("# c\na = 2 # one\n[t]\nb = [1, 2]\n", f.read("config/demo.toml"));
    }

    @Test
    public void theRootCanBeReplacedAndScalarsEdited() throws Exception {
        ConfigEditor e = open("config/demo.json", "5", null);
        assertTrue(e.set(Collections.emptyList(), Node.of(new JsonPrimitive("s"))).taken());
        assertEquals("s", json(e.root()).getAsString());
        e = open("config/demo.json", "[1, [2]]", null);
        assertTrue(e.set(path("1", "0"), Node.of(JsonValues.number("9"))).taken());
        assertEquals(9, json(e.get(path("1", "0"))).getAsInt());
        assertNotNull(ConfigEditor.pointer(path("a/b", "c~d")));
        assertEquals("/a~1b/c~0d", ConfigEditor.pointer(path("a/b", "c~d")));
    }

    @Test
    public void newValuesByType() {
        assertEquals(Node.OBJECT, ConfigEditor.newValue("object", "").type());
        assertEquals(Node.ARRAY, ConfigEditor.newValue("array", "").type());
        assertTrue(ConfigEditor.newValue("boolean", "true").bool());
        assertEquals("1.50", ConfigEditor.newValue("number", "1.50").text());
        assertEquals(null, ConfigEditor.newValue("number", "abc"));
        assertEquals(Node.NULL, ConfigEditor.newValue("null", "").type());
        assertEquals("x", ConfigEditor.newValue("string", "x").text());
        assertEquals("object", ConfigEditor.typeOf(Node.of(new JsonObject())));
        assertEquals("null", ConfigEditor.typeOf(null));
    }

    @Test
    public void aMalformedNodeIsNotTaken() throws Exception {
        ConfigEditor e = open("config/demo.json", "{\"a\": 1}", null);
        assertEquals(ConfigEditor.Problem.FAILED, e.set(path("a"), new Node(Node.NUMBER, "1x", false, null, null)).problem());
        assertEquals(ConfigEditor.Problem.FAILED, e.set(path("a"), new Node("date", null, false, null, null)).problem());
        assertEquals(ConfigEditor.Problem.FAILED, e.set(path("a"), null).problem());
        assertFalse(e.isDirty());
    }
}
