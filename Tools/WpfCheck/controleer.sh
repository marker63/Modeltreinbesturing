#!/bin/bash
# BUG #466 (Marco 30-11 15:42: "Ik heb van de week te hard geroepen dat er geen builderrors meer voorkwamen, nu weer 1"):
# compileert de WPF-programma's (Modeltreinbesturing en Baanverkenner) hier op Linux, met de WPF-referentiebestanden van Marco's pc
# (map C:\Program Files\dotnet\packs\Microsoft.WindowsDesktop.App.Ref\8.0.x\ref\net8.0, hier in $WPFREF, standaard /home/claude/wpfref).
# De XAML wordt omgezet naar velden + InitializeComponent (genereer_xaml.py); bindingen en stijlen worden NIET gecontroleerd, wel alle C#-code,
# de x:Name-velden en of elke event-handler uit de XAML bestaat. Uitvoer: "WPF OK" of de fouten.
set -e
cd "$(dirname "$0")"
WPFREF=${WPFREF:-/home/claude/wpfref}
[ -f "$WPFREF/PresentationFramework.dll" ] || { echo "WPF-referentiebestanden ontbreken in $WPFREF"; exit 2; }
fout=0
for P in Modeltreinbesturing Baanverkenner; do
  python3 genereer_xaml.py ../../$P gen/$P > /dev/null
  if ! dotnet build $P.WpfCheck.csproj -p:WpfRef="$WPFREF" -v q -nologo 2>&1 | grep -E "error|warning CS" | grep -v "CS8" | sort -u > /tmp/wpfcheck_$P.txt; then :; fi
  if grep -q " error " /tmp/wpfcheck_$P.txt; then echo "== $P: FOUTEN"; grep " error " /tmp/wpfcheck_$P.txt | sed 's#.*/\(\(Modeltreinbesturing\|Baanverkenner\)[^/]*/[^(]*\)#\1#' | cut -c1-250; fout=1; else echo "== $P: OK"; fi
done
[ $fout = 0 ] && echo "WPF OK"
exit $fout
