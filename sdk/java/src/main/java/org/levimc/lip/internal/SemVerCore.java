package org.levimc.lip.internal;

import java.math.BigInteger;
import java.util.ArrayList;
import java.util.Arrays;
import java.util.Collections;
import java.util.List;

/**
 * A SemVerCore 2.0.0 version without a leading {@code v} (package 1), and {@link Range}: the ranges that
 * Semver.NET 3.0 {@code SemVerCoresionRange.Parse} (and, for tooth.json, {@code ParseNpm}) accepts with its
 * default options, with its matching and the text it writes them back as. Numbers have no size limit.
 */
public final class SemVerCore implements Comparable<SemVerCore> {
    public final BigInteger major, minor, patch;
    /** Prerelease identifiers; empty for a release. */
    public final List<String> prerelease;
    /** Build metadata identifiers; empty when absent. */
    public final List<String> build;
    private final String text;

    private SemVerCore(BigInteger major, BigInteger minor, BigInteger patch, List<String> prerelease, List<String> build, String text) {
        this.major = major;
        this.minor = minor;
        this.patch = patch;
        this.prerelease = Collections.unmodifiableList(prerelease);
        this.build = Collections.unmodifiableList(build);
        this.text = text != null ? text : major + "." + minor + "." + patch
                + (prerelease.isEmpty() ? "" : "-" + String.join(".", prerelease));
    }

    /** Parses a version strictly (build metadata allowed), or returns null when {@code s} is not one. */
    public static SemVerCore parse(String s) {
        if (s == null || s.length() > 1024) return null;
        int plus = s.indexOf('+');
        List<String> build = Collections.emptyList();
        if (plus >= 0) {
            String[] parts = s.substring(plus + 1).split("\\.", -1);
            List<String> b = new ArrayList<>(parts.length);
            for (String id : parts) {
                if (id.isEmpty() || !alnumDash(id)) return null;
                b.add(id);
            }
            build = b;
        }
        String core = plus >= 0 ? s.substring(0, plus) : s;
        int dash = core.indexOf('-');
        List<String> pre = Collections.emptyList();
        if (dash >= 0) {
            pre = prerelease(core.substring(dash + 1), false);
            if (pre == null) return null;
            core = core.substring(0, dash);
        }
        String[] n = core.split("\\.", -1);
        if (n.length != 3) return null;
        BigInteger[] v = new BigInteger[3];
        for (int i = 0; i < 3; i++) {
            if (!numeric(n[i])) return null;
            v[i] = new BigInteger(n[i]);
        }
        return new SemVerCore(v[0], v[1], v[2], pre, build, s);
    }

    /** Compares two version strings by precedence; an unparsable one sorts first. */
    public static int compare(String a, String b) {
        SemVerCore x = parse(a), y = parse(b);
        if (x == null || y == null) return x == null ? (y == null ? 0 : -1) : 1;
        return x.compareTo(y);
    }

    public boolean isPrerelease() {
        return !prerelease.isEmpty();
    }

    /** SemVerCore precedence (build metadata ignored). */
    @Override
    public int compareTo(SemVerCore o) {
        int c = major.compareTo(o.major);
        if (c == 0) c = minor.compareTo(o.minor);
        if (c == 0) c = patch.compareTo(o.patch);
        if (c != 0) return c;
        if (prerelease.isEmpty() || o.prerelease.isEmpty()) {
            return Boolean.compare(prerelease.isEmpty(), o.prerelease.isEmpty());
        }
        for (int i = 0; i < Math.min(prerelease.size(), o.prerelease.size()); i++) {
            String a = prerelease.get(i), b = o.prerelease.get(i);
            boolean na = digits(a), nb = digits(b);
            c = na && nb ? new BigInteger(a).compareTo(new BigInteger(b)) : na != nb ? (na ? -1 : 1) : a.compareTo(b);
            if (c != 0) return c;
        }
        return Integer.compare(prerelease.size(), o.prerelease.size());
    }

    private boolean sameCore(SemVerCore o) {
        return major.equals(o.major) && minor.equals(o.minor) && patch.equals(o.patch);
    }

    @Override
    public boolean equals(Object o) {
        return o instanceof SemVerCore && text.equals(((SemVerCore) o).text);
    }

    @Override
    public int hashCode() {
        return text.hashCode();
    }

    /** The version as written. */
    @Override
    public String toString() {
        return text;
    }

