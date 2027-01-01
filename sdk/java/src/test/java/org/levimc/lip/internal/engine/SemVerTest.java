package org.levimc.lip.internal.engine;

import org.levimc.lip.internal.SemVerCore;

import static org.junit.Assert.assertEquals;
import static org.junit.Assert.assertNotNull;
import static org.junit.Assert.assertNull;

import org.junit.Test;

/** Versions and ranges; expectations are Semver.NET 3.0 results. */
public class SemVerTest {
    @Test
    public void parsesStrictVersions() {
        for (String ok : new String[] {"1.2.3", "0.0.0", "1.2.3-rc.1", "1.2.3--", "1.2.3+build.01", "1.2.3-0a",
                "99999999999999999999.0.0"}) {
            assertNotNull(ok, SemVerCore.parse(ok));
        }
        for (String bad : new String[] {"", " 1.2.3", "1.2.3 ", "v1.2.3", "1.2", "1", "01.2.3", "1.02.3", "1.2.3-01",
                "1.2.3-", "1.2.3-a..b", "1.2.3+", "1.2.3.4", "1.2.3-é", "1.2.x"}) {
            assertNull(bad, SemVerCore.parse(bad));
        }
    }

    @Test
    public void comparesByPrecedence() {
        String[] ordered = {"1.0.0-0", "1.0.0-2", "1.0.0-10", "1.0.0-a", "1.0.0-a.1", "1.0.0-b", "1.0.0", "1.0.1",
                "1.1.0", "2.0.0", "18446744073709551616.0.0"};
        for (int i = 0; i + 1 < ordered.length; i++) {
            assertEquals(ordered[i] + " < " + ordered[i + 1], -1, Integer.signum(SemVerCore.compare(ordered[i], ordered[i + 1])));
        }
        assertEquals(0, SemVerCore.compare("1.0.0+a", "1.0.0+b"));
    }

    @Test
    public void parsesRanges() {
        for (String ok : new String[] {"1.2.3", " 1.2.3", "1.2.3  ||  2.0.0", "*", "*.*.*", "1.*", "1.2.*", "*-*",
                "1.2.3-*", "1.2.3-rc.*", "1.*-*", ">=1.0.0 <2.0.0", "> 1.2.3", "^1.2.3", "~1.2.3", "<0.0.0",
                "1.2.3 2.0.0", "1.2.3>=1.0.0", "26.60.*", "1.26.60"}) {
            assertNotNull(ok, SemVerCore.Range.parse(ok));
        }
        for (String bad : new String[] {"", " ", "\t", "1.2.3\t", "1.2.3 ||", "|| 1.2.3", "1.2.3 | 2.0.0", "a", "v1.0.0",
                "1.x", "1.0.0 - 2.0.0", "1.2", "1", "01.0.0", "1.2.3+build", "**", "*.1", "1.*.2", "1.*-rc", "*-0",
                ">=1.*", "^1.*", "~*", "=1.2.3-*", "1.2.3-*.a", "1.2.3-a*", ">=1.0.0, <2.0.0", "=>1.0.0", "~>1.0.0",
                "1.2.3-a_b", "1.2.3  ", "1.2.3 "}) {
            assertNull(bad, SemVerCore.Range.parse(bad));
        }
    }

    @Test
    public void matchesLikeSemverNet() {
        Object[][] cases = {
                {"1.2.3", "1.2.3", true}, {"1.2.3", "1.2.4", false},
                {"^1.2.3", "1.9.0", true}, {"^1.2.3", "2.0.0", false}, {"^1.2.3", "2.0.0-0", false},
                {"^0.1.2", "0.1.9", true}, {"^0.1.2", "0.2.0", false}, {"^0.0.2", "0.0.3", false},
                {"~1.2.3", "1.2.9", true}, {"~1.2.3", "1.3.0", false},
                {"1.*", "1.9.9", true}, {"1.*", "2.0.0", false}, {"1.*", "1.5.0-rc", false},
                {"1.2.*", "1.2.0", true}, {"26.60.*", "26.60.5", true}, {"*", "5.0.0", true}, {"*", "5.0.0-rc", false},
                {"*-*", "5.0.0-rc", true}, {"1.*-*", "1.5.0-rc", true}, {"1.*-*", "2.0.0-rc", false},
                {"1.2.3-*", "1.2.3-alpha", true}, {"1.2.3-*", "1.2.3", true}, {"1.2.3-*", "1.2.4-0", false},
                {"1.2.3-rc.*", "1.2.3-rc.7", true}, {"1.2.3-rc.*", "1.2.3-rc", false}, {"1.2.3-rc.*", "1.2.3-rd", false},
                {">=1.2.3-rc", "1.2.3-rc.1", true}, {">=1.2.3-rc", "1.3.0-rc", false}, {">=1.2.3-rc", "1.3.0", true},
                {"<1.2.3", "1.2.3-rc", false}, {"<1.2.3-0", "1.2.2", true}, {"~1.2.3-rc", "1.2.3-rc.2", true},
                {"^1.0.0 ^2.0.0", "1.5.0", false}, {"1.0.0 || 2.0.0", "2.0.0", true},
                {">1.0.0-99999999999999999999", "1.0.0-100000000000000000000", true},
                {"<18446744073709551616.0.0", "18446744073709551615.99.99", true},
        };
        for (Object[] c : cases) {
            assertEquals(c[0] + " ~ " + c[1], c[2], SemVerCore.Range.parse((String) c[0]).matches((String) c[1]));
        }
    }

