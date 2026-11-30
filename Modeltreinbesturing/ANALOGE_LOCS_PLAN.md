# Plan: analoge locs via Dinamo (onderzoek 29-11, nog geen code)

Bronnen: Dinamo Interface Specificatie 3.2 (§3.2 analoog, blokbesturing, Copy/Link, Unlink, Kickstart)
en Handleiding DinamoConfig 1.4 (§5.2 Analog, HFI-level, PWM-Multiplier).
Alles hieronder is **nog niet getest op de baan**.

## Vaste regel (Marco 29-11 18:32)
In één blok staat NOOIT meer dan één loc. Een blok is dus óf analoog (met één analoge loc) óf DCC.
Dit sluit precies aan bij Dinamo: "geen combinatie van verschillende types tegelijkertijd in één blok".

## 1. Wat Dinamo kan (uit de specificatie)
- Een blok staat in analoge of in DCC-modus. Een analoog commando naar een DCC-blok schakelt het naar
  analoog (DCC-pakketten gewist); een DCC-commando naar een analoog blok schakelt het naar DCC
  (analoge snelheid 0, HFI uit). Een blok kan ook stroomloos (Power-off).
- Snelheid analoog: `(010000B)(bbbbbbb)(1SSSSSS)[(AAAAAAA)]`, met polariteit:
  `(010001B)(bbbbbbb)(PSSSSSS)[(AAAAAAA)]`. S = 0..63 (pulsbreedte), P = polariteit = rijrichting,
  A = optionele massatraagheid in 1/60 s per stap. Tijdens het optrekken/afremmen stuurt Dinamo
  snelheidsgebeurtenissen terug.
- Licht: HFI (hoogfrequent) geeft permanente verlichting; aan/uit per blok, het niveau is globaal.
- Kickstart (011110B): extra duwtje voor motoren die moeilijk aanlopen; alleen in analoge modus.
- PWM-frequentie (PWM-Multiplier in DinamoConfig): 2 = 160 Hz, 4 = 320 Hz; lager = meer koppel bij
  lage snelheid.
- Copy/Link: met een permanente link krijgt het bestemmingsblok elk commando van het bronblok,
  identiek en synchroon. Unlink-up met Z-vlag maakt de bovenliggende blokken leeg en stroomloos,
  maar niet het blok zelf. Een willekeurig commando naar het bestemmingsblok verbreekt de link.

## 2. Hoe het programma een analoge loc laat rijden
Bij DCC krijgt de loc zijn opdracht via het adres; bij analoog rijdt alles wat in het blok staat.
Daarom gaat de spanning met de loc mee:
1. **Reserveren**: de analoge loc mag alleen een blok in dat vrij is (geen loc, geen reservering).
   Een blok met een DCC-loc wordt nooit analoog gemaakt (anders rijdt die DCC-loc niet meer of
   bromt hij), en omgekeerd krijgt een blok met de analoge loc nooit een DCC-commando
   (dat zet hem abrupt stil).
2. **Volgend blok koppelen**: vóór de loc de blokscheiding bereikt, wordt het volgende blok met een
   permanente link aan het huidige gekoppeld. Beide blokken geven dan precies dezelfde spanning en
   polariteit, zodat er bij het overbruggen van de scheiding geen kortsluiting of schok ontstaat.
   Snelheidswijzigingen gaan naar het bronblok en lopen vanzelf door.
3. **Achter de loc opruimen**: zodra de melder(s) van het vorige blok vrij zijn, wordt het nieuwe
   blok de bron (unlink-up met Z): het vorige blok wordt leeg en stroomloos en is weer beschikbaar,
   ook voor DCC (het eerste DCC-commando schakelt het terug).
