#!/bin/bash
# BUG #666: bouwt een aanpassing (map met *.csproj + *.cs, zoals Voorbeeld/) tot één DLL.
# Gebruik: bash Tools/Aanpassingen/maak.sh <map-van-de-aanpassing> <uitvoerbestand.dll>
# Daarna testen in de simulatie (Tools/Aanpassingen/Proef) en pas dan in C:\Marco\Aanpassingen zetten.
set -e
hier=$(cd "$(dirname "$0")" && pwd)
map=$(cd "$1" && pwd); uit=$2
proj=$(ls "$map"/*.csproj | head -1)
naam=$(grep -o '<AssemblyName>[^<]*' "$proj" | sed 's/<AssemblyName>//')
tmp=$(mktemp -d)
dotnet build "$proj" -c Release -o "$tmp" -nologo -v q 2>&1 | grep -E " error |warn.*CS" | grep -v "/ref/\|Baanverkenner.Kern/" || true
test -f "$tmp/$naam.dll" || { echo "BOUWEN MISLUKT"; exit 1; }
# controle: de DLL mag de Baanverkenner zelf niet meeleveren
ls "$tmp" | grep -qE '^(Baanverkenner\.Kern|Modeltreinbesturing\.Hardware)\.dll$' && rm -f "$tmp/Baanverkenner.Kern.dll" "$tmp/Modeltreinbesturing.Hardware.dll"
cp "$tmp/$naam.dll" "$uit"
echo "AANPASSING OK: $uit ($(stat -c %s "$uit") bytes, sha256 $(sha256sum "$uit" | cut -c1-16))"
rm -rf "$tmp"
