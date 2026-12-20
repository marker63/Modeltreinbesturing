# Verbeterlijst na versie 600 (test Marco 20-12)

Werkwijze (Marco 20-12): elke 10 minuten de logs in C:\Marco lezen, alles hier zetten, GEEN nieuwe versie leveren.
Pas als Marco erom vraagt: één complete, langdurig geteste versie met alle fixes (branch werk-na600).

| Nr | Gezien in log | Wat gaat er mis | Gevolg | Status |
|----|---------------|-----------------|--------|--------|
| #601 | 20-12 08:58-09:01 (Miniworld) | Na de blokproef rijdt de loc 'terug na blokproef' om weer netjes op melder m te staan. De vorige melder (waar de kruipproef net op kwam) knippert bij het wegrijden nog één keer bezet; dat telt als nieuwe melder in de rit. Daardoor stopt de rit niet op m maar rijdt door naar de volgende melder, en wordt die knipperende melder als 'via' onthouden. | Melders 5 en 16 werden overgeslagen (niet in de kaart), en daarna klopte de 'via' steeds niet (blokproef voor 5 "terug naar 14", voor 16 "terug naar 13"; echt was dat 13 en 5). Valse overgangen in de kennis, extra ritten later. | open, fix in werk-na600 |
| #602 | 20-12 08:58:37, 08:59:22, 09:01:14 | Bij die terugrit (kruipsnelheid 5) door een lange melder meldt hij na 12 s "de loc lijkt stil te staan" en stuurt naar alle blokken, terwijl de loc gewoon langzaam rijdt. | Onnodige escalatie en tijdverlies (~12 s per keer). Ook bij verkenningsritten op 25 en 27 (snelheid 12, 13 s zonder melder). | open, onderzoeken |
