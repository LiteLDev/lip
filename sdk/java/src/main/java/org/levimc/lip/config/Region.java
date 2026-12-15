package org.levimc.lip.config;

import java.util.ArrayList;
import java.util.Arrays;
import java.util.List;
import java.util.Locale;
import java.util.TimeZone;
import java.util.function.Function;

/**
 * Whether the user is in mainland China (config.toml(5), "Region"), which decides the automatic GitHub proxy
 * ({@link GithubProxy#effective}). lip, LeviLauncher and LeviLauncher for Android decide the same way.
 */
public final class Region {
    /** The time zones of mainland China: the IANA ids and the Windows id "China Standard Time". */
    private static final List<String> MAINLAND_CHINA_TIME_ZONES = Arrays.asList(
            "Asia/Shanghai", "Asia/Chongqing", "Asia/Chungking", "Asia/Harbin", "Asia/Urumqi", "PRC", "China Standard Time");

    /** The environment variables whose values are the locales of the user on systems other than Windows. */
    private static final String[] LOCALE_VARIABLES = {"LC_ALL", "LC_MESSAGES", "LANG"};

    private Region() {
    }

    /**
     * Whether the user is in mainland China: the time zone is one of mainland China
     * ({@link #isMainlandChinaTimeZone}), or one of the locales says so ({@link #localeSaysMainlandChina}). The
     * arguments are compared as they are; a caller that reads them from a file trims them first.
     */
    public static boolean isMainlandChina(String timeZone, List<String> locales) {
        if (isMainlandChinaTimeZone(timeZone)) return true;
        if (locales != null) {
            for (String l : locales) if (localeSaysMainlandChina(l)) return true;
        }
        return false;
    }

    /**
     * Whether a time zone, by its IANA or Windows id, is one of mainland China: Asia/Shanghai, Asia/Chongqing,
     * Asia/Chungking, Asia/Harbin, Asia/Urumqi, PRC or China Standard Time, compared ASCII case-insensitively.
     */
    public static boolean isMainlandChinaTimeZone(String timeZone) {
        if (timeZone == null) return false;
        for (String z : MAINLAND_CHINA_TIME_ZONES) if (asciiEqualFold(timeZone, z)) return true;
        return false;
    }

    /**
     * Whether a locale says that the user is in mainland China: without what follows its first {@code .} or
     * {@code @}, one of its subtags (its parts between {@code -} and {@code _}) after the first is {@code CN}, or it is
     * the single subtag {@code zh}; compared ASCII case-insensitively. So {@code zh_CN.UTF-8}, {@code en_CN},
     * {@code zh-Hans-CN} and {@code zh} say so, and {@code zh-Hans}, {@code zh_TW} and {@code en_US} do not.
     */
    public static boolean localeSaysMainlandChina(String locale) {
        if (locale == null) return false;
        String[] subtags = subtags(locale);
        if (subtags.length == 1 && asciiEqualFold(subtags[0], "zh")) return true;
        return hasRegionCN(subtags);
    }

    /**
     * Whether a POSIX, BCP 47 or AppleLocale tag has the region CN: one of its subtags after the first is
     * {@code CN}. Unlike {@link #localeSaysMainlandChina}, the bare language {@code zh} does not have it.
     */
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
        for (int i = 1; i < subtags.length; i++) if (asciiEqualFold(subtags[i], "CN")) return true;
        return false;
    }

    /** Whether {@code a} and {@code b} are equal after A-Z is replaced by a-z in both. */
    static boolean asciiEqualFold(String a, String b) {
        if (a.length() != b.length()) return false;
        for (int i = 0; i < a.length(); i++) if (lower(a.charAt(i)) != lower(b.charAt(i))) return false;
        return true;
    }

    private static char lower(char c) {
        return c >= 'A' && c <= 'Z' ? (char) (c + ('a' - 'A')) : c;
    }

    /**
     * The locales of the user on systems other than Windows: each value of {@code LC_ALL}, {@code LC_MESSAGES} and
     * {@code LANG} that is not empty, in that order, read with {@code getenv} ({@link System#getenv(String)} when
     * null).
     */
    public static List<String> localesFromEnv(Function<String, String> getenv) {
        List<String> out = new ArrayList<>();
        for (String key : LOCALE_VARIABLES) {
            String v = getenv == null ? System.getenv(key) : getenv.apply(key);
            if (v != null && !v.isEmpty()) out.add(v);
        }
        return out;
    }

    /** The id of the default time zone of this JVM, such as {@code Asia/Shanghai}. */
    public static String systemTimeZone() {
        return TimeZone.getDefault().getID();
    }

    /**
     * The locales of the user as this JVM knows them: the BCP 47 tags of its default display and format locales
     * (which an Android app follows; on Windows, the display language and the format locale), then
     * {@link #localesFromEnv} of this process (which have no effect on Android, where they are unset).
     */
    public static List<String> systemLocales() {
        List<String> out = new ArrayList<>();
        out.add(Locale.getDefault(Locale.Category.DISPLAY).toLanguageTag());
        out.add(Locale.getDefault(Locale.Category.FORMAT).toLanguageTag());
        out.addAll(localesFromEnv(null));
        return out;
    }

    /** Whether the user of this process is in mainland China: {@link #isMainlandChina} of the system's. */
    public static boolean inMainlandChina() {
        return isMainlandChina(systemTimeZone(), systemLocales());
    }
}
