#!/usr/bin/env bash
# Builds lip into bin/ and packages it into dist/ as it is released. Usage: package-cli.sh RUNTIME
# VERSION. CURSEFORGE_API_KEY, when set, goes into the build.
set -euo pipefail

runtime=$1
version=$2
name=lip-$version-$runtime

dotnet publish cli/Lip.Cli \
  -o bin \
  -r "$runtime" \
  --self-contained \
  -p:DebugType=embedded \
  -p:Version="$version" \
  -p:CurseForgeApiKey="${CURSEFORGE_API_KEY:-}"
unset CURSEFORGE_API_KEY

mkdir -p dist
case $runtime in
  linux-*) tar -cJf "dist/$name.tar.xz" -C bin . ;;
  osx-*) (cd bin && zip -qr9 "../dist/$name.zip" .) ;;
  win-*)
    # shellcheck disable=SC2016
    NAME=$name VERSION=$version ARCH=${runtime#win-} pwsh -NoProfile -NonInteractive -Command '
      $ErrorActionPreference = "Stop"
      Compress-Archive bin/* "dist/$env:NAME.zip"
      ./cli/packaging/wix/build.ps1 -Version $env:VERSION -Arch $env:ARCH -BinDir bin -OutDir dist
    '
    ;;
  *)
    echo "::error::$runtime is no runtime of lip."
    exit 1
    ;;
esac
ls -l dist
