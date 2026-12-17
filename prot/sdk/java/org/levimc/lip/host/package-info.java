// The normative public API of the lip SDK for Java (sdk/java): the public types and members that carry out what the
// clients of the SDKs of lip need, with every public type that their signatures reach; a public type or member of
// the SDK that prot/sdk/java/ does not declare is not part of its API (prot/lip-protocol.7.scd). Its behaviour is
// defined by the other pages of prot/.
// A stub: interfaces and abstract declarations are as they are; the concrete methods and constructors of classes
// throw UnsupportedOperationException. A class has no constructors but those declared here (no implicit default one),
// and a final field is declared without its initialisation unless its value is part of the API.
/**
 * The host interfaces (lip-sdk(3), "Host interfaces"): what the application that embeds the SDK says about itself and
 * about the system ({@link org.levimc.lip.host.Environment}), and what it does for the SDK that depends on the
 * platform: reporting ({@link org.levimc.lip.host.Reporter}), asking the user ({@link org.levimc.lip.host.Confirmer}),
 * running commands ({@link org.levimc.lip.host.CommandRunner}) and installing the game
 * ({@link org.levimc.lip.host.GameProvider}).
 */
package org.levimc.lip.host;
