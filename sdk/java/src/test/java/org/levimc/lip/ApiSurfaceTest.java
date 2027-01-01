package org.levimc.lip;

import static org.junit.Assert.assertEquals;
import static org.junit.Assert.assertFalse;
import static org.junit.Assert.assertTrue;

import org.junit.Test;

import java.io.File;
import java.io.IOException;
import java.lang.reflect.Constructor;
import java.lang.reflect.Field;
import java.lang.reflect.Method;
import java.lang.reflect.Modifier;
import java.net.URL;
import java.nio.charset.StandardCharsets;
import java.nio.file.Files;
import java.nio.file.Path;
import java.util.ArrayList;
import java.util.Arrays;
import java.util.Collections;
import java.util.HashSet;
import java.util.List;
import java.util.Set;
import java.util.TreeSet;
import java.util.regex.Matcher;
import java.util.regex.Pattern;

/**
 * Verifies that the public Java API surface of {@code org.levimc.lip} (excluding {@code org.levimc.lip.internal.*})
 * matches {@code protocol/sdk/java/org/levimc/lip/} verbatim: zero undeclared public types, zero missing types,
 * and exact public constructors, fields, and methods on every public type.
 */
public class ApiSurfaceTest {
    private static final String ROOT_PKG = "org.levimc.lip";
    private static final String INTERNAL_PREFIX = "org.levimc.lip.internal.";
    private static final Set<String> OBJECT_METHODS = new HashSet<>(Arrays.asList("equals", "hashCode", "toString"));
    private static final Set<String> ENUM_SYNTHETIC_METHODS = new HashSet<>(Arrays.asList("values", "valueOf"));

    private static Path protJavaRoot() {
        String conformance = System.getProperty("lip.conformance");
        Path start = conformance != null && !conformance.isEmpty()
                ? new File(conformance).toPath().toAbsolutePath().normalize()
                : new File("../..").toPath().toAbsolutePath().normalize();
        for (Path dir = start; dir != null; dir = dir.getParent()) {
            Path candidate = dir.resolve("protocol/sdk/java");
            if (Files.isDirectory(candidate)) {
                return candidate;
            }
        }
        return start.resolve("protocol/sdk/java");
    }

    private static Path mainClassesRoot() throws Exception {
        URL loc = LipException.class.getProtectionDomain().getCodeSource().getLocation();
        return new File(loc.toURI()).toPath();
    }

    private static Set<String> discoverNormativeTopLevelTypes(Path protRoot) throws IOException {
        Set<String> types = new TreeSet<>();
        Path base = protRoot.resolve("org/levimc/lip");
        Files.walk(base).filter(p -> p.toString().endsWith(".java")).forEach(p -> {
            String fileName = p.getFileName().toString();
            if (fileName.equals("package-info.java")) return;
            String rel = protRoot.relativize(p).toString().replace(File.separatorChar, '/');
            types.add(rel.substring(0, rel.length() - ".java".length()).replace('/', '.'));
        });
        return types;
    }

    private static Set<String> discoverActualPublicTypes(Path classesRoot) throws Exception {
        Set<String> types = new TreeSet<>();
        Path base = classesRoot.resolve("org/levimc/lip");
        Files.walk(base).filter(p -> p.toString().endsWith(".class")).forEach(p -> {
            String rel = classesRoot.relativize(p).toString().replace(File.separatorChar, '/');
            String binaryName = rel.substring(0, rel.length() - ".class".length()).replace('/', '.');
            if (binaryName.startsWith(INTERNAL_PREFIX) || binaryName.equals("org.levimc.lip.internal")) return;
            if (binaryName.endsWith(".package-info")) return;
            try {
                Class<?> cls = Class.forName(binaryName, false, ApiSurfaceTest.class.getClassLoader());
                if (Modifier.isPublic(cls.getModifiers()) && !cls.isAnonymousClass() && !cls.isLocalClass()) {
                    // Check enclosing classes are also public
                    Class<?> enc = cls.getEnclosingClass();
                    boolean allEnclosingPublic = true;
                    while (enc != null) {
                        if (!Modifier.isPublic(enc.getModifiers())) {
                            allEnclosingPublic = false;
                            break;
                        }
                        enc = enc.getEnclosingClass();
                    }
                    if (allEnclosingPublic) types.add(binaryName);
                }
            } catch (ClassNotFoundException e) {
                throw new RuntimeException(e);
            }
        });
        return types;
    }

