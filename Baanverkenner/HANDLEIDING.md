# Baanverkenner – handleiding

De Baanverkenner brengt je baan automatisch in kaart met één testloc. Je hoeft vooraf niets over de baan in te voeren. Het programma zoekt zelf uit:

- welke **bezetmelders** er zijn en in welke volgorde de loc ze tegenkomt, per rijrichting;
- welke **wisseladressen** er echt een wissel aansturen, waar die wissel ligt en welke stand waar naartoe leidt (alle adressen in het opgegeven bereik worden één voor één geprobeerd);
- waar de baan **doodloopt** (kopsporen, stootjukken) en waar **lussen** zitten;
- bij **Dinamo**: welk Dinamo-blok elke sectie van rijstroom voorziet;
- een **voorstel voor blokken**: aaneengesloten secties zonder wissel ertussen (en met hetzelfde Dinamo-blok).

Het resultaat is een leesbaar rapport (HTML of tekst), een logboek, en een **baankaart** (.json) die later in Modeltreinbesturing geïmporteerd kan worden.

---

## Eerst proberen zonder baan

Kies bij *Centrale* een **Simulatie-proefbaan** en klik op *Verbinden* en daarna op *Start*. De proefbaan is een ovaal met een inhaalspoor, een kopspoor met een zijspoor en nog een zijspoor. Met *Simulatie-tempo* bepaal je hoe snel het gaat. Op 20× sneller duurt een volledige verkenning een paar minuten. Zo zie je precies wat de verkenner doet, inclusief kortsluitingen en hoe hij die oplost.

## Voorbereiding op de echte baan

1. **Alleen de testloc op de baan.** Haal alle andere voertuigen weg: elke bezette melder die niet van de testloc is, verstoort de meting.
2. **Kies een goede testloc:** een losse loc zonder wagons, die betrouwbaar door wissels rijdt en op lage snelheid niet hapert.
3. **Zet de loc helemaal binnen één melder.** Die melder wordt de *startmelder*. De kant waar de loc heen rijdt als je "vooruit" geeft, is in het rapport steeds "vooruit".
4. **Blijf bij de noodstop**, zeker de eerste keer. De grote rode knop stopt direct alles en zet de verkenning op pauze.

## Instellingen

| Instelling | Uitleg |
|---|---|
| Decoderadres / rijstappen | Van de testloc. De rijstappen moeten overeenkomen met de decoder (CV29), anders reageert hij niet op het snelheidscommando. |
| Verkensnelheid | De "redelijke snelheid" van de ritten. Liever te laag dan te hoog. |
| Kruipsnelheid | Voor het precies neerzetten op een melder. |
| Adressen van / t/m | Alle adressen in dit bereik worden geprobeerd. Een groter bereik duurt langer. |
| Pauze na commando | Tijd die een wissel krijgt om om te gaan. |
| Dinamo: blokken | Blokadressen die geprobeerd worden bij het koppelen van secties aan blokken, bijv. `1-16`. |

Onder *Tijden en veiligheid* staan de wachttijden. Dit zijn de belangrijkste:

- **Max. seconden tussen melders (30):** komt er zo lang geen nieuwe melder, dan staat de loc tegen een stootjuk. Zodra er reistijden gemeten zijn, wacht de verkenner korter (3× de langste gemeten reistijd).
- **Geen melder bezet → kortsluiting na (3 s):** bij kortsluiting valt de spanning weg en daarmee ook de stroomdetectie. Heeft je baan onbewaakte stukken (wissels zonder melder) waar de loc langer "onzichtbaar" is, verhoog dit dan.

## Wat er gebeurt tijdens de verkenning

1. **Startmelder bepalen.** Bij Dinamo wordt de stand van alle melders opgevraagd.
2. **Blokkoppeling (alleen Dinamo).** Elk blok krijgt om beurten een rijcommando, tot er een melder verandert (maximaal 30 s per blok). Onderweg gebeurt dit opnieuw zodra de loc helemaal in een nieuwe sectie staat. De loc rijdt daarvoor eerst nog 1,5 s door en stopt dan. Daarna probeert hij steeds een klein stukje terug te rijden, zodat een fout blok al na een paar seconden duidelijk is.
3. **Alle wissels op rechtdoor.**
4. **Opdrachten.** Vanaf een melder in één richting:
   - eerst de **basisrit** (twee keer, ter controle), tot de loc doodloopt of weer op een bekende melder komt;
   - dan voor **elk nog onbekend adres**: omzetten, dezelfde rit, vergelijken, terugrijden, adres terugzetten.
     - Wijkt de rit af na melder X? Dan ligt daar een wissel (van de puntzijde bereden), en weet de verkenner welke stand waarheen gaat.
     - Geeft omzetten meteen een kortsluiting? Dan ligt daar een wissel die van achteren bereden wordt.
   - Elke nieuwe tak en elk doodlopend einde (andersom terug) wordt een nieuwe opdracht.
