#!/usr/bin/env bash
# Use real game and loader references, but a disposable project and persistent directory.
set -euo pipefail
cd "$(dirname "$0")/.."
export SPZ2_PATH SPZ2_SHIFTER
SPZ2_PATH=$(realpath -- "${SPZ2_PATH:?Set the Managed directory}")
SPZ2_SHIFTER=$(realpath -- "${SPZ2_SHIFTER:?Set the ShapezShifter.dll file}")
stage=$(mktemp -d)
stage=$(realpath -- "$stage")
trap 'rm -rf -- "$stage"' EXIT
mkdir -p "$stage/tests/CompanionHarness"
cp -R Actions Control Models Observation Runtime Main.cs manifest.json mapproj.{csproj,sln} "$stage/"
cp tests/CompanionHarness/*.{cs,csproj} "$stage/tests/CompanionHarness/"
cp tests/PlacementCheck.cs "$stage/tests/"

cd "$stage"
export SPZ2_PERSISTENT="$PWD/mock persistent"
dotnet build tests/CompanionHarness/CompanionHarness.csproj -c Release
dotnet build mapproj.sln -c Release -m:1
out=bin/Release/netstandard2.1
cmp manifest.json "$out/manifest.json"
test -s "$out/mapproj.dll"
test "$(find "$out" -name '*.dll')" = "$out/mapproj.dll"

for setting in SPZ2_PATH SPZ2_SHIFTER; do
    if dotnet build mapproj.csproj --no-restore "-p:$setting=" > check.log 2>&1; then
        echo "Build unexpectedly succeeded without $setting" >&2
        exit 1
    fi
    grep -Fq "Set $setting " check.log || { cat check.log >&2; exit 1; }
done
test ! -e "$SPZ2_PERSISTENT"

# Evaluate the empty setting without ever running a build that might write to /mods.
target=$(dotnet msbuild mapproj.csproj -p:SPZ2_PERSISTENT= -p:Configuration=Release -getProperty:TargetPath)
test "$target" = "$PWD/$out/mapproj.dll"
echo "Build isolation passed."

# Keep the game-dependent check separate from the standalone harness.
cd tests
cat > PlacementCheck.csproj <<'PROJECT'
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <OutputType>Exe</OutputType>
    <TargetFramework>net10.0</TargetFramework>
    <EnableDefaultCompileItems>false</EnableDefaultCompileItems>
  </PropertyGroup>
  <ItemGroup>
    <Compile Include="PlacementCheck.cs" />
    <Reference Include="mapproj" HintPath="../bin/Release/netstandard2.1/mapproj.dll" />
    <Reference Include="Core" HintPath="$(SPZ2_PATH)/Core.dll" />
    <Reference Include="Game.Core.Modding" HintPath="$(SPZ2_PATH)/Game.Core.Modding.dll" />
    <Reference Include="ShapezShifter" HintPath="$(SPZ2_SHIFTER)" />
  </ItemGroup>
</Project>
PROJECT
dotnet run --project PlacementCheck.csproj -c Release
test ! -e "$SPZ2_PERSISTENT"