    private static boolean digits(String s) {
        if (s.isEmpty()) return false;
        for (int i = 0; i < s.length(); i++) if (s.charAt(i) < '0' || s.charAt(i) > '9') return false;
        return true;
    }

    /** Digits without a leading zero. */
    private static boolean numeric(String s) {
        return digits(s) && (s.length() == 1 || s.charAt(0) != '0');
    }

    private static boolean alnumDash(String s) {
        for (int i = 0; i < s.length(); i++) {
            char c = s.charAt(i);
            if (!(c >= '0' && c <= '9' || c >= 'a' && c <= 'z' || c >= 'A' && c <= 'Z' || c == '-')) return false;
        }
        return true;
    }

    /** Prerelease identifiers, or null; with {@code wildcard}, a last identifier may be "*". */
    private static List<String> prerelease(String s, boolean wildcard) {
        List<String> ids = new ArrayList<>(Arrays.asList(s.split("\\.", -1)));
        for (int i = 0; i < ids.size(); i++) {
            String id = ids.get(i);
            boolean ok = id.equals("*") ? wildcard && i == ids.size() - 1
                    : !id.isEmpty() && alnumDash(id) && (!digits(id) || numeric(id));
            if (!ok) return null;
        }
        return ids;
    }

    private static SemVerCore of(BigInteger major, BigInteger minor, BigInteger patch, List<String> pre) {
        return new SemVerCore(major, minor, patch, pre, Collections.emptyList(), null);
    }

    private static final List<String> ZERO = Collections.singletonList("0"), NONE = Collections.emptyList();
    /** 0.0.0-0, the least version. */
    private static final SemVerCore MIN = of(BigInteger.ZERO, BigInteger.ZERO, BigInteger.ZERO, ZERO);
    /** 0.0.0, the least release. */
    private static final SemVerCore MIN_RELEASE = of(BigInteger.ZERO, BigInteger.ZERO, BigInteger.ZERO, NONE);

    /** Equal versions of a range (no build metadata): same numbers and prerelease identifiers. */
    private static boolean same(SemVerCore a, SemVerCore b) {
        return a.sameCore(b) && a.prerelease.equals(b.prerelease);
    }

    private boolean prereleaseIsZero() {
        return prerelease.size() == 1 && prerelease.get(0).equals("0");
    }

    /** Whether {@code b} is {@code a} + 1. */
    private static boolean succ(BigInteger a, BigInteger b) {
        return a.add(BigInteger.ONE).equals(b);
    }

    private static SemVerCore nextMinorZero(SemVerCore v) {
        return of(v.major, v.minor.add(BigInteger.ONE), BigInteger.ZERO, ZERO);
    }

    private static SemVerCore nextMajorZero(SemVerCore v) {
        return of(v.major.add(BigInteger.ONE), BigInteger.ZERO, BigInteger.ZERO, ZERO);
    }

    /** The exclusive upper end of a caret range of {@code v}, whose minor and patch, or patch, may be wildcards. */
    private static SemVerCore caretUpper(SemVerCore v, boolean wildMinorPatch, boolean wildPatch) {
        if (v.major.signum() != 0 || wildMinorPatch) return nextMajorZero(v);
        if (v.minor.signum() != 0 || wildPatch) return nextMinorZero(v);
        return of(v.major, v.minor, v.patch.add(BigInteger.ONE), ZERO);
    }

    /** The smallest prerelease identifier greater than {@code id}. */
    private static String nextIdentifier(String id) {
        return digits(id) ? new BigInteger(id).add(BigInteger.ONE).toString() : id + "-";
    }

    /**
     * A version range; immutable. It is held as Semver.NET 3.0 holds a {@code SemVerCoresionRange}: its comparator sets
     * ({@code UnbrokenSemVerCoresionRange}) without the empty ones, sorted and merged where their union is one, which
     * {@link #toString()} writes as {@code SemVerCoresionRange.ToString()} does.
     */
    public static final class Range {
        private final List<Unbroken> alternatives;

        private Range(List<Unbroken> parsed) {
            this.alternatives = Unbroken.normalize(parsed);
        }

        /** Parses {@code s} as {@code SemVerCoresionRange.Parse(s)} does, or returns null when it rejects it. */
        public static Range parse(String s) {
            if (s == null || s.length() > 2048) return null;
            List<Unbroken> out = new ArrayList<>();
            for (String part : splitOnOr(s)) {
                Unbroken u = Unbroken.parse(part);
                if (u == null) return null;
                out.add(u);
            }
            return new Range(out);
        }