5. **Kortsluitpunten oplossen.** Loopt een basisrit op een kortsluiting, dan onthoudt de verkenner die plek en rijdt hij er voortaan niet meer overheen. Aan het eind probeert hij de plek op te lossen met de wissels die inmiddels bekend zijn, met maximaal 3 kortsluitingen per plek.

**Bij een kortsluiting** stopt alles direct (noodstop), en rijdt de loc zelf terug naar de laatste melder. Lukt dat niet, dan vraagt het programma je de loc met de hand terug te zetten.

**Onderbreken mag.** De voortgang wordt steeds bewaard. Met *Vorige verkenning hervatten* ga je later verder: zet de loc dan weer op de startmelder, met dezelfde kant vooruit.

## Het resultaat

- **Rapport bekijken:** opent het rapport in je browser: wissels (adres, ligging, standen), gereden trajecten met de wissels erin, melders met hun buren, voorgestelde blokken, kopsporen, kortsluitpunten en adressen zonder effect.
- **Rapport opslaan (HTML/tekst):** om te bewaren of te printen.
- **Baankaart opslaan:** het .json-bestand voor de latere import in Modeltreinbesturing.
- **Logboek opslaan:** alles wat er gebeurd is, met tijden.
- **Hardwarelog opslaan:** de ruwe communicatie met de centrale (zonder keepalives), handig bij problemen.

"Rechtdoor" en "afbuigend" in het rapport zijn de **commando's** die naar het adres gestuurd zijn. Is een wisselmotor omgekeerd aangesloten, dan is het fysiek andersom, maar de koppeling commando ↔ melder klopt altijd.

## Beperkingen, eerlijk gezegd

- **Wissels met ongepolariseerd puntstuk** die van achteren tegen de stand in bereden worden, geven geen kortsluiting. De loc rijdt de wissel dan stil open. De verkenner merkt dat pas op de terugweg (de loc gaat een andere kant op). Hij legt het vast als "opengereden wissel vermoed" en vraagt je dan één keer de loc terug te zetten.
- **Een adres zonder gevonden effect** is geen bewijs dat er niets op zit. Het kan ook een wissel zijn die de loc alleen van achteren passeert zonder kortsluiting, of een wissel op een stuk dat de loc niet kon bereiken.
- **Reistijden** zijn globaal. Bij Dinamo gaan commando's één per 200 ms de deur uit, dus de metingen hebben daardoor wat speling.
- **Hoe lang het duurt** hangt vooral af van het aantal adressen en melders. Reken op een paar uur voor een middelgrote baan met 32 adressen.
- Draaischijven, keerlussen met ompoolmodule en kruiswissels met een eigen rijadres zijn nog niet specifiek getest.
- **Wissels op de rit die afbuigend moeten staan:** de verkenner begint met alle wissels op rechtdoor. Moet de loc op een bepaald stuk via de afbuigende poot van een wissel rijden (bijvoorbeeld een keerlus), dan botst hij met een gepolariseerd puntstuk tegen de tong en komt er kortsluiting. De verkenner herkent dat nu ook tijdens de blokproef en meldt bij welke melder het gebeurde. Zet die wissel in dat geval met de hand in de goede stand, of start de verkenning zo dat dat stuk er later pas bij komt.
- **De centrale meldt de werkelijke stand van de wisselmotoren niet terug.** "Alle wissels op rechtdoor" betekent dat het commando verstuurd is, niet dat de stand gecontroleerd is. Heeft iemand een wissel met de hand omgezet, controleer hem dan voor de start.

