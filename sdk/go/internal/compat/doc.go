// Package compat reads the files of format 3 and earlier as the package
// manager does (protocol/lip-compatibility.7.scd, "tooth.json" and
// "tooth_lock.json"):
//
//   - a tooth.json of format 1, 2 or 3 (formats 1 and 2 first read as format
//     3 by package migrate) is read, for an environment, as the format 4
//     package file "tooth.json" derives from it (Tooth.Derive);
//   - a tooth_lock.json at the root of a workspace without a state file
//     is read as the state file "tooth_lock.json" derives from it
//     (ReadToothLock, DeriveWorkspace).
//
// Errors: a *FormatError is a package format error (the tooth.json cannot be
// read for the environment). Any other error from Derive is a tooth.json the
// format 3 model cannot represent at all (a JSON null where a value is
// required); callers treat it as a failure of the operation.
package compat