        /**
         * Parses {@code s} in the syntax of npm as {@code SemVerCoresionRange.ParseNpm(s)} does (the dependencies of a
         * platform of a tooth.json of format 2, lip-compatibility(7)), or returns null when it rejects it.
         */
        public static Range parseNpm(String s) {
            if (s == null || s.length() > 2048) return null;
            List<Unbroken> out = new ArrayList<>();
            for (String part : splitOnOr(s)) {
                Unbroken u = Npm.unbroken(part);
                if (u == null) return null;
                out.add(u);
            }
            return new Range(out);
        }

        /** {@code GeneralRangeParser.SplitOnOrOperator}: the text between the "||" of {@code s}. */
        private static List<String> splitOnOr(String s) {
            List<String> out = new ArrayList<>();
            boolean possiblyInSeparator = false;
            int start = 0;
            for (int i = 0; i < s.length(); i++) {
                boolean separator = s.charAt(i) == '|';
                if (possiblyInSeparator && separator) {
                    possiblyInSeparator = false;
                    out.add(s.substring(start, i - 1));
                    start = i + 1;
                } else {
                    possiblyInSeparator = separator;
                }
            }
            out.add(s.substring(start));
            return out;
        }

        public boolean matches(SemVerCore v) {
            for (Unbroken u : alternatives) if (u.contains(v)) return true;
            return false;
        }

        /** Whether {@code version} is a version this range matches. */
        public boolean matches(String version) {
            SemVerCore v = SemVerCore.parse(version);
            return v != null && matches(v);
        }

        /** The range as {@code SemVerCoresionRange.ToString()} writes it, e.g. "~0.22.3" for "^0.22.3"; "" when empty. */
        @Override
        public String toString() {
            StringBuilder b = new StringBuilder();
            for (Unbroken u : alternatives) b.append(b.length() > 0 ? " || " : "").append(u);
            return b.toString();
        }
    }

    /** A left or right end of a comparator set; {@code v} null: unbounded. */
    private static final class Bound {
        static final Bound NONE = new Bound(null, false);
        final SemVerCore v;
        final boolean in;

        Bound(SemVerCore v, boolean in) {
            this.v = v;
            this.in = in;
        }

        boolean same(Bound o) {
            return in == o.in && (v == null ? o.v == null : o.v != null && SemVerCore.same(v, o.v));
        }

        /** {@code SemVerCoresion.ComparePrecedence} with null lowest. */
        static int precedence(SemVerCore a, SemVerCore b) {
            return a == null ? (b == null ? 0 : -1) : b == null ? 1 : a.compareTo(b);
        }

        static int left(Bound a, Bound b) {
            int c = precedence(a.v, b.v);
            return c != 0 ? c : -Boolean.compare(a.in, b.in);
        }

        static int right(Bound a, Bound b) {
            if (a.v == null || b.v == null) return a.v == null ? (b.v == null ? 0 : 1) : -1;
            int c = a.v.compareTo(b.v);
            return c != 0 ? c : Boolean.compare(a.in, b.in);
        }

        static int leftToRight(Bound l, Bound r) {
            if (r.v == null) return -1;
            int c = precedence(l.v, r.v);
            return c != 0 ? c : l.in && r.in ? 0 : 1;
        }

        static Bound leftMin(Bound a, Bound b) {
            return left(a, b) <= 0 ? a : b;
        }

        static Bound leftMax(Bound a, Bound b) {
            return left(a, b) >= 0 ? a : b;
        }

        static Bound rightMin(Bound a, Bound b) {
            return right(a, b) <= 0 ? a : b;
        }

        static Bound rightMax(Bound a, Bound b) {
            return right(a, b) >= 0 ? a : b;
        }

        boolean leftIncludesPrerelease() {
            return v != null && v.isPrerelease();
        }

        boolean rightIncludesPrerelease() {
            return v != null && v.isPrerelease() && !(!in && v.prereleaseIsZero());
        }
    }

    /**
     * One comparator set, Semver.NET's {@code UnbrokenSemVerCoresionRange}: the versions between two bounds, with all
     * their prereleases or only those of the bounds' own major.minor.patch.
     */
    private static final class Unbroken {
        Bound left = Bound.NONE, right = Bound.NONE;
        /** All prereleases between the bounds are in the range ({@code IncludeAllPrerelease}). */
        boolean allPrerelease;
        /** {@link #allPrerelease} only because the bounds cover all of them. */
        boolean coveredByEnds;

