// The normative public API of the lip SDK for Java (sdk/java): the public types and members that carry out what the
// clients of the SDKs of lip need, with every public type that their signatures reach; a public type or member of
// the SDK that prot/sdk/java/ does not declare is not part of its API (prot/lip-protocol.7.scd). Its behaviour is
// defined by the other pages of prot/.
// A stub: interfaces and abstract declarations are as they are; the concrete methods and constructors of classes
// throw UnsupportedOperationException. A class has no constructors but those declared here (no implicit default one),
// and a final field is declared without its initialisation unless its value is part of the API.
package org.levimc.lip.engine;

import java.util.List;

/**
 * Confirming hook commands (prot/lip-workspace.7.scd, "Confirming hook commands"): the hooks hash of a package entry.
 * The state file records the confirmed hash of a package as {@code hooks_confirmed} (prot/state.json.5.scd); what the
 * user is asked is a {@link org.levimc.lip.host.HookConfirmation}.
 */
public final class Hooks {
    private Hooks() { throw new UnsupportedOperationException(); }

    /**
     * The hooks hash: the lowercase hexadecimal SHA-256 of the UTF-8 octets of the RFC 8785 (JCS) text of the object
     * with the members pre_install, post_install, pre_uninstall and post_uninstall, each an array of strings.
     */
    public static String hash(List<String> preInstall, List<String> postInstall, List<String> preUninstall, List<String> postUninstall) { throw new UnsupportedOperationException(); }
}
