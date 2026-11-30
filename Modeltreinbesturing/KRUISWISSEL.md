# Kruiswissel (Engelse wissel 13/10) - wat vaststaat en wat niet

Dit bestand is de bron van waarheid voor de kruiswissel-standen. NIEUWE SESSIES: eerst lezen,
en nooit een wisselstraat "spiegelen" of afleiden zonder dit te controleren.

## Vaste feiten (door Marco vastgesteld, veldgetest)
- De Engelse wissel heeft twee onafhankelijke motoren: Adres 13 (StandAdres) en Adres 2 = 10
  (StandAdres2). Per rijweg een eigen, soms gemengde combinatie; er is GEEN vaste polariteitsregel
  (`Adres2OmgekeerdePolariteit` is vervallen en wordt niet meer gebruikt).
- Melder 24 is de kruiswissel-sectie en hoort bij de blokken 3, 4 en 7 tegelijk.
  De sectie heeft een eigen rijstroom-adres (Dinamo-blok 8, `Kruiswissel.RijAdres`).
- Blok 3/4 en blok 1/2 vormen elk een gesloten lus via de kruiswissel.
- Marco, 10-10-2026: vanuit blok 3 is de rit naar blok 7 *vooruit* en de rit naar blok 4
  *achteruit* (baanindeling). Zie BUG #49: dit staat nu per relatie in `BlokRelatie.RijrichtingVooruit`.

## Standen in de wisselstraten (project testbaan-v24, 10-04-2026)
Stand: 0 = rechtdoor, 1 = afbuigend. Kruiswissel = (motor 13, motor 10).

