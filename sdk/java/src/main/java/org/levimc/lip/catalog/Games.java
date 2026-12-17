package org.levimc.lip.catalog;

import java.util.ArrayList;
import java.util.Collections;
import java.util.List;
import java.util.Objects;

/** Derived compatible game versions per side (prot/lip-catalog.7.scd, "Games"). */
public final class Games {
    private final List<String> server;
    private final List<String> client;

    public Games(List<String> server, List<String> client) {
        this.server = server == null ? null : Collections.unmodifiableList(new ArrayList<>(server));
        this.client = client == null ? null : Collections.unmodifiableList(new ArrayList<>(client));
    }

    public List<String> server() {
        return server;
    }

    public List<String> client() {
        return client;
    }

    @Override
    public boolean equals(Object o) {
        if (!(o instanceof Games)) return false;
        Games g = (Games) o;
        return Objects.equals(server, g.server) && Objects.equals(client, g.client);
    }

    @Override
    public int hashCode() {
        return Objects.hash(server, client);
    }
}
