#!/usr/bin/env bash
# Installs the Atif.Net package in <feed> at <version> into a new console app, from that folder alone, and runs
# Program.cs against it:  .github/consumer/check.sh <feed directory> <version>
set -euo pipefail
feed=$(realpath "$1") version=$2 here=$(dirname "$(realpath "$0")")
work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT
cd "$work"
dotnet new console --output app --no-restore > /dev/null
cp "$here/Program.cs" app/Program.cs
cat > nuget.config <<XML
<configuration>
  <packageSources><clear /><add key="packed" value="$feed" /></packageSources>
</configuration>
XML
# Its own package folder: the machine's cache may hold another build of the same version.
export NUGET_PACKAGES="$work/packages"
dotnet add app package Atif.Net --version "$version" > /dev/null
dotnet run --project app
