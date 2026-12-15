package org.levimc.lip;

import static org.junit.Assert.assertNotNull;
import static org.junit.Assert.assertTrue;
import static org.junit.Assert.fail;

import org.junit.Test;

import java.io.ByteArrayOutputStream;
import java.io.InputStream;
import java.lang.reflect.Modifier;
import java.nio.charset.StandardCharsets;
import java.util.regex.Matcher;
import java.util.regex.Pattern;

/**
 * The consumer rules (META-INF/proguard/lip-sdk.pro) name classes that exist, so that renaming a class that Gson maps
 * breaks the build rather than an app that shrinks the SDK.
 */
public class ProguardRulesTest {
    private static final Pattern KEEP = Pattern.compile("^-keep class (\\S+)", Pattern.MULTILINE);

    @Test
    public void namesExistingClasses() throws Exception {
        String rules;
        try (InputStream in = getClass().getClassLoader().getResourceAsStream("META-INF/proguard/lip-sdk.pro")) {
            assertNotNull("lip-sdk.pro is not a resource", in);
            ByteArrayOutputStream out = new ByteArrayOutputStream();
            byte[] buf = new byte[4096];
            int n;
            while ((n = in.read(buf)) > 0) out.write(buf, 0, n);
            rules = new String(out.toByteArray(), StandardCharsets.UTF_8);
        }
        Matcher m = KEEP.matcher(rules);
        int count = 0;
        while (m.find()) {
            String name = m.group(1);
            count++;
            if (name.endsWith("$*")) {
                // Every nested class of an existing class.
                Class<?> outer = Class.forName(name.substring(0, name.length() - 2));
                assertTrue(name, outer.getDeclaredClasses().length > 0);
                for (Class<?> c : outer.getDeclaredClasses()) {
                    assertTrue(c.getName() + " is not static", Modifier.isStatic(c.getModifiers()));
                }
                continue;
            }
            try {
                Class<?> c = Class.forName(name);
                c.getDeclaredConstructor();
            } catch (ClassNotFoundException | NoSuchMethodException e) {
                fail(name + ": " + e);
            }
        }
        assertTrue(count > 0);
    }
}
