// The normative public API of the lip SDK for Java (sdk/java): the public types and members that carry out what the
// clients of the SDKs of lip need, with every public type that their signatures reach; a public type or member of
// the SDK that prot/sdk/java/ does not declare is not part of its API (prot/lip-protocol.7.scd). Its behaviour is
// defined by the other pages of prot/.
// A stub: interfaces and abstract declarations are as they are; the concrete methods and constructors of classes
// throw UnsupportedOperationException. A class has no constructors but those declared here (no implicit default one),
// and a final field is declared without its initialisation unless its value is part of the API.
/**
 * Package files ({@code prot/lip.toml.5.scd}): TOML and templates as lip reads them, reading and validating a
 * {@code lip.toml} or a {@code tooth.json} ({@code prot/lip-compatibility.7.scd}), the state file
 * ({@code prot/state.json.5.scd}), lip pkg init and lip pkg migrate ({@code prot/lip-pkg.1.scd}), and the package file
 * editor: drafts, their checks, and writing them back with the text that was not changed.
 */
package org.levimc.lip.packagefile;
