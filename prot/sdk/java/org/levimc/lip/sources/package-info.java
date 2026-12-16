// The normative public API of the lip SDK for Java (sdk/java): the public types and members that carry out what the
// clients of the SDKs of lip need, with every public type that their signatures reach; a public type or member of
// the SDK that prot/sdk/java/ does not declare is not part of its API (prot/lip-protocol.7.scd). Its behaviour is
// defined by the other pages of prot/.
// A stub: interfaces and abstract declarations are as they are; the concrete methods and constructors of classes
// throw UnsupportedOperationException. A class has no constructors but those declared here (no implicit default one),
// and a final field is declared without its initialisation unless its value is part of the API.
/**
 * The sources that packages are installed from ({@code prot/lip-package.7.scd}, "Terms"): directory and ZIP archives,
 * and a client of the git smart HTTP protocol version 2 with its cache of immutable objects.
 */
package org.levimc.lip.sources;