4. **Afremmen/stoppen**: hetzelfde remplan als bij de ijking (#444), maar dan met stappen 0..63.
   De ramp doet het programma zelf (één commando per 0,4 s), of Dinamo met de A-waarde; het
   programma doet het liefst zelf, zodat het remplan exact bekend is.
5. **Richting**: rijrichting = polariteit. Per blok moet het programma weten welke polariteit
   "dezelfde kant op" is als in het buurblok (bij een omgekeerd aangesloten blok is dat P andersom).
   Dat leert het programma zelf (zie 4), net als bij de wissels; niets hard coderen.

## 3. Bezetmelding van een stilstaande analoge loc (belangrijk)
Een analoge loc op snelheid 0 trekt geen stroom en wordt dan mogelijk niet gemeld. Met HFI aan
(verlichting) loopt er wel stroom. Plan: HFI aan in elk blok waar de analoge loc staat, ook bij
stilstand. Of de melders van Marco's TM44 dat oppikken moet op de baan getest worden.

## 4. Zelf leren: polariteit per blok
- Analoge loc langzaam (lage S) over een blokscheiding laten rijden met beide blokken gekoppeld
  (zelfde P). Rijdt hij gewoon door: zelfde oriëntatie. Kortsluiting op de scheiding: het
  buurblok is andersom aangesloten; dan P omkeren voor dat blok en noteren (kennis per relatie,
  zoals RijrichtingVooruit bij DCC).
- Kortsluiting bij de scheiding door de polariteit oplossen werkt alleen als de loc stilstaat;
  dus eerst snelheid 0, dan P van het nieuwe blok omdraaien (zelfde aanpak als de kortsluitproef).
- De wisselkennis uit de baankaart (DCC-loc) blijft gewoon geldig; die hangt niet van de loc af.

## 5. Een analoge loc ijken op hetzelfde ijktraject als de DCC-loc
- Zelfde ijktraject, zelfde secties en sectielengtes; Snelheidsijking krijgt een "aandrijving":
  DCC (decoderstap) of analoog (PWM-stap 0..63 op de blokken, met de koppeling uit §2).
  Meten, Mediaan/OpSnelheid/Aanloop en het remplan blijven gelijk.
- De DCC-loc (en elke andere loc) staat tijdens de ijking in een blok dat NIET op het ijktraject ligt,
  helemaal binnen één melder (niet op een grens, want twee melders = op de grens), en dat blok wordt
  stroomloos gemaakt (Power-off). Zo kan de analoge spanning nooit bij de DCC-loc komen, ook niet bij
  het overbruggen van een scheiding. De analoge loc mag het blok van de DCC-loc nooit inrijden:
  het remplan stopt hem in het blok ervoor.
- Omgekeerd (DCC-loc ijken terwijl de analoge loc op de baan staat): het blok van de analoge loc
  stroomloos, de ijkrit eromheen.
- Stappen: een analoge loc heeft geen 126 stappen maar 64; het nuttige gebied is vaak klein (pas
  vanaf S≈10-20 begint hij te rijden). Voorstel: eerst de aanloopstap zoeken (laagste S waarbij de
  melder verandert, met en zonder Kickstart), daarna ijken in stappen van 4 tot 63.
- Analoge snelheid hangt meer af van temperatuur en belasting: na het warmrijden ijken en twee ritten
  per stap (de spreiding wordt gelogd). De uitkomst per loc: S -> cm/s, opgeslagen naast de
  DCC-ijkingen in ijken.json (met het type "analoog" erbij).

## 6. Wat er in de code moet komen (later, na akkoord)
1. DinamoHardware: `ZetAnaloog(blok, S, polariteit, traagheid?)`, `ZetHfi(blok, aan)`,
   `ZetKickstart(blok, waarde)`, `Link(bron, doel)`, `UnlinkUp(blok, schoon)`, `PowerOff(blok)` +
   logvertaling. Eerst in de simulatie (SimulatieBaan met analoge blokken en kortsluiting bij
   verkeerde polariteit / gemengde modus).
2. Loc-type (DCC/analoog) in de locgegevens; reserveringsregel "één loc per blok" hard bewaken.
3. Analoge rit-volger (§2) in Modeltreinbesturing; polariteit-per-blok leren (§4).
4. Snelheidsijking met aandrijving analoog (§5).
5. Regressietest in Tools/CompileCheck: DCC-metingen niet slechter, plus nieuwe analoge varianten.

## 7. Onzeker / op de baan testen
- Of de melders een stilstaande analoge loc met HFI zien (§3).
- Of Marco's analoge loc bij 160 Hz netjes rijdt of beter met 320 Hz (DinamoConfig).
- Of de permanente link in Marco's Dinamo-versie werkt zoals beschreven (versie in de log nakijken).
- Of er blokken met omgekeerde polariteit zijn (wordt zelf geleerd, §4).
- Of een DCC-loc in een stroomloos blok zijn instellingen behoudt (decoders doen dat normaal wel).
- Hoe de analoge loc reageert op de kruiswissel en de overloopsets (zelfde wisselkennis, maar een
  analoge loc kan bij een blokscheiding op een wissel even stroom verliezen).

## Gebouwd (BUG #458, 30-11, nog niet getest op de baan)
- Locinstellingen: keuze **Digitaal (DCC-decoder)** of **Analoog (geen decoder)**. Bij analoog zijn de stappen altijd 63 en is het decoderadres alleen een
  uniek nummer (het programma weigert een nummer dat een andere loc al heeft).
- Bloksinstellingen: "Analoge locs: dit blok is andersom aangesloten (polariteit omdraaien)", standaard uit.
- Hardwarelaag (Modeltreinbesturing.Hardware/AnaloogSturing.cs): elk snelheidscommando voor een analoge loc wordt vlak voor de hardware een analoog
  blokcommando (Dinamo "Snelheid analoog met polariteit") voor precies dezelfde blokken die een DCC-loc zou krijgen (zijn blok en het gereserveerde blok).
  Polariteit = rijrichting (met "decoder andersom" en de blokinstelling). Stop = snelheid 0 naar de blokken die hij voedde; bij het verbinden naar het blok
  waar hij staat. F0 = HFI-licht van het blok; andere functies bestaan niet.
- Regel "nooit twee locs in één blok": nooit analoge spanning naar een blok waar een andere loc staat, nooit een DCC-commando naar het blok van een analoge
  loc (dat zou hem stilzetten); beide komen dan in het hardwarelog.
- Nog niet gebouwd: polariteit per blok zelf leren (§4), Kickstart, blokken achter de loc meteen stroomloos maken
  (ze blijven op de laatste analoge snelheid tot er een DCC-loc komt of de analoge loc stopt).

## Gebouwd (BUG #460, 30-11, nog niet getest op de baan): een analoge loc ijken
- Baanverkenner, *Snelheden ijken*: keuze Digitaal/Analoog. Analoog: alle blokken van het ijktraject krijgen tegelijk dezelfde analoge snelheid (1..63) en
  polariteit (in plaats van de Dinamo-link uit §2: zelfde effect, en de blokken buiten het traject worden nooit aangeraakt). Blokken andersom en HFI-licht
  instelbaar. Eerst de aanloopstap zoeken (§5), daarna de gewone ijking (meten, remplan, sectiecontrole). Bevestiging dat er geen andere loc op het traject staat.
- Afwijkend van §5: de DCC-loc wordt niet automatisch stroomloos gemaakt (het Power-off-datagram is nog niet gebouwd); de veiligheid komt van "alleen de
  blokken van het traject" plus de bevestiging bij de start.
