package org.levimc.lip.modconfig;

/** A failure of reading, checking or writing a configuration file, with a code the screen maps to a text. */
public final class ConfigException extends Exception {
    public static final String PATH = "ERR_MODCFG_PATH";
    public static final String READ = "ERR_MODCFG_READ";
    public static final String PARSE = "ERR_MODCFG_PARSE";
    public static final String VALUE = "ERR_MODCFG_VALUE";
    public static final String WRITE = "ERR_MODCFG_WRITE";

    private final String code;

    public ConfigException(String code, String message, Throwable cause) {
        super(message, cause);
        this.code = code;
    }

    public ConfigException(String code, String message) {
        this(code, message, null);
    }

    public String code() {
        return code;
    }
}
