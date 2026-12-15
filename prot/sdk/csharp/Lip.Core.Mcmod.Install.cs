// The public API of the C# SDK of lip (package Lip.Sdk, assembly Lip.Core): namespace
// Lip.Core.Mcmod.Install.
//
// The files of prot/sdk/csharp/ are the normative API of the C# SDK: the public types and
// members that carry out what the clients of the SDK need (the lip command-line program, and the
// capabilities that the launchers LeviLauncher and LeviLauncher-Android need of all SDKs of lip),
// with every public type that their signatures reach. A public type or member of Lip.Core that
// these files do not declare is not part of the API (prot/lip-protocol.7.scd). What the SDK does
// is defined by the other pages of prot/; the doc comments name them.
//
// Convention: declarations only. Every member with a body has the body `=> throw null!;`;
// initializers of fields and properties are left out, and so is `async` (a method that returns
// Task or ValueTask is asynchronous). Of the attributes, only those that change how the API is
// called (nullability, [Flags], [Obsolete]) are kept. A type lists its public properties and
// fields, but of its methods and constructors only those that are part of the API; a class
// none of whose constructors is part of the API lists an internal one, so that it gets no
// default one.

using Lip.Core.Infrastructure;
using Lip.Core.Mcmod.Lock;
using Lip.Core.Sources;
using System.Collections.Concurrent;
using System.Globalization;
using System.IO.Abstractions;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Encodings.Web;
using System.Text.Json.Nodes;
using System.Text.Json;
using System.Text;

namespace Lip.Core.Mcmod.Install;

/// <summary>
/// Thrown when an asset of a package cannot be obtained (prot/lip-workspace.7.scd, "Installing
/// and uninstalling" step 2). Name and Version: the package, as messages name it. IssuesUrl:
/// where to report a problem of the package to its author, when known.
/// </summary>
public class AssetUnavailableException : McmodInstallException {
  // No public constructor.
  internal AssetUnavailableException() => throw null!;

  public string Name { get; }

  public string Version { get; }

  public string? IssuesUrl { get; }
}

/// <summary>
/// Thrown when installing or uninstalling a package fails (prot/lip-workspace.7.scd, "Installing
/// and uninstalling"). Failures detected while planning leave the workspace untouched.
/// </summary>
public class McmodInstallException : Exception {
  // No public constructor.
  internal McmodInstallException() => throw null!;
}