    // REQ-SDK-002: org.levimc.lip is the only package outside org.levimc.lip.internal.
    @Test
    public void everyOtherPackageIsInternal() throws Exception {
        Path classes = mainClassesRoot();
        Set<String> packages = new TreeSet<>();
        Files.walk(classes).filter(p -> p.toString().endsWith(".class")).forEach(p ->
                packages.add(classes.relativize(p.getParent()).toString().replace(File.separatorChar, '.')));
        packages.removeIf(p -> (p + ".").startsWith(INTERNAL_PREFIX));
        assertEquals(Collections.singleton(ROOT_PKG), packages);
    }

    @Test
    public void publicTypesMatchProtExactly() throws Exception {
        Path protRoot = protJavaRoot();
        assertTrue("protocol/sdk/java must exist: " + protRoot, Files.isDirectory(protRoot));

        Set<String> expectedTopLevel = discoverNormativeTopLevelTypes(protRoot);
        assertFalse("protocol/sdk/java must declare public types", expectedTopLevel.isEmpty());

        // Also collect public nested types declared in prot stubs (e.g. Cancel$Handle).
        Set<String> expectedAll = new TreeSet<>(expectedTopLevel);
        Pattern nestedType = Pattern.compile("\\bpublic\\s+(?:static\\s+)?(?:final\\s+)?(?:class|interface|enum)\\s+(\\w+)");
        for (String top : expectedTopLevel) {
            Path stub = protRoot.resolve(top.replace('.', '/') + ".java");
            String src = stripComments(new String(Files.readAllBytes(stub), StandardCharsets.UTF_8));
            String simple = top.substring(top.lastIndexOf('.') + 1);
            Matcher m = nestedType.matcher(src);
            while (m.find()) {
                String name = m.group(1);
                if (!name.equals(simple)) {
                    expectedAll.add(top + "$" + name);
                }
            }
        }

        Set<String> actualAll = discoverActualPublicTypes(mainClassesRoot());

        Set<String> undeclared = new TreeSet<>(actualAll);
        undeclared.removeAll(expectedAll);

        Set<String> missing = new TreeSet<>(expectedAll);
        missing.removeAll(actualAll);

        // REQ-SDK-002: public types must match the Java stubs in both directions.
        assertEquals("Undeclared public types found outside org.levimc.lip.internal.*", Collections.emptySet(), undeclared);
        assertEquals("Missing normative public types from protocol/sdk/java", Collections.emptySet(), missing);
    }

