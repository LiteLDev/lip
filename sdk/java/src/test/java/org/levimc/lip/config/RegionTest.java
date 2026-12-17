package org.levimc.lip.config;

import static org.junit.Assert.assertEquals;

import java.util.Arrays;
import java.util.Collections;
import java.util.HashMap;
import java.util.List;
import java.util.Map;

import org.junit.Test;
import org.levimc.lip.host.TestEnvironment;
import org.levimc.lip.internal.RegionCore;

/** config.toml(5), "Region", with the cases of sdk/go/config and of LeviLauncher for Android. */
public class RegionTest {
    private static void check(String name, String tz, List<String> locales, boolean want) {
        assertEquals(name, want, RegionCore.isMainlandChina(tz, locales));
    }

    @Test
    public void isMainlandChina() {
        List<String> none = Collections.emptyList();
        check("Shanghai, English", "Asia/Shanghai", Collections.singletonList("en_US.UTF-8"), true);
        check("Urumqi", "Asia/Urumqi", none, true);
        check("Chungking", "asia/chungking", none, true);
        check("Harbin", "Asia/Harbin", null, true);
        check("Chongqing", "ASIA/CHONGQING", none, true);
        check("PRC", "prc", none, true);
        check("Windows id, any case", "china standard time", none, true);
        check("Windows China time, English UI", "China Standard Time", Arrays.asList("en-US", "en-US"), true);
        check("Windows US time, zh-CN format", "Pacific Standard Time", Arrays.asList("en-US", "zh-CN"), true);
        check("region CN, any language", "America/New_York", Collections.singletonList("en_CN"), true);
        check("script and region", "", Collections.singletonList("zh-Hans-CN"), true);
        check("bare zh", "Europe/Berlin", Collections.singletonList("zh"), true);
        check("bare zh with encoding", "", Collections.singletonList("zh.UTF-8"), true);
        check("bare zh with modifier", "", Collections.singletonList("ZH@euro"), true);
        check("modifier before the encoding", "", Collections.singletonList("zh@a.b"), true);
        check("Taiwan", "Asia/Taipei", Arrays.asList("zh_TW.UTF-8", "zh-Hant-TW"), false);
        check("Hong Kong", "Asia/Hong_Kong", Collections.singletonList("zh_HK"), false);
        check("zh-Hans without region", "Asia/Singapore", Collections.singletonList("zh-Hans"), false);
        check("Singapore Chinese", "Asia/Singapore", Collections.singletonList("zh_SG"), false);
        check("Taipei Standard Time", "Taipei Standard Time", Collections.singletonList("zh-TW"), false);
        check("nothing", "", none, false);
        check("no time zone", null, null, false);
        check("zone substring is not a zone", "Asia/Shanghai2", none, false);
        check("not ASCII", "", Collections.singletonList("zh_C\u212a"), false);
        check("CN as the first subtag is a language", "", Collections.singletonList("CN"), false);
        check("empty first subtag", "", Collections.singletonList("_CN"), true);
        check("zh with an empty subtag", "", Collections.singletonList("zh_"), false);
        check("white space is not trimmed", " Asia/Shanghai", Collections.singletonList("zh "), false);
        check("Java locale tags", "UTC", Arrays.asList("en-US", "zh-CN"), true);
        check("POSIX", "UTC", Arrays.asList("C", "POSIX", "en_US.CN"), false);
    }

    @Test
    public void locales() {
        Map<String, Boolean> cases = new HashMap<>();
        cases.put("zh_CN", true);
        cases.put("zh_CN.UTF-8", true);
        cases.put("en_CN", true);
        cases.put("zh-Hans-CN", true);
        cases.put("zh_CN@calendar=chinese", true);
        cases.put("zh-cn", true);
        cases.put("", false);
        cases.put("zh", false);
        cases.put("zh_HK", false);
        cases.put("zh-Hant-TW", false);
        cases.put("zh_US", false);
        cases.put("en_US", false);
        cases.put("en_US.UTF-8", false);
        for (Map.Entry<String, Boolean> c : cases.entrySet()) {
            assertEquals(c.getKey(), c.getValue(), RegionCore.isMainlandChinaLocale(c.getKey()));
            assertEquals(c.getKey(), c.getValue() || c.getKey().equals("zh"), RegionCore.localeSaysMainlandChina(c.getKey()));
        }
    }

    @Test
    public void localesFromEnv() {
        Map<String, String> env = new HashMap<>();
        env.put("LC_ALL", "");
        env.put("LC_MESSAGES", "zh_CN.UTF-8");
        env.put("LANG", "en_US.UTF-8");
        env.put("LANGUAGE", "zh");
        assertEquals(Arrays.asList("zh_CN.UTF-8", "en_US.UTF-8"), RegionCore.localesFromEnv(env::get));
    }

    @Test
    public void localesFromEnvWithoutAFunctionIsEmpty() {
        assertEquals(Collections.<String>emptyList(), RegionCore.localesFromEnv(null));
    }

    @Test
    public void isMainlandChinaOfTheEnvironmentOfTheHost() {
        assertEquals(true, RegionCore.isMainlandChina(new TestEnvironment("Asia/Shanghai", Collections.<String>emptyList())));
        assertEquals(true, RegionCore.isMainlandChina(new TestEnvironment("", Arrays.asList("en-US", "zh-Hans-CN"))));
        assertEquals(false, RegionCore.isMainlandChina(new TestEnvironment("Europe/Berlin", Arrays.asList("de-DE"))));
        assertEquals(false, RegionCore.isMainlandChina((org.levimc.lip.host.Environment) null));
    }
}