        boolean contains(SemVerCore v) {
            if (left.v != null && (left.in ? v.compareTo(left.v) < 0 : v.compareTo(left.v) <= 0)) return false;
            if (right.v != null && (right.in ? v.compareTo(right.v) > 0 : v.compareTo(right.v) >= 0)) return false;
            return allPrerelease || !v.isPrerelease()
                    || left.v != null && left.v.isPrerelease() && v.sameCore(left.v)
                    || right.v != null && right.v.isPrerelease() && v.sameCore(right.v);
        }

        void lower(SemVerCore v, boolean inclusive) {
            left = Bound.leftMax(left, new Bound(v, inclusive));
        }

        void upper(SemVerCore v, boolean inclusive) {
            right = Bound.rightMin(right, new Bound(v, inclusive));
        }

        /** {@code UnbrokenSemVerCoresionRange.Create(start, end, includeAllPrerelease)} on the bounds; returns this. */
        Unbroken create() {
            if (boundsEmpty()) {
                left = Bound.NONE;
                right = new Bound(MIN, false);
                allPrerelease = coveredByEnds = false;
                return this;
            }
            boolean covered = false;
            SemVerCore s = left.v, e = right.v;
            if (s != null && e != null) {
                if (same(s, e)) {
                    covered = s.isPrerelease();
                    allPrerelease = covered;
                } else if (left.leftIncludesPrerelease() || right.rightIncludesPrerelease()) {
                    covered = s.sameCore(e) || (right.rightIncludesPrerelease() || e.prereleaseIsZero())
                            && s.major.equals(e.major) && s.minor.equals(e.minor) && succ(s.patch, e.patch);
                }
            }
            allPrerelease |= covered;
            coveredByEnds = covered;
            return this;
        }

        private boolean boundsEmpty() {
            SemVerCore s = left.v, e = right.v;
            if (e == null) return false;
            int c = Bound.precedence(s, e);
            if (c > 0) return true;
            if (c == 0) return !(left.in && right.in);
            if (s == null) return !right.in && (same(e, MIN) || !allPrerelease && same(e, MIN_RELEASE));
            if (left.in || right.in || allPrerelease || s.isPrerelease() || e.isPrerelease()) return false;
            return s.major.equals(e.major) && s.minor.equals(e.minor) && succ(s.patch, e.patch);
        }

        boolean isEmpty() {
            return left.same(Bound.NONE) && right.same(new Bound(MIN, false)) && !allPrerelease;
        }

        /** {@code UnbrokenSemVerCoresionRange.ToString()}. */
        @Override
        public String toString() {
            if (isEmpty()) return "<0.0.0-0";
            if (left.in && right.in && left.v != null && right.v != null && same(left.v, right.v)) return left.v.toString();
            boolean extra = allPrerelease && !coveredByEnds;
            boolean leftUnbounded = left.v == null && !left.in, rightUnbounded = right.v == null && !right.in;
            if (leftUnbounded && rightUnbounded) return extra ? "*-*" : "*";
            String special = special(extra);
            if (special != null) return special;
            String s = leftUnbounded ? rightText() : rightUnbounded ? leftText() : leftText() + " " + rightText();
            return extra ? "*-* " + s : s;
        }

        private String leftText() {
            return (left.in ? ">=" : ">") + left.v;
        }

        private String rightText() {
            return (right.in ? "<=" : "<") + right.v;
        }

