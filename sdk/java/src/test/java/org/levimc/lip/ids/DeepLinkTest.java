package org.levimc.lip.ids;

import static org.junit.Assert.assertEquals;
import static org.junit.Assert.assertFalse;
import static org.junit.Assert.assertThrows;
import static org.junit.Assert.assertTrue;
import static org.junit.Assert.fail;

import org.junit.Test;
import org.levimc.lip.ErrorCodes;
import org.levimc.lip.LipException;

/** lip-uri(7), "Reading a link". */
public class DeepLinkTest {
    private static DeepLink ok(String link) throws Exception {
        return Ids.parseLink(link);
    }

    private static void invalid(String link) {
        try {
            Ids.parseLink(link);
            fail("valid: " + link);
        } catch (LipException expected) {
            assertEquals(ErrorCodes.ERR_PKG_INVALID_ARGUMENT, expected.code());
        }
    }

    @Test
    public void readsALink() throws Exception {
        DeepLink l = ok("levimc://install/github.com/IceBlcokMC/PLand?version=0.26.1&variant=headless&side=server");
        assertEquals("install", l.action());
        assertEquals("github.com/IceBlcokMC/PLand", l.modulePath());
        assertEquals("0.26.1", l.version());
        assertEquals("headless", l.variant());
        assertEquals("server", l.side());
        assertEquals("github.com/IceBlcokMC/PLand#headless@0.26.1", l.packageArgument());
        // REQ-URI-001: formatting reorders a noncanonical query.
        assertEquals("written in its canonical form: variant, version, side",
                "levimc://install/github.com/IceBlcokMC/PLand?variant=headless&version=0.26.1&side=server", Ids.formatLink(l));

        l = ok("LEVIMC://Install/github.com/a/b/");
        assertEquals("github.com/a/b", l.modulePath());
        assertEquals("", l.version());
        assertEquals("", l.variant());
        assertEquals("", l.side());
        assertEquals("github.com/a/b", l.packageArgument());

        l = ok("levimc://install/github.com/a/b?version=&variant=&&x=1&x=2&side=client#frag?side=server");
        assertEquals("", l.version());
        assertEquals("client", l.side());
        assertEquals("github.com/a/b", ok("levimc://install/github.com/%61/b").modulePath());
        assertEquals("1.0.0-rc.1+b", ok("levimc://install/github.com/a/b?version=1.0.0-rc.1%2Bb").version());
        assertEquals("1.0.0+b", ok("levimc://install/github.com/a/b?version=1.0.0+b").version());
        assertEquals("client", ok("levimc://install/github.com/a/b?variant=client").variant());
        assertEquals("", ok("levimc://install/github.com/a/b#variant=x").variant());
        assertTrue(Ids.isLink("LeviMC://x"));
        assertFalse(Ids.isLink("lip://install/github.com/a/b"));
    }

    @Test
    public void rejectsInvalidLinks() {
        invalid("lip://install/github.com/a/b");
        invalid("levilauncher://install/github.com/a/b");
        invalid("levimc://open/github.com/a/b");
        invalid("levimc://install");
        invalid("levimc://install/");
        invalid("levimc://install?version=1.0.0");
        invalid("levimc://install/LeviLamina");
        invalid("levimc://install/GitHub.com/a/b");
        invalid("levimc://install/https://github.com/a/b");
        invalid("levimc://install/github.com/a/b?version=v1.0.0");
        invalid("levimc://install/github.com/a/b?version=branch:main");
        invalid("levimc://install/github.com/a/b?version=tag:v1");
        invalid("levimc://install/github.com/a/b?version=rev:0123456789012345678901234567890123456789");
        invalid("levimc://install/github.com/a/b?version=1.0.0&version=1.0.0");
        invalid("levimc://install/github.com/a/b?variant=a&variant=a");
        invalid("levimc://install/github.com/a/b?side=client&side=client");
        invalid("levimc://install/github.com/a/b?side=");
        invalid("levimc://install/github.com/a/b?side");
        invalid("levimc://install/github.com/a/b?side=Client");
        invalid("levimc://install/github.com/a/b?variant=Bad");
        invalid("levimc://install/github.com/a/b c");
        invalid("levimc://install/github.com/a/b%2");
        invalid("levimc://install/github.com/a/b%zz");
        invalid("levimc://install/github.com/a/%ff");
    }

    @Test
    public void linkLengthLimitIsInclusive() throws Exception {
        // REQ-URI-001, INV-URI-001: the longest valid canonical link still round-trips.
        String prefix = "levimc://install/github.com/a/";
        String link = prefix + "b".repeat(2048 - prefix.length());
        assertEquals(link, Ids.formatLink(ok(link)));
        invalid(link + "b");
        String query = "levimc://install/github.com/a/b?x=";
        invalid(query + "y".repeat(2049 - query.length()));
    }

    @Test
    public void formattingRejectsInvalidOrLossyLinks() {
        // REQ-URI-001, REQ-SDK-001: check the length after percent encoding as well.
        String path = "example.com/" + "x".repeat(2048 - "levimc://install/example.com/".length());
        for (DeepLink input : new DeepLink[] {
                new DeepLink("install", path + "x", "", "", ""),
                new DeepLink("install", path.substring(0, path.length() - 12), "", "a/b", ""),
                new DeepLink("install", " example.com/a", "", "", ""),
                new DeepLink("install", "example.com/a ", "", "", ""),
                new DeepLink("install", "example.com/a/", "", "", "")
        }) {
            LipException error = assertThrows(LipException.class, () -> Ids.formatLink(input));
            assertEquals(ErrorCodes.ERR_PKG_INVALID_ARGUMENT, error.code());
        }
    }
}
