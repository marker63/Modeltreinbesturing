# Feiten over de Miniworld-testbaan (bijgehouden door Claude, Marco 24-12: "bewaar al de feiten in een log op je eigen servers")

Alleen voor het analyseren van logs en rapporten. NIETS hiervan wordt in het programma hard gecodeerd (het programma blijft zelflerend).
Bron per regel tussen haakjes. Bij elke nieuwe vondst bijwerken.

## Wissels en overlopen
- Wissel 1 en 2 vormen een overloop tussen melder 12 en melder 5: beide afbuigend = 12 <-> 5 (Marco 24-12, bevestigd door #649 op de baan 24-12 14:16:
  "alle adressen afbuigend maakte de loc los; nodig bleek: wissel 1, 2 afbuigend"). Een loc in de overloop staat op de puntstukken van beide wissels
  (Marco 24-12: "dubbele kortsluiting"); één wissel omzetten helpt dan nooit.
- Wissel 5 en 6 vormen een overloop (Marco 20-10 18:32); wissel 6 is omgekeerd aangesloten (Dinamo 'afbuigend' = baan rechtdoor).
- Wissel 9 is omgekeerd aangesloten (Marco 14-11): baan afbuigend = naar de kruiswissel.
- Melder 129 bestaat uit wissel 6 en 9 (Marco 17-11). Melder 24 = Engelse wissel (kruiswissel) met motoren 10 en 13.
- Wissels 3, 4, 7, 8, 11, 12 bestaan niet; adressen 15-32 ook niet (Marco 18-10, 24-12 instellingen 1-32).
- Op de verkenning van 24-12 gevonden (log): wissel 2 na melder 16 (vooruit, vanaf 15): rechtdoor -> 5, afbuigend -> kortsluiting;
  wissel 14 na melder 8 (vooruit, vanaf 17): rechtdoor -> 15, afbuigend -> kortsluiting; wissel 9 na melder 4 (achteruit, vanaf 11): afbuigend -> 129.

## Spoor
- Geen keerlus (Marco 17-11). Melder 268, 137 en 138 bestaan niet (spookmelders bij kortsluitpieken).
- Melder 25: de loc bleef er 24-12 14:29 in beide richtingen staan (vuil spoor of slecht contact); daarna weer gewoon bereden.
- Melder 4 knipperde 24-12 14:19:53 0,4 s bij de rit 129 -> 14 (geen echte doorgang).
- De baan is erg vuil (Marco 15-12).

## Instellingen van Marco (sinds 22-12)
- Gekoppelde wissels: leeg; omgekeerd aangesloten: leeg; kruismotoren: leeg; adressen 1-32; Dinamo-blokken 1-24 (instellingen.json 24-12).
  Het programma moet de overlopen en omgekeerde aansluitingen dus zelf leren.

## Dinamo
- Een blok in kortsluiting wordt spanningsloos; de melders in dat blok melden dan niets (24-12 10:37-10:48: 11 minuten geen meldingen van blok 2).
- Dinamo probeert na een kortsluiting om de paar seconden opnieuw (kortsluiting weg / weer kortsluiting in het hardwarelog).