        /** The wildcard, tilde and caret forms of {@code UnbrokenSemVerCoresionRange.ToString()}; null for none. */
        private String special(boolean extra) {
            String prefix = extra ? "*-* " : "";
            // Most special ranges follow the pattern ">=X.Y.Z <P.Q.R-0".
            if (left.in && !right.in && right.v != null && right.v.prereleaseIsZero()) {
                SemVerCore start = left.v, end = right.v;
                boolean tilde = false;
                // Wildcards like 2.*, 2.*-*, 2.3.* and 2.3.*-*.
                if (start.patch.signum() == 0 && end.patch.signum() == 0 && (!start.isPrerelease() || start.prereleaseIsZero())) {
                    String result = null;
                    if (start.major.equals(end.major) && succ(start.minor, end.minor)) {
                        result = start.major + "." + start.minor + ".*";
                    } else if (succ(start.major, end.major) && start.minor.signum() == 0 && end.minor.signum() == 0) {
                        result = start.major + ".*";
                    } else {
                        tilde = true;
                    }
                    if (!tilde) {
                        if (!extra) return result;
                        return start.prereleaseIsZero() ? result + "-*" : "*-* " + result;
                    }
                }
                // Wildcards like 2.1.4-*: ">=X.Y.Z-0 <X.Y.(Z+1)-0".
                if (!tilde && start.prereleaseIsZero() && start.major.equals(end.major) && start.minor.equals(end.minor)
                        && succ(start.patch, end.patch)) {
                    return start.major + "." + start.minor + "." + start.patch + "-*";
                }
                // Tilde ranges like ~1.2.3 and ~1.2.3-rc.
                if (start.major.equals(end.major) && succ(start.minor, end.minor) && end.patch.signum() == 0) {
                    return prefix + "~" + start;
                }
                // Caret ranges; ^0.1.2 and ^0.2.3-rc are written as tilde ranges above.
                if (start.major.signum() != 0) {
                    if (succ(start.major, end.major) && end.minor.signum() == 0 && end.patch.signum() == 0) return prefix + "^" + start;
                } else if (end.major.signum() == 0 && start.minor.signum() == 0 && end.minor.signum() == 0
                        && succ(start.patch, end.patch)) {
                    return prefix + "^" + start;
                }
            }
            // Wildcards with a prerelease: ">=X.Y.Z-p.a.0 <X.Y.Z-p.b".
            if (left.in && !right.in && left.v != null && right.v != null && left.v.sameCore(right.v)
                    && left.v.isPrerelease() && right.v.isPrerelease()) {
                List<String> lp = left.v.prerelease, rp = right.v.prerelease;
                if (lp.size() < 2 || !lp.get(lp.size() - 1).equals("0") || lp.size() - 1 != rp.size()) return null;
                for (int i = 0; i < lp.size() - 2; i++) if (!lp.get(i).equals(rp.get(i))) return null;
                if (!nextIdentifier(lp.get(lp.size() - 2)).equals(rp.get(rp.size() - 1))) return null;
                SemVerCore s = left.v;
                return s.major + "." + s.minor + "." + s.patch + "-" + String.join(".", lp.subList(0, lp.size() - 1)) + ".*";
            }
            return null;
        }

        private boolean overlaps(Unbroken o) {
            if (isEmpty() || o.isEmpty()) return false;
            return Bound.leftToRight(left, o.right) <= 0 && Bound.leftToRight(o.left, right) <= 0;
        }

        private boolean overlapsOrAbuts(Unbroken o) {
            if (overlaps(o)) return true;
            if (isEmpty() || o.isEmpty()) return false;
            boolean lessOrEqual = compare(this, o) <= 0;
            Bound leftEnd = lessOrEqual ? right : o.right, rightStart = lessOrEqual ? o.left : left;
            if ((leftEnd.in || rightStart.in) && leftEnd.v != null && rightStart.v != null && same(leftEnd.v, rightStart.v)) {
                return true;
            }
            if (allPrerelease || o.allPrerelease || leftEnd.rightIncludesPrerelease() || rightStart.leftIncludesPrerelease()) {
                return false;
            }
            return rightStart.in && leftEnd.v != null && rightStart.v != null && leftEnd.v.sameCore(rightStart.v);
        }

        private boolean containsRange(Unbroken o) {
            if (o.isEmpty()) return true;
            if (o.allPrerelease && !allPrerelease) return false;
            if (Bound.left(left, o.left) > 0 || Bound.right(o.right, right) > 0) return false;
            if (allPrerelease) return true;
            if (o.left.leftIncludesPrerelease()
                    && (left.v == null || !left.v.isPrerelease() || !left.v.sameCore(o.left.v))) {
                return false;
            }
            return !o.right.rightIncludesPrerelease()
                    || right.v != null && right.v.isPrerelease() && right.v.sameCore(o.right.v);
        }

        /** The union of this and {@code o} when it is one comparator set, else null. */
        private Unbroken union(Unbroken o) {
            if (containsRange(o)) return this;
            if (o.containsRange(this)) return o;
            if (allPrerelease != o.allPrerelease || !overlapsOrAbuts(o)) return null;
            Unbroken u = new Unbroken();
            u.left = Bound.leftMin(left, o.left);
            u.right = Bound.rightMax(right, o.right);
            u.allPrerelease = allPrerelease;
            u.create();
            if (!allPrerelease) {
                Bound otherLeft = Bound.leftMax(left, o.left);
                if (otherLeft.leftIncludesPrerelease() && !u.contains(otherLeft.v)) return null;
                Bound otherRight = Bound.rightMin(right, o.right);
                if (otherRight.rightIncludesPrerelease() && !u.contains(otherRight.v)) return null;
            }
            return u;
        }

