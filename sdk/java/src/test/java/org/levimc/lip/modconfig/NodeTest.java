package org.levimc.lip.modconfig;

import static org.junit.Assert.assertEquals;
import static org.junit.Assert.fail;

import java.util.Arrays;
import java.util.Collections;

import org.junit.Test;

public class NodeTest {
    @Test
    public void aValueKeepsTheOrderOfItsMembersAndTheTextOfItsNumbers() throws Exception {
        Node n = Node.of(ConfigParser.parse("json", "{\"z\": 1.50, \"a\": [true, null, \"s\"], \"m\": {}}"));
        assertEquals(Node.OBJECT, n.type());
        assertEquals(Arrays.asList("z", "a", "m"), n.keys());
        assertEquals(new Node(Node.NUMBER, "1.50", false, null, null), n.children().get(0));
        Node a = n.children().get(1);
        assertEquals(Node.ARRAY, a.type());
        assertEquals(Collections.<String>emptyList(), a.keys());
        assertEquals(true, a.children().get(0).bool());
        assertEquals(Node.NULL, a.children().get(1).type());
        assertEquals("s", a.children().get(2).text());
        assertEquals(n, Node.of(n.toJson()));
        assertEquals("{\"z\":1.50,\"a\":[true,null,\"s\"],\"m\":{}}", n.toString().replaceAll("\\s", ""));
    }

    @Test
    public void aMalformedNodeHasNoValue() {
        Node[] bad = {
                new Node(null, null, false, null, null),
                new Node("date", null, false, null, null),
                new Node(Node.NUMBER, "01", false, null, null),
                new Node(Node.OBJECT, null, false, Arrays.asList("a"), null),
                new Node(Node.ARRAY, null, false, null, Arrays.asList((Node) null)),
        };
        for (Node n : bad) {
            try {
                Node.value(n);
                fail(String.valueOf(n));
            } catch (ConfigException e) {
                assertEquals(ConfigException.VALUE, e.code());
            }
        }
    }
}
