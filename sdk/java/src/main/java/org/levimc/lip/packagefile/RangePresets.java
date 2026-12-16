package org.levimc.lip.packagefile;

import org.levimc.lip.engine.SemVer;

import java.util.Arrays;
import java.util.Collections;
import java.util.List;

/** The ranges of {@link RangePreset}s. */
public final class RangePresets {
    private RangePresets() {
    }

    /** The presets in the order the editor offers them, the recommended one first. */
    public static final List<RangePreset> ALL = Collections.unmodifiableList(Arrays.asList(RangePreset.values()));

    /** The range of a preset for a version. */
    public static String of(RangePreset preset, SemVer version) {
        String text = withoutMetadata(version);
        switch (preset) {
            case PATCH:
                return "~" + text;
            case MINOR:
                return "^" + text;
            case AT_LEAST:
                return ">=" + text;
            case EXACT:
                return text;
            default:
                return "*";
        }
    }

    /** The preset that gives a range for a version, or null when none does. */
    public static RangePreset match(String range, SemVer version) {
        String text = range.trim();
        for (RangePreset preset : ALL) {
            if (of(preset, version).equals(text)) return preset;
        }
        // How the editor used to write PATCH, which matches the same versions as ~.
        String legacy = ">=" + withoutMetadata(version) + " <" + version.major + "." + version.minor.add(
                java.math.BigInteger.ONE) + ".0";
        return text.equals(legacy) ? RangePreset.PATCH : null;
    }

    /**
     * The version that a range starts at, when it is one that a preset gives: what the editor takes as the version
     * chosen for a dependency that was read. Null when it is none.
     */
    public static SemVer start(String range) {
        String text = range.trim();
        for (String prefix : new String[]{">=", "^", "~", "="}) {
            if (text.startsWith(prefix)) {
                text = text.substring(prefix.length());
                break;
            }
        }
        String first = "";
        for (String part : text.split(" ")) {
            if (!part.isEmpty()) {
                first = part;
                break;
            }
        }
        return SemVer.parse(first);
    }

    private static String withoutMetadata(SemVer version) {
        return version.major + "." + version.minor + "." + version.patch
                + (version.prerelease.isEmpty() ? "" : "-" + String.join(".", version.prerelease));
    }
}