        /** {@code UnbrokenSemVerCoresionRangeComparer}. */
        private static int compare(Unbroken a, Unbroken b) {
            int c = Bound.left(a.left, b.left);
            if (c == 0) c = -Bound.right(a.right, b.right);
            return c != 0 ? c : -Boolean.compare(a.allPrerelease, b.allPrerelease);
        }

        /** The body of {@code SemVerCoresionRange.Create}: without empty sets, sorted (stably), merged. */
        static List<Unbroken> normalize(List<Unbroken> in) {
            List<Unbroken> ranges = new ArrayList<>();
            for (Unbroken u : in) if (!u.isEmpty()) ranges.add(u);
            ranges.sort(Unbroken::compare);
            for (int i = 0; i < ranges.size() - 1; i++) {
                for (int j = ranges.size() - 1; j > i; j--) {
                    Unbroken union = ranges.get(i).union(ranges.get(j));
                    if (union != null) {
                        ranges.remove(j);
                        ranges.set(i, union);
                    }
                }
            }
            return ranges;
        }

        /** A comparator set in the standard syntax; null when {@code SemVerCoresionRange.Parse} rejects it. */
        static Unbroken parse(String s) {
            Unbroken u = new Unbroken();
            int i = spaces(s, 0);
            if (i < 0 || i == s.length()) return null;
            while (i < s.length()) {
                int j = i;
                while (j < s.length() && operatorChar(s.charAt(j))) j++;
                String op = s.substring(i, j);
                if (!op.isEmpty() && !Arrays.asList("=", "<", "<=", ">", ">=", "~", "^").contains(op)) return null;
                if ((i = spaces(s, j)) < 0) return null;
                j = i;
                while (j < s.length() && !whitespace(s.charAt(j)) && !operatorChar(s.charAt(j))) j++;
                if (!u.comparison(op, s.substring(i, j)) || (i = spaces(s, j)) < 0) return null;
            }
            return u.create();
        }

        /** Applies one comparison; false when it is invalid. */
        boolean comparison(String op, String version) {
            int dash = version.indexOf('-');
            String[] n = (dash < 0 ? version : version.substring(0, dash)).split("\\.", -1);
            List<String> pre = Collections.emptyList();
            if (dash >= 0 && (pre = prerelease(version.substring(dash + 1), true)) == null) return false;
            boolean preWild = !pre.isEmpty() && pre.get(pre.size() - 1).equals("*");
            if (preWild) pre = pre.subList(0, pre.size() - 1);
            int wild = 3; // index of the first wildcard number part
            BigInteger[] v = {BigInteger.ZERO, BigInteger.ZERO, BigInteger.ZERO};
            if (n.length > 3) return false;
            for (int k = 0; k < 3; k++) {
                if (k >= n.length) {
                    if (wild > k) return false; // a number is missing and no wildcard precedes it
                } else if (n[k].equals("*")) {
                    wild = Math.min(wild, k);
                } else if (wild < k || !numeric(n[k])) {
                    return false;
                } else {
                    v[k] = new BigInteger(n[k]);
                }
            }
            if (!op.isEmpty() && (wild < 3 || preWild) || wild < 3 && !pre.isEmpty()) return false;
            SemVerCore ver = of(v[0], v[1], v[2], pre);
            switch (op) {
                case "=": lower(ver, true); upper(ver, true); return true;
                case ">": lower(ver, false); return true;
                case ">=": lower(ver, true); return true;
                case "<": upper(ver, false); return true;
                case "<=": upper(ver, true); return true;
                case "~":
                    lower(ver, true);
                    upper(nextMinorZero(ver), false);
                    return true;
                case "^":
                    lower(ver, true);
                    upper(caretUpper(ver, false, false), false);
                    return true;
                default:
                    break;
            }
            allPrerelease |= preWild;
            if (wild == 0) return true;
            List<String> low = pre;
            if (preWild) {
                low = new ArrayList<>(pre);
                low.add("0");
            }
            lower(of(v[0], v[1], v[2], low), true);
            if (wild == 1) {
                upper(nextMajorZero(ver), false);
            } else if (wild == 2) {
                upper(nextMinorZero(ver), false);
            } else if (!preWild) {
                upper(ver, true);
            } else if (pre.isEmpty()) {
                upper(of(v[0], v[1], v[2].add(BigInteger.ONE), ZERO), false);
            } else {
                List<String> high = new ArrayList<>(pre);
                high.set(high.size() - 1, nextIdentifier(high.get(high.size() - 1)));
                upper(of(v[0], v[1], v[2], high), false);
            }
            return true;
        }

