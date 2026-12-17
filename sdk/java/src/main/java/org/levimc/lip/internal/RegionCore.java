package org.levimc.lip.internal;

import java.util.ArrayList;
import java.util.Arrays;
import java.util.List;
import java.util.function.Function;

import org.levimc.lip.host.Environment;

/** Internal mainland-China region detection (config.toml(5), "Region"). */
public final class RegionCore {
    private static final List<String> MAINLAND_CHINA_TIME_ZONES = Arrays.asList(
            "Asia/Shanghai", "Asia/Chongqing", "Asia/Chungking", "Asia/Harbin", "Asia/Urumqi", "PRC", "China Standard Time");

    private static final String[] LOCALE_VARIABLES = {"LC_ALL", "LC_MESSAGES", "LANG"};

    private RegionCore() {
    }

    public static boolean isMainlandChina(String timeZone, List<String> locales) {
        if (isMainlandChinaTimeZone(timeZone)) return true;
        if (locales != null) {
            for (String l : locales) if (localeSaysMainlandChina(l)) return true;
        }
        return false;
    }

    public static boolean isMainlandChinaTimeZone(String timeZone) {
        if (timeZone == null) return false;
        for (String z : MAINLAND_CHINA_TIME_ZONES) if (SourceChecks.asciiEqualsIgnoreCase(timeZone, z)) return true;
        return false;
    }

    public static boolean localeSaysMainlandChina(String locale) {
        if (locale == null) return false;
        String[] subtags = subtags(locale);
        if (subtags.length == 1 && SourceChecks.asciiEqualsIgnoreCase(subtags[0], "zh")) return true;
        return hasRegionCN(subtags);
    }

    public static boolean isMainlandChinaLocale(String locale) {
        return locale != null && hasRegionCN(subtags(locale));
    }

    private static String[] subtags(String locale) {
        int end = locale.length();
        int dot = locale.indexOf('.'), at = locale.indexOf('@');
        if (dot >= 0) end = Math.min(end, dot);
        if (at >= 0) end = Math.min(end, at);
        return locale.substring(0, end).replace('_', '-').split("-", -1);
    }

    private static boolean hasRegionCN(String[] subtags) {
        for (int i = 1; i < subtags.length; i++) if (SourceChecks.asciiEqualsIgnoreCase(subtags[i], "CN")) return true;
        return false;
    }

    public static List<String> localesFromEnv(Function<String, String> getEnv) {
        List<String> out = new ArrayList<>();
        if (getEnv == null) return out;
        for (String key : LOCALE_VARIABLES) {
            String v = getEnv.apply(key);
            if (v != null && !v.isEmpty()) out.add(v);
        }
        return out;
    }

    public static boolean isMainlandChina(Environment env) {
        return env != null && isMainlandChina(env.timeZone(), env.locales());
    }
}
