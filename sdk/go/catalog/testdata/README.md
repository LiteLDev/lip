# Catalogue test data

Real files of version 5 of the API of levimc.org, kept byte for byte as levimc.org served them on
2026-12-15 at 04:17 UTC (`Last-Modified: Tue, 15 Dec 2026 02:49:23 GMT`), the
same build as the files of `conformance/catalog/mods/`. Do not edit them; to update them, download
them again and recompute the expected values of the tests that read them (`fixtures_test.go`,
`catalog_test.go`, `detail_test.go`, `index_test.go`).

| File | URL |
|---|---|
| `index.json` | `https://levimc.org/api/v5/mods/index.json` |
| `<id>/index.json` | `https://levimc.org/api/v5/mods/<id>/index.json`, for `github.com/IceBlcokMC/PLand`, `github.com/LiteLDev/Arke`, `github.com/LiteLDev/LegacyScriptEngine` and `github.com/ZMBlocks/LSE_Waila` |

The shared conformance fixtures of the catalogue, LeviLamina's file included, are read from
`conformance/catalog/` and not copied here.
