package org.levimc.lip.modconfig;

/** Why a schema is not used: it cannot be got or read, or a reference of it cannot be. */
public final class SchemaException extends Exception {
    public SchemaException(String message) {
        super(message);
    }
}