        /** Skips ASCII spaces; -1 when another white space character follows. */
        private static int spaces(String s, int i) {
            while (i < s.length() && s.charAt(i) == ' ') i++;
            return i < s.length() && whitespace(s.charAt(i)) ? -1 : i;
        }

        private static boolean whitespace(char c) {
            return Character.isWhitespace(c) || Character.isSpaceChar(c) || c == '\u0085';
        }

        /** Characters that start or continue an operator: punctuation and symbols but '-', '.' and '*'. */
        private static boolean operatorChar(char c) {
            if (c == '-' || c == '.' || c == '*' || Character.isSurrogate(c) || whitespace(c)) return false;
            return punctuationOrSymbol(c);
        }
    }

    /** {@code char.IsPunctuation(c) || char.IsSymbol(c)}. */
    private static boolean punctuationOrSymbol(char c) {
        switch (Character.getType(c)) {
            case Character.CONNECTOR_PUNCTUATION: case Character.DASH_PUNCTUATION:
            case Character.START_PUNCTUATION: case Character.END_PUNCTUATION:
            case Character.INITIAL_QUOTE_PUNCTUATION: case Character.FINAL_QUOTE_PUNCTUATION:
            case Character.OTHER_PUNCTUATION: case Character.MATH_SYMBOL:
            case Character.CURRENCY_SYMBOL: case Character.MODIFIER_SYMBOL: case Character.OTHER_SYMBOL:
                return true;
            default:
                return false;
        }
    }

    /** Semver.NET's {@code NpmRangeParser} with {@code includeAllPrerelease} false. */
    private static final class Npm {
        /** Wildcards of a version: the patch, the minor and patch, or all three numbers. */
        static final int PATCH = 1, MINOR_PATCH = 2, ALL = 3;

        /** A version of a range and its wildcard ({@code 0}: none). */
        static final class Parsed {
            final SemVerCore v;
            final int wild;

            Parsed(SemVerCore v, int wild) {
                this.v = v;
                this.wild = wild;
            }
        }

        static Unbroken unbroken(String s) {
            Unbroken u = new Unbroken();
            for (int i = 1; i < s.length() - 1; i++) {
                if (s.charAt(i) == '-' && whitespace(s.charAt(i - 1)) && whitespace(s.charAt(i + 1))) {
                    Parsed a = hyphenSegment(s.substring(0, i - 1)), b = hyphenSegment(s.substring(i + 2));
                    if (a == null || b == null) return null;
                    lowerBound(u, a);
                    upperBound(u, b);
                    return u.create();
                }
            }
            int i = skipWhitespace(s, 0);
            while (i < s.length()) {
                i = comparison(u, s, i);
                if (i < 0) return null;
            }
            return u.create();
        }

        private static Parsed hyphenSegment(String s) {
            int i = skipWhitespace(s, 0);
            if (i == s.length() || !versionChar(s.charAt(i))) return null;
            int j = versionEnd(s, i);
            Parsed v = version(s.substring(i, j));
            return v == null || skipWhitespace(s, j) != s.length() ? null : v;
        }

        /** Applies the comparison at {@code i}; the index after it, or -1 when it is invalid. */
        private static int comparison(Unbroken u, String s, int i) {
            int j = i;
            while (j < s.length() && operatorChar(s.charAt(j))) j++;
            String op = s.substring(i, j);
            if (op.length() > 2 || op.length() == 2 && op.charAt(1) != '=' && !op.equals("~>")) return -1;
            boolean orEqual = op.length() == 2 && op.charAt(1) == '=';
            char c = op.isEmpty() ? 0 : op.charAt(0);
            if (c != 0 && !(c == '<' || c == '>' || !orEqual && (c == '=' || c == '~' || c == '^'))) return -1;
            i = skipWhitespace(s, j);
            j = versionEnd(s, i);
            Parsed v = version(s.substring(i, j));
            if (v == null) return -1;
            i = skipWhitespace(s, j);
            SemVerCore ver = v.v;
            switch (c) {
                case '>':
                    if (orEqual) {
                        lowerBound(u, v);
                    } else if (v.wild == ALL) {
                        u.right = new Bound(MIN, false); // nothing matches
                    } else if (v.wild == MINOR_PATCH) {
                        u.lower(of(ver.major.add(BigInteger.ONE), BigInteger.ZERO, BigInteger.ZERO, NONE), true);
                    } else if (v.wild == PATCH) {
                        u.lower(of(ver.major, ver.minor.add(BigInteger.ONE), BigInteger.ZERO, NONE), true);
                    } else {
                        u.lower(ver, false);
                    }
                    break;
                case '<':
                    if (orEqual) upperBound(u, v);
                    else u.upper(v.wild != 0 ? of(ver.major, ver.minor, ver.patch, ZERO) : ver, false);
                    break;
                case '^':
                    if (v.wild == ALL) break;
                    lowerBound(u, v);
                    u.upper(caretUpper(ver, v.wild == MINOR_PATCH, v.wild == PATCH), false);
                    break;
                case '~':
                    if (v.wild == ALL) break;
                    lowerBound(u, v);
                    u.upper(v.wild == MINOR_PATCH ? nextMajorZero(ver) : nextMinorZero(ver), false);
                    break;
                default: // "=" or none
                    lowerBound(u, v);
                    upperBound(u, v);
                    break;
            }
            return i;
        }