| Rit | Wissels | Kruiswissel | Herkomst |
|---|---|---|---|
| 7 -> 3 | wissel 5 = 0 | (1, 1) | veldgetest door Marco |
| 4 -> 3 | wissel 5 = 0, wissel 14 = 1 | (0, 0) | veldgetest door Marco |
| 3 -> 4 | wissel 2 = 0 | (0, 0) | herkomst niet vastgelegd (v20, vermoedelijk door Marco) |
| 3 -> 7 | wissel 5 = 0 | (1, 1) | **door Claude toegevoegd als spiegel van 7 -> 3 (BUG #23) - NIET veldgetest** |
| 7 <-> 1 | onbekend | motor 13 = 0, motor 10 = 1 | bekend uit eerdere sessie, nog niet in een wisselstraat (BUG #24-26) |

## Waarnemingen 10-10-2026 die de spiegel-aanname tegenspreken (BUG #48)
- Rit vanuit blok 3 met kruiswissel (1,1) (bedoeld 3->7): eerste testrit reed naar blok 4; tweede
  rit bleef op de tongen staan met kortsluiting in blok 8; na omzetten naar (0,0) reed de loc blok 7 in.
- Rit met (0,0) (bedoeld 3->4): de loc reed naar blok 7 (spookmelding).
- Dit past bij: vanuit blok 3 (richting vooruit) geeft (0,0) toegang tot 7 en (1,1) tot 4,
  terwijl 7->3 (1,1) en 4->3 (0,0) veldgetest zijn. De rit naar 4 is volgens Marco achteruit, dus de
  richting waarin blok 3 de kruiswissel verlaat verschilt en de stand van de rit 3 -> x hoeft niet gelijk
  te zijn aan die van x -> 3. NOG NIET BEWEZEN: eerst fysiek testen (kruiswissel handmatig zetten,
  loc in blok 3 in de juiste richting laten rijden) en dan dit bestand aanvullen.

## Regels voor wijzigingen
1. Een kruiswisselstand in een wisselstraat pas als "veldgetest" markeren als Marco het fysiek bevestigd heeft.
2. Nooit een omgekeerde rit afleiden uit de heenrit (een lus gebruikt de kruiswissel in een andere richting).
3. Rijrichting (vooruit/achteruit) hoort bij de relatie en is net zo belangrijk als de stand.


## Baanverkenner
De Baanverkenner meet rijrichting per melderovergang; `Beheren -> Baankaart vergelijken` kan daaruit lege `RijrichtingVooruit`-velden invullen (BUG #53). Kruiswissel-/wisselstanden uit de verkenner worden NIET automatisch overgenomen; jouw vastgestelde stands blijven leidend.

## Uit de Koploper-export testbaan_002 (Marco, 10-10-2026; bron: Koploper_export_testbaan_002.xlsx, NIET veldgetest door Claude)
Welke blok-overgangen gebruiken welke melder (Koploper-blokken 1-7, niet de Dinamo-blokken):
- Melder 24: 1 -> 4, 4 -> 1, 4 -> 3, 7 -> 1, 7 -> 3 (dus niet 3 -> 4 of 3 -> 7).
- Melder 129: 1 -> 2, 1 -> 4, 4 -> 1, 7 -> 1.
- Melder 14: 2 -> 3, 4 -> 3, 7 -> 3 (14 hoort bij blok 3, aan de kruiswissel-kant).
- Melder 8: 1 -> 4, 3 -> 4, 5 -> 4 (8 hoort bij blok 4); melder 21: 1 -> 7, 3 -> 7, 6 -> 7 (blok 7).
- Wissels in Koploper: 1, 2, 5, 6, 9, 10 (hoort bij 13), 13, 14.
Gevolgtrekking (voorlopig): melder 24 wordt ook voor blok 1 gebruikt (niet alleen 3, 4 en 7) en melder 129 hoort bij blok 1. De kruiswissel heeft vier benen: kant 8/21 (blok 4/7) en kant 14/129 (blok 3/1); de motoren 10 en 13 bepalen welk been bij welk been hoort. Het beschikbare vervolg vanaf melder 24 hangt dus af van de ingangskant en de motorstanden (zie BUG #71, punt 2).

## Marco 10-10-2026 17:12
- Melder 24 zit aan de afbuigende poot van wissel 14 (wissel 14 afbuigend: melder 8 <-> melder 24; rechtdoor: melder 8 <-> melder 17). De loc past helemaal in de melder-sectie van 24.
## Afgeleid uit het log 16:40-17:01 (hypothese, NIET veldgetest)
- 21 -> 24 -> 14 en 14 -> 24 -> 21 lukken met motor 13 en 10 beide rechtdoor.
- 8 -> 24 -> 14 lukt alleen met motor 13 afbuigend (16:48:29); met 13 rechtdoor (ook met 12 of 15 erbij) volgt kortsluiting. 14 -> 24 -> 8 (16:59-17:00) lukte met 13 afbuigend.
- 21 -> 24 -> 129 lukte met motor 10 afbuigend.
- Conclusie: het vervolg na melder 24 hangt af van de kant waar de loc binnenkwam EN de standen van motor 13 en 10 (Engelse wissel met vier benen).

## Marco 10-10-2026 17:56
- De kruiswissel (motoren 13 en 10) ligt IN de sectie van melder 24. De loc fysiek "terugschuiven naar melder 24" is dus maar een paar cm in die sectie: hij staat dan nog (deels) op het kruiswissel.
- Hypothese uit het log 17:18-17:54 (NIET veldgetest): motor 13 rechtdoor verbindt 21 <-> 14, motor 13 afbuigend verbindt 8 <-> 14 (melder 24 ertussen). Een loc die vanaf 8 in 24 komt en naar 14 wil, heeft dus 13 afbuigend nodig.

## Marco 10-10-2026 18:09 - ingangskant
Marco bevestigt dat het onthouden van de ingangskant (voorgaande melder + melder + volgende melder + wisselstand) belangrijk is. Gebouwd als BUG #74 (`Baankaart.Doorgangen`). Voor de kruiswissel in sectie 24: de verkenner leert uit de gereden ritten welke ingangskant bij welke stand hoort en kiest die stand voor de eerste stap bij het terugnavigeren; bewijs ontbreekt = niets veranderen. Nog niet getest op de baan.

## Referentie motor 13 en 10 voor een rit door melder 24 (BUG #85, 11-10-2026; bron: baankaart 11:03 en logs 10-10 16:40-17:01; NIET veldgetest door Claude)
Benen (melders van 24 af naar buiten): blok 1: 129 - 10 - 9 - 1 | blok 3: 14 - 13 - 5 | blok 4: 8 - 15 - 16 | blok 7: 21 - 29 - 30. (Melder 10, 9 en 13 hier zijn BEZETMELDERS, niet de motoren.)

| Rit door 24 (beide richtingen) | Motor 13 | Motor 10 | Status |
|---|---|---|---|
| 14 <-> 21 | rechtdoor | rechtdoor | bewezen (13 afbuigend is ook eens gezien, niet nodig) |
| 14 <-> 8 | afbuigend | vrij (beide gezien) | bewezen |
| 129 <-> 21 | rechtdoor | afbuigend | bewezen |
| 129 <-> 8 | onbekend | onbekend | nog nooit gereden: eerst meten, niets afgedwongen |

De standen in de Modeltreinbesturing-wisselstraten (tabel hierboven, "veldgetest") spreken dit deels tegen (7 -> 3 daar (1,1), hier 14 <-> 21 (0,0); 4 -> 3 daar (0,0), hier 13 afbuigend). Beide staan er onaangepast; dit kan op een omgekeerde polariteit van de motoren wijzen, maar dat is NIET bewezen: Marco moet dit bevestigen voordat iets wordt overgenomen of gespiegeld.

## Controle in Modeltreinbesturing (BUG #91, 11-10-2026)
"Controleer mijn baan" vergelijkt de kruisstanden van de wisselstraten met de referentie hierboven en meldt verschillen (Info). Het past NIETS aan. Afwijkend op testbaan-v24: 7 -> 3, 4 -> 3 en 3 -> 4; de door Claude gespiegelde 3 -> 7 (0,0) komt wel overeen met de referentie. Wacht op bevestiging van Marco welke bron klopt.

## Marco 16-10-2026 17:55 + log 17:27-17:50 (BUG #165) - NIET veldgetest door Claude
- 24 -> 8 (vooruit) en 8 -> 24 (achteruit) vragen motor 13 afbuigend EN wissel 14 afbuigend (melder 24 zit aan de afbuigende poot van wissel 14; Marco 10-10 17:12). Met alleen motor 13 afbuigend volgt kortsluiting in blok 4 (17:27:40); met wissel 14 erbij lukt het (17:36-17:37, lus 24-8-15-16-5-13-14-24).
- 15 -> 8 -> 24 -> 14 (achteruit, wissel 14 afbuigend) vraagt vóór het inrijden van 24 motor 13 afbuigend; met motor 13 rechtdoor blijft de loc op 24 hangen (17:43) of geeft kortsluiting (17:47, 17:50).
- Hypothese (past bij alle bewezen standen, NIET bewezen): Engelse wissel = dubbele wissel; motor 13 kiest de oostkant (rechtdoor = 21, afbuigend = 8), motor 10 de westkant (rechtdoor = 14, afbuigend = 129). Dan geldt 14<->21 = (10 r, 13 r), 14<->8 = (10 r, 13 a), 129<->21 = (10 a, 13 r) en zou 129<->8 = (10 a, 13 a) zijn. Alleen de eerste drie zijn gereden.
- De kaart legde standen vast die de wissels niet hadden (ZetConfiguratie slaat een motor over als de loc op de kruiswissel staat). Dat is gerepareerd (`WerkelijkeStand`); oudere kaarten kunnen nog zulke ruis bevatten.

## Marco 14-11-2026 11:52 (vastgesteld door Marco)
- Melder 24 is de kruiswissel.
- Van melder 14 naar 24 met de overloop 5/6 rechtdoor: de loc komt op de "onderste poot" van de kruiswissel (melder 24).
- Van melder 14 met de overloop 5/6 afbuigend: de loc komt in melder 129; staat wissel 9 dan afbuigend, dan komt hij ook op de kruiswissel, maar op de
  "rechterpoot". Dat is een omweg naar de kruiswissel.
- Marco 12:08: "wissel 9 moet afbuigend staan als je via 5/6 afbuigend van 14 naar 24 rijdt via 129". De verkenner zag met de Dinamo-commando's juist
  'afbuigend' -> melder 4 en 'rechtdoor' -> kruiswissel: wissel 9 is dus omgekeerd aangesloten, zoals wissel 6 (BUG #418, eenmalige aanpassing).

## Marco 17-11 08:15
- Er zit geen keerlus in de baan. Melder 129 bestaat uit de twee wissels 6 en 9.
- Vanuit 14 de kruiswissel bereiken: wissel 5 rechtdoor = de ene poot (direct); wissel 5 (+6) afbuigend en wissel 9 afbuigend (op de baan) = de andere poot, via 129.
- Hardwarelogs 4-14 nov: 10 -> 129 met wissel 9 naar de kruiswissel en motor 10 rechtdoor gaf 61 keer kortsluiting, met motor 10 afbuigend 1 keer. Dus vanaf 129 moet motor 10 afbuigend.

## Nieuw blokkenschema na 'vervangen' (BUG #450/#456, 30-11-2026; NIET getest op de baan)
- Na het vervangen van het blokkenschema (Marco 29-11 19:35) is **blok 8 alleen melder 24** (de kruiswissel, Dinamo-blok 8). Melder 24 zit niet meer in
  blok 3, 4 en 7. De oude wisselstraten (o.a. 7 -> 3 met (1,1)) zijn daarbij vervangen door de wisselstraten uit de verkenning.
- Bewijs uit de verkenning van 29-11 (kaart 18:43, doorgangen door 24):
  - 21 -> 24 -> 14 en 14 -> 24 -> 21: 10x gereden met motor 13 en 10 rechtdoor.
  - 21 -> 24 -> 129 en 129 -> 24 -> 21: 12x gereden, altijd met motor 10 afbuigend, motor 13 rechtdoor.
  - 21 achteruit met motor 13 afbuigend: kortsluiting (kortsluitproef: "21|Achteruit|13|False", #445). Ook de rit in Modeltreinbesturing van 29-11 18:54:22
    (oude wisselstraat 7 -> 3 met (1,1)) gaf kortsluiting in blok 8. De oude regel "7 -> 3 = (1,1) veldgetest 10-10" klopt dus niet met de huidige aansluiting.
  - 24 <-> 8 (blok 4) is in deze verkenning NIET gereden (wissel 14 afbuigend werd alleen vanaf 17 geprobeerd: kortsluiting). Volgens 16-10 vraagt die poot
    motor 13 afbuigend en wissel 14 afbuigend. Er komt daarom (nog) geen relatie/wisselstraat 8 <-> 4; de verkenner meldt nu "Kruiswissel bij melder 24: aan de
    ene kant 2 poten bekend, aan de andere kant maar 1".
- De import maakt de wisselstraten vanuit blok 8 per herkomst (Wisselstraat.ViaBlok): 8 -> 3 komend uit 7 = (13 r, 10 r); 8 -> 9 komend uit 7 = (13 r, 10 a);
  8 -> 7 komend uit 3 = (13 r, 10 r); 8 -> 7 komend uit 9 = (13 r, 10 a). Getest in Tools/CompileCheck (Kruis456Test) met de kaart van 18:43 in een leeg schema.
- Treinroute: rijdt een trein blok 8 in, dan wordt de uitgang al gekozen en worden wissels en motoren daarvoor gezet vóór de loc op de kruiswissel staat; op
  de kruiswissel zelf worden de motoren nooit omgezet (alleen een waarschuwing in het log).