    /** The text a range is written back as: Semver.NET's SemVerCoresionRange.ToString() (sorted, merged, canonical). */
    @Test
    public void writesRangesLikeSemverNet() {
        String[][] cases = {
                {"*", "*"}, {"*.*.*", "*"}, {"*-*", "*-*"}, {"1.2.3", "1.2.3"}, {"=1.2.3", "1.2.3"}, {"1.2.3-*", "1.2.3-*"},
                {"1.2.*", "1.2.*"}, {"1.2.* *-*", "*-* 1.2.*"}, {"1.2.*-*", "1.2.*-*"}, {"1.*.*", "1.*"}, {"1.*-*", "1.*-*"},
                {"1.2.3-rc.*", "1.2.3-rc.*"}, {"~2.5.3", "~2.5.3"}, {"~0.5.3-rc", "~0.5.3-rc"}, {"^6.2.3", "^6.2.3"},
                {"^0.0.7", "^0.0.7"}, {"^0.2.3", "~0.2.3"}, {"^0.22.3", "~0.22.3"}, {"^2.0.0", "2.*"}, {"~1.2.0", "1.2.*"},
                {"<6.0.0 >=1.0.0", ">=1.0.0 <6.0.0"}, {">1.0.0 <=3.2.6 || >=1.0.0 <6.0.0", ">=1.0.0 <6.0.0"},
                {" >= 5.6.7 ||  < 1.2.3", "<1.2.3 || >=5.6.7"}, {">=1.2.0 <1.3.0-0", "1.2.*"}, {"1.2.3 4.5.6", ""},
                {"1.0.0 || 1.0.0", "1.0.0"}, {">=1.2.3-0 <1.2.4-0", "1.2.3-*"}, {"<0.0.0", ""},
        };
        for (String[] c : cases) {
            String text = SemVerCore.Range.parse(c[0]).toString();
            assertEquals(c[0], c[1], text);
            if (!text.isEmpty()) assertEquals(c[0] + " written back", text, SemVerCore.Range.parse(text).toString());
        }
    }

    /** Ranges in the syntax of npm (the dependencies of a platform of a tooth.json of format 2), as Semver.NET reads them. */
    @Test
    public void parsesNpmRangesLikeSemverNet() {
        String[][] cases = {
                {"", "*"}, {"||", "*"}, {"1.2.3 ||", "*"}, {"1.2.3  ||  2.0.0", "1.2.3 || 2.0.0"}, {"1.2.3\u00a0", "1.2.3"},
                {"~>1.0.0", "1.0.*"}, {"v1.0.0", "1.0.0"}, {"1.x", "1.*"}, {"1.X", "1.*"}, {"1", "1.*"}, {"1.2", "1.2.*"},
                {"~1.2", "1.2.*"}, {"1.0.0 - 2.0.0", ">=1.0.0 <=2.0.0"}, {"1.2.3 - 2.3", ">=1.2.3 <2.4.0-0"},
                {"1.2.3+build", "1.2.3"}, {">=1.*", ">=1.0.0"}, {"^1.*", "1.*"}, {"~*", "*"}, {">*", ""}, {"x", "*"},
                {"^0.1.2", "~0.1.2"}, {"~0.0.0", "0.0.*"}, {"> 1.2.3", ">1.2.3"}, {"1.0.0 *", "1.0.0"},
                {"^1.0.0 ^2.0.0", ""}, {">1.2.*", ">=1.3.0"}, {"<1.2.*", "<1.2.0-0"}, {"<=1.2.*", "<1.3.0-0"},
                {">=1.0.0 <2.0.0 || 3.x", ">=1.0.0 <2.0.0 || 3.*"}, {"^99999999999999999999.0.0", "99999999999999999999.*"},
        };
        for (String[] c : cases) {
            SemVerCore.Range r = SemVerCore.Range.parseNpm(c[0]);
            assertNotNull(c[0], r);
            assertEquals(c[0], c[1], r.toString());
        }
        for (String bad : new String[] {"1.x.x-rc", "1.x-rc", "1-rc", "1.2.3-*", "1.x.3", "x.2.3", ">*1.2.3", ">1.*2.3",
                "1.0.0 - 2.a.*", ">1.0.0 - 2.0.0", " - 2.0.0", "1.0.0 - ", "~<1.2.3", "~=1.2.3", "==1.2.3",
                "=1.2.3|4.5.6", "@&%1.2.3", "\u22651.2.3", "V1.0.0", "01.0.0", "1.2.3.4"}) {
            assertNull(bad, SemVerCore.Range.parseNpm(bad));
        }
    }
}