    @Test
    public void publicMembersMatchProtSignatures() throws Exception {
        Path protRoot = protJavaRoot();
        Set<String> expectedTopLevel = discoverNormativeTopLevelTypes(protRoot);
        List<String> diffs = new ArrayList<>();

        for (String className : expectedTopLevel) {
            Path stubPath = protRoot.resolve(className.replace('.', '/') + ".java");
            String src = stripComments(new String(Files.readAllBytes(stubPath), StandardCharsets.UTF_8));
            Class<?> cls = Class.forName(className, false, ApiSurfaceTest.class.getClassLoader());
            String simple = cls.getSimpleName();

            if (cls.isEnum()) {
                Set<String> expectedConstants = parseEnumConstants(src);
                Set<String> actualConstants = new TreeSet<>();
                for (Object c : cls.getEnumConstants()) actualConstants.add(((Enum<?>) c).name());
                if (!expectedConstants.equals(actualConstants)) {
                    diffs.add(className + " enum constants mismatch: expected " + expectedConstants + ", actual " + actualConstants);
                }
                for (Method m : cls.getDeclaredMethods()) {
                    if (Modifier.isPublic(m.getModifiers()) && !m.isSynthetic() && !m.isBridge()
                            && !OBJECT_METHODS.contains(m.getName()) && !ENUM_SYNTHETIC_METHODS.contains(m.getName())) {
                        diffs.add(className + " has undeclared public method: " + m.getName());
                    }
                }
                continue;
            }

            // Strip nested type bodies before parsing outer class members
            String outerBody = extractOuterBody(src, simple);

            // Check public constructors
            Set<String> expectedCtors = parseConstructors(outerBody, simple);
            Set<String> actualCtors = new TreeSet<>();
            for (Constructor<?> c : cls.getDeclaredConstructors()) {
                if (Modifier.isPublic(c.getModifiers())) {
                    actualCtors.add(formatParams(c.getParameterTypes()));
                }
            }
            if (!expectedCtors.equals(actualCtors)) {
                diffs.add(className + " public constructors mismatch: expected " + expectedCtors + ", actual " + actualCtors);
            }

            // Check public fields
            Set<String> expectedFields = parseFields(outerBody, cls.isInterface());
            Set<String> actualFields = new TreeSet<>();
            for (Field f : cls.getDeclaredFields()) {
                if (Modifier.isPublic(f.getModifiers()) && !f.isSynthetic()) {
                    actualFields.add(f.getType().getSimpleName() + " " + f.getName());
                }
            }
            if (!expectedFields.equals(actualFields)) {
                diffs.add(className + " public fields mismatch: expected " + expectedFields + ", actual " + actualFields);
            }

            // Check public methods
            Set<String> expectedMethods = parseMethods(outerBody, simple, cls.isInterface());
            Set<String> actualMethods = new TreeSet<>();
            for (Method m : cls.getDeclaredMethods()) {
                if (Modifier.isPublic(m.getModifiers()) && !m.isSynthetic() && !m.isBridge()
                        && !OBJECT_METHODS.contains(m.getName())) {
                    actualMethods.add(formatMethod(Modifier.isStatic(m.getModifiers()),
                            m.getReturnType().getSimpleName(), m.getName(), m.getParameterTypes()));
                }
            }
            if (!expectedMethods.equals(actualMethods)) {
                Set<String> extra = new TreeSet<>(actualMethods);
                extra.removeAll(expectedMethods);
                Set<String> miss = new TreeSet<>(expectedMethods);
                miss.removeAll(actualMethods);
                if (!extra.isEmpty()) diffs.add(className + " undeclared public methods: " + extra);
                if (!miss.isEmpty()) diffs.add(className + " missing public methods: " + miss);
            }
        }

        // REQ-SDK-002: constructors, fields, methods and enum constants.
        assertEquals("Public API member mismatches against protocol/sdk/java", Collections.emptyList(), diffs);
    }

    private static String stripComments(String src) {
        src = src.replaceAll("/\\*[\\s\\S]*?\\*/", "");
        src = src.replaceAll("//[^\\n]*", "");
        return src;
    }

    private static String extractOuterBody(String src, String simple) {
        int brace = src.indexOf('{');
        int lastBrace = src.lastIndexOf('}');
        if (brace < 0 || lastBrace <= brace) return "";
        String body = src.substring(brace + 1, lastBrace);
        // Remove nested type blocks like `public interface Handle ... { ... }`
        StringBuilder out = new StringBuilder();
        int i = 0;
        while (i < body.length()) {
            Matcher m = Pattern.compile("\\bpublic\\s+(?:static\\s+)?(?:final\\s+)?(?:class|interface|enum)\\b")
                    .matcher(body);
            if (!m.find(i)) {
                out.append(body.substring(i));
                break;
            }
            out.append(body, i, m.start());
            int b = body.indexOf('{', m.end());
            int depth = 1;
            int j = b + 1;
            while (j < body.length() && depth > 0) {
                char c = body.charAt(j++);
                if (c == '{') depth++;
                else if (c == '}') depth--;
            }
            i = j;
        }
        return out.toString();
    }

    private static Set<String> parseEnumConstants(String src) {
        int brace = src.indexOf('{');
        int end = src.indexOf(';', brace);
        if (end < 0) end = src.lastIndexOf('}');
        String inside = src.substring(brace + 1, end);
        Set<String> out = new TreeSet<>();
        for (String part : inside.split(",")) {
            String t = part.trim();
            if (!t.isEmpty()) out.add(t);
        }
        return out;
    }