## Waar zet je de loc bij de start?
Zet de loc bij de start van een verkenning op de melder die op de tekening **linksonder** moet komen (bij de testbaan: melder 5). Het programma weet niet hoe de baan er echt uitziet; zo weet de tekening uit de verkenning (zie hieronder) toch hoe hij moet liggen. (Optie 6 "rondrijden" is weggehaald, BUG #622.)

## Tekening uit de verkenning (BUG #635, nieuw 24-12, nog niet getest op de baan)
In Modeltreinbesturing, in het baanontwerp (bewerken), staat de knop **"Tekening uit verkenning..."**. Die maakt op een **nieuw tabblad** een eerste tekening: per melder een lijn met het meldernummer en het blok, de wissels met hun adres, en korte lijnen voor de wissel- en kruisingsstukken. De bestaande tekening blijft staan.
- Alleen de **verbindingen** zijn zeker (welke sectie aan welke vastzit, welke wissel waar ligt). De **vorm** is berekend uit de rijtijden; bochten en de echte ligging kloppen niet. Versleep lijnen en wissels daarna met de hand.
- Bij de vraag "welke melder linksonder?" staat de melder waar de loc bij de start van de verkenning stond al ingevuld.
- Waar de verkenning twijfelt (welke poot rechtdoor is, omgekeerd bedraad, welke motor van de kruiswissel waar zit) kiest het programma wat het beste past bij de routes die de verkenning echt gereden heeft (de tekeningcontrole). Wat dan nog niet klopt, staat in de melding na het maken en in "Baan controleren".
- Een kruiswissel (zoals 24 met motor 10 en 13) wordt als twee gewone wissels getekend; vervang die door het symbool Engelse wissel.
- De blokken staan maar op één tabblad. Het programma vraagt of ze mee moeten naar de nieuwe tekening; kies "Nee" om eerst alleen te kijken.

## Melderschema
Met de knop "Melderschema tonen" (en onder het blokkenschema in het rapport) zie je alle gevonden melders als punten met hun gereden verbindingen. Het gele blokje op een lijn is de wissel en stand die daar hoort; oranje melders hebben drie of meer buren (kruiswissel of splitsing). Dit werkt ook als de bloknummers nog niet bekend zijn. De plaatsing is automatisch en klopt dus niet met de afstanden op de baan.

## Automatische tussenstand (vanaf 18-10)
Tijdens een verkenning worden elke 10 minuten en aan het einde automatisch het baanrapport (txt en html), de baankaart, het logboek en de hardwarelog weggeschreven naar `C:\Marco`. In `LAATSTE.txt` staat welke set de nieuwste is. Instelbaar in de instellingen (`AutoTussenstandMinuten`, 0 = uit, en `AutoTussenstandMap`).

## Rijregelaar (handbediening, nieuw 29-11, nog niet getest op de baan)
Knop **Rijregelaar…** onder 1. Verbinding (eerst verbinden). Er opent een apart venster:
- **Loc**: decoderadres en rijstappen (beginwaarde uit 2. Testloc). Een andere loc: vul het adres in en klik op *Overnemen*; de vorige loc wordt eerst stilgezet.
- **Schuifregelaar**: omhoog = vooruit, omlaag = achteruit, in het midden = stilstand. Toetsen: pijltje omhoog/omlaag = één stap, PageUp/PageDown = grotere stap, spatie = stop.
- **Stop (midden)** zet de loc stil met voorrang; **NOODSTOP** haalt via de centrale overal de rijspanning weg.
- **Locfuncties**: *Licht (F0)* en F1 t/m F28 als aan/uit-knoppen.
- Alle commando's gaan naar **alle Dinamo-blokken** uit 4. Dinamo → Blokken, zodat de loc overal rijdt, ook over blokgrenzen. Dinamo verstuurt één bericht per 0,2 s: met 8 blokken staat een nieuwe stand na ongeveer 1,6 s in het laatste blok. Bij doorschuiven worden oude, nog niet verstuurde standen weggegooid, zodat er geen achterstand ontstaat.
- Tijdens een verkenning of controle is de regelaar geblokkeerd (de verkenner bestuurt dan de loc). Bij het sluiten van het venster stopt de loc.

## Snelheden ijken (nieuw 29-11, nog niet getest op de baan)
Knop **Snelheden ijken…** onder 1. Verbinding. Per rijstap wordt de werkelijke snelheid van de loc gemeten.
1. **Loc**: decoderadres, rijstappen en de schaal (standaard 1:87, H0).
2. **Ijktraject**: vul de blokken in (bijv. 10-12) en klik op *Secties ophalen uit de baankaart*. De melders van die blokken komen in rijvolgorde in de lijst ('vooruit' = van boven naar beneden). Vul per sectie de **lengte in cm** in (langs het spoor, van scheiding tot scheiding). Kies een recht stuk zonder wissels, met minstens 4 secties; stootjukken aan de einden mogen.
3. **Meten**: standaard **Automatisch** (werkwijze uit Koploper): beginnen bij stap 6 (die rijdt zeker), dan stap voor stap omlaag tot de loc op schaal 10 km/h of langzamer rijdt (of niet meer rijdt), daarna vanaf stap 7 omhoog tot de hoogste stap. Beginstap, ondergrens en stapgrootte zijn in te stellen (bij 126 rijstappen standaard stap 27, per 4). Zet je *Automatisch* uit, dan meet hij de rijstappen uit je eigen lijst (bijv. 14-28). Verder: het aantal ritten per stap (2 = heen en terug), de kruipstap en hoe ver de loc bij het parkeren van het eind wegblijft.
- De loc kruipt eerst naar het begin van het traject. Daarna rijdt hij per stap heen en weer; de tijd tussen het bezet worden van twee opeenvolgende secties is de tijd over die sectie (de lengte van de loc telt niet mee). De eerste sectie is aanloop.
- **Snel stoppen** (BUG #476, standaard aan, alleen bij een DCC-loc): zodra de loc de voorlaatste sectie inrijdt, staat hij direct stil (Dinamo-noodstop,
  ongeveer een seconde voor de hele baan, en snelheid 0). Daarna kruipt hij naar het eind. Zo tellen bij elke stap alle secties tot de voorlaatste mee,
  ook bij hoge stappen en een decoder met een lange remvertraging. Zet het vinkje uit voor het geleidelijk afremmen hieronder.
- Zonder snel stoppen (en bij een analoge loc): in de voorlaatste sectie remt de loc geleidelijk af naar de parkeerstap (de beginstap, nooit hoger dan de kruipstap): uit de lengte van de sectie en de gemeten snelheden berekent het programma de remtijd en verdeelt de tussenstappen daarover (bijv. 14 > 13 > ... > 5 over 90 cm). In het logboek staat per rit het remplan. Zodra de loc de laatste sectie inrijdt, stopt hij direct. Remt de loc bij hoge stappen te traag af, dan begint het afremmen bij de volgende stappen een sectie eerder; kan dat niet meer, dan stopt de ijking (remweg te lang voor dit traject).
- Het resultaat (km/u op schaal, vooruit, achteruit en gemiddeld; per sectie en met een controle per sectie) staat rechts en wordt automatisch bewaard in `%AppData%\Modeltreinbesturing\Ijking\snelheidsijking_loc<adres>.json` (voor Modeltreinbesturing, later) en als tekst.
- Tijdens de ijking zijn de rijregelaar en het starten van een verkenning geblokkeerd.

### Snelheden afdrukken (BUG #474, nieuw 1-12, nog niet getest)
Rechts onder het resultaat staat **Snelheden afdrukken…**. Dat drukt alleen een lijst af: per rijstap de snelheid vooruit, achteruit en gemiddeld in
km/u op schaal (hele km/u, '-' = niet gemeten), met daarboven de loc, het aantal rijstappen, de schaal en de datum van de ijking. Het gaat om de ijking die
in het venster staat; is er nog niets gemeten, dan om de bewaarde ijking van de loc in het adresveld. Kies als printer 'Microsoft Print to PDF' om er een
PDF van te maken die je kunt doorsturen.

### Een analoge loc ijken (BUG #460, nieuw 30-11, nog niet getest op de baan)
Kies bij **1. Loc** *Analoog (geen decoder)*. In plaats van het decoderadres vul je het **locnummer** in (het nummer uit de locinstellingen van
Modeltreinbesturing). De rijstappen zijn dan altijd 1-63: dat is de analoge rijspanning die Dinamo op een blok zet (de polariteit is de rijrichting).
- Alleen de blokken van het ijktraject krijgen analoge rijspanning, **allemaal tegelijk met dezelfde spanning en polariteit**. Zo rijdt de loc zonder
  kortsluiting of schok over de blokscheidingen. Andere blokken worden niet aangeraakt. Is een blok van het traject andersom aangesloten, vul het dan in bij
  *Blokken andersom* (meestal leeg; merk je het aan een kortsluiting op de scheiding, dan weet je welk blok).
- Bij de start vraagt het programma of er **geen andere loc** op die blokken staat (nooit twee locs in één blok).
- *Licht (HFI) aan* (standaard aan): dan loopt er ook stroom als de loc stilstaat, zodat de melder hem ziet.
- Eerst zoekt het programma de **aanloopstap**: vanaf de kruipstap steeds 2 hoger tot de loc een melder verlaat of binnenrijdt (8 s per stap). Daarmee
  kruipt hij verder. Automatisch meten begint dan bij de beginstap (standaard 24, elke stap: stapgrootte 1), nooit lager dan de aanloopstap, gaat omlaag tot de
  ondergrens of tot hij niet meer rijdt, en daarna omhoog tot 63. Een analoge loc rijdt warm anders dan koud: eerst even warmrijden, en liever 4 ritten per stap.
- Na de ijking staan de blokken van het traject analoog op 0 (stil). Het eerste DCC-commando (verkenner of Modeltreinbesturing) zet een blok vanzelf weer op DCC.
- De meetrit en de schatting van sectielengtes werken alleen met de ijking van een DCC-loc.

### Sectielengtes meten met de geijkte loc (BUG #455, nieuw 30-11, nog niet getest op de baan)
Onderaan het ijkvenster. Nodig: een ijkresultaat van de loc in het adresveld (map Ijking) en, voor de meetrit, een bewaarde verkenning met module 2.
- **Meetrit sectielengtes**: de loc rijdt alle bekende overgangen van de verkenning op één vaste lage stap (standaard 8; de stap moet in de ijking gemeten
  zijn), standaard 3 keer en in beide richtingen. De wissels worden gezet zoals de verkenning ze kent. Lengte = snelheid uit de ijking x de tijd tussen
  'melder bezet' en 'volgende melder bezet'. Een sectie telt alleen als de loc er al een hele sectie op die stap reed en de stap tot de volgende melder
  niet veranderde (geen optrekken of afremmen). Omkeren op een wissel, de kruiswissel of een korte melder doet de meetrit niet; zo'n overgang wordt
  overgeslagen. De verkenning zelf wordt niet veranderd of opgeslagen.
- **Schatting uit een verkenningslog**: zonder te rijden; kies een of meer `baanverkenner-log_*.txt`. Alleen stukken waarop de loc al een hele sectie op
  dezelfde stap reed tellen mee. De rijrichting van de decoder staat niet in het log, daarom het gemiddelde van vooruit en achteruit uit de ijking.
- Het **resultaat** is een tabel per sectie en per weg door de sectie (de twee buren; in een sectie met een wissel is rechtdoor anders dan afbuigend):
  lengte (mediaan), aantal metingen, spreiding, heen/terug en een opmerking (weinig metingen, grote spreiding, mogelijk een helling, of een melder die
  steeds te laat of te vroeg meldt). Kopsporen en secties tegen een stootjuk worden niet gemeten (er komt geen volgende melder). Het resultaat wordt
  bewaard in de map Ijking (`sectielengtes_datum_tijd.txt` en `.json`).
- **Lengtes overnemen in het ijktraject…** zet de gemeten lengtes pas in de sectielijst nadat je het overzicht hebt bevestigd.

### Treinlengte meten met de geijkte loc (BUG #471, nieuw 30-11, nog niet getest op de baan)
Onderaan het ijkvenster, onder de sectielengtes. Zelfde voorwaarden: een ijkresultaat van de loc in het adresveld en een bewaarde verkenning met module 2.
- **Hoe**: rijdt de trein op een vaste stap van sectie k naar sectie k+1, dan zijn beide melders bezet van het moment dat de kop over de grens gaat tot het
  moment dat het laatste stroomafnemende deel sectie k verlaat. Lengte = snelheid uit de ijking x die tijd (**methode 1**). Daarnaast **methode 2**:
  snelheid x hoe lang melder k bezet was, min de sectielengte van k. Methode 2 werkt alleen voor melders waarvan de lengte in het ijktraject staat
  (met het meetlint ingevuld) en is een controle: verschillen de twee methodes veel, dan klopt een sectielengte niet of meldt een melder te laat of te vroeg.
- **Alleen wat stroom afneemt** wordt gezien: de loc zelf en wagons met weerstandsassen. Zonder weerstandsassen meet je alleen de loc.
- **Vrijmeld-vertraging**: Dinamo meldt 'vrij' vaak later dan 'bezet' (afvalvertraging van de melder). Daardoor lijkt de trein te lang. Daarom meet de
  meetrit op **twee stappen** (standaard 8 en 16; beide moeten in de ijking gemeten zijn). Uit de twee snelheden worden de echte lengte én de vertraging
  berekend ("gecorrigeerd", met ± de onzekerheid). Hoe verder de stappen uit elkaar liggen en hoe meer metingen, hoe zekerer. Laat je stap 2 leeg, dan
  wordt alleen gemeld hoeveel cm elke 0,1 s vertraging scheelt.
- **Meetrit treinlengte** (BUG #472): de loc rijdt het langste stuk baan dat hij zonder omkeren kan rijden, van het ene eind naar het andere (wissels
  zoals de verkenning ze kent): heen op stap 1, terug op stap 2. Elke grens die hij onderweg op constante snelheid passeert is een meting. Zijn er na
  een rit nog geen 15 metingen (instelbaar) op die stap, dan rijdt hij nog een stuk. In de simulatie: 7 tot 9 minuten. Een grens telt pas als de
  loc al twee secties of minstens 8 seconden op de stap rijdt (optrekken); de laatste sectie (afremmen) telt niet mee.
- **Rijstroom op alle blokken** (BUG #473, idee van Marco): tijdens deze meetrit krijgen alle blokken dezelfde stap, zodat de loc nergens op een
  blokgrens kan blijven staan. Onderweg gaan er alleen commando's naar Dinamo als de stap verandert (aan het eind kruipen en stoppen). De
  "loc lijkt stil te staan"-tijd is hier aangepast aan de snelheid (4 m baan), want lange secties (zoals 140 en 144) duren op stap 8 bijna een minuut.
- **Schatting uit logs…**: zonder te rijden; kies een of meer `baanverkenner-log_*.txt` én de `hardwarelog_*.txt` van dezelfde sessie (dat bevat de
  vrij-meldingen met de tijd van Dinamo). Meestal maar op één stap, dus zonder correctie.
- Het **resultaat** (voorstel, beide methodes, per stap, alle losse metingen) wordt bewaard in de map Ijking (`treinlengte_loc<nummer>_datum_tijd.txt` en `.json`).
- **Lengte overnemen in de ijking…** zet de voorgestelde lengte, na bevestiging, in het ijkresultaat van de loc (`snelheidsijking_loc<nummer>.json`).
  In Modeltreinbesturing komt hij in de loc (Lengte) met **Ijking uit de Baanverkenner overnemen** in het locvenster. Opnieuw ijken laat een
  gemeten treinlengte staan.


## Meerdere losse trajecten (BUG #447)
Ligt een deel van de baan fysiek los van de rest (zoals het tweede traject 132-144), dan kan de loc daar niet zelf naartoe rijden. Is de verkenning of de
controle op het traject van de loc klaar en ligt er op een ander traject nog werk, dan vraagt het programma: "Zet de loc met de hand op melder X ... en klik
op OK". Daarna zoekt het de loc op dat traject en gaat het daar verder. Met Annuleren wordt dat traject overgeslagen (het staat dan als 'niet gereden' in het
verslag). Een traject waar de loc nog nooit geweest is, kent het programma niet: zet de loc daar zelf neer en hervat.

## Dinamo-configuratie uitlezen (BUG #529)
Knop **Dinamo-configuratie uitlezen** (naast "Snelheden ijken…", na Verbinden met de Dinamo). Leest in ongeveer een minuut, alleen lezend, uit:
type en firmware van de centrale, protocolversie, dipswitches, piekbelasting, opties, alle aangesloten modules (TM44/TM-H/UCCI-s, PM32, OC32) met
status en firmware, en de 64 configuratievariabelen van de centrale (actief en opgeslagen). Het rapport opent in de browser (met knop Afdrukken)
en wordt bewaard in `%AppData%\Modeltreinbesturing\Rapporten\dinamo-configuratie_<datum>_<tijd>.html`. Er wordt niets ingesteld.
De instellingen in de modules zelf (TM44: HFI, vertragingen, PWM, OCD; PM32: pulstijden; OC32) staan er nog niet in.


## Meelezen en bijsturen (nieuw 24-12, nog niet getest op de baan)
- **Venster "Overgangen en wisselstanden"** (knop naast "Melderschema tonen"): elke gereden sectieovergang met de wisselstand van dat moment (welke adressen
  afbuigend stonden), hoe vaak en wanneer het laatst. "WISSEL" in de kolom Splitsing = na deze melder in deze richting zijn verschillende uitkomsten gezien:
  daar ligt een wissel. Bovenaan: waar de loc staat, de wisselstanden nu, de geleerde overloopsets en bijzondere spoorobjecten (Engelse wissel/kruising,
  stootjuk). Ververst elke 2 seconden.
- **Feitenboek**: bij elke tussenstand komt er een bestand `feitenboek_<datum_tijd>.txt` bij: alles wat de verkenner over de baan weet, in gewone taal
  (gevonden wissels, splitsingen met de wisselstanden, overlopen, verklaarde kortsluitingen, stootjukken, plekken waar de loc niet wegkwam, de laatste 60
  wisselcommando's).
- **TOESTAND-regel**: in het logboek staat bij elke taak één regel met de plek van de loc, alle wisselstanden, de gevonden wissels, de overlopen en de tellers.
- **Stuurbestand** `C:\Marco\STUUR.txt` (de map van de tussenstanden): vóór elke taak gelezen, daarna hernoemd naar `STUUR_verwerkt_<tijd>.txt`.
  Eén opdracht per regel:
  - `OVERLOOP 1 2` - wissel 1 en 2 vormen een overloop (altijd samen om)
  - `OVERLOOP 5 afbuigend 6 rechtdoor` - idem met eigen Dinamo-standen (nodig als een van de twee omgekeerd aangesloten is, versie 692). Wordt een
    overloop geweigerd, dan staat er "NIET vastgelegd" in het logboek.
  - `STOORDER 16 vooruit 2 rechtdoor` - na melder 16 (vooruit) moet wissel 2 rechtdoor staan, anders kortsluiting
  - `VERGEET 25 achteruit doodlopend` - vergeet de waarnemingen "na melder 25 (achteruit) doodlopend" (ook een melder of `kortsluiting`)
  - `SLA OVER tekst` - sla taken over waarvan de omschrijving deze tekst bevat
  - `SCHAKEL ZONDER651=1` - zet een proefschakelaar voor deze sessie (alleen ZONDERnnn of METnnn)
  - `ZET LusDrempel 2` - een afstelwaarde veranderen (nieuw 26-12); `ZET ?` zet alle afstelwaarden in het logboek. Bekend: `LusDrempel` (3),
    `LusSessie` (6), `MisluktDrempel` (2), `ZelfZoekenMinuten` (10), `MaxTaken` (900), `DinamoHerstelSeconden` (120), `StatusSeconden` (5)
  - `ERVARING WEG` - het ervaringsgeheugen wissen (bijv. na een verbouwing van de baan)
  - `NOTITIE tekst` - alleen in het logboek
  - `STOP` - de verkenning netjes stoppen
  In het logboek staat bij elke regel wat ermee gebeurd is ("STUURBESTAND: ...").

## Aanpassingen tijdens het rijden, live status en ervaring (nieuw 26-12, nog niet getest op de baan)
- **Aanpassingen** `C:\Marco\Aanpassingen\*.dll`: Claude kan tijdens een verkenning een stukje programmacode neerzetten dat de verkenner meteen inlaadt,
  zonder te stoppen of een nieuwe zip. Zo'n aanpassing kan vóór elke taak beslissen (doorgaan, overslaan, netjes stoppen), na elke taak meekijken,
  bij een kortsluiting meekijken, de kennis verbeteren en opdrachten geven zoals in STUUR.txt. Het logboek toont "AANPASSING INGELADEN" met naam, uitleg
  en vingerafdruk. Bestand vervangen = de nieuwe versie geldt; bestand weghalen = weer het gewone gedrag. Een aanpassing die drie keer een fout geeft,
  wordt vanzelf uitgezet; de verkenning loopt altijd door. Claude test elke aanpassing eerst in de simulatie. Schermen (knoppen, vensters) kunnen zo
  niet veranderd worden; daarvoor blijft een nieuwe versie nodig.
- **Live status** `C:\Marco\baanverkenner_live.txt`: elke 5 seconden bijgewerkt met de taak, de TOESTAND-regel, de actieve aanpassingen, de
  afstelwaarden en de laatste 80 regels van het logboek. Zo kan Claude meelezen zonder op de tussenstand van 10 minuten te wachten.
- **Ervaringsgeheugen** `C:\Marco\ervaring_baanverkenner.json`: wat in eerdere verkenningen bewezen is (overloopsets, wisselstanden die kortsluiting
  geven) blijft bewaard. In een nieuwe verkenning geldt het pas weer als dezelfde wissels op dezelfde plek opnieuw gevonden zijn; op een andere baan
  wordt er dus niets van overgenomen. Wissen: `ERVARING WEG` in STUUR.txt of het bestand weggooien.

## Dinamo zelf herstellen (nieuw 26-12, nog niet getest op de baan)
Komt er 2 minuten lang geen enkele terugmelding op wisselcommando's, dan stuurt het programma eerst "Reset Fault" naar de Dinamo. Helpt dat na nog
2 minuten niet, dan sluit het de COM-poort, opent hem opnieuw en stuurt de wissels zonder terugmelding opnieuw. Pas als ook dat niet helpt (en
minstens 10 minuten na het begin) vraagt de Baanverkenner u de Dinamo uit en aan te zetten; na OK verbindt hij opnieuw. Eén terugmelding = hersteld.
In het hardwarelog staat elke stap als "HERSTEL STAP n". Tijd per stap aanpassen: `ZET DinamoHerstelSeconden 300` in STUUR.txt (0 = uit).
Zolang dit zelfherstel bezig is, vraagt de Baanverkenner niet meer na 3 minuten "Dinamo voert geen wisselcommando's uit" (versie 690, BUG #689). Lukt het
herstel niet, dan komt meteen de vraag om de Dinamo uit en aan te zetten; na 20 minuten zonder resultaat alsnog de oude vraag.

## Overgangen en wisselstanden: alleen echte wissels (26-12)
De tabel toont per overgang alleen nog de wissels die de verkenner daar echt gevonden heeft, met hun stand ("5 afbuigend, 6 rechtdoor").
"geen wissel" betekent: op dit stuk ligt (voor zover bekend) geen wissel. Adressen waar geen wissel zit, worden nergens meer genoemd.

## Nieuw in de versie van 29-12 (nog niet getest op de baan)
- **Overgangentabel**: eerste kolom "Rit" (bijv. "17 → 8 → 15 (vooruit)"), daarna kwam van / stond op / reed naar / richting. Afgeleide regels (de terugweg,
  berekend, met dezelfde wisselstanden) staan standaard uit (vinkje). Regels die er gelijk uitzien worden samengevoegd; "tegenspraak (wordt nog uitgezocht)"
  = zelfde overgang en wisselstand, toch verschillende uitkomsten. Bij kortsluitregels staat wat de kortsluitproef liet zien ("wissel 13 rechtdoor heft de
  kortsluiting op").
- **Stilvallen op een grens** (loc op twee melders, geen kortsluiting, bijv. op het hartstuk van de Engelse wissel): wordt niet meer als doodlopend of stootjuk
  vastgelegd maar als "deze wisselstand werkt hier niet" (net als een kortsluiting), en de verkenner zoekt zelf de juiste stand. Lukt rijden in geen enkele
  richting, dan zet hij met de loc stil de wissels één voor één om en probeert telkens kort te rijden (stilvalproef).
- **Melder vlak na het stoppen**: raakt een nieuwe melder bezet terwijl de loc nog op de vorige staat, dan telt die als bereikt (lus bij 29/30).
- **Loc komt niet van zijn plek**: na 10 minuten zelf proberen vraagt de verkenner u even te kijken, in plaats van te stoppen met "NIET af"; daarna krijgen
  alle overgeslagen taken weer een kans.
- **Geen 'voltooid' meer** zolang er nog een melder in een richting onverkend is.
- **Dinamo zelf herstellen** bij wisselcommando's zonder terugmelding (zie hierboven).


## Einde van de verkenning (versie 693, BUG #693)
De verkenning stopt niet meer te vroeg. Vlak voor het einde:
- is er nog geen enkele wissel gevonden, dan wordt elk doodlopend einde nog één keer gereden, en daarna vraagt het programma één keer of het spoor daar
  echt ophoudt (loc vast of spoor vuil?);
- zijn er nog taken over en komt de loc niet van zijn plek, dan zet het programma met de loc stil de wissels één voor één om (stilvalproef) en vraagt pas
  daarna of je de loc wilt nakijken (hoogstens 3 keer per verkenning).