        private static void lowerBound(Unbroken u, Parsed v) {
            if (v.wild != ALL) u.lower(v.v, true);
        }

        private static void upperBound(Unbroken u, Parsed v) {
            if (v.wild == 0) u.upper(v.v, true);
            else if (v.wild == MINOR_PATCH) u.upper(nextMajorZero(v.v), false);
            else if (v.wild == PATCH) u.upper(nextMinorZero(v.v), false);
        }

        /**
         * {@code SemVerCoresionParser.Parse} with a lower 'v', optional minor and patch (then wildcards), the wildcards
         * 'x', 'X' and '*' and build metadata (dropped); null when it rejects {@code s}.
         */
        static Parsed version(String s) {
            if (s.isEmpty()) return null;
            int plus = s.indexOf('+');
            if (plus >= 0) {
                for (String id : s.substring(plus + 1).split("\\.", -1)) {
                    if (id.isEmpty() || !alnumDash(id)) return null;
                }
                s = s.substring(0, plus);
            }
            int dash = s.indexOf('-');
            String mmp = dash < 0 ? s : s.substring(0, dash);
            List<String> pre = Collections.emptyList();
            if (dash >= 0 && (pre = prerelease(s.substring(dash + 1), false)) == null) return null;
            if (mmp.startsWith("v")) mmp = mmp.substring(1);
            String[] n = mmp.split("\\.", -1);
            if (n.length > 3) return null;
            BigInteger[] v = {BigInteger.ZERO, BigInteger.ZERO, BigInteger.ZERO};
            int wild = 0;
            for (int k = 0; k < 3; k++) {
                boolean w;
                if (k >= n.length) {
                    w = true; // a missing minor or patch is a wildcard
                } else if (!n[k].isEmpty() && "xX*".indexOf(n[k].charAt(0)) >= 0) {
                    if (n[k].length() > 1) return null;
                    w = true;
                } else if (wild != 0 || !numeric(n[k])) {
                    return null; // a number after a wildcard, or not a number
                } else {
                    w = false;
                    v[k] = new BigInteger(n[k]);
                }
                if (w && wild == 0) wild = k == 0 ? ALL : k == 1 ? MINOR_PATCH : PATCH;
            }
            if (wild != 0 && !pre.isEmpty()) return null;
            return new Parsed(of(v[0], v[1], v[2], pre), wild);
        }

        private static int skipWhitespace(String s, int i) {
            while (i < s.length() && whitespace(s.charAt(i))) i++;
            return i;
        }

        private static int versionEnd(String s, int i) {
            while (i < s.length() && versionChar(s.charAt(i))) i++;
            return i;
        }

        /** {@code char.IsWhiteSpace}. */
        private static boolean whitespace(char c) {
            return c >= '\t' && c <= '\r' || c == '\u0085' || Character.isSpaceChar(c);
        }

        /** {@code GeneralRangeParser.IsPossibleOperatorChar(c, true)}. */
        private static boolean operatorChar(char c) {
            if (c == '=' || c == '<' || c == '>' || c == '~' || c == '^') return true;
            if (Character.isSurrogate(c) || c == '*' || c == '+' || whitespace(c)) return false;
            return punctuationOrSymbol(c);
        }

        /** {@code GeneralRangeParser.IsPossibleVersionChar(c, true)}. */
        private static boolean versionChar(char c) {
            return !whitespace(c) && (!operatorChar(c) || c == '-' || c == '.' || c == '+');
        }
    }
}