    private static Set<String> parseConstructors(String body, String simple) {
        Set<String> out = new TreeSet<>();
        Pattern p = Pattern.compile("public\\s+" + Pattern.quote(simple) + "\\s*\\(([^)]*)\\)");
        Matcher m = p.matcher(body);
        while (m.find()) {
            out.add(normalizeParamList(m.group(1)));
        }
        return out;
    }

    private static Set<String> parseFields(String body, boolean isInterface) {
        Set<String> out = new TreeSet<>();
        // Constants in classes: public static final Type NAME = ...;
        // Constants in interfaces: Type NAME = ...;
        Pattern p = isInterface
                ? Pattern.compile("(?m)^\\s*(?:public\\s+)?(?:static\\s+)?(?:final\\s+)?([A-Za-z0-9_<>, ?\\[\\]]+?)\\s+([A-Z][A-Z0-9_]*)\\s*=")
                : Pattern.compile("public\\s+(?:static\\s+)?(?:final\\s+)?([A-Za-z0-9_<>, ?\\[\\]]+?)\\s+(\\w+)\\s*=");
        Matcher m = p.matcher(body);
        while (m.find()) {
            out.add(rawSimpleType(m.group(1)) + " " + m.group(2));
        }
        return out;
    }

    private static Set<String> parseMethods(String body, String simple, boolean isInterface) {
        Set<String> out = new TreeSet<>();
        // Normalize whitespace to single spaces for multiline declarations
        String clean = body.replaceAll("@Override", "");
        Pattern p = isInterface
                ? Pattern.compile("(?m)^\\s*(?:public\\s+)?(static\\s+)?([A-Za-z0-9_<>, ?\\[\\]]+?)\\s+(\\w+)\\s*\\(([^)]*)\\)\\s*(?:throws[^;{]*)?[;{]")
                : Pattern.compile("public\\s+(static\\s+)?(?:final\\s+)?([A-Za-z0-9_<>, ?\\[\\]]+?)\\s+(\\w+)\\s*\\(([^)]*)\\)\\s*(?:throws[^;{]*)?[;{]");
        Matcher m = p.matcher(clean);
        while (m.find()) {
            String name = m.group(3);
            if (name.equals(simple)) continue;
            boolean isStatic = m.group(1) != null;
            String ret = rawSimpleType(m.group(2));
            String params = normalizeParamList(m.group(4));
            out.add((isStatic ? "static " : "") + ret + " " + name + "(" + params + ")");
        }
        return out;
    }

    private static String normalizeParamList(String raw) {
        String trimmed = raw.trim();
        if (trimmed.isEmpty()) return "";
        List<String> types = new ArrayList<>();
        int depth = 0;
        int start = 0;
        for (int i = 0; i <= trimmed.length(); i++) {
            char c = i < trimmed.length() ? trimmed.charAt(i) : ',';
            if (c == '<') depth++;
            else if (c == '>') depth--;
            else if (c == ',' && depth == 0) {
                String param = trimmed.substring(start, i).trim();
                if (!param.isEmpty()) {
                    // Split off parameter name (last token)
                    int lastSpace = param.lastIndexOf(' ');
                    String typePart = lastSpace < 0 ? param : param.substring(0, lastSpace).trim();
                    types.add(rawSimpleType(typePart));
                }
                start = i + 1;
            }
        }
        return String.join(", ", types);
    }

    private static String rawSimpleType(String type) {
        String t = type.trim();
        int lt = t.indexOf('<');
        if (lt >= 0) t = t.substring(0, lt).trim();
        int dot = t.lastIndexOf('.');
        if (dot >= 0) t = t.substring(dot + 1);
        return t;
    }

    private static String formatParams(Class<?>[] params) {
        List<String> names = new ArrayList<>(params.length);
        for (Class<?> p : params) names.add(p.getSimpleName());
        return String.join(", ", names);
    }

    private static String formatMethod(boolean isStatic, String ret, String name, Class<?>[] params) {
        return (isStatic ? "static " : "") + ret + " " + name + "(" + formatParams(params) + ")";
    }
}
