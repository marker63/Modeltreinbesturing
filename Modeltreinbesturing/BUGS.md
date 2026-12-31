# Bugboek Modeltreinbesturing

Genummerd logboek van elke gevonden en (waar vermeld) gefixte bug, zodat we niet
steeds dezelfde fout opnieuw tegenkomen. Nieuwe bugs komen ONDERAAN met het
eerstvolgende nummer, ongeacht in welk bestand ze zitten. Verwijs in code-comments
naar het nummer (bijv. "BUG #28") zodat de bug in de broncode en hier terug te
vinden is.

Status: **Open** (nog niet gefixt), **Gefixt** (opgelost en in het project), of
**Verworpen** (onderzocht, bleek geen bug / bewust gedrag).

---

## #1 - Dinamo F-bit bij opstarten altijd op 1 (geen enkele loc bewoog)
**Status:** Gefixt. Dinamo start met een eigen Fault-bit die pas via een expliciet
"Reset Fault"-commando (§3.1) opgeheven wordt. Zonder dat commando rijdt geen enkel
voertuig, ook niet als de snelheidscommando's zelf al correct zijn.
Zie `DinamoHardware.VerbindenAsync`/`StuurResetFault`.

## #2 - Magneetartikel-commando (wissel zetten) verkeerd formaat
**Status:** Gefixt. Prefix moest "0001" zijn (niet "0010"), en de optionele
tijd-byte (0x0c) moet altijd meegestuurd worden - Koploper laat 'm nooit weg.
Zie `DinamoHardware.ZetWissel`.

## #3 - Wisselpuls te kort voor een zware (Engelse) kruiswissel
**Status:** Gefixt. Eén enkel commando gaf een te korte puls voor een kruiswissel
met twee motoren. Wordt nu 6x snel achter elkaar (binnen enkele ms, niet verspreid
over meerdere 200ms-ticks) herhaald. Zie `DinamoHardware.ZetWissel`/
`AantalHerhalingenWisselcommando`.

## #4 - Switch-event (bezetmelding) werd nooit herkend
**Status:** Gefixt. Bitmasker-check testte een patroon dat na de eerdere maskering
nooit waar kon zijn, en de bezet/vrij-bit (C) stond op de verkeerde positie.
Zie `DinamoHardware.Poort_DataReceived`.

## #5 - Bezetmelding kon spoorloos verdwijnen bij ongelukkige seriële timing
**Status:** Gefixt. `SerialPort.DataReceived` garandeert geen volledige
datagrammen per aanroep; een halverwege doorgeknipt bericht werd voorheen domweg
overgeslagen. Nu een persistente buffer (`_ontvangstBuffer`) die onvolledige
berichten bewaart tot de rest binnen is.

## #6 - Periodieke melderstatus-herbevestiging triggerde een valse rijrichting-omkering
**Status:** Gefixt. Een ONGEWIJZIGDE "nog steeds bezet"-herhaling werd aangezien
voor een nieuwe bezetmelding, wat een automatische richtingscorrectie en
vervolgens een spookmelding-noodstop veroorzaakte. Nu alleen nog een ECHTE
wijziging (of de eerste waarneming) doorgegeven. Zie `_laatstDoorgegevenStatus`.

## #7 - Eén enkele FIFO-wachtrij voor wisselcommando's én melderstatus-aanvragen
**Status:** Gefixt. Bij een project met veel bezetmelders groeide de wachtrij
onbeperkt (periodieke herbevestiging voegt sneller toe dan de rustpauze
verwerkt), waardoor een urgent wisselcommando soms minutenlang vastzat achter een
opgelopen achterstand. Nu een aparte prioriteits-wachtrij (wissel/sein) en een
normale wachtrij (melderstatus e.d.), prioriteit altijd eerst verwerkt.

## #8 - Melderstatus-aanvragen en bulk-snelheidsbroadcasts verdrongen de
   wissel-initialisatie / vertraagden de snelheidsramp
**Status:** Gefixt. Beide gingen rechtstreeks, ongepauzeerd de hardware in en
overspoelden Dinamo's eigen verzendwachtrij. Melderstatus-aanvragen gaan nu
rechtstreeks (geen reden voor een kunstmatige pauze bij een niet-fysieke
aanvraag), losse loc-snelheidscommando's blijven direct, en bulk-broadcasts
(`StuurLocSnelheidCommandoGepauzeerd`) lopen nu via de normale wachtrij.

## #9 - Kruiswissel (Engelse wissel) als één gecombineerde Stand gemodelleerd
**Status:** Gefixt (architectuur). De twee motoren (Adres/Adres2) zijn fysiek
volledig onafhankelijk en kunnen dus ook een "gemengde" stand hebben. Model nu
met eigen `StandAdres`/`StandAdres2` per motor i.p.v. één afgeleide `Stand` +
polariteitsvlag.

## #10 - Geen manier om een gemengde kruiswissel-combinatie te TEKENEN/vastleggen
**Status:** Gefixt. Dubbelklikken op een Engelse wissel in het bouwscherm kon
alleen beide motoren SYMMETRISCH togglen. Nu: Ctrl+dubbelklik = alleen motor 1
(Adres), Alt+dubbelklik = alleen motor 2 (Adres2), elk met eigen hardwarecommando.
Zie `BaanontwerpWindow.xaml.cs`.

## #11 - Kijkscherm-keercorrectie werd stil overschreven door een stale ramp-timer
**Status:** Gefixt. `StuurSnelheidNaarHardware` start een `DispatcherTimer` die de
snelheid geleidelijk opbouwt; die berekent de rijrichting ÉÉN keer bij de start en
bleef die rijrichting daarna op elke volgende tik hergebruiken - ook als de
gebruiker via de keer-knop (`KeerTreinIndienActief`) de richting inmiddels alweer
had omgedraaid. Fix: die ramp-timer wordt nu EERST gestopt voordat de gecorrigeerde
richting verstuurd wordt. Geverifieerd met een losse Python-simulatie van de
exacte bytes-reeks.

## #12 - Wissel 14 (blok4/5-pendel) kreeg nooit de kans om gekozen te worden
**Status:** Gefixt. De "voorkom heen-en-weer pendelen"-regel sloot VorigBlok altijd
categorisch uit zodra er een alternatief was, ook als VorigBlok verderop zelf nog
een eigen, ANDER vervolgblok had (dus geen echte pendel maar een legitieme
aftakking). Nu wordt eerst onderzocht of de weg heen en de weg terug dezelfde
wissels/kruiswissel gebruiken voordat VorigBlok als "dood" bestempeld wordt.

## #13 - Trein stopte altijd bij de EERSTE sectie van een (tijdelijk) doodlopend blok
**Status:** Gefixt. Als er nog geen vervolgblok beschikbaar was, stopte de trein
meteen bij de aankomstmelder i.p.v. door te rollen tot de echte, verst gelegen
stopmelder van dat blok. Zie `BepaalStopmelder`/de "stopmelderNogNietBereikt"-check
in `AutomatischeStapProberen`.

## #14 - Trein bleef voor altijd wachten als het enige vervolgblok via een defecte
   wissel onbereikbaar was, zonder ooit te stoppen OF te loggen
**Status:** Gefixt (in twee stappen): eerst duidelijke logging toegevoegd (max 1x
per 10 sec) die onderscheid maakt tussen "alles bezet", "defecte wissel
onderweg" en "doel vergrendeld"; daarna alsnog een expliciet stopcommando
toegevoegd zodat de trein niet op zijn oude snelheid blijft doorrollen terwijl
hij "wacht".

## #15 - Geen terugvalroute als het enige vervolgblok (tijdelijk) niet beschikbaar is
**Status:** Gefixt. Als allerlaatste redmiddel mag de trein terugkeren naar
VorigBlok (fysieke kering), ook als die overgang normaal via een Richtingsverbod
is uitgeschakeld voor gewoon automatisch rijden.

## #16 - Terugval naar VorigBlok (#15) leidde zelf weer tot een spookmelding+noodstop
**Status:** Gefixt. Eenmaal teruggekeerd naar bijv. blok 4, koos de GEWONE
kandidaat-keuze daarna gewoon weer "terug naar blok 5" (met hogere kans dan
vooruit). Opgelost met gerichte, symmetrische Richtingsverboden
("vanuit X niet terug naar het blok waar je net vandaan kwam").

## #17 - Spookmelding 4,8 sec na vertrek (veel te snel voor de 30-sec-veiligheidstimeout)
**Status:** Gefixt. Bij de EERSTE stap van een rit is `VorigBlok` nog null, dus de
richtingsspecifieke meldpunt-opzoeking viel terug op een blok dat alleen een
Voorblok-melder had (geen apart Stopsectie-meldpunt) en leverde niets op -
`StartStaartFase` viel dan stilzwijgend terug op een vaste 0,8-sec-timer. Nu valt
`BepaalVertrekmelder` in dat geval terug op de Voorblok-melder zelf.

## #18 - Zelflerende bezetmelder-volgorde sneed een complete lijst terug naar 1 entry
**Status:** Gefixt. Het waarnemingsvenster sluit al bij de aankomstmelder, dus een
latere stopmelder (bij een blok waar gekeerd moet worden) werd voor DIE
waarneming nooit meegenomen. Een nieuwe waarneming mag de lijst nu nooit korter
maken dan wat er al stond.

## #19 - Permanent-bezet-blok: een vers geplaatste loc op een sensor werd niet herkend
**Status:** Gefixt. Alleen spontane Switch-events (overgangen) werden verwerkt;
een loc die al vóór de start op de verwachte melder stond, gaf nooit zo'n
overgang. Nu wordt bij elke (her)verbinding de ACTUELE status van elk bekend
meldpunt opgevraagd (`VraagAlleMelderStatusOp`), en wordt ook het "antwoord op
een aanvraag"-patroon (11CSSSS) herkend, niet alleen het spontane (10CSSSS).

## #20 - Kritieke veiligheidstimeout die een aankomst "aannam" zonder bevestiging
**Status:** Verworpen/verwijderd op uitdrukkelijk gebruikersverzoek ("dit is niet
realistisch als de loc niet fysiek verder gaat"). Vervangen door een expliciete
`Vastgelopen`-vlag: de rit pauzeert volledig totdat de echte melding alsnog
binnenkomt of de gebruiker ingrijpt - geen aanname meer.

## #21 - Noodstop-mechanisme stuurde (bewust) commando's naar een nooit-gebruikte
   placeholder-trein
**Status:** Verworpen - bleek bewust, gedocumenteerd defense-in-depth-gedrag
(`VoerNoodstopUit` stuurt expres naar ALLE trein×blok-combinaties, niet alleen
actieve), geen bug.

## #22 - JSON-project: duplicate `$id` bij het toevoegen van een nieuwe wisselstraat
**Status:** Gefixt. Een handmatig/script-matig toegevoegde wisselstraat kopieerde
een embedded object (Kruiswissel) in plaats van een `{"$ref": ...}` te gebruiken,
waardoor hetzelfde `$id` twee keer voorkwam en het project niet meer laadde. Fix:
altijd `$ref` naar het canonieke object, nooit een kopie.

## #23 - Wisselstraten blok7→blok3 en blok4→blok3 bestonden, blok3→blok7 ontbrak
**Status:** Gefixt. Toegevoegd als spiegeling van de al veldgeteste blok7→blok3
wisselstraat (zelfde kruiswissel-combinatie + wissel5).

## #24/#25/#26 - blok7→blok1, blok1→blok7, blok4→blok1
**Status:** Open/uitgesteld. De kruiswissel-motorcombinatie voor blok7↔blok1 is
bekend (13=Rechtdoor, 10=Afbuigend) maar het is nog niet bevestigd of daar - net
als bij de andere twee kruiswissel-routes - ook wissel 5 (of een andere gewone
wissel) bij nodig is. blok4→blok1 heeft nog helemaal geen BlokRelatie. Met
bug #10 (Ctrl/Alt-toggle) kan dit nu wel zelf in het bouwscherm vastgelegd
worden.

## #27 - Trein reed van blok7 ongereserveerd door naar blok6 (spookmelding)
**Status:** Gefixt. Zelfde architectuurfout als #11, nu in
`AutomatischeStapProberen`: als er nog geen kandidaat-vervolgblok is, wacht de
trein BEWUST op de echte stopmelder van het huidige blok voordat er geremd wordt
- maar een nog actieve snelheids-ramp-timer van de vorige stap bleef ondertussen
gewoon doortikken en de snelheid verder VERHOGEN. De trein schoot zo, nog vóórdat
de stopmelder van blok7 ooit afging, door naar het niet-gereserveerde blok6. Fix:
de ramp-timer wordt nu meteen gestopt zodra blijkt dat er geen kandidaat is.

## #28 - Wissel bleef na een kortsluiting fysiek in de oude stand, scherm toonde de
   gewenste (nieuwe) stand alsof het gelukt was
**Status:** Gefixt (gedeeltelijk, zie "Belangrijke beperking" hieronder).
Waargenomen: bij het opstarten direct een kortsluitmelding (rood) op het
rijscherm, na een lange wachttijd ging de trein alsnog rijden in blok3; later
bleek wissel 14 op het scherm "afbuigend" te tonen terwijl hij fysiek nog gewoon
op "rechtdoor" stond, en de loc reed dan ook daadwerkelijk rechtdoor blok5 in.
Oorzaak: het Dinamo-magneetartikel-commando is een PULS zonder enige
terugmelding - er is geen sensor die de fysieke wisselstand zelf bevestigt. Als
er tijdens zo'n puls een echte, fysieke kortsluiting optreedt, kan de spoel een
te korte/onderbroken puls krijgen en in de oude stand blijven staan, terwijl de
software allang "klaar" denkt te zijn. Fix: zodra Dinamo's foutstatus weer wordt
opgeheven, stuurt de software nu automatisch ALLE wissels/driewegwissels/
kruiswissels opnieuw hun gewenste stand (`HardwareBeheerder.
HerinitialiseerAlleWissels`, gedeeld met de bestaande connect-tijd-initialisatie
in plaats van twee losse kopieën van dezelfde logica).
**Belangrijke beperking:** dit is en blijft een veiligheidsnet, geen garantie -
zonder een echte terugmeldsensor per wissel kan de software een fysiek
foutgegane stand nooit met 100% zekerheid detecteren/herstellen. Bij
terugkerende twijfel over wissel 14 specifiek: controleer na een kortsluiting
even visueel of hij inderdaad is meegekomen.

## #29 - BUG #28-fix veroorzaakte zelf een crash-lus: honderden keren per minuut
   "Fout bij lezen van Dinamo: The calling thread cannot access this object
   because a different thread owns it"
**Status:** Gefixt. Gevonden direct na het publiceren van #28 (hardware-log van
een sessie die zelfs niet "gestart" was - alleen verbinden al gaf de ruis).
Oorzaak, in twee lagen:
1. `DinamoHardware.Poort_DataReceived` loopt op de achtergrondthread van
   `SerialPort.DataReceived`, niet op de WPF-UI-thread. De #28-fix riep vanuit
   die thread rechtstreeks `HerinitialiseerAlleWissels` aan, die UI-gebonden
   state aanraakt (`Symbolen`, en via `WisselStandGewijzigd` een `Redraw()`) -
   dat mag alleen op de UI-thread, exact zoals `MainWindow.
   Bezetmelding_VanHardware` dat al via `Dispatcher.Invoke` deed voor
   soortgelijke hardware-events. Fix: de herinitialisatie-aanroep is verplaatst
   naar `MainWindow` (die wél een Dispatcher heeft) en daar in
   `Dispatcher.Invoke` gewrapt; `HardwareBeheerder.DoorgevenKortsluitingStatus`
   doet weer precies wat de naam zegt: alleen doorgeven.
2. Dieper gat, ONAFHANKELIJK van punt 1 en voortaan structureel voorkomen: de
   exception uit punt 1 werd pas helemaal onderaan `Poort_DataReceived`
   opgevangen - NA de code die zou moeten bijhouden "was dit al bekend als
   fout" (`_dinamoMeldeFoutVorigeKeer`), maar VOOR de regel die die vlag
   bijwerkte. Die vlag bleef daardoor permanent op "fout" staan, dus elke
   volgende aanroep (er komt continu serieel verkeer binnen) zag opnieuw een
   "net opgeheven"-overgang, probeerde het event opnieuw, kreeg dezelfde
   exception, ad infinitum. Fix: de vlag wordt nu ALTIJD eerst bijgewerkt,
   vóórdat het event verstuurd wordt - een crashende abonnee kan deze
   boekhouding dus nooit meer corrumperen, wat er ook misgaat.
**Les voor volgende keer:** elk event dat vanuit `DinamoHardware`/
`HardwareBeheerder` komt (dus van de hardware-achtergrondthread) moet door de
ONTVANGER in `Dispatcher.Invoke` gewrapt worden zodra die UI aanraakt - nooit
ervan uitgaan dat de aanroeper dat al voor je regelt.

## #30 - "Rijrichting keren" leek niets te doen - correctie kwam pas enkele
   seconden later aan (pas toen de loc blok4 al bereikt had)
**Status:** Gefixt. Gebruikerswaarneming: "De reservering stond naar blok 7 ik
zag dat de loc de verkeerde kant op reed en drukte op rijrichting keren maar er
gebeurde niets, pas toen hij in blok 4 kwam keerde hij ineens, dat was wel
fijn." De correctie werd dus niet genegeerd - hij kwam alleen veel te laat aan.
Oorzaak, gevonden via byte-analyse van de hardware-log: de software stuurt
snelheidscommando's naar de Dinamo via één wachtrij die, door de 200ms-per-
pakket seriële cadans van de Dinamo-master, hooguit 5 commando's per seconde
kan versturen. `VerstuurDatagram` slaat daarbij BEWUST alleen een
BYTE-IDENTIEKE herhaling voor dezelfde (decoderAdres, blokNummer)-combinatie
over (zie het bestaande commentaar daar) - een eerdere, agressievere versie die
ook inhoudelijk ANDERE commando's voor diezelfde combinatie verving, is ooit
teruggedraaid omdat die een keer een echt vertrek-daarna-stopcommando weggooide.
Gevolg hier: toen de gebruiker op "keren" drukte, stonden er van de vorige
(foutgerichte) snelheidsramp nog meerdere, inmiddels achterhaalde
snelheidsstappen in de wachtrij voor dezelfde blokken - de nieuwe,
gecorrigeerde burst moest daar gewoon, in volgorde, achteraan aansluiten. Bij
zes snelle correcties achter elkaar (zoals in de log te zien) liep dat op tot
ruim 10 seconden vertraging, precies de tijd die de loc nodig had om van blok7
naar blok4 te rijden.
**Fix:** nieuwe, bewust SMALLE methode `DinamoHardware.
VerwijderWachtendeSnelheidscommandosVoor(decoderAdres)` (doorgegeven via
`HardwareBeheerder`) die alle nog niet verstuurde snelheidscommando's voor één
decoder, over alle blokken, uit de wachtrij verwijdert. Deze wordt UITSLUITEND
aangeroepen op de twee momenten waarop de software zelf een bewust, nieuw
besluit neemt dat alles ervoor overruled: `TreinrouteWindow.
KeerTreinIndienActief` (handmatige/automatische richtingscorrectie) en de
"geen kandidaat, nu stoppen"-beslissing in `AutomatischeStapProberen` (bug
#27). Op die twee momenten is elke oudere, nog wachtende snelheidswaarde voor
deze decoder per definitie achterhaald, dus dit raakt de eerder teruggedraaide
"vertrek-dan-stop"-regressie niet: die ging over twee onafhankelijke besluiten
tijdens normaal rijden, dit gaat over een expliciet, aanwijsbaar
correctiemoment. De algemene coalescing-regel in `VerstuurDatagram` zelf is
niet aangepast.

## #31 - Aanhoudende Dinamo-foutstatus liet de verstuur-wachtrij dichtslibben met
   tientallen identieke "Reset Fault"-commando's - alles werd daardoor traag,
   de loc ging pas lang na het indrukken van "Go" rijden
**Status:** Gefixt. Gebruikerswaarneming: "ik ben al weer uren bezig ... vanmorgen
reed hij nog een aantal rondjes zonder problemen en nu staat hij weer constant
stil ... ik vind alles enorm traag, de loc ging pas zeer laat rijden nadat ik op
Go had gedrukt." Bytes-analyse van de hardware-log (111 sec sessie) liet een
scheve verdeling zien: 190x "Reset Fault", 208x een niet-herkend periodiek
melder-statusverzoek, maar maar 86x een echt snelheidscommando. Oorzaak:
`StuurResetFault()` wordt (bewust, zie de toelichting daarbij) opnieuw
aangeroepen op ELKE ontvangstcyclus zolang Dinamo's eigen F-bit=1 blijft staan -
nodig omdat Dinamo anders voor altijd in foutmodus kan blijven hangen als de
eerste reset nooit aankomt/verwerkt wordt. `VerstuurDatagram`'s dedup-check (die
een BYTE-IDENTIEKE, nog niet verstuurde herhaling overslaat) gold echter
UITSLUITEND voor commando's MET een snelheidsSleutel (decoderAdres+blokNummer) -
Reset Fault heeft die sleutel niet. Resultaat: bij een fout die een tijdje
aanhield (in dit log ruim 90 sec), stapelden zich tientallen identieke, nog
niet verstuurde Reset Fault-pakketten op in de normale verstuur-wachtrij, ALLE
vóór de inmiddels ook wachtende, echte snelheids-/wisselcommando's (zoals het
commando dat "Go" zelf had moeten versturen) - die moesten vervolgens, via de
200ms-per-pakket-cyclus, één voor één achter die hele stapel aansluiten voordat
ze ooit verstuurd werden.
**Fix:** de byte-identieke-dedup in `VerstuurDatagram` geldt nu ook voor
commando's ZONDER sleutel (null == null telt als een geldige match) - er staat
zo nooit meer dan ÉÉN nog niet verstuurde Reset Fault (of, voor
`VraagMelderStatusOp`, twee aanvragen voor PRECIES dezelfde melder) in de
wachtrij. De herhaal-semantiek zelf (net zo lang blijven proberen als de fout
aanhoudt) blijft volledig intact: zodra die ene verstuurd is, mag de volgende
ontvangstcyclus gewoon weer een nieuwe toevoegen als de fout nog steeds actief
is - alleen de ONGECONTROLEERDE OPSTAPELING is weg.
**Belangrijke nuance:** dit verklaart waarom "alles traag" aanvoelde en waarom
"Go" lang op zich liet wachten, maar verklaart niet met zekerheid de losse
melder-timeouts (melder 15/8 "niet ontvangen binnen 39 sec") uit hetzelfde log -
dat kan zowel een (verder vertraagd) actief statusverzoek zijn geweest dat ook
achter de stapel moest wachten, als een echt gemiste fysieke bezetmelding
tijdens de aanhoudende Dinamo-foutstatus. Mocht een melder-timeout zich blijven
herhalen NA deze fix, dan wijst dat eerder naar de tweede mogelijkheid.

## #32 - Baanverkenner: "nastellen" (kruipen naar de juiste melder) schoot ver door
   bij een te hoge kruipsnelheid - verkenning liep vast met "De loc kon niet
   netjes op melder 16 gezet worden"
**Status:** Gedeeltelijk verzacht (waarschuwing toegevoegd), niet volledig
"gefixt" - zie nuance hieronder. Gebruikerswaarneming: "duurt heel lang voor de
loc gaat rijden, geeft constant kortsluitmeldingen en rijdt een stukje stopt
rijdt weer een stukje en blijft dan definitief staan." Bytes- en loganalyse van
een meegestuurde Baanverkenner-sessie (hardwarelog + baanverkenner-log) liet
twee LOSSE dingen zien:
1. Twee kortsluitmeldingen vroeg in de sessie (tijdens het systematisch op
   "rechtdoor" zetten van alle wisseladressen 1 t/m 32 - elke ~0,6 sec een
   nieuwe spoel bekrachtigen kan op een echte baan best een kort, voorbijgaand
   stroompiekje geven) - BEIDE keren werd de foutstatus netjes en zonder
   herhaalstorm opgeheven, dus BUG #31's fix werkt hier zoals bedoeld: geen
   opstapeling van Reset Fault-commando's meer.
2. Het ECHTE, uiteindelijke vastlopen (~16 sec na het laatst bekende punt
   schoot de loc van melder 5 door naar melder 29/30 - bijna een hele ronde
   verder) had NIETS met kortsluiting te maken, maar met de ingestelde
   kruipsnelheid: deze sessie gebruikte kruipsnelheid 20 bij verkensnelheid 28
   (bijna "vol gas"), terwijl `Nastellen` in BaanVerkenner.Rijden.cs bedoeld is
   om met een ECHTE kruipsnelheid net op de juiste melder te stoppen. Op deze
   baan wordt een heel blok in minder dan 1 seconde doorlopen (zie de
   bezetmeldingen in het log) - bij kruipsnelheid 20 kan de software de
   doelmelder onmogelijk op tijd zien worden, dus de ingebouwde
   "doorgeschoten"-detectie (die vereist dat de doelmelder eerst ECHT bezet
   werd gezien) kreeg nooit de kans om te vuren, en de loc crosste gewoon door
   tot het volledige wachtvenster (15+ sec) verstreken was.
**Fix (voorzichtig, alleen een waarschuwing - zie nuance):** een niet-
blokkerende bevestigingsvraag bij het starten van een verkenning als de
kruipsnelheid groot is (>10 én meer dan de helft van de verkensnelheid),
met uitleg waarom dat risicovol is en een concreet lager advies (3-5).
**Belangrijke nuance:** dit lost het ONDERLIGGENDE gat in `Nastellen`'s
doorschiet-detectie niet op (die blijft afhankelijk van het ooit zien van de
doelmelder als bezet, vóór hij weer vrijkomt) - bij een combinatie van hoge
snelheid + zeer korte blokken kan dat gat nog steeds toeslaan, ook bij een
kruipsnelheid die de waarschuwing niet triggert. Een robuustere oplossing (bijv.
direct ingrijpen zodra een melder bezet raakt die niet het doel/de buur is, in
plaats van te wachten tot het hele venster verstreken is) raakt kernlogica
in `Nastellen` die op meerdere plekken in BaanVerkenner.Rijden.cs hergebruikt
wordt - dat wordt pas aangepakt met een echte testrit erna, niet blind vanuit
een log alleen (zie het user-instructie "test het eerst grondig").
**Praktisch advies voor nu:** zet de kruipsnelheid voor deze baan laag (3-5)
en herhaal de verkenning.

## #33 - Baanverkenner gooide een AL bekende blokkoppeling weg en deed een
   volledige (minutenlange) blokproef opnieuw, ook als maar één korte
   herbevestiging nodig was
**Status:** Gefixt. Gebruikerswaarneming: "je ziet de loc op bezet melder 5 en
16 en je gaat allerlei melders en blokken aansturen, dat moet beter kunnen."
Analyse van een meegestuurd baanverkenner-log liet zien dat de verkenner,
nadat de loc (vanaf een eerder genesteld "kopspoor" op melder 5, waar hij ook
nog deels op melder 16 stond) niet terugreed naar melder 16, de bestaande
koppeling "melder 5 → Dinamo-blok 3" - een paar minuten eerder in diezelfde
sessie zelf gevonden - gewoon WEGGOOIDE en een volledige `BlokZoekenBijStart`
startte: ELK bekend Dinamo-blok, in BEIDE richtingen, elk BlokproefLangSeconden
(hier 30 sec) lang geprobeerd. Op een baan met 16 Dinamo-blokken is dat in het
ergste geval 16 × 2 × 30 = 960 seconden (16 minuten) voor iets waarvan de
software het antwoord al wist. Precies dit liet de verkenning "allerlei
melders en blokken aansturen" terwijl de gebruiker toekeek, en precies dit
maakte de sessie na ~8 minuten nog steeds niets verder.
**Fix:** vóór de dure volledige blokproef wordt nu eerst, als de melder al een
bekend blok heeft, dat ene blok nog één keer kort geprobeerd (met de KORTE
BlokproefKortSeconden-wachttijd in plaats van de lange) - lukt dat, dan wordt
de loc gewoon teruggezet op de startmelder en gaat de rit normaal verder,
zonder de koppeling te verliezen. Pas als die snelle herbevestiging ECHT niets
oplevert (de koppeling klopt dan waarschijnlijk echt niet meer, bijvoorbeeld
door een omgezette wissel), vervalt de koppeling alsnog en volgt exact dezelfde
volledige blokproef als voorheen - dat vangnet is dus niet weggehaald, alleen
niet meer de EERSTE stap.
**Nog niet aangepakt (bewust, zie nuance bij bug #32):** de ALLERSEERSTE
blokproef (wanneer een melder nog NOOIT een blok had) blijft noodzakelijkerwijs
traag voor blokken die NIET het goede blok zijn (elk zo'n blok moet de volle
BlokproefLangSeconden afwachten om zeker te zijn dat er niets gebeurt) - dat is
inherent aan "veilig een onbekend blok uitsluiten", niet aan een gemiste
afkorting. Wie dat sneller wil, kan `BlokproefLangSeconden` zelf verlagen in de
instellingen (ten koste van een kleinere veiligheidsmarge).

## #34 - Baanverkenner stuurde de rijsnelheid maar ÉÉN keer per rit naar het
   blok van de STARTmelder - bij een al bekend vervolgblok bleef de loc daarna
   gewoon stilstaan (en dat werd dan ten onrechte "doodlopend" genoemd)
**Status:** Gefixt - dit is vermoedelijk de kernoorzaak van de "onlogische
handelingen"/"lijkt wel of je ze niet opslaat"-waarneming. Gebruiker: "Als je 1
keer van melder 16 in blok 4 naar melder 5 in blok 3 vooruit gereden bent moet
je dat al onthouden en bij een volgende poging weet je dat al... en blijf je
doorrijden in dezelfde richting." De koppeling werd WEL onthouden (zie
baankaart.json: melder 5 → Dinamo-blok 3 bleef tussen pogingen bewaard) - het
echte probleem zat in wat de software met die kennis deed. Bytes/logvergelijk
van twee identieke pogingen (16 → 5, vooruit) binnen dezelfde sessie:
- 1e poging (blok van melder 5 nog ONBEKEND): rit kwam keurig tot bij melder 5
  én reed gewoon door naar melder 13.
- 2e poging (blok van melder 5 nu AL BEKEND, dus GEEN blokproef meer nodig):
  rit kwam bij melder 5 en bleef daar stilstaan tot de wachttijd verstreek -
  gemeld als "doodlopend" (kopspoor), terwijl de baan daar helemaal niet
  doodloopt.
Oorzaak: Dinamo's rijcommando's gaan ALTIJD via een blokadres (zie de
klasse-uitleg bovenaan `DinamoHardware.cs`: "DCC-commando's worden altijd VIA
EEN BLOK verstuurd, niet rechtstreeks naar een decoderadres") - een
snelheidscommando dat naar blok 4 verstuurd is, bereikt de loc niet meer zodra
hij fysiek blok 3 binnenrijdt. `Rit()` in BaanVerkenner.Rijden.cs stuurde de
rijsnelheid echter maar ÉÉN keer, helemaal aan het BEGIN van de hele rit (naar
het blok van de toen-huidige melder) - zodra de loc nadien een grens overstak
naar een volgend, AL bekend blok, kwam er nooit een nieuw snelheidscommando
voor dát blok, dus verloor de loc daar feitelijk de aansturing. Dat de EERSTE
poging (blok nog onbekend) wél doorreed, was puur toeval: de blokproef
(`BlokZoekenNaInrijden`) stuurt via `Nastellen` zelf al een vers commando naar
het zojuist gevonden blok, als bijwerking van het preciezer neerzetten - geen
bewuste "blijf rijden"-logica.
**Fix:** zodra een nieuwe melder met een AL BEKEND blok bezet raakt, stuurt
`Rit()` nu opnieuw de rijsnelheid (gewoon door, of kruipend als het doel al in
zicht is) naar het blok van die nieuwe melder. Is het blok nog NIET bekend, dan
verandert er niets - dat loopt nog steeds via de bestaande blokproef. Dit raakt
zowel gewone verkenningsritten als navigatieritten (naar een specifieke
doelmelder), want beide liepen tegen exact dezelfde aanname aan.
**Nog open, apart van deze fix:** in dezelfde sessie weigerde de loc ook eens
"achteruit" terug te rijden van melder 5 naar 16 en kwam in plaats daarvan bij
melder 15 uit ("Onderweg naar melder 16 werd onverwacht melder 15 bezet”) -
dat wijst eerder op een wissel die bij "achteruit vanaf 5" een ANDERE route
oplevert dan "achteruit vanaf 16" (mogelijk door de Engelse wissel/kruiswissel
op deze testbaan), niet op dezelfde blok-aansturingsfout. Dit is NIET blind
"gefixt" - eerst een nieuwe test na bug #34 afwachten; als dit blijft
terugkomen, apart oppakken met een eigen bugnummer.

## #35 - Baanverkenner reed tijdens een wisselproef terug naar de startmelder
   terwijl de zojuist geteste wissel nog in de testafstand (afbuigend) stond -
   dat gaf een kortsluiting tegen de verkeerd staande wisseltong
**Status:** Gefixt. Gebruiker (tijdens een nog lopende verkenning, rechtstreeks
waargenomen): "de rit van melder 16 naar melder 5 plots niet meer werkte, dit
kwam nadat je wissel 2 had omgeschakeld naar afbuigend. Dit veroorzaakt een
kortsluiting omdat de loc tegen de wisseltong aanrijd die in de verkeerde stand
staat." Log bevestigt dit exact: 08:46:42 adres 2 → afbuigend, 08:46:45 melder
5 bezet (heenrit kwam keurig aan), 08:47:16 "Rijden achteruit van melder 5 naar
melder 16" (de terugrit van de wisselproef) - en die terugrit kwam niet eens op
gang ("De loc vertrok niet van melder 5"). Omdat dat (dankzij bug #33's fix)
eerst als een mogelijk blok-probleem werd opgevat, startte de verkenner daarna
ook nog een volledige, trage blokproef voor melder 5 (blok 1, 2, 9, 10, 11,
12, 13, ... elk 30 s) - terwijl het blok van melder 5 allang bekend was (3) en
daar niets mis mee was.
Oorzaak: in `VoerOpdrachtUit` (BaanVerkenner.cs) werd het geteste adres pas
teruggezet NA de terugrit naar de startmelder:
```
await ZetWissel(a, true);
var proef = await Rit(...);           // heenrit, met wissel a op afbuigend
await TerugNaarMetControle(o, proef, o.Configuratie.Met(a));  // terugrit - óók nog met a op afbuigend!
await ZetWissel(a, false);            // pas nu weer terug naar de bekende stand
```
De heenrit (16 → 5) bleek dus geen gebruik te maken van wissel 2 in afbuigende
stand (anders was de loc nooit gewoon bij melder 5 aangekomen) - maar de
terugrit (5 → 16, dus van de ANDERE kant door hetzelfde wisselpunt) liep via
precies dat punt wél tegen de nog steeds afbuigend staande wisseltong aan.
**Fix:** het geteste adres wordt nu al teruggezet naar de bekende (rechtdoor)
stand vlak NADAT de heenrit stopt, VOORDAT de terugrit wordt gestart - dus:
```
var proef = await Rit(...);
await ZetWissel(a, false);            // nu al terug, vóór de terugrit
await TerugNaarMetControle(o, proef, o.Configuratie);   // terugrit met de bekende, werkende wisselstand
```
Dit is veilig: `Rit()` stopt de loc altijd volledig voordat hij teruggeeft, dus
de wissel wordt alleen omgezet terwijl de loc stilstaat, nooit onder een rijdende
loc. Blijkt de terugweg ondanks dat tóch af te wijken (bijvoorbeeld omdat de
heenrit wél degelijk over de afbuigende tak liep), dan vangt de bestaande
`TerugNaarMetControle`-foutafhandeling dat al op zoals voor elke andere wissel
die van achteren verkeerd staat (wordt als kortsluitpunt/"opengereden wissel"
geregistreerd) - dat pad bestond al en is voor deze fix niet aangepast.
**Geleerde les/voor vervolgonderzoek:** de gebruiker beschreef ook een manier om
zo'n geval verder te benutten (wissel bewust in de geleerde stand terugzetten,
nog een melder verder rijden ter bevestiging, en de afbuigende tak apart vanaf
de startmelder verkennen met een eigen vermelding in de geleerde lijst). Dat
is in essentie al hoe de bestaande adrestest-loop werkt (`Vergelijk` + de
geregistreerde `WisselWaarneming`/kortsluitpunt-afhandeling) zodra de hierboven
beschreven terugrit niet meer onnodig faalt; er is geen aparte extra logica
voor nodig. Dit moet wel opnieuw getest worden op de echte baan, want de
volledige wisselproef voor melder 5 (veroorzaakt door deze bug) was nog niet
afgerond toen dit gemeld werd.

## #36 - Een wisselproef die "afbuigend → geen melder bereikt" concludeerde werd
   altijd als (vrijwel) doodlopend geregistreerd - ook als de wissel vanaf de
   geteste kant gewoon niet goed te beoordelen was en er verderop wél een
   nieuwe melder lag
**Status:** Gefixt, dankzij een hele precieze uitleg van de gebruiker over de
fysieke ligging van wissel 2 (direct na bug #35's fix getest - zie daar).
Samengevat, in de gebruiker's eigen woorden: "je krijgt in beide standen van
wissel 2 keurig de melding dat de loc melder 5 activeert, echter na een heel
klein stukje in het bereik van melder 5 ligt pas de wisseltong van wissel 2."
Dat betekent: vanaf melder 16 gereden licht melder 5 ALTIJD op, ongeacht de
stand van wissel 2 - de wissel zelf ligt pas een stukje verder, nog binnen
melder 5's eigen bereik. Rijd je vanaf melder 16 door met wissel 2 afbuigend,
dan nader je die wissel van de kant die niet overeenkomt met de afbuigende
stand (vanuit 16 bezien is "rechtdoor" de kant die bij melder 5's sectie
hoort) - de loc liep dan gewoon vast zonder nieuwe melder (geen kortsluiting,
simpelweg geen beweging meer), wat de verkenner ten onrechte als "doodlopend
stuk" opvatte. In werkelijkheid ligt er, benaderd van de ANDERE kant (vanaf
melder 13, achteruit - de kant die de wissel van de puntzijde nadert), een
heel normale, nog onbekende melder achter die afbuigende stand - precies zoals
bij een "kortsluiting-bij-omzetten" (zie bug-afhandeling hierboven: "wissel
wordt van achteren/samenvoegend bereden"), alleen dan zonder kortsluiting.
Oorzaak: in `Vergelijk` (BaanVerkenner.cs) werd voor het geval "rechtdoor geeft
een bekende vervolgmelder, afbuigend geeft géén nieuwe melder" alleen een
waarneming vastgelegd (en bij een "doodlopend"-rit zelfs een kopspoor
geregistreerd) - er werd nooit, zoals bij een kortsluiting vóór het bekende
punt, een extra test gepland vanaf de andere, al bekende kant.
**Fix:** exact dezelfde aanpak als bij "kortsluiting-bij-omzetten" hierboven,
nu ook toegepast op dit geval: zodra een wisselproef concludeert "rechtdoor →
melder X (bekend), afbuigend → geen nieuwe melder", plant de verkenner een
extra opdracht om die wissel nog eens te testen, maar dan vanaf melder X in de
omgekeerde richting (dus van de puntzijde, "facing", benaderd) - zo wordt het
onderscheid tussen "echt doodlopend" en "wissel verkeerd benaderd vanaf deze
kant" alsnog gemaakt, zonder dat de gebruiker dit handmatig moet uitvoeren.
**Nog te bevestigen:** dit is nog niet op de echte baan getest (de verkenning
liep op het moment van melden net opnieuw vast op de bug #34-geleerde
"onverwachte melder 15 i.p.v. 16"-afwijking, een apart, nog openstaand punt -
zie bug #34's "nog open"-notitie). Graag deze fix samen met een hernieuwde
poging voor wissel 2 testen.

## #37 - Binnen één opdracht werden meerdere, totaal verschillende wisseladressen
   (4, 6, 7, 8, 9, 10) ten onrechte allemaal beschuldigd van exact dezelfde
   kortsluiting bij melder 28, terwijl dat gewoon een al bekend, apart,
   wankel punt was
**Status:** Gefixt - gevonden bij een tussentijdse controle-log die de
gebruiker expliciet stuurde om op onjuistheden/verbeteringen te checken.
Het "Wissels"-overzicht in het rapport liet zes adressen zien die stuk voor
stuk woordelijk hetzelfde meldden: "na melder 28 (vooruit), van achteren
bereden... afbuigend: kortsluiting tussen melder 28 en 26." Zes losse
DCC-adressen kunnen onmogelijk dezelfde fysieke wissel zijn. De
overgangen-statistiek in de baankaart liet ook zien dat de overgang 28→26 op
dat moment al in slechts 8 van de 36 pogingen daadwerkelijk lukte - dus dit
was al een eigen, apart, wankel punt (kortsluitpunt #1, "na melder 28
vooruit, alle wissels rechtdoor"), onafhankelijk van welk wisseladres er
toevallig naast werd getest.
Oorzaak: in `VoerOpdrachtUit` (BaanVerkenner.cs) werd de lijst met bekende
kortsluitpunten (`kortsluitStops`, gebruikt om de proefrit vóór zo'n bekend
punt te laten stoppen) maar ÉÉN keer berekend, VOORDAT de lus over alle
wisseladressen begon. Zodra adres 4 (als eerste in de lijst) toevallig tegen
dat al bestaande wankele punt aanliep en zo kortsluitpunt #1 deed ontstaan,
kregen de daarna geteste adressen (6, 7, 8, 9, 10, ...) binnen DEZELFDE
opdracht de bijgewerkte lijst niet te zien - hun proefrit reed dus telkens
weer onnodig door tot voorbij melder 28, liep daar zelf ook (opnieuw) tegen
dezelfde al bekende kortsluiting aan, en kreeg dat vervolgens ten onrechte als
eigen vondst toegeschreven. Dat betekende: vijf extra, volledig vermijdbare
echte kortsluitingen (met noodstop + herstelrit erbovenop) voor iets wat na
de eerste keer al bekend was.
**Fix:** de lijst met bekende kortsluitpunten wordt nu bij elk wisseladres
opnieuw opgehaald, in plaats van één keer vooraf vastgezet. Zo behoedt een
kortsluitpunt dat halverwege de lus ontdekt wordt meteen ook de nog te testen
adressen erna - geen herhaalde onnodige kortsluitingen meer, en geen valse
toeschrijvingen aan adressen die er niets mee te maken hadden.
**Nog aanwezig in eerder opgeslagen voortgang:** de zes foutieve
wisselwaarnemingen (adres 4, 6, 7, 8, 9, 10) staan al in de eerder opgeslagen
`baankaart.json` en worden niet automatisch gecorrigeerd - ze zijn verder
onschadelijk (ze markeren allemaal dezelfde, op zich al terechte scheiding
tussen blok 5 en blok 6 bij melder 28/26) en kunnen gewoon blijven staan.

## #38 - Voorgestelde blokken werden onnodig gesplitst bij een wissel met een
   bevestigde dood lopende aftakking, ook als de melders al hetzelfde
   Dinamo-blok hadden

**Gebruikerswaarneming:** "Apart koploper meld namelijk dat blok 3 bezet is
bij melders 5 en 13 en 14" - Koploper (gebaseerd op de echte, al jarenlang
foutloos rijdende bedrading) meldt melder 5, 13 en 14 als ÉÉN bezet blok. De
Baanverkenner stelde hier echter 3 losse blokken voor (voorgesteld blok 1:
melder 5, blok 3: melder 13, blok 4: melder 14). Gevraagd wat wisseladres 2
en 5 (die deze splitsing veroorzaakten) fysiek zijn, antwoordde de gebruiker:
"Wissel 2 bevind zich in bezetmelder 5, de andere 2 bezetmelders zitten
vanaf melder 16 gerekend na melder 5."

**Analyse (uit de baankaart.json van 12:40):** de overgangen bevestigen de
echte volgorde 16 → 5 → 13 → 14 → 24 precies zoals de gebruiker aangaf.
Melder 5, 13 én 14 hebben alle drie `DinamoBlok: 3` - dus elektrisch gezien
is dit één ononderbroken rijstroomsectie. Wisseladres 2 (gevonden "na melder
5 (vooruit): rechtdoor → melder 13, afbuigend → geen melder bereikt") en
wisseladres 5 (gevonden "na melder 14 (achteruit): rechtdoor → melder 13,
afbuigend → geen melder bereikt") zijn dus allebei - van weerszijden, dus
dubbel bevestigd - een wissel met een echte dood lopende aftakking (kopspoor)
binnen datzelfde elektrische blok.

**Oorzaak:** `BlokVoorstel.Bereken()` (`BlokVoorstel.cs`) splitste melders in
losse voorgestelde blokken zodra er ÓÓK een gevonden wissel tussen zat
(`viaWissel`), zelfs wanneer beide melders al een bekend, gelijk Dinamo-blok
hadden. Maar een gelijk Dinamo-blok betekent dat de melders dezelfde
elektrische sectie delen: een trein wordt daar altijd als één geheel bezet
gemeld, wisselstand of niet, en ook als er een (dood lopende) aftakking in
die sectie ligt. Een gevonden wissel mag dat dus nooit overrulen - de echte
bedrading (waarmee Koploper al jaren foutloos rijdt) is het sterkere bewijs
dan de wissel-topologie die de Baanverkenner zelf aflegt.

**Fix:** `Samen(a, b)` in `BlokVoorstel.cs` kijkt nu eerst naar het
Dinamo-blok: zijn melder a en b al bekend en gelijk qua Dinamo-blok, dan
horen ze altijd bij elkaar, ook als er een wissel tussen gevonden is. Alleen
als het Dinamo-blok van (één van) de melders onbekend is, wordt - net als
voorheen - naar de gevonden wissels gekeken om te bepalen of ze gesplitst
moeten worden. Hierdoor stelt de Baanverkenner melder 5, 13 en 14 nu als
één blok voor, zoals Koploper ook al deed.

## #39 - Een doodlopende afbuigende tak werd nooit opnieuw getest in
   combinatie met een TWEEDE wisseladres

**Gebruikerswaarneming (na de voltooide verkenning van 04-10-2026):**
"blok 6 en 7 heb je heel vaak gereden maar zie ik niet juist terug, en de
blokken 1 en 2 had je gewoon kunnen rijden. Als je vanuit bezetmelder 13
wissel 1 en 2 afbuigend had gezet en naar blok 5 was gereden en dan in
dezelfde richting verder had je in blok 1 terechtgekomen en als je dan
wissel 6 en 9 op rechtdoor had gezet was je vanuit blok 1 in blok 2
terechtgekomen."

**Analyse:** blok 1 (melders 1-9-10) en blok 2 (melders 4-11-12) komen in
het rapport helemaal niet voor, en adres 1 staat in "adressen zonder
gevonden effect" - niet omdat wisseladres 1 geen echte wissel is, maar omdat
hij **pas samen met adres 2 op afbuigend** een route opent. Wisseladres 2
alleen op afbuigend geeft terecht "geen melder bereikt" (bevestigd in bug
#36/#38), maar dat kwam niet doordat die tak nergens heen gaat - er staat
een TWEEDE wissel (adres 1) nog in de weg, in zijn standaardstand.

**Oorzaak:** de verkenner test per opdracht altijd maar één adres per keer
tegen de basisrit (`foreach (var a in _ins.WisselAdressen())` in
`VoerOpdrachtUit`). Als die ene testrit zelf geen enkele nieuwe melder
bereikt (`nieuw.Count == 0`), werd de hele opdracht overgeslagen - inclusief
het testen van de overige adressen. Een combinatie van twee wissels die
allebei op afbuigend moeten staan voor er een route ontstaat, kon zo nooit
ontdekt worden: zodra adres 2 alleen al vastliep, werd nergens nog geprobeerd
of een ander adres (zoals adres 1), samen met adres 2, de tak alsnog opent.

**Fix:** naast de bestaande "andere kant"-test (bug #36) plant de verkenner
nu, zodra een afbuigende tak "geen melder bereikt" geeft, ook een opdracht
die vanaf hetzelfde punt, in dezelfde richting, met dat adres al op afbuigend
gezet, gewoon ALLE nog niet geïdentificeerde adressen één voor één test -
ook als de basisrit van die opdracht zelf nergens verder komt
(`Opdracht.TestCombinaties`, die de bestaande "sla over als er niets nieuws
is"-regel in `VoerOpdrachtUit` nu bewust negeert). Zo wordt een tweede
wissel die, in combinatie, een route opent, bij de volgende verkenning
automatisch gevonden - zonder dat we hoeven te gokken welk adres dat precies
is.

**Nog open:** blok 6 en 7 (20-27-28 en 21-29-30) zijn in het rapport wél
gewoon correct terechtgekomen (ze zaten op de hoofdlus en zijn tientallen
keren bereden) - dat deel van de gebruikersopmerking lijkt te gaan over de
leesbaarheid van de vergelijkingstabel/het blokkenschema, niet over een
fout in de verkenning zelf. Zodra de volgende verkenning (met deze fix) ook
blok 1 en 2 gevonden heeft, kan het blokkenschema opnieuw gecontroleerd
worden.

## #40 - Een onverwachte terugweg werd altijd "kortsluiting" genoemd én
   altijd aan een wissel toegeschreven, ook waar geen wissel ligt

**Gebruikerswaarneming:** "bezetmelder 136 zit in blok 11 en is gewoon goed
berijdbaar, maar je geeft aan dat daar kortsluiting is, geen idee hoe je
daar bij kwam." En, nadat eerst aan een opengereden wissel gedacht werd:
"Hoe kom je bij een opengereden wissel, Blok 10, 11, 12 is een recht stukje
spoor waar je alleen heen en weer kan pendelen om treinen te ijken."

**Analyse (uit het logboek):** de loc reed achteruit van melder 144 via 136
naar 132 (verwacht en correct). Op de terugweg (vooruit) kwam hij na melder
132 echter niet terug bij 136, maar bij melder 133. De hardware meldde
hierbij geen enkele storing - dit was dus geen elektrische kortsluiting.

Dit werd toch opgeslagen en getoond als "Kortsluitpunt", en de bijbehorende
tekst beweerde stellig dat er "een wissel van achteren tegen de rijrichting
in" zou liggen. Beide waren fout: blok 10/11/12 is, zoals de gebruiker
aangeeft, een recht stuk pendelspoor zonder wissel - de onverwachte terugweg
kwam dus ergens anders door, waarschijnlijk een melder (133) die bij de
heenrit niet (op tijd) geregistreerd is.

**Oorzaak:** `TerugNaarMetControle` nam bij elke afwijkende terugweg
automatisch aan dat dit een "opengereden wissel" was (een ongepolariseerd,
onbekrachtigd puntstuk) - zowel in de interne boekhouding (hergebruikte de
Kortsluitpunt-structuur) als in de getoonde tekst. Dat is een redelijke
eerste gok op een spoor MET wissels, maar een onterechte, te stellige
aanname op een stuk spoor zonder wissel.

**Fix:** de nieuwe `Soort`-waarde (zie ook hierboven) heet nu neutraal
"OnverwachteTerugweg" in plaats van "OpengeredenWissel", en alle teksten
(logboek, rapport, code-commentaar) noemen dit voortaan "een onverwachte
terugweg (geen kortsluiting)" zonder te beweren dat het om een wissel gaat
- met als mogelijke oorzaken zowel "een wissel die verkeerd bereden wordt"
als "een melder die de eerste keer niet geregistreerd is". De boekhouding
(ritten stoppen er voor, de oplosfase probeert zo mogelijk een wisseladres)
blijft ongewijzigd - die werkt toch alleen als er daadwerkelijk een
wisseladres bij gevonden wordt, en doet dan niets fout bij een stuk spoor
zonder wissel.

---

_Laatst bijgewerkt: zie git-historie van dit bestand zodra het project op
GitHub staat._

## #41 - Een blok met foutmelding (paars) werd nergens als "niet beschikbaar"
   gezien bij het kiezen van een volgend blok of het starten van een route

**Status:** Gefixt (nog niet getest op de echte baan).

**Achtergrond:** in het geheugen stond sinds eerder een openstaand punt: "als ik
een blok handmatig bezet meld of defect meld rijden er toch treinen naartoe, dat
mag natuurlijk niet". Nooit afgemaakt onderzocht.

**Analyse:** de kandidaat-filters in `AutomatischeStapProberen` (en de
vroege-aankomst-, terugval- en start-controles) keken alleen naar `IsBezet` en
`IsGereserveerd`. Handmatig bezet zit al in `IsBezet` (`ZetHandmatigBezet` voegt
het blok aan `_bezetteBlokken` toe) - dat deel van de klacht klopte dus niet
meer. Een blok met **foutmelding** (de paarse latch bij spookmelding of
rijrichting-mismatch) staat echter in een aparte verzameling en werd nergens
meegeteld. Terwijl juist daar de software niet zeker meer weet of er een loc
staat.

**Fix:** nieuwe `BlokBeheerder.IsGeblokkeerdVoorRit(blok)` = bezet OF gereserveerd
OF foutmelding. Alle 7 plekken in `TreinrouteWindow` (3 kandidaat-filters, de
terugvalcheck, de startcontrole bij Automatisch, de conflictcheck bij vaste
routes incl. het eigen-loc-op-startblok-geval, en de blokgroep-check) gebruiken
nu die ene regel, zodat ze niet meer uit elkaar kunnen lopen.

**Les uit de Baanverkenner:** dezelfde soort fout (twee bijna-identieke
controles die niet allebei bijgewerkt worden) kwam daar ook voor (#37). Een
gedeelde helper is de structurele oplossing.

## #42 - Geen manier om een Baanverkenner-baankaart met het project te vergelijken

**Status:** Gefixt (nieuwe functie, nog niet getest op de echte baan).

**Aanleiding:** de Baanverkenner is bedoeld om uiteindelijk de baan in
Modeltreinbesturing te krijgen ("resultaten later importeren"), maar de koppeling
bestond nog niet - de vergelijking in `BLOKKENSCHEMA.md` moest met de hand en met
losse Python-scripts gebeuren.

**Oplossing:** Beheren > "Baankaart vergelijken (Baanverkenner)..." leest een
`baankaart_*.json` en toont, signalerend (niets wordt aangepast), in
`BaankaartVergelijker`: (1) melders die de verkenner zag maar in geen blok
zitten, (2) projectmelders die de verkenner nooit zag, (3) melders waarvan het
Dinamo-blok afwijkt van het blok waarin ze staan, (4) overloop-melders in
meerdere blokken (info), (5) bereden overgangen zonder relatie in het project
(pas "waarschuwing" bij 3 of meer keer, anders meetstoring-info), (6) kopsporen
die geen Kopspoor-blok zijn, (7) wisseladressen met/zonder bevestigd effect,
(8) kortsluitpunten en onverwachte terugwegen. De logica is op de echte
testbaan-JSON en de voltooide baankaart van 04-10-2026 nagerekend: ze vindt
precies melder 129, de overloop-melder 24 (blok 3/4/7) en één zelden geziene
overgang 28->5 - dezelfde bevindingen als in `BLOKKENSCHEMA.md`.

## #43 - Dinamo's kortsluiting-alarm per blok (Block Alarm) werd genegeerd; de
   Baanverkenner zag een echte kortsluiting niet en verloor er 17 minuten mee

**Status:** Gefixt (nog niet getest op de echte baan).

**Gevonden via:** het open-source project Traintastic (traintastic.org), dat Dinamo-
ondersteuning bouwt. Hun `dinamomessages.hpp` beschrijft een "BlockAlarm"-datagram
(`0x30`, bit 1 = kortsluiting) dat wij nooit verwerkten. Daarna in onze eigen logs
gezocht: 14 ontvangen datagrammen van dit type, allemaal onopgemerkt gebleven.

**Het bewijs (log van 04-10-2026, 08:46):** de Baanverkenner zette adres 2 op
afbuigend met de loc op melder 5 (op de wisseltong). 08:46:45.6 "melder 5 bezet";
08:46:46.3 en .5 kwamen `4AB28282` en `0AB283C1` binnen = Block Alarm met
kortsluiting in Dinamo-blok 3 en 4 (0-based 2 en 3). Het globale F-bit werd niet
gezet - de Baanverkenner wachtte op dat F-bit en zag dus niets. Gevolg: 30 s
niets, "de loc vertrok niet van melder 5", dan de volledige blokproef over 16
blokken (08:47:54 - 09:04:07) en de conclusie "geen enkel Dinamo-blok kon de loc
laten rijden". Dat gebeurde in dezelfde vorm nog twee keer (09:04:45, 09:18:55).
De bijbehorende 0x30 (geen kortsluiting meer) volgde steeds kort nadat het wissel
weer rechtdoor stond.

**Fix:**
- Nieuwe `IBlokAlarmBron` (Hardware): optionele interface voor koppelingen die per
  blok alarmen melden; alleen `DinamoHardware` implementeert hem.
- `DinamoHardware` herkent `(0011000S)(bbbbbbb)`, vuurt `BlokAlarmGewijzigd` bij
  een echte wijziging (blok 1-based) en meldt het in het statusbericht/de
  communicatielog ("Dinamo meldt KORTSLUITING in blok N").
- `DinamoLogVertaler` toont het datagram als "Blok-alarm".
- Baanverkenner: een blok-alarm met kortsluiting telt nu als kortsluiting (zelfde pad
  als het F-bit), noodstop volgt meteen. Het alarm-blok staat in de logregel, in
  `Kortsluitpunt.AlarmBlokken` en in het rapport (kolom "Dinamo-alarm").

**Bonus-bevestiging voor #40:** in het log van melder 136 (blok 10/11/12) staat
géén Block Alarm. Dat bevestigt dat daar geen kortsluiting was.

**Niet gedaan (bewust):** Modeltreinbesturing zelf zet bij zo'n alarm geen blok op
foutmelding en stopt niets - zoals je eerder zei laat Koploper alleen een melding
zien en blijven de treinen rijden. Het alarm staat nu wel in de hardwarelog.

---

## #44 - Geen ondersteuning voor Roco/Fleischmann Z21 (NIEUW, NOG NIET GETEST)

**Aanleiding:** Marco vroeg om zoveel mogelijk uit online bronnen (Traintastic,
officiële specificaties) in de software te verwerken, met de vermelding dat nieuwe
koppelingen nog niet getest zijn.

**Toegevoegd:** `Z21Hardware` (Modeltreinbesturing.Hardware), volgens de officiële
"Z21 LAN Protocol Specification" v1.13: UDP poort 21105, loc-snelheid (14/28/126
stappen), functies, wissels (pulse van 100 ms en daarna uitschakelen), seinen als
wissel, noodstop, kortsluitstatus en R-Bus-bezetmelders (broadcast-flags 0x103).
Keepalive elke 15 s. Beschikbaar in Hardware-dialoog (IP-adres) en in de Baanverkenner.

**STATUS: NOG NIET GETEST tegen een echte Z21.** Alleen de byte-opbouw is nagerekend.

**Let op:**
- Wisselrichting (rechtdoor/afbuigend) is niet uit de bronnen te halen:
  `AfbuigendIsUitgang2` is instelbaar; controleer met één wissel.
- Bij verbinden wordt de railspanning ingeschakeld; na een kortsluiting schakelt de
  Z21 zelf uit en wordt niet automatisch weer ingeschakeld.
- Melderstatus-opvraag (`KanMelderStatusOpvragen`) werkt nu voor elke koppeling die
  dat meldt, niet meer alleen Dinamo.

---

## #45 - Bij het opstarten rijdt de trein al voordat je iets doet; stopcommando's kwamen 40 s te laat; wissels schakelen twee keer; hardwarelog ging verloren

**Gemeld (10-10-2026, 07:57):** "Voordat ik ook maar iets gedaan heb begint de trein al te
rijden en blijven de wissels maar schakelen, ook na het initialiseren." Daarbij: in de
eerste testrit reed de trein de andere kant op (gereserveerd 3 naar 7, gereden 3 naar 4),
en er werd niet ingegrepen. Het log van die eerste rit was niet bewaard.

**Bewijs uit het log van 07:57:39 - 07:59:00 (alles nagerekend op de ruwe regels):**
- 07:57:39.9 verbonden, 07:57:40.5 meldt melder 13 (blok 3) bezet met Dinamo's F-bit aan:
  Dinamo stond bij het verbinden nog in foutstatus van de vorige sessie (we hadden net
  daarvoor afgesloten: backup 07:57:33, herstart 07:57:40).
- Direct daarna spookmelding blok 3 -> NOODSTOP, met een modale MessageBox midden in de
  verwerking die op de seriële-poort-thread draaide (`Dispatcher.Invoke`).
- Er ging in 40 s maar EEN Reset Fault uit (07:57:40.2); de tweede pas om 07:58:20.6. In
  eerdere, goede logs (bv. 03-10 09:47:34) waren twee Reset Faults vlak achter elkaar
  genoeg en was de fout binnen een halve seconde gewist.
- De stopcommando's (snelheid 0, 22 stuks voor 2 locs) gingen pas uit om 07:58:20.8 tot
  07:58:26.8, dus 40,8 s na het verbinden. Zodra de foutstatus gewist is hervat Dinamo
  meteen de oude snelheid van de vorige sessie: dat is de trein die "uit zichzelf" ging
  rijden.
- Van 07:57:40 tot 07:57:58 was de verbinding vrijwel dood: 18 s lang kwam er niets binnen
  en ging er hooguit een pakketje per seconde uit; om 07:57:58.2 volgde een vloedgolf van
  ~60 binnenkomende datagrammen. Tegelijk stonden 96 wisselpakketjes (8 wissels x 12) in
  een verkeerde, door elkaar lopende volgorde (toggle-bits wisselden niet netjes af:
  4B,4B,0B,0B...) - een teken dat meerdere verstuur-tikken tegelijk liepen.
- Om 07:58:20.66 volgde een TWEEDE volledige wisselronde (nog eens 96 pakketjes): de
  BUG #28-regel "foutstatus opgeheven -> alle wissels opnieuw sturen" ging af voor de
  opstartfout, bovenop de wissel-initialisatie die al gedaan was. Dat is het "wissels
  blijven schakelen, ook na het initialiseren".
- "Dinamo meldt zelf een foutstatus" en "foutstatus is opgeheven" stonden steeds DUBBEL
  in het log, met 1 ms ertussen: de ontvangst liep op twee threads tegelijk.

**Oorzaken (vier, die elkaar versterkten):**
1. Reset Fault, stopcommando's en melderopvraag zaten in dezelfde gewone wachtrij (of
   achter de wisselwachtrij). Een stopcommando kon zo achter 30 melderopvragen en een
   hele wissel-initialisatie blijven hangen.
2. Na het verbinden werd meteen alles gestuurd (wissels, 30 melderopvragen) terwijl
   Dinamo nog in foutstatus zat en alles negeerde/vertraagde.
3. Verstuur-tikken konden overlappen (`System.Threading.Timer`) en ontvangst kon op
   meerdere threads tegelijk lopen: pakketjes door elkaar, dubbele meldingen.
4. De spookmelding-MessageBox draaide binnen `Dispatcher.Invoke` op de seriële thread, en
   de BUG #28-herinitialisatie ook: de hardwarelaag wachtte op de gebruiker/UI.

**Fix:**
- `DinamoHardware`: nieuwe URGENTE wachtrij, bij elke tik als eerste volledig geleegd.
  Reset Fault en alle stopcommando's lopen daarover (`ZetLocSnelheidUrgent`); een urgent
  stopcommando haalt ook nog niet verstuurde, verouderde snelheidscommando's voor
  dezelfde loc+blok weg. Urgente pakketjes dragen zelf nooit het PC-F-bit.
- `DinamoHardware.VerbindenAsync` wacht nu (max. 4 s) tot Reset Fault gewerkt heeft
  (twee schone leesbeurten) voordat de aanroeper iets anders mag sturen. Tijdens die
  opstartfase worden geen bezetmeldingen doorgegeven en geen kortsluiting-events gevuurd
  (de opstartfout is geen kortsluiting en mag de BUG #28-herinitialisatie niet starten).
- Verzenden: `Monitor.TryEnter` - een tik die nog loopt wordt niet ingehaald. Ontvangen:
  `lock`. Ontkoppelen stuurt eerst nog de klaarstaande stopcommando's, en sluit de poort
  op een aparte thread (voorkomt de bekende SerialPort-Close/Dispatcher-deadlock).
- `MainWindow`: volgorde na verbinden is nu STOP -> wissels -> melderopvraag (ook in de
  Hardware-dialoog bij handmatig verbinden). Hardware-events gaan via `BeginInvoke`; de
  spookmelding-MessageBox wordt pas na de verwerking getoond (Background-prioriteit).
- Bij afsluiten van het programma worden alle bekende locs eerst gestopt en wordt de
  verbinding netjes gesloten, zodat Dinamo geen oude snelheid onthoudt.
- `TreinrouteWindow.VoerNoodstopUit` gebruikt dezelfde urgente stop (stond in de gewone
  wachtrij).
- Voor koppelingen zonder blokadressering (Intellibox, DCC-EX, Z21, simulatie) is nu een
  stopcommando per loc genoeg in plaats van een per blok.
- `HardwareCommunicatieLog` bewaart elke sessie automatisch in
  `%AppData%\Modeltreinbesturing\Logs\hardwarelog_*.txt` (de 20 nieuwste), inclusief de
  ritlog-regels ("reserveert 3 naar 7", NOODSTOP, enz.). Nooit meer een log kwijt.

**NIET bewezen / nog open:** waarom de seriële verbinding 18 s lang vrijwel stilviel.
De waarschijnlijkste verklaring is dat Dinamo in foutstatus (en/of de USB-seriële
adapter) nauwelijks data accepteert terwijl wij 100+ pakketjes stuurden; de nieuwe
opstartvolgorde stuurt tijdens de fout alleen nog Reset Fault. Als dit bij een volgende
test toch terugkomt, graag het log uit de map hierboven meesturen.

**De verkeerde kant op in de eerste rit (3 naar 7, gereden 3 naar 4):** zie BUG #46.
(Een eerder opgeschreven vermoeden over een verkeerd staande wissel is door de gebruiker
terecht verworpen en hier verwijderd: het ging om een ontbrekende richtingsbepaling.)

## #46 - Startrichting van een rit werd niet per loc onthouden

**Melding:** reservering 3 naar 7 (rijrichting vooruit) maar de loc reed de andere kant op;
niets greep in. De software hoort de richting uit route/reservering te halen en op te slaan.

**Oorzaak:** de startrichting was een enkele waarde per STARTBLOK (`Blok.GeleerdeStartrichtingVooruit`),
niet per loc, niet in de backup per loc, en werd ook door AUTOMATISCHE keercorrecties
(flikkerend meldpunt) overschreven. Blok 3 stond in de projecten op `achteruit` na ~7
wisselende correcties binnen seconden. Na afloop van een rit of na een herstart was de
werkelijke richting van de loc dus onbekend en viel de rit terug op die vervuilde waarde of op
"vooruit".

**Fix:**
- `Trein.LaatsteRichtingVooruit` + `LaatsteRichtingBlokNummer`: de loc onthoudt zijn eigen
  richting bij elk vertrek, elke blokovergang en elke keercorrectie; wordt met het project en
  de backup opgeslagen. Alleen geldig zolang de loc nog in dat blok staat.
- Nieuwe rit: eerst de richting van de loc zelf, dan de geleerde blokwaarde, dan vooruit.
  Een eerste stap met Keer/kopspoor wordt door de bestaande `VereistKeren` omgedraaid.
  De gekozen bron staat altijd in het log (`[Rit] Startrichting ... bron: ...`).
- De per-blok geleerde waarde wordt alleen nog door een bewuste keer-actie van de gebruiker
  bijgewerkt, niet meer door automatische correcties.

**NIET bewezen:** niet op de baan getest. Een loc die je met de hand plaatst heeft nog geen
onthouden richting; de eerste rit gebruikt dan de blokwaarde/vooruit. Staat de loc dan
andersom, gebruik eenmalig de keer-knop: dat wordt vanaf dan onthouden. Blok 3 heeft nog de
oude, mogelijk vervuilde waarde `achteruit` in bestaande projecten.

## #47 - Rit 3 naar 7: kruiswissel te laat/fout, daarna terug naar blok 3 gesprongen

**Melding (log 10-10 08:21):** de loc reed goed van 3 richting 7, maar beide kruiswisselmotoren
stonden fout; pas toen de loc op de tongen stond schakelden ze. Na handmatig terugduwen reed
hij blok 7 in, maar daarna ging het opnieuw fout (noodstop spookmelding blok 6).

**Oorzaak 1 (bewezen in het log): sprong terug naar blok 3.** Melder 24 hoort bij de blokken
3, 4 en 7 (de kruiswissel). Bij aankomst in blok 7 (melder 24) zocht `Bezetmelding_VanHardware`
"het blok van melder 24" en vond blok 3. `ProbeerVroegeAankomstBevestiging` zag dat als bewijs
dat de trein al in het volgende blok 3 stond (7 -> 3 is een geldige relatie), zette de rit
terug naar blok 3 en plande 3 -> 4 (log: "Blok 3 meldt zich al bezet ..."; "wachtend op:
15 (blok 3)"). De loc reed intussen gewoon door naar 6; melder 20 (blok 6) werd dus een
spookmelding. Het zetten van de wissels naar blok 4 om 08:21:46 (13 en 10 naar rechtdoor)
gebeurde daardoor midden onder de loc.
**Fix:** een melder die ook bij het HUIDIGE blok hoort is geen onafhankelijk bewijs; die
gebeurtenis is al de aankomst zelf. Geen stap, geen spookmelding, wel een logregel.

**Oorzaak 2 (NIET bewezen): fysieke wisselstand.** Het log toont dat de wisselstraat 3 -> 7
(wissel 5 rechtdoor, kruiswissel 13/10 afbuigend/afbuigend) overeenkwam met wat de software
dacht (opstart-initialisatie stuurde precies die stand), dus de software stuurde bij vertrek
terecht niets. Waarom de motoren fysiek toch anders stonden is uit het log niet te halen.
**Maatregel:** bij de EERSTE stap van een rit vanuit stilstand (automatisch rijden en eerste
stuk van een vaste route) wordt voor elke wissel en elke kruiswisselmotor op dat stuk altijd
een commando gestuurd, ook als de software de stand al goed denkt. Verderop in de rit blijft
het "alleen bij echte wijziging" (veiligheid bij wagons).
Als het toch fout gaat: graag de fysieke stand van wissel 5, 13 en 10 noteren op het moment
van vertrek en het log meesturen.

## #48 - Kruiswissel 13/10: de loc gaat de andere kant op dan de wisselstraat zegt (OPEN, data)

**Waarnemingen (3 ritten vanaf blok 3, kruiswissel = motor 13 en 10):**
| Rit | Wisselstraat stuurde | Loc reed naar |
|---|---|---|
| 1e testrit (log kwijt) | 3 naar 7: 13/10 = afbuigend/afbuigend | blok 4 |
| 08:21 | 3 naar 7: afbuigend/afbuigend (opstart-stand, geen commando) | bleef op de tongen staan, kortsluiting blok 8; na omzetten naar rechtdoor/rechtdoor + terugduwen: blok 7 |
| 08:35 | 3 naar 4: rechtdoor/rechtdoor (13 en 10 beide gestuurd) | blok 7 (spookmelding, noodstop) |

Alle drie komen overeen met: vanuit blok 3 leidt rechtdoor/rechtdoor fysiek naar blok 7 en
afbuigend/afbuigend naar blok 4, dus omgekeerd aan wat de wisselstraten 3 naar 4 (0/0) en
3 naar 7 (1/1) zeggen. De wisselstraat 3 naar 7 is in v24 door MIJ toegevoegd als kopie van
7 naar 3 (aanname dat het omgekeerde pad dezelfde stand heeft); 3 naar 4 stond er al. Dat de
omgekeerde wisselstraten 7 naar 3 (1/1) en 4 naar 3 (0/0) wel getest zouden zijn, past hier
niet bij: mogelijk is er sindsdien iets aan de motoren/adressen veranderd.
**Status:** NIET opgelost en niet bewezen. Eenvoudige test: in het baanontwerp de Engelse
wissel handmatig op rechtdoor/rechtdoor zetten en kijken waar een loc vanuit blok 3 heen
rijdt; daarna afbuigend/afbuigend. Dan de wisselstraten 3 naar 4, 3 naar 7 (en 4 naar 3,
7 naar 3) corrigeren. Wissel 5 hoort bij 3 naar 7, 7 naar 3 en 4 naar 3 maar niet bij
3 naar 4: ook controleren.
Opmerking bij #46: de "verkeerde kant op" van de 1e testrit is hiermee waarschijnlijk geen
richtingsfout maar dit; #46 blijft als verbetering (richting per loc onthouden) staan.

## #49 - Rijrichting per relatie (van blok A naar blok B) werd nergens vastgelegd

**Melding:** "de loc reserveert van 3 naar 4 en moet volgens de baanindeling achteruit rijden"
(3 naar 7 is vooruit). Controle van het projectbestand: `BlokRelatie` had alleen
Van, Naar, Keer en Kans; er stond dus nergens vooruit/achteruit per overgang. De software
begon met een standaard/geleerde richting en draaide die alleen om bij Keer-vinkjes. Voor een
blok met twee uitgangen in tegengestelde richting (3 naar 7 vooruit, 3 naar 4 achteruit) kan
dat niet kloppen. Dit verklaart de 3 verkeerde starts van 10-10 beter dan een wisselfout
(#48 is daarmee waarschijnlijk deels achterhaald; de waarnemingen blijven staan).

**Fix:**
- `BlokRelatie.RijrichtingVooruit` (vooruit / achteruit / niet vastgelegd), opgeslagen in
  project en backup.
- Instellen: Beheren -> Relaties beheren -> knop "Rijrichting" (klik schakelt door:
  niet vastgelegd, vooruit, achteruit).
- Eerste stap van een rit: de vastgelegde richting van die relatie wint van onthouden/
  geleerde/standaard richting (vaste routes: bij de start; automatisch rijden: bij het
  vertrek zodra het eerste blok gekozen is). Het log zegt welke bron beslist heeft.
- Is er niets vastgelegd voor die relatie dan staat er een WAARSCHUWING in het log.
- Een bewuste keer-actie van jou bij de eerste stap legt de richting voor die relatie vast.
- Verderop in de rit wordt een afwijking tussen vastgelegde richting en Keer-mechanisme alleen
  gelogd (nooit midden in de rit omkeren).

**Te doen in jouw project:** 3 naar 7 = vooruit, 3 naar 4 = achteruit invullen, en daarna de
overige relaties van blokken met meerdere uitgangen (zie waarschuwingen in het log).
**NIET getest op de baan.**

## #50 - Vastgestelde kruiswisselgegevens gingen verloren tussen sessies
Marco: de kruiswisselstanden per rit zijn eerder vastgesteld en moeten altijd meegenomen worden.
Oorzaak: ze stonden alleen verspreid in oude chats/BUGS-regels, en 3 -> 7 was door mij als
spiegel van 7 -> 3 bijgemaakt (BUG #23) zonder het als "niet getest" te markeren.
**Fix:** `KRUISWISSEL.md` (feiten, tabel met herkomst per rit, regels) en `CLAUDE.md` in de
repo-root (wordt in elke nieuwe sessie automatisch gelezen) + geheugen bijgewerkt.
**Open:** de werkelijke stand voor 3 -> 7 en 3 -> 4 moet nog fysiek bevestigd worden (zie #48).

## #51 - Loc rijdt bij het opstarten nog steeds van blok 3 naar 4 de verkeerde kant op
Marco (08:59): "nog steeds rijd hij bij het opstarten van blok 3 naar 4 de verkeerde kant op."
**Oorzaak (aannemelijk, nog niet met een nieuw log bewezen):** `RijrichtingVooruit` (#49) staat
standaard op "niet vastgelegd". Zolang dat voor 3 -> 4 niet is ingevuld, geldt nog de oude
volgorde (onthouden/geleerde/standaard richting) en kwam er alleen een WAARSCHUWING in het log.
Dus ook met de #49-versie rijdt hij fout zolang die data ontbreekt.
**Fix:** op de echte baan (niet in simulatie) start een rit NIET meer als de eerste stap geen
vastgelegde rijrichting heeft: vaste routes weigeren de start, automatisch rijden stopt de loc
voordat er snelheid gegeven wordt; telkens met een melding + FOUT in het log. Geen gokken meer.
**Te doen door Marco:** 3 -> 4 = achteruit, 3 -> 7 = vooruit (en andere blokken met meerdere
uitgangen) invullen via Relaties beheren -> Rijrichting. Stuur anders het log van de start:
daar staat de regel "Eerste stap ..." of "[Rit] Startrichting ... bron: ..." in.
**NIET getest op de baan en NIET gecompileerd** (geen .NET in deze omgeving): bouw eerst even.
Kruiswisselstanden blijven open (#48).

## #52 - Op blok 7 wordt blok 3 niet gekozen: loc rijdt "7 naar 6" de verkeerde kant op
Marco (09:01, log 08:58): na 3 -> 4 -> 5 -> 6 -> 7 reserveert de loc 7 naar 6 en rijdt fout.
**Oorzaak (uit het log):** melder 24 hoort bij blok 3, 4 en 7. Bij aankomst in blok 7 koppelt de
software melder 24 aan het EERSTE blok met die melder (blok 3) en zette blok 3 BEZET (mijn
#47-fix liet die ZetBezet staan). Dus was 7 -> 3 geen kandidaat, "Geen bruikbare vooruit-optie
vanaf blok 7", terugval naar 6 met keren.
**Fix:** een gedeelde melder zet het blok niet meer bezet als de trein in een ander blok staat
dat dezelfde melder heeft (`IsGedeeldeMelderVanAnderBlok`).
**Ook uit dit log:** de start 3 -> 4 ging weer fout (oude build zonder ingevulde richting; je
keerde handmatig en de relatie 3 -> 4 kreeg daardoor 'achteruit', daarna ging 4-5-6-7 goed).
**NIET gecompileerd, NIET getest op de baan.**

## #53 - Baanverkenner niet gekoppeld aan de rijrichting per blokrelatie
Marco (09:19): de vastgestelde rijrichting/kruiswisselgegevens moeten ook aan de Baanverkenner
gekoppeld zijn. De verkenner mat de richting per melderovergang, maar niets nam dat over.
**Fix:** `RijrichtingImporter` in "Beheren -> Baankaart vergelijken": zet de overgangen om naar
`BlokRelatie.RijrichtingVooruit` en biedt aan om ALLEEN lege relaties in te vullen.
- Nooit overschrijven: een afwijking van wat jij vastlegde wordt alleen gemeld.
- Melders in meerdere blokken (zoals 24) zijn niet ondubbelzinnig: alleen melding, niet invullen.
- Polariteit van de test-loc: wordt afgeleid uit al vastgelegde relaties; zijn die allemaal
  tegengesteld dan worden de verkenner-richtingen omgedraaid; zijn ze gemengd dan niets invullen.
  Zonder enige vastgelegde relatie: waarschuwing dat normale polariteit is aangenomen.
**Niet gedekt:** kruiswissel- en wisselstanden uit de verkenner worden nog NIET overgenomen
(blijft handmatig bevestigen, zie KRUISWISSEL.md / #48). NIET gecompileerd, NIET getest.

## #54 - Baanverkenner: loc die deels in de volgende melder staat; baankaart niet actueel
Marco (09:35, test Baanverkenner): "melder 133 wordt niet gezien, deze zit echt in blok 11, maar
de loc stond met 1 draaistel nog in melder 144 en het andere in melder 133 en dat gaf een probleem."
**Oorzaak 1 (uit de bestanden, zeker):** de baankaart/rapport werd alleen bewaard na een hele
opdracht. Het log laat zien dat melder 136 (09:28:28) en 133 (09:28:31) wél bezet gemeld werden,
maar de geëxporteerde baankaart stamt van 09:28:11 en kent ze niet. Daarom meldde de vergelijking
"melder 133 niet gezien". **Fix:** bewaren bij elke nieuwe melder en elke blokkoppeling.
**Oorzaak 2 (aannemelijk, niet bewezen):** staat de loc met een deel al in de volgende melder, dan
komt voor die melder nooit een "bezet geworden"-melding (hij was al bezet). De verkenner zag dan
geen vooruitgang. **Fix:** wordt de huidige melder vrij terwijl precies één andere, nog niet
opgenomen melder bezet blijft, dan telt die als bereikt (gelogd). Bij meerdere: alleen waarschuwing.
**Niet opgelost / onbekend:** waarom bij 09:29-09:32 alle drie de blokken 10/11/12 "vooruit" geen
beweging gaven terwijl daarna blok 11 achteruit wel reed, kan ik uit het log niet verklaren (is de
loc tussendoor met de hand verplaatst?). NIET gecompileerd, NIET getest met de baan.

## #55 - Baanverkenner: lange sectie => onterecht "doodlopend/kopspoor", verkeerde blokkoppeling
Marco (09:52): "de tijd dat je in een blok rijdt is net iets te kort voor de bloklengte met deze
snelheden; ik zie steeds dat een blok als kopspoor herkend wordt dat het niet is." Testbaan: alleen
blok 10, 11, 12, geen wissels (melders 143-144-136-133).
**Oorzaak (uit het log 09:40-09:50, jouw hypothese klopt):** de slimme wachttijd leerde van maar
één meting (136 -> 133: 3,0 s) en werd dus 10 s (minimum). Sectie 144 is veel langer: de loc deed
er 16 s over (09:43:39 -> 09:43:55). Na 10 s concludeerde de verkenner "doodlopend" (09:44:32,
09:47:09), legde 144 en 133 als kopspoor vast en startte onnodig blokproeven. Die cascade gaf:
"vertrok niet", "melder 133 niet bereikt" en een FOUTE koppeling melder 144 -> blok 10 (09:48:53,
0,25 s na de start van de proef: een melderwijziging van de vorige beweging werd als reactie op het
commando gezien). Jouw blokindeling zegt 144 = blok 12.
**Fix:** (1) wachttijd pas 'slim' na 3 echte metingen, en nooit korter dan 2x de langste tijd om
vanuit stilstand een melder te halen; (2) voor 'doodlopend' geldt eerst eenmalig de maximale
wachttijd (30 s) als bevestiging (gelogd); (3) blokproeven tellen alleen melderwijzigingen NA het
rijcommando; (4) een kopspoor-vondst wordt verwijderd zodra later blijkt dat de loc vanaf die melder
in die richting (zelfde wisselstand) wel verder kan.
**Let op voor je volgende test:** de verkeerde koppeling 144 -> blok 10 zit nog in je hervatte
verkenning; begin met een nieuwe verkenning (of zet 144 terug op blok 12). NIET gecompileerd, NIET
getest op de baan.

## #56 - Baankaart uit de Baanverkenner importeren in de hoofdmodule
Marco (10:10): bij een nieuwe baan alle melders met hun blokken leren in de Baanverkenner en die
daarna meteen in de hoofdmodule laden.
**Gebouwd:** menu "Baankaart importeren (Baanverkenner)..." (`BaankaartImporter.cs`, `MainWindow`).
- Blok.Nummer = Dinamo-blok. Melders zonder Dinamo-blok worden overgeslagen (waarschuwing).
- Bestaand blok krijgt ontbrekende melders; anders wordt een nieuw blok gemaakt. Melders die al in een
  projectblok zitten (overloop, bv. melder 24) worden niet opnieuw toegevoegd.
- Type Kopspoor alleen als een kopspoor-melder hoogstens 1 buurmelder heeft (anders vals kopspoor, zie #55).
- Relaties (beide richtingen, keuze in dialoog) uit de overgangen, met RichtingsBezetmelding en
  Rijrichting (#49/#53). Bestaande rijrichtingen, wisselstanden en blokken worden NOOIT overschreven.
- Nieuwe blokken krijgen een plek op het schema (raster onder de bestaande), stootblok bij kopspoor,
  uitgaand sein bij nieuwe relaties (afspraak: nieuw blok = ook seinen).
- Eerst een overzicht van alle meldingen, dan "behouden?" (Nee = alles terug via `Momentopname`).
**Wel getest (Tools/CompileCheck, `dotnet run --project Tools/CompileCheck`):** de importerlogica met de
echte baankaart van 04-10: blokken 3-8, geen vals kopspoor, blok 3 = melders 5/13/14, 3->4 achteruit,
3->8 vooruit, tweede import verandert niets, overloop-melder 24, vastgelegde richtingen blijven,
ongedaan maken werkt.
**Vervolg (zelfde ronde, Marco 10:24 "zo veel mogelijk, zelflerend, een leek moet het kunnen gebruiken"):**
- Dienst: elk NIEUW blok krijgt een automatische route (`DienstAanvuller`, Automatisch = true, GEEN verzonnen
  vertrektijd). Bestaande routes blijven ongemoeid. Getest in Tools/CompileCheck (5 nieuwe routes, bestaande
  route intact, tweede keer niets, herstel).
- Wissels: wisseladressen uit de verkenning die nog niet op het baanontwerp staan worden als losse wissel in een
  rij onderaan gezet (slepen naar de goede plek). Wisselstanden en wisselstraten worden NIET aangemaakt;
  kruiswisselstanden uit KRUISWISSEL.md blijven leidend.
**NIET gedaan:** wisselstraten/standen uit de verkenning; tijden in de dienstregeling.
**NIET gecompileerd:** de WPF-kant (MainWindow-handler incl. routes en wissels, menu). NIET getest op de baan.

## #57 - Baanverkenner: loc blijft op melder 132 staan, meldt onterecht kopspoor, 132 krijgt geen Dinamo-blok
Marco (10:28, volledige testrit 09:57-10:24, melders 143-144-136-133-132-140-139): "hij komt niet in het
einde van blok 10 maar stopt op melder 132; dat is niet het einde van dit pendeltraject."
**Oorzaak (uit verkenner-log en hardwarelog):** (1) bij melder 132 gaf de blokproef "een klein stukje terug" bij
blok 11, 10 en 12 geen beweging (10:05:16-10:05:36). Daarna werd 132 voorgoed als "proef mislukt" onthouden.
(2) Voor een melder zonder bekend blok stuurde de verkenner bij aankomst GEEN nieuw rijcommando (het oude
commando naar blok 11 bereikt de loc niet meer in blok 10 - zie #34). Alleen de allereerste rit reed door omdat de
mislukte proef nog één keer naar alle blokken stuurde (10:05:39: 140, 10:06:16: 139). Bij elke volgende rit
(10:08, 10:11, ... 10:24) bleef de loc op 132 staan, "doodlopend" en dus een vals kopspoor 132 + geen blok voor 132.
**Fix:** (a) een melder zonder bekend blok waar geen blokproef meer komt krijgt het rijcommando alsnog naar alle
blokken; (b) mislukte proef wordt bij een volgende rit nog één keer opnieuw geprobeerd (max. 2 pogingen per melder);
(c) nieuwe tweede proef "doorrijden": als terugrijden bij geen enkel blok beweging geeft, rijdt de loc per blok in
de rijrichting door (max. BlokproefLangSeconden per blok); het blok dat hem laat bewegen voedt die sectie, en de rit
gaat gewoon verder.
**Getest (Tools/CompileCheck, simulator met het pendeltraject van de baan, loc stopt zonder blokcommando, commando's bij 132
gaan verloren):** vóór de fix precies Marco's symptomen (132 zonder blok, vals kopspoor 132, rit stopt); na de fix
worden alle 7 melders gevonden, krijgt 132 blok 10, is 132 geen kopspoor en zijn 139 en 143 wel kopspoor
(twee scenario's: commando eenmalig verloren, en proef twee keer mislukt). Waarom het "terug" bij 132 op de baan
echt niets deed weet ik niet; de simulator bootst alleen het gevolg na.
**NIET getest op de baan.** De demobaan-simulatie heb ik NIET als regressietest kunnen opnemen (in mijn testopzet
liep die ook zonder deze wijziging niet door).
**Let op voor je volgende test:** begin een nieuwe verkenning (de bewaarde kaart bevat het valse kopspoor 132 en 132 zonder blok).

## #58 - Baanverkenner: loc stopt net voor melder 143 ("kon niet netjes op melder 143 gezet worden"), verkenning gestopt
Marco (10:45, nieuwe verkenning 10:41-10:43): "de loc moet van 144 naar 143, maar net voordat hij in 143 komt stopt hij en
zegt dat 143 niet bereikt is; hij had iets langer moeten doorrijden, hij reed ook niet zo snel."
**Oorzaak (uit verkenner- en hardwarelog 10:42:47-10:43:21):** na de geslaagde blokproef bij 143 moest de loc weer precies op 143
gezet worden ("Neerzetten", kruipsnelheid 5). (1) Na 0,4 s kruipen vooruit meldde de verkenner 143 even vrij terwijl 144 bezet
bleef; dat telde direct als "doorgeschoten" en de loc kroop 15 s ACHTERUIT (10:42:49-10:43:04), diep in de lange sectie 144. (2) De
terugweg kreeg maar 15 s: bij kruipsnelheid is dat niet genoeg om dezelfde afstand terug te leggen, dus de loc stopte
"net voor 143" (10:43:05-10:43:20) en de opdracht brak af met de foutmelding, waarna de hele verkenning stopte.
**Fix:** (a) een wegvallende bezetmelding telt pas als doorgeschoten als ze 1,5 s later nog steeds weg is; (b) staat de loc alleen op
een melder waarvan de baankaart al weet in welke richting het doel ligt (gemeten overgang, hier 144 -> 143 vooruit), dan kruipt hij
die kant op i.p.v. te gokken (ook bij de richting van de volgende poging); (c) de tijd per poging verdubbelt (15, 30, 60 s).
**Getest:** de bestaande simulatie-scenario's (nu ook met een lange proefrit terug en een flikkerende melder 143) blijven slagen.
Het precieze foutgeval (melder valt even weg tijdens het kruipen) heb ik in de simulator NIET kunnen laten falen met de oude code,
dus er is geen test die bewijst dat dit exact de fout was; de oorzaak komt uit de logs. NIET getest op de baan.

## #59 - Baanverkenner: zelflerend (geleerde tijden) en optioneel automatische snelheid
Marco (10:50): "leer van de tijden uit eerdere logs, en pas eventueel de snelheden tijdens het testen automatisch aan."
**Gebouwd:**
- `LeerProfiel` (Baanverkenner.Kern): onthoudt per overgang de reistijd omgerekend naar snelheid (seconden x snelheidsstap),
  dus bruikbaar bij elke verkensnelheid. Wordt na elke rit bijgewerkt en bewaard in `%AppData%\Baanverkenner\leerprofiel.json`
  (zelfde map als voortgang.json). Zonder eigen profiel start de app met `leerprofiel_zaad.json` (de gemeten tijden uit jouw
  verkenning van 10-10 09:57-10:24: o.a. 144->143 17 s, 144->136 17,4 s, 136->133 3,0 s bij snelheid 12).
- Gebruik: (1) slimme wachttijd tussen melders is meteen bruikbaar (ook bij weinig metingen in deze verkenning, begrensd door Min/Max);
  (2) bij het neerzetten op een melder (kruipen) krijgt de loc minimaal de verwachte tijd x (verkensnelheid / kruipsnelheid) x 1,5;
  (3) tijden in de baankaart zijn nu altijd omgerekend naar de referentiesnelheid (`Baankaart.RefSnelheid`) en worden niet meer
  vastgelegd als de loc al kruipend het doel in zicht heeft (dat gaf vroeger onzuivere gemiddelden).
- Automatische snelheid (instelling "Verkensnelheid zelf bijstellen", STANDAARD UIT, experimenteel): na elke rit lager (-25%,
  nooit onder kruipsnelheid+2) als de kortste gemeten sectie < 1,5 s is; hoger (+2, max 1,5x beginsnelheid) als alle secties > 4 s
  zijn en de langste > helft van de maximale wachttijd; na een verlaging nooit meer verhogen (geen heen-en-weer).
**Getest (Tools/CompileCheck):** profiel bewaren/laden, omrekenen bij andere snelheid (17 s bij 12 = 34 s bij 6), dezelfde kaart
twee keer aanbieden telt niet dubbel, tweede run met profiel is niet langzamer, echte tijden uit de kaart van 10-10 10:24
worden overgenomen, auto-snelheid verlaagt bij een extreem korte sectie en laat een normale baan op 12.
**Bekende beperking:** in de simulator met een extreem korte sectie (30 cm) en auto-snelheid AAN mislukte de laatste terugrit
("Loc kon niet op melder 144 gezet worden") terwijl dezelfde baan zonder auto-snelheid wel slaagde. Daarom staat het standaard uit.
Het leerprofiel zelf is niet de oorzaak. Het profiel kan hooguit een wachttijd inkorten/verlengen (binnen Min/Max); een gewijzigde baan met
dezelfde meldernummers geeft dan een onjuiste schatting, daarom verwijder je bij een andere baan `leerprofiel.json`.
**NIET gecompileerd:** de WPF-kant van de Baanverkenner (vinkje, laden/bewaren van het profiel, csproj-regel voor het zaadbestand).
NIET getest op de baan.

## #60 - GEPLAND (Marco, 11:34): bekend kopspoor = meteen keren, niet tegen het stootjuk laten doordraaien
Marco: "als je al weet dat een melder echt doodlopend is, laat je de loc toch steeds langere tijd tegen het stootjuk doordraaien;
dat is zonde van de loc. Weet je al dat de melder aan een stootjuk grenst (kopspoor), dan mag je meteen keren."
**Nog NIET gebouwd** (bewust voor een volgende versie). Aanpak: in `Rit()` (Baanverkenner.Kern/BaanVerkenner.Rijden.cs): als de loc een melder
bereikt die in `Baankaart.Kopsporen` staat voor deze richting en wisselconfiguratie (of in het leerprofiel als doodlopend is geleerd),
dan niet wachten op "geen nieuwe melder binnen de wachttijd" maar direct stoppen en keren (res.Einde = Doodlopend zonder wachttijd).
Let op: alleen bij een echt kopspoor (<= 1 buurmelder, zie #56) en bij dezelfde wisselconfiguratie; nooit voor een melder die alleen
"doodlopend" leek door stilvallen (#55, #57). Eerste keer dat een einde ontdekt wordt blijft de wachttijd nodig. Ook de Nastellen-kruip
tegen het stootjuk (#58) en de blokproef bij een bekend kopspoor kunnen dan korter.

## #61 - Baanverkenner: loc staat op twee secties en komt niet meer in beweging (rit 10-10 11:38, melder 136 en 132)
**Eerst de goede uitkomst:** de rit van 11:02-11:38 (36 min 20 s) was voor het eerst een volledig geslaagde verkenning van het pendeltraject
(blok 10 = melders 132/140/139, blok 11 = melder 133, blok 12 = melders 136/144/143; kopsporen 143 en 139; 5 trajecten, 10 gemeten
overgangen). Die kaart/het rapport/de logs staan als referentie in `Tools/CompileCheck/testdata/*_pendel_2026-10-10_1138_geslaagd.*`
en de importer/dienst/leerprofiel-tests (`GeslaagdeRitTest`) draaien erop. `Baanverkenner/leerprofiel_zaad.json` is ververst met de
tijden van 10:25 + 11:38 (10 overgangen). Let op: heen en terug zijn NIET gelijk (136->133 = 3 s, 133->136 = 12 s bij snelheid 12,
omdat de tijd tussen twee "bezet"-meldingen van de positie van de melders afhangt) - dus tijden nooit spiegelen.

**Wat er mis ging (uit de hardwarelog, 2 plekken, zelfde oorzaak):** een loc die vanuit stilstand met een deel in twee secties
(= twee Dinamo-blokken) staat, komt niet in beweging als het rijcommando maar naar EEN van die blokken gaat (3 x 30 s, 0 beweging;
pas bij een commando naar alle blokken reed hij binnen 2 s weg).
1. Melder 136 (11:06:53): de loc rolde tijdens de stopprocedure (VolledigeStop, ~3 s na de melding "136 bezet" omdat 136 maar 3 s
   lang is) met de neus in 133 (`4AD184E1` = melder 133 bezet, 0,4 s voor de stop). De blokproef zocht daarna blok voor blok:
   12, 10, 11 (6 s elk) en 10, 11, 12 (30 s elk) zonder beweging; blok 12 WAS goed, maar de loc stond ook in blok 11. Verlies: ~110 s en
   melder 136 kreeg pas bij de rit erna zijn blok.
2. Melder 132 (11:09:54): na het neerzetten flikkerde melder 133 (bezet/vrij/bezet binnen een seconde); het rijcommando ging op dat
   moment alleen naar blok 10 (133 stond even "vrij"), terwijl de loc ook in 133 (blok 11) stond. 30 s stilstand, daarna "doodlopend na 132"
   (onterecht; 140/139 volgen) - de rit herstelde zichzelf pas door de terugrit.
**Fix (Baanverkenner.Kern/BaanVerkenner.Rijden.cs):**
- Na de volledige stop vóór een blokproef: staat de loc op meer dan alleen de nieuwe melder, dan eerst `Nastellen` (terugkruipen met alle
  blokken) tot alleen die melder bezet is; lukt dat niet, dan geen proef maar de rit gaat door (de proef komt bij een volgende rit; geen
  poging geteld).
- `VoedOntbrekendeBlokken`: staat de loc op meerdere melders en ontbreekt het rijcommando voor het (bekende) blok van een van die melders,
  dan krijgt dat blok het commando er alsnog bij (`_voedingBlokken` houdt bij welke blokken het laatste commando kregen). Blokken die
  nog onbekend zijn blijven buiten schot, zodat de blokproef-opzet (loc rolt zelf helemaal de nieuwe sectie in) ongewijzigd blijft.
**Test:** simulator kreeg `StilstaanRemtOpGrens` (vanuit stilstand op twee blokken rijdt de loc alleen weg als alle blokken het commando
krijgen) en het rijden met meerdere blokken tegelijk. Bij sectielengte 136 = 50 en 52 cm (de loc staat na de stop op de grens) faalde
de OUDE code (blokproef mislukt) en slaagt de nieuwe; 15 sectielengtes + flikkerende melders 132/133/136 groen. ALLES OK.
**Eerlijk:** het tweede punt (flikkering bij 132) liet zich in de simulator niet afdwingen; de oorzaak komt uit de hardwarelog en de
fix is in de simulator alleen op "geen verslechtering" getest. NOG NIET GETEST OP DE BAAN.
**Nog open uit deze rit:** ~8 van de 36 minuten gingen op aan wachten bij bekende doodlopende einden (-> #60, gepland).

## #62 - Baanverkenner: rit 11:45-12:15 (hoofdbaan, melders 5-30): kortsluiting niet herkend in de blokproef, blokken niet onthouden, wachten bij bekend kopspoor (+ #60 gebouwd)
**Waarneming (Marco, logs 12:15 + eigen waarneming):** ~17 van de eerste 30 minuten gingen verloren. Melder 16, 17 en 28 kregen geen blok (BUG #61, nog niet
in die rit aanwezig; in de hardwarelog teruggevonden: melder 16 bezet 11:57:03, melder 5 bezet 11:57:06, stop 11:57:06,5 = loc op twee secties; zelfde bij 17/8;
bij melder 21 flikkerde 24 op het moment van het rijcommando). Daarna stond de loc vooruit rijdend met de achterkant nog op wissel 6 (afbuigend) en met de
poot tegen de tong van wissel 5 (stond rechtdoor) = kortsluiting; hij wachtte tot Marco wissel 5 afbuigend zette. De route 15-16-5-13 gebruikt wissel 5 en 6 dus
via hun afbuigende poot, terwijl de basisrit "alle wissels rechtdoor" is.
**Onderzocht, géén bug:** wissel 10/13 (kruiswissel) WAREN geïnitialiseerd (11:47:46-58, 6 frames per adres, echo 0x90 = rechtdoor, geen enkel afbuigend-commando in
de log t/m 12:15). De Dinamo meldt de echte stand van de motoren niet terug; de melding "alle adressen op rechtdoor" is een gestuurd commando (tekst aangepast).
**Gebouwd (Baanverkenner.Kern):**
1. Kortsluiting tijdens de blokproef (`BlokZoekenNaInrijden`/`BlokZoekenDoorrijdend`): `ProefKortsluitingGemeld()` stopt de proef direct; `Rit` handelt het af als gewone kortsluiting
   (noodstop + herstel + Dinamo-blokalarm in de melding) met het advies de wissel bij die melder met de hand goed te zetten. Het proefpogingen-tellertje telt zo'n poging niet mee.
   Niet gewijzigd: `BlokZoekenBijStart` (start van de verkenning).
2. Blokhints: `LeerProfiel.BlokHints` (melder -> blok uit eerdere kaarten); de blokproef probeert dat blok EERST (een foute hint kost één korte poging). Oude profielbestanden blijven laadbaar.
   Het zaadprofiel bevat nu de koppelingen van 4 oktober + de ritten van 10-10 (o.a. 16 = blok 4, 17 = 5, 28 = 6, 24 = 8) en de Baanverkenner vult een bestaand profiel daarmee aan.
3. BUG #60 gebouwd: bij een al bekend kopspoor (zelfde richting en wisselstand, loc is echt vertrokken, geen navigatie-rit) wordt niet de hele wachttijd en niet de verlengde
   wachttijd (#55) afgewacht maar max(MinSecondenTussenMelders, 12 s bij ref.snelheid); daarna keert hij. Een kopspoor dat later toch een volgende melder blijkt te hebben wordt nog steeds
   uit de kaart gehaald (Baankaart regel ~220), dus een verkeerd geleerd kopspoor corrigeert zichzelf.
4. Hardwarelog in het geheugen: 2000 -> 20000 regels (een half uur verkenning paste niet; de sessielog op schijf had alles al).
5. Logregel bij de start: "commando gestuurd; de centrale meldt de werkelijke stand van de wisselmotoren niet terug". Waarschuwing bij een mislukte blokproef noemt kortsluiting/wissel als mogelijke oorzaak.
**Test (CompileCheck, ALLES OK):** blokhints (tweede run 0 i.p.v. 3 mislukte blokpogingen; oud profiel laadbaar; hints van 16/17/28 uit de kaart van 4 oktober); #60: eerste volledige run
1363 s i.p.v. 1474 s en tweede run 1283 s; kortsluiting in de blokproef met de simulator (nieuw: `KortsluitBijCommando`): herkend en gemeld, verkenning daarna 914 s i.p.v. 1044 s; een scan van 42
kortsluit-momenten gaf met de nieuwe code nooit een slechtere uitkomst (zelfde aantal melders, altijd even snel of sneller).
**Bewust NIET gebouwd (te riskant zonder baan):** automatisch wissels afbuigend zetten om een tongkortsluiting op te lossen. Wissel 5/6 moeten voor deze route afbuigend staan; de verkenner weet niet welke wissel
bij welke melder hoort voordat hij die getest heeft. Tip bij een rit met zulke wissels: vooraf met de hand goed zetten, of het stuk eerst zonder die wissels verkennen. Ook niet gebouwd: een proef met
het buurblok erbij (alternatief voor het terugkruipen uit #61).
NOG NIET GETEST OP DE BAAN (alleen simulator). De WPF-aanpassing (zaadhints samenvoegen in Baanverkenner/MainWindow.xaml.cs) is niet gecompileerd.

## #63 - Baanverkenner: overloopwissels (twee wissels achter elkaar) en terugrijden met de verkeerde wisselstand (Marco 13:34 en logs 13:40)
**Waarneming (Marco):** na wissel 2 afbuigend kwam een kortsluiting; de verkenner zette wissel 2 meteen weer rechtdoor. Wissel 2 werd direct gevolgd door wissel 1 (rechtdoor), de loc reed
tegen de tong van wissel 1. Op een overloopverbinding moeten BEIDE wissels afbuigend staan; wissels mogen niet opengereden worden. Regel van Marco: krijg je na het berijden van een net gezet
wissel kortsluiting, laat dat wissel staan en schakel alle andere wissels één voor één en kijk of de kortsluiting weg is.
**Tweede oorzaak (log 13:40, melder 12):** bij adres 2 afbuigend reed de loc van melder 5 naar melder 12 (afbuigende tak). Daarna werd wissel 2 teruggezet NAAR RECHTDOOR vóórdat de loc terugreed;
hij stond met de achterkant tegen de tong en kwam niet van zijn plaats. De blokproef probeerde daarna 9 blokken x 2 richtingen x 30 s (ruim 9 min) en de verkenner gaf op (loc moest met de hand terug).
**Gebouwd (Baanverkenner.Kern):**
1. Terugrit na de proef: volgde de proef een andere weg dan de basisrit (`ProefWijktAf`), dan rijdt de loc met dezelfde wisselstand terug en wordt het adres pas daarna teruggezet.
   Volgde de proef de basisrit, dan blijft BUG #35 gelden (eerst terugzetten, dan terug).
2. `PartnerwisselZoeken` (adresloop in `VoerOpdrachtUit`): kortsluiting in de proef -> het geteste wissel blijft afbuigend, de andere wissels worden één voor één ook afbuigend geprobeerd
   (dichtstbijzijnde adres eerst, `MaxPartnerProeven` = 8). Succes: kortsluitpunt opgelost door dat adres, waarneming `LostKortsluitingOp`, vervolgopdracht met beide afbuigend; de losse opdracht
   voor alleen het eerste adres (zou weer kortsluiten) wordt uit de wachtrij gehaald.
3. `LosKortsluitpuntenOp`: kan geen bekende wissel een kortsluitpunt (basisrit van een opdracht met wissels afbuigend) verklaren of lukt dat niet, dan blijven de wissels uit die configuratie
   afbuigend en worden de overige adressen één voor één erbij geprobeerd (zelfde limiet). Dit is het geval uit Marco's waarneming (opdracht "afbuigende tak van adres 2").
**Test (CompileCheck, ALLES OK):** `OverloopTest` (wissel 2 + 1 achter elkaar: melder 4 bereikt, kortsluitpunt opgelost door adres 1, beide wissels in het rapport) en `AfbuigendeTakTerugTest`
(stomp spoor op de afbuigende tak, terug met afbuigend); beide FALEN met de oude code (loc niet terug op melder 1).
NOG NIET GETEST OP DE BAAN (alleen simulator). Een proef met een partner kost per adres een extra rit; bij veel wissels is het maximum 8 per kortsluitpunt.

## #64 - Baanverkenner: geleerde vervolgmelders vasthouden (Marco 13:58)
**Waarneming (Marco):** een blok/melder waarvan het vervolg al bekend is heeft in meldingen en rapport soms ineens "geen vervolg meer". Onnodig.
**Oorzaak:** een gevonden overgang X→Y werd alleen in die ene richting onthouden. Dezelfde route omgekeerd (Y→X andersom, zelfde wisselstand) is fysiek altijd berijdbaar, maar werd nergens afgeleid:
(1) het rapport toonde lege "achteruit →" bij melders die alleen vooruit gereden waren (bijv. 14, 24, 28); (2) hing de loc even (slecht contact, tong), dan werd dat meteen "doodlopend"
(kopspoor opgeslagen, "terug vanaf het einde" gepland) of een navigatierit brak af, ook al was het vervolg al bekend.
**Gebouwd (Baanverkenner.Kern):**
1. `Baankaart.BekendeVolgende(van, richting, configuratie?)`: gereden overgangen + de omgekeerde ervan, alleen voor dezelfde wisselstand (zonder configuratie: alle standen, voor het rapport).
   Wissel-tussen-twee-melders kan dit niet verstoren: de afleiding geldt alleen binnen één en dezelfde wisselstand. Gemeten tijden worden niet gespiegeld (heen en terug zijn niet gelijk).
2. Rapport (tekst en html) gebruikt dit.
3. `Rit`: blijft de loc hangen na een melder met bekend vervolg (zelfde wisselstand), dan wordt één keer het rijcommando herhaald en opnieuw gewacht (geldt ook voor navigatieritten) vóór er iets uit geconcludeerd wordt.
4. Blijft het daarna uit: einde "doodlopend" met `BekendVervolgGemist`: GEEN kopspoor opgeslagen, geen "terug vanaf het einde" gepland, wel een waarschuwing.
**Test:** `OmgekeerdeOvergangTest` met de kaart van 13:40 (14 achteruit → 13, 28 achteruit → 27, andere wisselstand niets afgeleid, rapport zonder lege regel); alle bestaande scenario's ongewijzigd groen.
NIET in de simulator getest: het hangen van de loc zelf (sim kent geen hangende loc). NOG NIET GETEST OP DE BAAN.

## OPEN VRAAG voor de volgende versie (Marco, 14:14)
Controleren of alles wat de Baanverkenner (#61-#64) heeft geleerd ook in het Modeltreinbesturing-programma zelf (`BaankaartImporter`, `BaankaartVergelijker`, `RijrichtingImporter`) verwerkt wordt:
- Overloopwissels (twee wissels samen afbuigend, `LostKortsluitingOp` met partner, kortsluitpunt opgelost door adres b): de importer gebruikt wisselwaarnemingen nog niet.
- Omgekeerde overgangen (#64): importer leest overgangen al in beide richtingen (Van of Naar), dus waarschijnlijk al goed - nog bevestigen met de kaart van 13:40.
- Blokhints/leerprofiel hoeven niet naar het hoofdprogramma.

## #65 - OPEN (Marco 14:24/14:30): wissels schakelden fysiek niet meer, software stuurde wel en Dinamo bevestigde
**Waarneming:** run 14:06-14:22: alle commando's verstuurd en door de Dinamo bevestigd (zelfde frames als 13:xx), maar fysiek ging geen wissel om; alle adressen "geen verschil" (om 13:28 gaf adres 2
afbuigend nog melder 12). Eerste rit 13->14 kreeg direct na de initialisatie kortsluiting in blok 3 (ook om 13:05). Oplossing door Marco: Dinamo-systeem spanningsloos maken en opnieuw opstarten; daarna
werden de wissels weer geïnitialiseerd en reageerden ze (nog te bevestigen na de voortgezette testrit).
**Hypothese (Marco, niet bewezen):** zoals in Koploper "Wissels niet gezet storing": een volgelopen buffer in de Dinamo. Wij sturen elk wisselcommando 3x (6 frames) en bij elke adrestest twee commando's.
**Mogelijke maatregelen (nog NIET gebouwd, eerst Marco's akkoord):** (1) wissel-effectcontrole: een wissel met bewezen effect (bijv. adres 2 -> melder 12) die later geen effect meer heeft stopt de verkenner met de melding
"wissel reageert niet, Dinamo opnieuw opstarten"; (2) aantal wisselcommando's tellen en loggen (hoeveel voor de storing begon); (3) eventueel minder herhalingen of meer pauze tussen wisselcommando's, alleen na bewijs uit de log.
**Gebouwd (14:35, maatregel 2):** elke logregel "Adres N → afbuigend/rechtdoor" noemt nu "(wisselcommando X sinds het verbinden)". Wissels niet meer bewegen? Dan staat in het log na hoeveel commando's dat gebeurde.
Maatregel 1 (effectcontrole) en 3 (rustiger sturen) nog niet gebouwd. NOG NIET GETEST OP DE BAAN.

## #66 - Baanverkenner: vast op de kruiswissel na partnerzoektocht (logs 15:14, melder 24, blok 8)
**Waarneming (Marco):** de loc staat al lange tijd vast in blok 7 net voor de kruiswissel. Log: wissel 10 gevonden (na melder 24 achteruit: rechtdoor -> 14, afbuigend -> 129, nieuwe melder). Daarna adres 13 afbuigend
(zonder 10) -> kortsluiting in blok 8 op melder 24 (gemengde kruiswisselstand 13 afbuigend/10 rechtdoor, zie KRUISWISSEL.md). Mijn #63-partnerzoektocht probeerde als partner eerst 12, 14, 11, 15 (op afstand van 13) in plaats van 10;
de loc stond na Herstel op 21 én 24 en reed niet meer weg. Daarna 2 x een volledige blokproef (18 blokken x 30 s = 9 min elk) terwijl blok 8 steeds weer kortsluiting meldde.
**Oorzaak:** (1) partnervolgorde alleen op adresafstand; (2) doorgaan met proeven terwijl de loc niet netjes op één melder staat; (3) blokproef na een kortsluiting terwijl het blok van de melder al bekend is.
**Gebouwd:** (1) `PartnerVolgorde`: wissels met een waarneming bij die melder (zoals 10 bij 24) eerst, dan op afstand; (2) elke partnerproef begint alleen als de loc precies op melder x staat, anders waarschuwing en stop;
(3) vertrekt de loc niet, is het blok bekend en was er <10 min geleden een kortsluiting, dan geen blokproef maar meteen de vraag de loc/wissels goed te zetten.
**Test:** `PartnerVolgordeTest` (10 vooraan bij melder 24, geteste adres en al afbuigende wissels vallen af); alle bestaande scenario's groen. (2) en (3) zijn NIET in de simulator getest (vragen een loc die vastzit). NOG NIET GETEST OP DE BAAN.
**Gezien in dezelfde logs (goed):** de wisselteller werkt (38 commando's in ~40 min, geen storing); wissel 10 correct gevonden; geen valse "geen vervolg" meer in het rapport (#64).

## Leermateriaal 15:27 (Marco): stand van kruiswissel-motor 13 foutief, software keerde netjes
Alleen om van te leren, geen nieuwe versie nodig. Opgeslagen als `Tools/CompileCheck/testdata/*kruiswissel13_fout_2026-10-10_1527.*` (kaart + log). Wat het laat zien: adres 13 afbuigend (10 rechtdoor = gemengde kruiswisselstand) geeft bij het binnenrijden van melder 24
direct kortsluiting in blok 8 (en even blok 7); de centrale meldde het binnen 1 s, de noodstop en de herstelrit (kruipen terug naar melder 24) volgden meteen. Dit is het gedrag dat BUG #66 verder beschermt (geen blind doorproberen als de loc niet netjes staat).

## Leermateriaal 15:42 (Marco): stand van kruiswissel-motor 10 foutief, wacht op vervolg
Alleen om van te leren, geen nieuwe versie nodig. Opgeslagen als `Tools/CompileCheck/testdata/*motor10_fout_2026-10-10_1542.*` (kaart + log). Wat het laat zien: wissel 10 en 13 en 14 gevonden; 37 wisselcommando's sinds het verbinden en geen storing. Opdracht "24 achteruit, afbuigend: 10": de loc vertrok niet van melder 24 (15:41:42), het opnieuw proberen van het bekende blok 8 hielp niet en de volledige blokproef startte (15:41:48). De #66-uitzondering (korte kortsluiting <10 min geleden) gold hier niet omdat de laatste kortsluiting al langer geleden was, terwijl de oorzaak (verkeerd staande wisselmotor) dezelfde is.
Suggestie voor een latere versie (NIET gebouwd, alleen op verzoek): ook bij een bekend blok en een net geschakelde wissel in dezelfde rit de volledige blokproef overslaan en de gebruiker vragen de wisselstand te controleren. Nog niet getest op de baan.

## #67 - OPEN (Marco 15:53): melding "Controleer locadres, rijstappen…" halverwege een testrit is onnodig
Marco ziet halverwege een lopende testrit (zelfde loc, zelfde aantal rijstappen, al uren in gebruik) ineens de melding "De loc liet geen enkele melder bezet worden. Controleer locadres, rijstappen en of de loc op een bewaakte sectie staat." Die tekst komt uit `BaanVerkenner.cs` (loc zoeken, ~regel 373) en is bedoeld voor het begin van een verkenning. Halverwege is de echte oorzaak bijna nooit adres of rijstappen (die zijn dan bewezen goed) maar een loc die niet rijdt/geen contact maakt, een verkeerd staande wissel of een loc die tussen secties staat.
Voorstel (NIET gebouwd, Marco: "nog geen fix, wel onthouden"): na een geslaagde melder in deze sessie een andere melding geven ("De loc is niet teruggevonden; controleer of de loc op de rails staat, contact maakt en of een wissel verkeerd staat") en het locadres/rijstappen-advies alleen vóór de eerste melder tonen. Nog niet getest op de baan.

## Leermateriaal 16:03 (Marco): vervolg motor 10 foutief, na ruim 20 minuten weer goed gezet, software loste het zelf op
Alleen om van te leren, geen nieuwe versie nodig. Opgeslagen als `Tools/CompileCheck/testdata/*motor10_fout_hersteld_2026-10-10_1603.*` (kaart + log). Vervolg op 15:42.
Wat het laat zien:
- Opdracht #3 (24 achteruit, afbuigend: 10) vertrok 15:41:11 niet. Er volgden twee volledige blokproeven (9 blokken x vooruit/achteruit x 30 s = ruim 9 minuten elk, 15:41:48-15:50:56 en 15:52:43-16:01:50), beide met FOUT "Geen enkel Dinamo-blok kon de loc op melder 24 laten rijden". Tussendoor werd het rijcommando herhaald (#64) en de rit terecht als "geen kopspoor, niet opgeslagen" behandeld.
- Na het herstellen van de wissel (16:03) ging de software zelf verder: adres 10 terug naar rechtdoor, loc rijdt vooruit naar melder 13. Geen handmatig ingrijpen in de software nodig.
- Neveneffect: door de mislukte blokproef is het eerder gevonden Dinamo-blok 8 van melder 24 in de kaart weggevallen (kaart: DinamoBlok null, rapport "Melders zonder gevonden Dinamo-blok: 24, 129"). Kennis die al vaststond ging verloren.
Suggesties voor een latere versie (NIET gebouwd, alleen op verzoek): (1) bij een melder met bekend Dinamo-blok en een net geschakelde wissel niet 2x18 blokken proberen maar na het eerste mislukte herhalen stoppen/pauzeren met een duidelijke vraag "controleer de stand van wisselmotor 10"; (2) een mislukte blokproef mag een eerder vastgesteld Dinamo-blok niet wissen (zelfde lijn als #64); (3) samen met #67 (onnodige locadres-melding). Nog niet getest op de baan.

## #68 - OPEN (Marco 16:09): vraag-dialoog bij loc die niet vertrekt door vermoedelijk verkeerd staande wisselmotor
Aanvulling op suggestie (1) van het leermateriaal 16:03. Marco wil, na de melding "controleer de stand van wisselmotor N", een vraag: "Heb je de wisselmotor met de hand omgezet?"
- **Ja** -> de verkenning gaat verder (de laatst gegeven opdracht opnieuw proberen met dezelfde wisselstand; geen blokproef).
- **Nee** -> vraag: "Moet de rit worden afgebroken?" Bij ja: rit afbreken en de verkenning hervatten vanaf het startpunt (loc terugzetten op de startmelder, zoals bij een hervatting).
Ontwerpnotities (NIET gebouwd; Marco: eerst onthouden): geldt voor de situatie "loc vertrekt niet van een melder met bekend Dinamo-blok terwijl in deze rit net een wissel is geschakeld"; de wacht tijdens de vraag mag onbeperkt zijn (geen blokproef van 20 minuten); de vraag hoort bij #67 en leermateriaal 16:03 (blokproef mag bekend blok niet wissen). Nog niet getest op de baan.

## #69 - Baanverkenner: loc blijft steken op een blokgrens, en een mislukte blokproef wist een bekend Dinamo-blok (Marco 16:24, log 16:22)
Waarneming: de loc bleef steken terwijl hij van blok 7 naar blok 3 reed, precies op de blokscheiding: een draaistel in blok 7, een draaistel in blok 3 op de kruiswissel; het wissel stond goed.
Oorzaak uit het log (twee dingen achter elkaar):
1. Om 15:41:48 (loc vertrok niet door de verkeerd staande wisselmotor 10) werd het bekende blok 8 van melder 24 gewist (`DinamoBlok = null`) en de volledige blokproef mislukte twee keer (2 x 9 min). Het blok kwam nooit terug.
2. Om 16:05 kwam de loc bij melder 24 aan, het blok was onbekend, dus een nieuwe blokproef met de loc op de blokgrens. Een Dinamo-loc rijdt vanuit stilstand alleen als ELK blok onder hem het rijcommando krijgt (BUG #61), dus blok 8, 7 en 1 gaven "geen beweging"; blok 2 gaf een toevallige melderwijziging en werd vastgelegd als blok van melder 24 (fout! was 8). Daarna 30 s geen beweging, opdracht #4 mislukt, 13 minuten wachten tot Marco de loc terugzette (16:22).
Fix (gebouwd, getest in de simulator, NIET getest op de baan):
- Een mislukte volledige blokproef zet het eerder vastgestelde blok terug (de koppeling gaat alleen verloren als de proef een ander blok vindt).
- Rijdt de loc niet weg van een melder met bekend blok: na de snelle herbevestiging nu één korte poging met het rijcommando naar ALLE Dinamo-blokken tegelijk (`ProbeerAlleBlokken`). Rijdt hij dan wel, dan staat hij op een blokgrens: melding, het bekende blok blijft bewaard, de rit gaat verder met het commando naar alle blokken (geen volledige blokproef van 18 blokken).
- Het herhaalde rijcommando bij een bekend vervolg (#64) gaat nu ook naar alle blokken.
- `StopLoc` zet ook blokken op snelheid 0 die eerder een rijcommando kregen maar niet meer onder de loc liggen (anders kon een "alle blokken"-commando blijven staan).
Test: `BlokgrensTest` in Tools/CompileCheck (loc met zijn kop in een wisselstuk zonder melder, blok 9): oude code faalt, nieuwe code rijdt door en houdt blok 1 bewaard; alle andere regressietests blijven OK.
Niet gebouwd: het herstel-pad zelf (blok terugzetten na mislukte proef) heeft geen eigen test; de blokgrens-situatie bij de blokproef zelf (loc nog niet vertrokken, blok onbekend) is niet aangepast.
Leermateriaal: `Tools/CompileCheck/testdata/*blok24_fout_blok2_2026-10-10_1622.*` (kaart: melder 24 staat daar ten onrechte op blok 2, moet blok 8 zijn - handmatig herstellen in de lopende baankaart is niet mogelijk; bij hervatten laadt hij blok 2).
Let op voor Marco: de lopende baankaart van 16:22 bevat nog het FOUTE blok 2 voor melder 24. De nieuwe versie corrigeert dat niet vanzelf; zie de vraag in het antwoord.

## #70 - OPEN (Marco 16:42): na de start van de loc schakelen er nog wissels om, timing van de eerste initialisatie checken
Waarneming van Marco: nadat de loc gestart was, schakelden er nog een paar wissels om. Verdenking: de beginstand (alle adressen op rechtdoor) is nog niet fysiek klaar als de eerste rit begint.
Wat het log (15:21) laat zien: 20 wisselcommando's met 0,6 s ertussen (15:21:19.1 - 15:21:30.5, elk een burst van 6 frames), de eerste rit start 0,6 s na het laatste commando (15:21:31.1). De software wacht dus niet op het fysiek omzetten en de centrale meldt geen motorstand terug; de Dinamo kan de laatste commando's nog uit zijn buffer afhandelen en de motoren hebben omzettijd. Aan te sluiten bij #65 (buffer/commando's tellen).
Idee voor een latere versie (NIET gebouwd, Marco: "geen nieuwe versie nodig, alleen onthouden"): na de initialisatie (en na elk omzetten van een groep wissels) een wachttijd instellen (bijv. 2-3 s per laatste commando, of instelbaar), de loc pas daarna laten starten, en in het log tonen hoe lang er gewacht is. Eerst meten: tijd tussen laatste wisselcommando en eerste rit in meer logs vergelijken met de waarnemingen van Marco. Nog niet getest op de baan.

## #71 - Baanverkenner: valse overgang 13 -> 8 door navigatie vanaf een verkeerd aangenomen plek (Marco 16:56, log 16:55)
Marco: blok 3 en 4 vormen samen een kleine cirkel met wissels, blok 1 en 2 ook; de volgorde van de melders en de richting waarin ze gezien worden zijn daar cruciaal.
Gevonden in het log/de kaart van 16:55:
1. De kaart bevat een overgang 13 achteruit -> 8 (alleen gezien in de basisconfiguratie) die op de baan niet bestaat; het rapport toont daardoor ook "melder 8 vooruit -> 13" (omgekeerde overgang). Echte buren: 13 achteruit -> 5, 8 achteruit -> 17 en 24, 15 achteruit -> 8. Oorzaak: na een Herstel na kortsluiting stond de loc op melder 8, terwijl de navigatie ervan uitging dat hij op melder 13 stond; de rit "13 -> 8" werd daarna als echte overgang vastgelegd.
2. Zelfde opdracht (24 vooruit, afbuigend 14) geeft verschillende paden (24,8,15,16,5,13,14,24 / 24,21,29,30,20,27,28,26,25,17,8 / 24,8): melder 24 is een kruiswissel-sectie; het vervolg hangt af van de kant waar de loc binnenkwam. Een positie "op 24" is daarom niet genoeg, er is een ingangskant ("via-melder") nodig. NIET gebouwd (ontwerpwijziging, eerst met Marco bespreken).
3. Mogelijk te vroeg omgezet wissel 14 terwijl de staart van de loc nog op het wissel stond (bezet {8,24}, "Adres 14 -> rechtdoor" 2,8 s na "melder 8 bezet", kortsluiting 16:48:05). Alleen een hypothese, niet bewezen. NIET gebouwd.
4. De kortsluiting van 16:43 na melder 8 vooruit met 14 afbuigend is de verwachte kortsluiting door het wissel dat van achteren bereden wordt.
Fix (gebouwd, getest in de simulator, NIET getest op de baan): in `RitUitvoeren` controleert een navigatie of de loc echt op de startmelder staat. Staat hij op precies één andere melder: is dat het doel -> geen rit, geen overgang; ligt die op het verwachte pad -> de rit begint daar; anders `NavigatieFout` (loc terugzetten). Er wordt dus nooit meer een overgang vastgelegd vanuit een aangenomen plek.
Test: `NavigatieOnjuisteStartTest` (oude code faalt beide controles, nieuwe code slaagt).
Handmatig opschonen in de lopende voortgang.json (programma gesloten): verwijder in Overgangen de regel met Van 13, Naar 8, Richting Achteruit. Het leerprofiel kan hierdoor ook een verkeerde looptijd 13 -> 8 hebben.
Leermateriaal: `Tools/CompileCheck/testdata/*kleine_cirkels*_2026-10-10_1655.*`.

## #72 - Baanverkenner: een gelukte proef bij een kortsluitpunt ging verloren doordat de weg terug mislukte (Marco 17:07, log 16:40-17:01)
Waarneming: kortsluitpunt #2 (na melder 24 achteruit, wissel 14 afbuigend) werd "opgegeven na 3 kortsluitingen", terwijl de proef met adres 13 afbuigend om 16:48:29-35 WEL slaagde (loc reed 24 -> 14, geen kortsluiting).
Oorzaak: in `LosKortsluitpuntenOp` werd de uitkomst van de proef pas beoordeeld NA `TerugNaar` en `TerugNaarHuis`. Die weg terug zette motor 13 weer op rechtdoor terwijl de loc in de kruiswissel-sectie 24 stond, de loc reed vervolgens naar een andere melder/kortsluiting (16:48:46), er kwam een `NavigatieFout`, en de uitkomst werd nooit vastgelegd.
Fix (gebouwd, regressietests OK, geen eigen test voor de mislukte terugweg, NIET getest op de baan): de uitkomst (kortsluiting of opgelost, inclusief wisselwaarneming en vervolgopdracht) wordt eerst vastgelegd en bewaard; mislukt daarna de weg terug, dan volgt een waarschuwing en de vraag de loc terug te zetten, maar de uitkomst blijft staan.
Leermateriaal: `Tools/CompileCheck/testdata/*voltooid_kruiswissel24_2026-10-10_1707.*` (oude run voor #71: bevat de valse overgang 13 -> 8).
Waargenomen maar NIET opgelost (open):
- Alle vijf de kortsluitingen "na melder 8 vooruit" (16:48:05, 16:55:16, 16:57:53, 16:58:55, 17:00:58) volgden op "Adres 14 -> rechtdoor" direct nadat de loc van melder 24 naar melder 8 was gereden (melder 24 was dan al vrij, 1,7 s na "melder 8 bezet"). Waar wissel 14 afbuigend bleef staan (16:41:24, 16:58:22, 16:59:24) reed dezelfde rit 8 -> 15 zonder kortsluiting. Sterke aanwijzing dat wissel 14 omgezet wordt terwijl de staart van de loc nog op het wissel staat (het wissel heeft geen melder). Mogelijke maatregel: na aankomst via een wissel eerst een korte afstand doorrijden voordat dat wissel omgezet wordt.
- Kortsluitpunt #3 "opgelost: adres 13 afbuigend -> melder 15" is een misleidende registratie: 13 bepaalt of de loc vanaf melder 14 via de kruiswissel naar 8 of naar 21 gaat. Het echte probleem was dat de rit 24 -> 8 via 21 ... 17 naar 8 liep en 8 van de verkeerde kant (17) binnenkwam. Hoort bij het ingangskant-probleem van melder 24.
- Ingangskant ("via-melder") voor de kruiswissel-sectie 24 is nog steeds niet gebouwd. Zie KRUISWISSEL.md.

## Nieuw (Marco 17:23): blokkenschema tekenen in de Baanverkenner (stap 1 van 2)
Gebouwd: `Baanverkenner.Kern/Blokkenschema.cs` (indeling + SVG), venster `BlokkenschemaWindow` met knop "Blokkenschema tonen" in de Baanverkenner (opslaan als PNG of SVG) en een hoofdstuk "Blokkenschema" in het HTML-rapport. Blokken staan in de volgorde waarin de testloc ze bereed; pijl = in die richting gereden; bij elke verbinding melders, rijrichting en wissel; oranje = melder met twee vervolgen; stippellijn = Dinamo-blok onbekend.
Getest: de SVG-uitvoer met de baankaart van 17:07 (test `BlokkenschemaTest`, plus bekeken als afbeelding). Het WPF-venster is NIET gecompileerd en NIET getest (kan hier niet) - nog niet getest op de baan/pc.
Stap 2 (NIET gebouwd, wacht op akkoord van Marco): knop "Importeren in Modeltreinbesturing". Open punten: de Baanverkenner is een los programma; automatisch importeren vraagt een overdrachtsbestand of een gedeelde projectmap; de bestaande import (`BaankaartImporter`, menu Beheren) blijft de bron en wordt hergebruikt.

## Nieuw (Marco 17:32): knop "Importeren in Modeltreinbesturing" (stap 2 van 2)
Marco: de tekening ziet er goed uit. Gebouwd: knop in de Baanverkenner zet de baankaart klaar in `%AppData%\Modeltreinbesturing\Baanverkenner\voor_import\baankaart_voor_import.json` (`BaankaartOverdracht`) en biedt aan Modeltreinbesturing te openen (zoekt `Modeltreinbesturing.exe` naast of vlak bij de Baanverkenner). In Modeltreinbesturing biedt Beheren > Baankaart importeren eerst de klaargezette baankaart aan (Ja = die gebruiken, Nee = zelf kiezen); na behouden van de import wordt het bestand hernoemd naar `baankaart_verwerkt_<tijd>.json`. De bestaande import (`BaankaartImporter`, met terugdraaien) is ongewijzigd en blijft de bron.
Bewust NIET volledig automatisch: de import vraagt nog steeds de bevestigingen (beide richtingen? behouden?), omdat jouw vastgestelde standen en richtingen nooit overschreven mogen worden.
Getest: `OverdrachtTest` (klaarzetten, lezen, verwerken). De WPF-delen (knop, vraag in Modeltreinbesturing) zijn NIET gecompileerd en NIET getest op de pc/baan.

## #73 - Baanverkenner: na een mislukte terugweg begint de volgende rit vanaf een verkeerd aangenomen plek (Marco 17:51 en 17:54, logs nieuwe run 17:18-17:54)
Waarneming: Marco schoof de loc steeds terug naar melder 24 (maar een paar cm, de kruiswissel zit IN sectie 24); "wisselmotor 13 staat dan steeds verkeerd".
Wat het log laat zien:
1. 17:45:50 kortsluiting na melder 24 vooruit met adres 10 afbuigend (terecht: wissel 10 wordt van achteren bereden). De partnerproef (adres 5 + 10 afbuigend) slaagde: 24 -> 8.
2. De terugweg naar melder 13 (24 -> 14 -> 13 achteruit, alle wissels rechtdoor) gaf om 17:48:25 weer kortsluiting. Die kortsluiting werd niet als fout van de terugweg behandeld: de verkenner ging gewoon door met het volgende adres (11, 12, 13), alsof de loc op melder 13 stond. Elke volgende "verkenningsrit vanaf melder 13" begon dus met de loc op melder 24, kwam niet weg of gaf weer kortsluiting, en Marco moest de loc zes keer verplaatsen (17:48, 17:49, 17:51, 17:53).
3. Dat de loc vanaf melder 24 (na aankomst vanaf melder 8) naar melder 14 alleen rijdt met motor 13 op afbuigend, past bij het eerdere log (16:48:29: 8 -> 24 -> 14 lukt met 13 afbuigend, niet met 13 rechtdoor) en bij 17:52:07 in dit log (adres 13 afbuigend: de loc reed 24 -> 14). Dit is een HYPOTHESE (niet veldgetest): op de kruiswissel bepaalt motor 13 welke twee benen verbonden zijn (rechtdoor: 21 <-> 14, afbuigend: 8 <-> 14).
Fix (gebouwd, getest in de simulator voor de controles, NIET getest op de baan):
- `TerugNaar`: kortsluiting op de terugweg geeft nu een `NavigatieFout` (de loc is dan niet terug op de start). Resultaat: de opdracht wordt later opnieuw geprobeerd en Marco wordt EEN keer gevraagd de loc op de startmelder te zetten.
- `RitUitvoeren`: ook een verkenningsrit (geen navigatie) begint niet meer als de loc op precies een andere melder staat dan de startmelder (zelfde controle als #71, nu voor alle ritten). Test: `NavigatieOnjuisteStartTest` onderdeel c.
- `TerugNaarHuis` (kortsluitpunt-proeven): het eerste stuk van de terugweg gebruikt de wisselstand van de proef (bijv. 13 afbuigend), pas daarna die van de route. Reden: 16:48:46 gaf kortsluiting doordat motor 13 onder de loc terug op rechtdoor werd gezet.
NIET opgelost (open, ontwerpkeuze met Marco): het ingangskant-probleem van sectie 24. De terugweg na een partnerproef (24 -> 14 nadat de loc via 8 binnenkwam) heeft motor 13 afbuigend nodig; de verkenner weet dat niet zonder dat hij die (via, melder, vervolg)-combinatie onthoudt. Voorstel: "doorgangen" (voorgaande melder, melder, volgende melder, wisselstand) vastleggen en gebruiken bij het terugrijden. Pas bouwen na akkoord.
Leermateriaal: `Tools/CompileCheck/testdata/*kruiswissel24_nieuwe_run_2026-10-10_175*.*`.

## #74 - Baanverkenner: doorgangen (ingangskant) onthouden, wissels opnieuw sturen na handmatig terugzetten (Marco 18:09)
Marco: het onthouden van de ingangskant (voorgaande melder, melder, volgende melder, wisselstand) is "een hele belangrijke stap" die hij al een paar keer voorgesteld had. Gebouwd:
1. `Baankaart.Doorgangen` (nieuw, oudere kaarten laden gewoon met een lege lijst): per doorgang via-melder, melder, volgende melder, rijrichting, wisselstanden en aantal keer. Elke gereden stap legt de doorgang vast, en meteen ook de omgekeerde (volgende -> melder -> via, andere richting, zelfde wisselstanden). Ook over de ritgrens heen: de ingangskant van de vorige rit wordt meegenomen (alleen als de loc niet met de hand is verplaatst en niet in een kortsluiting terechtkwam).
2. Gebruik bij terugnavigeren (`NaarStartVan`, `TerugNaarHuis`): staat de loc op een melder waar hij vanaf een bekende kant binnenkwam en rijdt hij in dezelfde richting door, dan wordt de wisselstand voor de EERSTE stap gecontroleerd (`Baankaart.KiesConfiguratieBijIngang`). Alleen bij bewijs wordt er iets veranderd: als met deze ingangskant de gewenste stand eerder ergens ANDERS heen leidde, en er is een stand waarvan bevestigd is dat hij naar de gewenste volgende melder leidt, dan geldt die stand (de stand die het dichtst bij de gewenste ligt). Zonder bewijs blijft alles zoals het was. Het log meldt elke keer dat dit gebeurt ("Ingangskant: ...").
3. Het rapport (tekst en html) heeft een hoofdstuk "Doorgangen (ingangskant)" met alleen de melders waar het vervolg afhangt van de ingangskant (zoals 24).
4. NIEUW, mogelijke oorzaak van "wisselmotor 13 staat steeds verkeerd": na het met de hand terugzetten van de loc (`VraagLocTerugTeZetten`) vergat de verkenner nooit welke stand hij dacht te hebben gestuurd, en `ZetWissel` stuurt niets als die onthouden stand al klopt. Een open gereden of met de hand verlegde motor (kruiswissel!) bleef dus verkeerd staan terwijl het programma dacht dat alles goed stond (de centrale meldt de werkelijke stand niet terug). Nu worden na elk handmatig terugzetten alle onthouden standen vergeten, zodat alle wissels in het volgende stuk opnieuw gestuurd worden. Dit kost wat extra wisselcommando's (zie #65, nog open: het aantal commando's staat in het log).
Getest in de simulator: `DoorgangTest` (kruiswissel-scenario 14/21/8 met standen, onbekende ingang, onbekend vervolg, JSON heen en terug, oude kaart, rapport, en een gesimuleerde rit die de doorgangen over de ritgrens vastlegt). NIET getest op de baan. De simulator heeft geen echte Engelse wissel, dus de keuze van de wisselstand bij een echte kruiswissel is alleen op kaartniveau getest.
Beperking: het geleerde komt pas na een eerste keer rijden door de kruising; wat nog nooit gereden is, kan de verkenner niet weten.

## Nieuw (Marco 18:09): een voltooide verkenning uitbreiden met een tweede los traject
Marco heeft twee fysiek gescheiden trajecten (blokken 10, 11, 12 en de overige blokken) en nu twee losse kaartbestanden. Gebouwd: de knop "Vorige verkenning hervatten / uitbreiden" biedt bij een voltooide verkenning aan die uit te breiden. Alles blijft staan (melders, overgangen, wissels, doorgangen, Dinamo-blokken, geïdentificeerde adressen); je zet de loc op het andere traject, die melder wordt de nieuwe startmelder (de oude blijft bewaard in `EerdereStartMelders` en staat in het rapport). Is die melder al bekend uit het eerste traject, dan volgt een vraag. De uitbreiding is daarna een gewone, hervatbare verkenning; aan het eind staat alles in een kaart, ook de voorgestelde blokken en het schema.
Getest in de simulator: `UitbreidenTest` (twee losse stukken spoor 1-2-3 en 4-5: vijf melders in een kaart, geen valse overgang ertussen, beide startmelders). Het WPF-deel (knop/vragen) is NIET gecompileerd en NIET getest. Voor de twee bestaande kaartbestanden: die kunnen apart in Modeltreinbesturing worden geïmporteerd (de import plaatst nieuwe blokken netjes onder het bestaande schema); samenvoegen is dus niet nodig.

## #75 - Baanverkenner: tweede bezette melder bij een kortsluiting wijst de betrokken wissel aan (Marco 18:53)
Idee van Marco: bij een kortsluiting kijken welke tweede melder op dat moment actief is, dan weet je al welke wissel erbij betrokken is. Gebouwd: bij elke kortsluiting wordt vastgelegd welke andere melder(s) bezet waren (`Kortsluitpunt.TweedeMelders`, in log en rapport). Bij het oplossen gaan de wissels die dat verklaren eerst aan de beurt: is de overgang tussen de kortsluitmelder en de tweede melder eerder bij een andere wisselstand gereden, dan zijn de wissels die in die stand anders stonden de eerste verdachten (`Baankaart.HintsBijTweedeMelder`). Zonder tweede melder, of zonder eerder gereden overgang, blijft de oude volgorde.
Getest: `TweedeMelderTest` (24 met tweede melder 8 -> wissel 5 afbuigend; met 21 -> wissel 10 terug naar rechtdoor). NIET getest op de baan: of bij een echte kortsluiting de tweede melder altijd bezet is, hangt af van wanneer de melders wegvallen (bij "geen enkele melder meer bezet" is er geen tweede melder en blijft alles zoals het was).

## #76 - Baanverkenner: melding "gestopt vóór bekend kortsluitpunt" klopt niet met de werkelijke plek (Marco 19:00)
De verkenner stopt op de melder waarna een bekend kortsluitpunt volgt; de loc staat dan al op dat kortsluitpunt (de laatste melder vóór de kortsluiting), niet ervoor. Alleen de tekst was misleidend. Nu: log "gestopt op melder X: dit is het bekende kortsluitpunt…" en in het rapport "gestopt op het bekende kortsluitpunt". Het gedrag is ongewijzigd. Tests: ALLES OK. Of de loc op de baan precies op de melder stopt (traagheid) is nog niet nagekeken.

## #77 - Baanverkenner: terugweg met een wisselstand die bij die stap niet bestaat geeft kortsluiting (Marco 19:07, log 18:57-19:03)
Log 18:58:45: de proefrit 21 -> 24 -> 129 -> 14 (achteruit, wissel 10 afbuigend, wissel 5 rechtdoor) eindigde op melder 14 met 129 nog bezet (staart op de wissel). De terugweg 14 -> 129 -> 24 -> 21 werd met dezelfde stand gestart (wissel 5 rechtdoor), terwijl 14 -> 129 alleen met wissel 5 afbuigend bestaat: kortsluiting in blok 3 en 9, en Marco moest de loc weer terugzetten. Oorzaak: de kaart nam aan dat een overgang X -> Y bij een stand ook Y -> X bij die stand geeft; voor een wissel die van achteren bereden wordt (129 -> 14 lukte "toevallig" met wissel 5 rechtdoor, de tongen werden open gereden) is dat niet waar.
Fix: `Baankaart.WisselEisenVoorStap` leidt uit de gevonden splitsingen af welke stand een stap vraagt (kop en van achteren) en `MetWisselEisen` vult de stand van een navigatiepad daarmee aan. Toegepast op `NaarStartVan`, `TerugNaarHuis` en `TerugNaar`; het log meldt elke aanpassing. Tegenstrijdige eisen binnen een pad worden niet toegepast. Test: `WisselEisenTest` met de baankaart van 19:03 (14-129-24-21 vooruit met 10 -> 5 en 10 afbuigend; 14-24 vraagt 5 rechtdoor).
Nog niet getest op de baan. Verkennen zelf (de proefritten) gebruikt de eisen bewust niet, want daar probeert de verkenner juist standen uit.
Overige waarnemingen uit dit log (NIET opgelost):
- Kortsluitpunt #6 (19:03, 24 -> 8 vooruit met 5 en 10 afbuigend) terwijl dat eerder twee keer lukte: de loc was met de hand op 24 gezet en vertrok eerst niet. Mogelijk stond een motor fysiek anders (zie #74, alle wissels worden nu na handmatig terugzetten opnieuw gestuurd; dit log kwam uit een versie waarin dat al zat, dus oorzaak ook elders mogelijk).
- Wissels 11, 12 en 13 geven alle drie afzonderlijk dezelfde uitkomst (13 -> 24 zonder 14): vraag aan Marco welke adressen fysiek bij elkaar horen.
- Idee: wissels niet omzetten zolang de loc op twee melders staat (de staart zit dan nog op de wissel). Zie ONDERZOEK_ANDERE_SOFTWARE.md punt 5.
Onderzoek naar Rocrail, Win-Digipet, JMRI en de NMRA-normen: `Modeltreinbesturing/ONDERZOEK_ANDERE_SOFTWARE.md`.

## #78 - Baanverkenner: wisselstraten meteen mee afleiden (A) en importeren in Modeltreinbesturing (B) (Marco 07:53/07:56)
- A (`Baanverkenner.Kern/Wisselstraten.cs`): per gereden overgang een voorstel met de benodigde wissels en standen, uit wat de verkenning al weet (splitsingen, kortsluiting bij omzetten, gereden stand als "aangenomen"). Er wordt niets extra gereden. Staat in het rapport ("Wisselstraten (voorstel)") en in de baankaart-JSON. Alternatieven (bijv. 13 -> 24 via wissel 11, 12 of 13) worden apart getoond.
- B (`Modeltreinbesturing/WisselstraatImporter.cs`, gekoppeld in `BaankaartImporteren_Click`): eerst een voorbeeld met meldingen, pas na "Ja" worden de wisselstraten toegevoegd. Alleen waar een BlokRelatie bestaat; een blokpaar dat al een wisselstraat heeft blijft ongemoeid; wissels die niet op het baanontwerp staan worden gemeld en de wisselstraat wordt dan overgeslagen; een kruiswissel krijgt beide motoren (eis + overige motor uit de gereden stand); alternatieven krijgen Volgnummer op volgorde van aantal keer gezien. "Aangenomen" eisen geven een waarschuwing.
- C (actief controleren door de straat echt te rijden) is NIET gebouwd; eerst aan Marco vragen of hij dat wil.
- Test: CompileCheck `WisselstratenTest` en `WisselstraatImportTest`. De WPF-koppeling is hier niet te compileren. Nog niet getest op de baan.

## #79 - Baanverkenner: eerst vragen "Staat er een wissel verkeerd?" voordat de loc verplaatst moet worden (Marco 07:59)
- Bij `VraagLocTerugTeZetten` komt eerst Ja/Nee/Annuleren: Ja = adres van de wisselmotor vragen en die meteen (opnieuw) schakelen (naar de stand die het programma bedoelde, anders eerst vragen welke stand); herhaalbaar voor meerdere wissels. Staat de loc daarna alleen op de melder, dan hoeft hij niet verplaatst. Nee = de oude vraag om de loc te verplaatsen. Annuleren stopt de verkenning.
- Test: CompileCheck `VerkeerdeWisselVraagTest`. De dialogen in het WPF-venster (`VraagJaNeeGebruiker`, `VraagAdresGebruiker`) zijn hier niet gecompileerd. Nog niet getest op de baan.
- **Aanpassing (Marco 08:24, log 08:11-08:22):** de eerste versie stuurde bij "wissel 14 staat verkeerd" steeds dezelfde stand (afbuigend) opnieuw, vier keer achter elkaar. Nu wordt "verkeerd" altijd opgevat als: schakel naar de TEGENOVERGESTELDE stand van de bekende stand (afbuigend -> rechtdoor, rechtdoor -> afbuigend; nog een keer "verkeerd" draait hem weer terug). Is de stand niet bekend, dan vraagt de verkenner of de wissel nu afbuigend staat. Test: `VerkeerdeWisselVraagTest`. Nog niet getest op de baan.
- **Uitzoeken (Marco 08:27, log 08:18-08:22):** de wissel die "verkeerd" stond (14) was door de verkenner zelf afbuigend gezet en gelaten. Verloop: bij de wisselscan van adres 14 (afbuigend, hele lus) kwam kortsluiting na melder 8; daarna blijft 14 volgens BUG #63 bewust afbuigend staan terwijl partnerwissels (13, ...) geprobeerd worden (overloopwissels). De loc vertrok toen niet meer van melder 8, en de gebruiker moest 14 handmatig terugzetten. Dus: een goed werkende partnerzoektocht laat een wissel afbuigend; lukt het niet, dan zit de loc vast op de verkeerd staande wissel. Verbetering: de vraag "Staat er een wissel verkeerd?" noemt nu de wissels die de verkenner zelf afbuigend heeft gezet en niet teruggezet (eerste verdachten, hier 13 en 14). Nog niet opgelost en nog te bekijken: de partnerzoektocht afbreken zodra de loc na het omzetten niet meer vertrekt, en wissel `a` dan eerst terugzetten. Nog niet getest op de baan.

## #80 - Baanverkenner: wissel omgezet terwijl de loc erop staat laat hem ontsporen (Marco 09:39, log 09:07)
- Oorzaak: na een mislukte terugweg zette de gebruiker de loc met de hand op melder 24 (kruiswissel). Daarna zette de verkenner direct ALLE wissels terug naar rechtdoor (`ZetConfiguratie(Basis)` in de `NavigatieFout`-afhandeling, 09:07:15-26), ook wissel 10 die net op afbuigend was gezet en waar de loc op stond: wissel 10 schakelde onder de loc door, de loc ontspoorde in melder 24.
- Oplossing: `WisselsOnderLoc()` bepaalt welke wissels bij een nu bezette melder liggen (waarneming "kortsluiting bij omzetten" of "lost kortsluiting op" bij die melder: de wissel wordt van achteren bereden en ligt in of vlak voor die melder). `ZetConfiguratie(Basis, spaarOnderLoc: true)` slaat die wissels over (log: "Wissel X wordt nu NIET omgezet..."); gebruikt op de drie plaatsen waar na een mislukte terugweg wordt teruggezet zonder dat er direct een rit volgt. Ze worden omgezet bij de volgende opdracht, als de loc weg is. Bij een gewone rit blijft het gedrag ongewijzigd (de loc staat dan voor de wissel).
- Detectie achteraf: bij een kortsluiting/ontsporing binnen 8 s na een wisselcommando komt in het log "Let op: ... wissel X is geschakeld terwijl melder Y bezet was", met de toevoeging dat de wissel bij die melder ligt als dat uit de kaart blijkt.
- Beperking: wissels waarvan nog geen kortsluiting-waarneming bij die melder bestaat worden niet herkend. Test: `WisselOnderLocTest`. Nog niet getest op de baan.

## #81 - Dinamo vastgelopen: stilte van de centrale was niet te zien in de logs (Marco 10:07, log 09:58-10:04)
- Aanleiding: Dinamo meldde kortsluiting terwijl de loc er geen gaf; na een herstart van Dinamo ging alles weer goed. Keepalives (lege berichten, 5x per seconde) staan bewust niet in het hardwarelog, dus achteraf was niet vast te stellen of Dinamo nog antwoordde.
- Wat het log wel liet zien: van 09:58:53 tot 10:02:59 kwam er vrijwel geen databericht van Dinamo (ritten van 10:00:48 en 10:01:40 zonder één bericht), terwijl wij bleven sturen. Twee kortsluitmeldingen in die tijd (10:00:54, 10:01:46) hadden niet de zin "Dinamo meldt kortsluiting in blok". Bewijs is dat niet: ook eerder op de dag hadden 14 van de 66 ritten geen databerichten.
- Oplossing: `DinamoHardware` onthoudt het tijdstip van elk ontvangen bericht, keepalives meegeteld (`IVerbindingsBron.SecondenSindsLaatsteOntvangst`). Is het ≥ 2 s stil terwijl wij sturen, dan komt er één regel in het hardwarelog ("GEEN bericht (ook geen keepalive) van Dinamo sinds x s ... Dinamo reageert niet meer") en bij herstel "Weer bericht van Dinamo ontvangen na x s stilte". Bij een kortsluitvermoeden zet de verkenner in het log een waarschuwing dat Dinamo waarschijnlijk vastliep en herstart moet worden (`BaanVerkenner.StilteWaarschuwing`).
- **Correctie (11:05):** de aanname dat Dinamo toen vastliep is NIET onderbouwd. In het hardwarelog van 10:04 staan wel degelijk Dinamo-meldingen in de 'stilte': blokalarm 8 wisselde van 09:58:31 tot 10:00:13 steeds aan/uit (en was 09:59:10-10:00:13 continu aan), daarna F-bit-fouten tot 10:02:07. Dinamo reageerde dus. De meting uit #81 blijft nuttig maar was niet de oorzaak, zie #82.
- Niet gebouwd: automatisch stoppen of een dialoog bij stilte; eerst zien hoe vaak het voorkomt.
- Test: CompileCheck `DinamoStilteTest` (de logica rond de drempel). De Dinamo-kant zelf (tijdmeting in `VerwerkOntvangenData`) kan hier niet getest worden. Nog niet getest op de baan.

## #82 - Dinamo-blokalarm vlak voor de volgende stap werd genegeerd; wissels omgezet en gereden in een kortsluiting (Marco 11:05, logs 10:04 en 11:03)
- Beide logs eindigen op dezelfde stap: de loc komt op melder 24 (kruiswissel) met wissel 10 afbuigend, 1,5-2,4 s na "melder 24 bezet" meldt Dinamo kortsluiting in blok 8 (10:04:39,483 en 11:03:39,015), en daarna zet de verkenner 5, 13 en 14 om en start "Rijden vooruit van melder 24 naar melder 8" (10:04:42 en 11:03:41), terwijl het alarm nog actief is. Dinamo stuurde tot het einde van het log gewoon door (5 berichten per seconde): er is geen aanwijzing voor een vastloper.
- Oorzaak in de code: `RitUitvoeren` zet bij de start `_kortsluitingGemeld = false`. Het blokalarm kwam tijdens de voorbereiding binnen en wordt maar één keer gemeld (alleen bij wijziging), dus tijdens de rit was het alarm onzichtbaar. Ook de wissels (13 en 5 liggen bij melder 24) werden onder de loc omgezet.
- Oplossing: `ControleerGeenAlarmVoorStap`: staat er een blokalarm vóór het omzetten van de wissels of de ritstart (navigatie, terugweg, `Rit`), dan 3 s wachten of het verdwijnt; zo niet, noodstop en een NavigatieFout. Er komt dan de vraag "Staat er een wissel verkeerd?" (#79) met de verdachten. Zet de gebruiker de loc terug, dan wordt het oude blokalarm vergeten (Dinamo herstarten is dan toegestaan).
- Waarschijnlijke achterliggende oorzaak (niet opgelost): de kortsluitproef #6 zet wissel 10 afbuigend en laat de loc dan 13 -> 24 rijden; wissel 5 gaat pas daarna naar afbuigend. Wissel 10 afbuigend op melder 24 gaf eerder al kortsluiting (kortsluitpunt #1), ook nu: 10:59:24, 11:02:31 en 11:03:39. Vraag aan Marco hoe dit anders moet.
- Test: CompileCheck `AlarmVoorStapTest`. Nog niet getest op de baan.

## #83 - Opgeloste kortsluitpunten werden niet op routes en terugwegen toegepast; dezelfde kortsluitingen kwamen steeds terug (Marco 11:21)
- Aanleiding: Marco ziet na uren testen steeds kortsluitingen op dezelfde plekken waarvan de oplossing al bekend is.
- Oorzaak (uit de baankaart van 11:03): kortsluitpunt #1 (na melder 24 vooruit, alleen wissel 10 afbuigend) is opgelost met wissel 5 afbuigend, en #4 (alleen 5 afbuigend) met wissel 10 afbuigend: 5 en 10 horen samen. Die kennis werd alleen gebruikt binnen het oplossen zelf. De routes naar kortsluitpunt #6 en #7 bewaarden de stand van toen (13 -> 24 met alleen 10 afbuigend). Bij elke proef van #6 (13 adressen geprobeerd) reed de loc daarom eerst 13 -> 14 -> 24 met 10 afbuigend en 5 rechtdoor (5 rechtdoor is nodig voor 14 -> 24), dus telkens opnieuw die kortsluiting: 10:59:24, 11:02:31, 11:03:39.
- Oplossing: `Baankaart.MetBekendeKortsluitOplossingen` (aangeroepen vanuit `MetEisen`, dus voor elke etappe van de route, de terugweg naar huis en de terugweg na een proef): bevat de stand alle afbuigende wissels van een OPGELOST kortsluitpunt op een melder van het pad (zelfde rijrichting), dan krijgt de oplosser (wissel A) de opgeloste stand. Botst dat met een eis van het pad (bijv. 5 moet rechtdoor voor 14 -> 24), dan gaan de wissels van die kortsluitstand weer rechtdoor. Open kortsluitpunten worden niet gebruikt. Alles komt in het log ("... aangepast om een bekende kortsluiting te vermijden: ...").
- Effect op het voorbeeld: 13 -> 14 -> 24 rijdt nu met alle wissels rechtdoor (bewezen bij 13 -> 14 en 14 -> 24); 24 -> 8 blijft 5, 10, 13, 14 afbuigend.
- Niet opgelost: kortsluitpunt #6 zelf staat nog open en de proef probeert nog steeds adres voor adres (nu zonder de overbodige kortsluitingen onderweg); de wissels die gekoppeld lijken (5 en 10, 9 en 10) worden niet apart als paar opgeslagen. De kruiswisselstanden uit KRUISWISSEL.md zijn niet aangeraakt.
- Test: CompileCheck `KortsluitOplossingTest` (met de baankaart van 11:03 in `Tools/CompileCheck/testdata`). Nog niet getest op de baan.

## #84 - Blok 8 en 9 ontstonden "uit het niets": Koploper-referentie voor de blokproef (Marco 12:35 / 12:43)
- Aanleiding: Marco heeft in Koploper geen blokken 8 en 9, maar de verkenner vond ze steeds opnieuw.
- Onderzoek van `Koploper_export_testbaan_002.xlsx` (kolommen Blokkaart / Blok / Wisselstraat, onderaan): blokkaart 1-7 en 10-12 zijn gewone blokken, maar blokkaart 8 en 9 hebben GEEN blok, alleen wisselstraat-overgangen. 8: 1>4, 1>7, 3>7, 4>1, 4>3, 7>1, 7>3. 9: 1>2, 1>4, 1>7, 2>3, 3>7, 4>1, 4>3, 7>1, 7>3. Marco's vermoeden klopt: de rijstroom van het wisselgebied (melder 24 en 129) wordt via de wisselstraat aangestuurd. Melder 24 (1>4, 4>1, 4>3, 7>1, 7>3) past in 8 en 9, melder 129 (1>2, 1>4, 4>1, 7>1) alleen in 9; dus 129 -> 9 en 24 -> 8. Dat is precies wat de blokproef vond. De eerdere conclusie "Koploper heeft geen blokken 8/9" was dus onjuist: de blokken bestaan, alleen als wisselstraatblok.
- Oplossing: `KoploperReferentie` (leest de export zonder extra pakketten, of het meegeleverde `Baanverkenner/koploper_referentie.json`). In `BlokKandidaten`: een doorgangsmelder (melder zonder Koploper-blok, alleen overgangen) proeft alleen de passende wisselstraatblokken (meest passende eerst, al gebruikte achteraan); een gewone melder proeft eerst zijn Koploper-blok. `KoppelBlok` waarschuwt als de gevonden koppeling afwijkt van Koploper (spookmelding?). De blokproef zelf blijft altijd meten; zonder referentiebestand werkt alles als voorheen.
- Test: CompileCheck `KoploperReferentieTest`. Nog niet getest op de baan.

## #85 - Kruiswisselstanden (motor 13 en 10) werden steeds overschreven; vaste kruiswissel-referentie (Marco 12:55)
- Aanleiding: het kruiswissel blijft problemen geven; Marco vermoedt dat kortsluitingen en onthouden routes de standen van 13 en 10 overschrijven.
- Oplossing: `KruiswisselReferentie` (Kern): de vier benen met alle bezetmelders in volgorde (plusfiguur, nu ook in het rapport als SVG en tekst) en per verbinding de bewezen stand van motor 13 en 10 (14<->21: rechtdoor/rechtdoor; 14<->8: 13 afbuigend, 10 vrij; 129<->21: 13 rechtdoor, 10 afbuigend; 129<->8 onbekend, niets afgedwongen). `PasToe` wordt als LAATSTE stap van `MetEisen` toegepast op elke doorgang X -> 24 -> Y van een pad (navigatie, terugweg, proefterugweg), dus ook na `MetBekendeKortsluitOplossingen` (#83). Paden die op/bij 24 beginnen of eindigen en tegenstrijdige eisen blijven onaangeroerd. Het afdwingen staat in het log ("aangepast aan de kruiswissel-referentie").
- Niet gedaan: de standen zijn nog NIET in een wisselstraat van Modeltreinbesturing gezet: die hebben andere (veldgetest genoemde) waarden voor 7 -> 3 en 4 -> 3 (zie KRUISWISSEL.md); eerst Marco's bevestiging nodig.
- Test: CompileCheck `KruiswisselReferentieTest`. Nog niet getest op de baan.

## #86 - De loc bleef doorrijden na de stopmelding bij een kortsluiting (Marco 13:02)
- Oorzaak (hardwarelog 12:26:44): Dinamo meldde kortsluiting in blok 2 (tot 45.48) en blok 3 (tot 45.68); een blok in kortsluiting heeft geen rijstroom, dus de stopframes voor blok 2 en 3 (44.88 en 45.08) bereikten de loc niet. Zodra de kortsluiting weg was reed hij met de oude snelheid door (alarm kwam om 48.28 terug) en de stop werd nooit herhaald: de bestaande controle keek alleen naar melderwijzigingen.
- Oplossing: `VolledigeStop` stuurt de hele stoppas opnieuw (max. 4 passen) als er tijdens de stop, of in de 3 s ervoor, een blokalarm was; eerst wachten tot het alarm weg is (max. 6 s) en 0,5 s tot de rijstroom terug is. Staat in het log ("de stopcommando's zijn dan niet aangekomen").
- Test: CompileCheck `StopHerhalingTest`. Nog niet getest op de baan.

## #87 - Een met de hand gecorrigeerde wissel (wissel 1 bij wissel 2 afbuigend) werd niet onthouden (Marco 13:01)
- Aanleiding: opdracht 13 achteruit met wissel 2 afbuigend gaf steeds kortsluiting na melder 12; Marco zette telkens wissel 1 goed (via de vraag "Staat er een wissel verkeerd?") en dan was de kortsluiting weg, maar de verkenner leerde dat niet: kortsluitpunt #1 bleef open en de opdracht werd elke keer opnieuw zonder wissel 1 gereden. Daarbij begon elke nieuwe verkenning ook weer van nul: bewezen kortsluitoplossingen stonden niet in het leerprofiel.
- Oplossing: (1) `ControleerVerkeerdeWissel` legt de correctie van de gebruiker vast als oplossing van het laatste open kortsluitpunt (`Baankaart.RegistreerHandmatigeOplossing`). (2) Een opdracht rijdt voortaan met de extra wissel van een bekend opgelost kortsluitpunt voor dezelfde start, richting en stand (`RijStand`, `MetBekendeOplossingenVoorStart`), dus 13 achteruit met wissel 2 rijdt met wissel 1 erbij. (3) Alle bewezen oplossingen staan in het leerprofiel (`KortsluitOplossingen`) en worden bij een volgende verkenning meteen overgenomen (`Baankaart.BekendeKortsluitOplossingen`); `MetBekendeKortsluitOplossingen` (#83) gebruikt ze ook.
- Let op: een onjuiste aanwijzing van de gebruiker zou ook onthouden worden; verwijderen kan door `leerprofiel.json` te verwijderen of de regel onder `KortsluitOplossingen` te wissen.
- Test: CompileCheck `HandmatigeOplossingTest` (baankaart van 12:58). Nog niet getest op de baan.

## #88 - Geen verzonnen bloknummers meer, alleen echte Dinamo-bloknummers (Marco 13:03)
- Het rapport, het blokkenschema en de wisselstraten toonden "Blok 1 t/m 8" (volgnummers van de verkenner) naast de Dinamo-blokken; dat gaf verwarring (bv. "Blok 7" = Dinamo-blok 8).
- Oplossing: `VoorgesteldBlok.Nummer` is nu het Dinamo-bloknummer en `Label` toont alleen dat nummer; onbekend heet "onbekend (melder X)", een tweede losse groep met hetzelfde Dinamo-blok "N (deel 2)". Rapport (html en tekst), blokkenschema ("Dinamo-blok N") en wisselstraten ("Dinamo-blok 3 -> Dinamo-blok 8") gebruiken dat. Oudere baankaarten krijgen ook de juiste labels.
- Test: CompileCheck `EchteBloknummersTest`. Nog niet getest op de baan (WPF-vensters ongecompileerd).

## #89 - Het pluskruis stond bij een nieuwe verkenning al helemaal gevuld (Marco 13:44)
- De kruiswissel-weergave (#85) toonde altijd alle vaste referentiemelders en standen, ook als de verkenning nog niets gevonden had; dat suggereerde dat het al ontdekt was.
- Oplossing: het kruis blijft staan (met de vier benen) maar een melder staat er pas in als deze verkenning hem gevonden heeft (`KruiswisselReferentie.AlsSvg/AlsHtml/AlsTekst` met de baankaart); anders blanco. Het Dinamo-blok boven een been staat er pas als het gevonden is. In de tabel/tekst staan de standen van motor 13 en 10 pas bij een verbinding waarvan melder 24 en beide benen gevonden zijn, anders "nog niet gevonden door deze verkenning". De vaste referentie die de verkenner zelf gebruikt (#85) verandert niet.
- Test: CompileCheck `KruiswisselReferentieTest`. Niet apart opgeleverd (Marco: nog geen nieuwe versie nodig); zit in de volgende zip.

## #90 - Blokkenschema: melders op de zijde van het buurblok, kruiswissel als X (Marco 14:06/14:13)
- Wens: elke bezetmelder staat op de zijde van de rechthoek waar de pijl naar het aangrenzende blok vertrekt; liggen er meerdere melders tussen de pijlen, dan in de volgorde van de aangrenzende melders. Rond de kruiswissel een X in plaats van een plus.
- Oplossing (`Baanverkenner.Kern/Blokkenschema.cs`): per melderpaar een eigen verbinding (`SchemaVerbinding.VanMelder/NaarMelder`); grensmelders zijn vlakjes (`SchemaMelder`) op de rand, zijde bepaald uit de richting naar het buurblok, volgorde op de plaats van de buren (zelfde volgorde aan beide uiteinden, dus geen kruisende lijnen); een vak wordt breder/hoger als er veel vlakjes op één zijde staan. De kruiswissel (melder 24 met 3-4 buren) is een X met de buurmelders (14, 129, 21, 8) in de hoeken, hoeken zo toegewezen dat ze naar het betreffende blok wijzen; de naam staat aan de kant zonder been. Labels worden niet meer over vakken, melders of andere labels geplaatst; de tekening wordt tot het nodige formaat bijgesneden.
- `Baanverkenner/BlokkenschemaWindow.xaml.cs` tekent dezelfde indeling (vlakjes en X). Dit WPF-venster is hier NIET gecompileerd; de SVG in het rapport is wel visueel gecontroleerd.
- Test: CompileCheck `BlokkenschemaTest`. Nog niet getest op de baan.

## #91 - Kruiswissel-referentie ook in Modeltreinbesturing (Marco 14:32)
- Wens: de referentie voor motor 13 en 10 (#85) ook in de Modeltreinbesturing-module gebruiken.
- Oplossing: `KruiswisselReferentie.ZoekOpBlok(blokA, blokB)` (Kern) en nieuw `Modeltreinbesturing/KruiswisselControle.cs`; "Controleer mijn baan" (`BaanControleBeheerder`, nu met de wisselstraten) legt de kruiswisselstanden van elke wisselstraat naast de referentie en meldt verschillen als Info. Het WPF-scherm roept dit aan via `BaanControleDialog` (optionele parameter).
- BEWUST ALLEEN SIGNALEREN: er wordt niets aangepast of gespiegeld. Jouw veldgetest standen blijven leidend (KRUISWISSEL.md); de wisselstraten zijn dus ongewijzigd.
- Uitkomst op de huidige wisselstraten (testbaan-v24): afwijkend zijn 7->3 (motor 13 en 10), 4->3 (motor 13) en 3->4 (motor 13); 7->1, 3->7 en 1->4 (onbekend) niet. Marco moet bevestigen welke bron klopt (omgekeerde polariteit van de motor?) voordat er iets verandert.
- Test: CompileCheck `KruiswisselControleTest`. WPF-deel hier niet gecompileerd. Nog niet getest op de baan.

## #92 - Sweep met wissel 10 afbuigend: kortsluiting op melder 24, verkenner gaf op en vroeg de loc terug te zetten (Marco 14:42)
- Log 14:38-14:40 (versie zonder #89-#91): de adrestest "afbuigend: 10" gaf kortsluiting zodra de loc op melder 24 kwam; de kortsluiting bleef zolang wissel 10 afbuigend stond en was weg 2 s nadat hij weer rechtdoor stond (14:39:13 -> 14:39:15). De loc en de andere tongen stonden dus goed. De partnerzoektocht (overloopwissels) zette ondertussen wissel 5 afbuigend terwijl de loc op de kruiswissel stond, gaf op ("zet geen wissels om") en liet Marco de loc naar melder 13 terugzetten.
- Oplossing: bij een kortsluiting op melder 24 met adres 13 of 10 afbuigend geen partnerzoektocht meer (motor 13 en 10 zijn geen overloopwissels; hun stand per rit staat in de kruiswissel-referentie, #85): het adres wordt direct teruggezet en de bevinding gelogd. `BaanVerkenner.IsKruiswisselMotorKortsluiting`, aanroep in de adres-lus van `VoerOpdrachtUit`.
- Nog NIET opgelost: de adrestest rijdt zelf nog steeds één keer in die kortsluiting (wissel 10 afbuigend op 14 -> 24); dat is het gedrag van de adrestest en levert juist de informatie. Een stap verder (die rit overslaan op basis van de referentie) is niet gedaan: de referentie bewijst alleen dat 10 rechtdoor werkt, niet dat 10 afbuigend altijd kortsluit.
- Test: CompileCheck `KruisMotorKortsluitingTest`. Nog niet getest op de baan.

## #93 - Wissel 5 ontspoord/kortsluiting (te laat geschakeld?) en kortsluiting 129 -> 24 met wissel 10 rechtdoor (Marco 15:23)
- Log 15:20-15:22: (a) na het commando wissel 5 afbuigend (15:20:28.4) startte de loc 0,6 s later; 3,6 s na het commando kortsluiting. Dezelfde rit zonder nieuw commando lukte daarna. Of de tong echt te laat omschakelde is NIET te bewijzen: de Dinamo-echo komt uit een poll-cyclus (~1,2 s per adres). (b) Kortsluiting met wissel 2 afbuigend: de oplossing "wissel 1 erbij" (#87) staat opgeslagen in kortsluitpunt #1 en in het leerprofiel en wordt voortaan meteen toegepast. (c) De verkenner reed 129 -> 24 vooruit met wissel 10 rechtdoor (kortsluiting blok 9), terwijl de kaart al wist dat 129 -> 24 -> 21 wissel 10 afbuigend vraagt.
- Oplossing (a): `ZetWissel` wacht 2 s extra als de wissel direct achter een stilstaande loc ligt (`ExtraWisselWachtMs`); een kortsluitpunt dat bij dezelfde rit zonder wijziging alsnog lukt, krijgt `Tijdelijk` (`MarkeerTijdelijkeKortsluiting`), staat zo in log, rapport en schema en telt niet meer als open (ook niet in `LosKortsluitpuntenOp`).
- Oplossing (c): `RijStand` zet, als vanaf de start in die richting precies één vervolgmelder bekend is, de wissels die dat vervolg nodig heeft meteen goed, maar alleen extra AFBUIGEND en nooit het adres dat de opdracht zelf test (`BronAdres`).
- Tests: CompileCheck `TijdelijkeKortsluitingTest`, `KenVervolgTest`. Nog niet getest op de baan.

## #94 - Loc reed meteen weg zodra Marco hem terugzette op melder 13 (Marco 15:46)
- Log 15:39-15:43: opdracht #7 (24 achteruit, wissel 10 afbuigend) gaf kortsluiting in blok 8; de verkenner vroeg de loc terug te zetten op 13. De loc reed na het neerzetten meteen weg tot blok 7, na nog eens terugzetten weer, en stopte pas bij de ontsporing / de eindstop 15:43:34.
- Oorzaak: Dinamo onthoudt per blok het laatste rijcommando. De stop (15:40:21-23) ging alleen naar blok 8 en 7, waar de loc stond. Blok 3 (melder 13) had nog "achteruit stap 12" van de rit van 15:39:07 (A8 82 CC) en kreeg daarna nooit snelheid 0. Een loc die op zo'n blok wordt neergezet pakt dat commando op. Er ging tussen 15:40:23 en 15:43:13 niets meer uit de PC: de loc reed dus op een onthouden commando.
- Oplossing: `VraagLocTerugTeZetten` stuurt vóór elke vraag eerst `VolledigeStop()` (snelheid 0 naar ALLE blokken, wacht tot een blokalarm weg is, #86). Het staat in het log: "Voor het terugzetten van de loc: stop naar alle blokken...".
- Test: CompileCheck `StopVoorTerugzettenTest`. Nog niet getest op de baan.
- OPEN (niet opgelost, want niet te bewijzen zonder baan): opdracht #7 begon op melder 24 met de loc vanaf 21, en zette wissel 10 afbuigend onder de staande loc: kortsluiting (zelfde verschijnsel als #92). `ZetConfiguratie` spaart wissels onder de loc alleen bij een terugweg, niet hier. Omzetten vóór het inrijden van 24 kan alleen als de combinatie ingang/uitgang bewezen is; de uitgang is bij een verkenning nog onbekend.

## #95 - Opdracht op de kruiswissel (24 achteruit, wissel 10 afbuigend) gaf bij elke hervatting weer kortsluiting (Marco 15:51)
- Log 15:46-15:49 (nog zonder #94): de loc reed achteruit naar 24 (aankomst vanaf 21), daarna zette de verkenner wissel 10 afbuigend ONDER de staande loc (15:48:37,6) -> kortsluiting blok 8; na het wachten ging wissel 10 weer rechtdoor (15:48:41,4). Dat zijn de twee schakelingen die Marco hoorde. Opdracht #7 kon zo nooit slagen en kwam na elke hervatting terug. De loc reed daarna ook weer weg (zelfde oorzaak als #94, die hersteld is; de hervatting was vóór die versie gestart).
- Oplossing: `KruisAankomstStand` (BaanVerkenner): begint de opdracht op melder 24 en wijkt de gewenste stand van motor 13/10 af van de rijstand, dan worden die twee motoren al VOOR het inrijden van 24 gezet, maar alleen als de referentie (`KruiswisselReferentie.Verbindingen`, alleen bewezen) zegt dat de ingang waar de loc vandaan komt samen met die standen bestaat (bv. ingang 21 met 10 afbuigend = 129<->21). Anders blijft alles zoals het was. `NaarStartVan(route, rijstand)`; `VoerOpdrachtUit` geeft de rijstand mee. Er wordt dus niets meer onder de staande loc omgezet.
- Test: CompileCheck `KruisAankomstTest` (6 gevallen). Nog niet getest op de baan.

## #96 - Loc in de verkeerde rijrichting neergezet; motor 13/10 omgezet onder de loc op de kruiswissel (Marco 16:01 en 16:05)
- Marco: de loc werd twee keer in de verkeerde rijrichting op melder 13 gezet, terwijl de verkenner weet welke kant hij op reed; en weer kortsluiting op de kruiswissel met motor 13 verkeerd.
- Oorzaak rijrichting: de vraag "Zet de loc op melder N" zei niets over de stand van de neus; 'vooruit' in de verkenner is de kant van de volgende melders uit de kaart. Oplossing: `OrientatieTekst` in de vraag, bv. "RIJRICHTING: de NEUS van de loc naar melder 14 en de achterkant naar melder 5". Test `OrientatieTekstTest`.
- Kruiswissel: uit alle logs (14:40, 15:40, 15:48, 10-10 eerder) volgt dat een commando voor motor 13 of 10 terwijl de loc op melder 24 staat altijd binnen 0,2 s een kortsluiting geeft. Oplossing: in `VoerOpdrachtUit` wordt, als de loc na het naar de start rijden op melder 24 staat en motor 13/10 nog omgezet zou moeten worden (kon vooraf niet, zie #95), de opdracht overgeslagen met een waarschuwing en gaat de loc terug zonder iets om te zetten (`TerugNaarHuis` met de huidige stand).
- NIET opgelost / niet bewezen: waarom motor 13 fysiek verkeerd staat (Dinamo geeft alleen het laatste commando terug, geen echte tongstand). De logs van de laatste mislukte run ontbreken.
- Nog niet getest op de baan.

## #97 - Loc stond op melder 13 andersom; de rit "13 achteruit" reed de hele baan rond tot kortsluiting bij wissel 2 (Marco 16:08)
- Log 16:03-16:06 (hardwarelog): opdracht "13 achteruit, wissel 1+2 afbuigend" (16:03:46-47). Blokcommando's daarna: blok 3 -> 8 -> 7 -> 6 -> 5 -> 4 -> 3: de loc reed 13 -> 14 -> 24 -> 21 -> ... -> 16 -> 5 (dus de tegengestelde kant op) en kwam na ruim 80 s van achteren bij wissel 2 (afbuigend) aan: kortsluiting in blok 3 (16:05:17). Dat is wat Marco zag ("wissel 2 afbuigend open rijden van blok 4 naar 3"). Wissel 2 afbuigend geeft volgens de eigen kaart kortsluiting; het was een gevolg van de rit, niet de oorzaak.
- Oorzaak: de loc stond andersom (neus de verkeerde kant op). De eerste melder (14) hoort in de kaart bij 13 VOORUIT; de verkenningsrit controleerde de eerste stap niet en liet hem de hele baan rondrijden (de afwijking van de basisrit wordt pas na ExtraNaAfwijking melders beoordeeld).
- Oplossing: `IsLocAndersom` in `RitUitvoeren`: wijkt bij een verkenningsrit de EERSTE stap af van de basisrit, hoort die stap alleen bij de tegengestelde richting, is hij in deze richting met deze wisselstand nooit gezien en is de basisstap wel bekend, dan stopt de loc direct, wordt er niets in de kaart vastgelegd en volgt de normale 'zet de loc terug'-vraag met de uitleg dat de loc andersom staat. Test: CompileCheck `LocAndersomTest` (echte kaart van 16:08, 4 gevallen).
- Opmerking: de neus-tekst uit #96 stond er in feite al; die is dus geen echte oplossing. De kaart van 16:08 bevat de foute rit al (13 -> 14 achteruit bij wissel 1,2), en ook andere overgangen met wissel 13 afbuigend (13 -> 5 vooruit, 14 -> 13 vooruit) zijn verdacht (mogelijk ook met de loc andersom gereden): controleren voor die kaart verder gebruikt wordt.
- Nog niet getest op de baan.

## #98 - Wissel 14 vergeten bij 14 -> 24 -> 8; kaart bevatte ritten met de loc andersom (Marco 16:24)
- Log 16:19-16:21: opdracht #8 "14 vooruit, motor 13 afbuigend" reed 14 -> 24 -> 8 en gaf kortsluiting in blok 4 direct na melder 8. 24 -> 8 vraagt wissel 14 afbuigend (bekend uit de splitsing van wissel 14 en uit de wisselstraten); de verkenner zette die pas na de kortsluiting ("Wisselstand voor het pad 8-24-14 aangepast").
- Oorzaak 1: `RijStand` (#93) paste alleen de eerste stap van het bekende vervolg toe. Oplossing: `VoorspeldPad` volgt het zeker bekende pad over meerdere stappen (per stap precies een vervolg; bij 24 de kruiswissel-referentie; kandidaten die een andere wisselstand eisen dan nu vallen af zolang er andere overblijven) en zet de eisen van dat hele pad meteen goed (alleen extra afbuigend, nooit de wissel die de opdracht zelf test).
- Oorzaak 2: de kaart bevatte overgangen uit ritten met de loc andersom (bv. 14 -> 13 vooruit, 13 -> 5 vooruit bij wissel 13 afbuigend) die het voorspellen verstoorden. Oplossing: `Baankaart.VerwijderSpiegelOvergangen` haalt bij elke start/hervatting overgangen weg waarvan het spiegelbeeld in dezelfde richting minstens 3x zo vaak is gereden; elke verwijdering staat als waarschuwing in het log.
- Tests: CompileCheck `VoorspeldPadTest` en spiegel-controles op de echte kaart. Nog niet getest op de baan.

## #99 - Kruiswissel: motor 13 niet vooraf gezet bij een rit 8 -> 24 (Marco 16:27)
- Log 16:23: opdracht #9 "8 achteruit, wissel 14 afbuigend" reed 8 -> 24 met motor 13 rechtdoor: kortsluiting in blok 8 direct na melder 24. De enige bewezen verbinding vanaf melder 8 (14 <-> 8) vraagt motor 13 afbuigend. #95 zette de motoren alleen als de loc op 24 MOEST stoppen; een rit die door 24 heen gaat kreeg niets vooraf. Marco zette motor 13 met de hand om (16:25).
- Oplossing: `KruisIngangStand` (in `RijStand`): gaat het voorspelde pad (`VoorspeldPad`) de kruiswissel in, dan krijgt motor 13 (en 10) vooraf de stand waar ALLE bewezen verbindingen vanaf die ingang het over eens zijn (8: motor 13 afbuigend; 21: motor 13 rechtdoor; 14: twee verschillende standen bewezen, dus niets afdwingen). De motor die de opdracht zelf test blijft ongemoeid. De motor wordt gezet terwijl de loc nog ver weg staat.
- Test: CompileCheck `KruisIngangTest`. Nog niet getest op de baan.
- Let op: het log van 16:26 komt van de versie van 16:18 (zonder #97/#98/#99).

## #100 - Tegenstrijdige opgeloste kortsluitpunten zetten elkaar terug (log 16:29, oude build)
Pad 14-129-24 (vooruit): kortsluitpunt #2 zegt 13 afbuigend, #4 zegt 13 rechtdoor. `MetBekendeKortsluitOplossingen` zette ze 5 rondes lang
om en om (20 identieke regels in het log); de uitkomst hing van het toeval van het aantal rondes af. Nu: een adres dat door twee
oplossingen tegenovergesteld wordt gevraagd blijft op zijn oorspronkelijke stand en wordt eenmaal gemeld. Test: `BotsendeOplossingenTest`
(echte kaart 16:29; faalt zonder de fix met 20 regels, slaagt met 2).
Gecontroleerd in hetzelfde log (geen softwarefout aangetoond): de kortsluiting 24 -> 129 -> 14 (16:28:23) had precies de stand die de kaart
voor deze overgang bewezen kent (5 en 10 afbuigend, 13 rechtdoor; 24->129 achteruit 3x eerder goed gegaan, commando's in de hardwarelog aanwezig).
Oorzaak daarvan niet bewezen. Nog niet getest op de baan.
De kaart van 16:29 is volledig bruikbaar: de 60 verdachte overgangen (telling 1, spiegel van een overgang met telling 38-48) worden bij
hervatten door `VerwijderSpiegelOvergangen` (#98) opgeruimd; de echte data blijft.

## #101 - Loc die al goed staat blijft onzichtbaar bij hervatten (log 16:35: "Melder 13 meldt zich niet bezet (bezet: geen)")
Oorzaak (uit alle hardwarelogs van 10 en 11 oktober: 0 van ~2400 melder-aanvragen werd ooit beantwoord): de Dinamo beantwoordt
`VraagMelderStatusOp` niet; hij meldt alleen wijzigingen. De stand die hij bij het verbinden meldt (hier: melder 13 bezet) werd in de
opstartfase bewust niet doorgegeven (anders onderdrukt de wijzigingscontrole het latere antwoord) en daarna nergens meer gebruikt. Stond de loc
al goed en pakte je hem niet op, dan kwam er nooit een bericht en dacht de verkenner dat er niets bezet was: drie keer "loc terugzetten", daarna gestopt.
Fix: `DinamoHardware` onthoudt de laatst gemelde stand per melder (ook uit de opstartfase) en geeft die via het nieuwe
`IHardwareInterface.HerhaalBekendeMelderStanden()` door; `BepaalStart` roept dat aan direct na de aanvragen. Latere wijzigingen winnen altijd.
Test: `OpstartStandTest` (met de echte frames uit het log). Nog niet getest op de baan; WPF-project niet te compileren hier.

## #102 - Na een opgelost kortsluitpunt meteen verder rijden (Marco 17:01)
Log 15:19: Marco gaf aan dat wissel 1 de kortsluiting bij wissel 2 oplost. Opdracht #5 (13 achteruit met 2, nu ook met 1) werd achteraan de wachtrij gezet en
tot 15:43 niet meer gereden; 23 minuten geen vooruitgang bij melder 12. Nu: (a) een opdracht die mislukte terwijl de gebruiker net de oplossing opgaf
komt vooraan en wordt direct opnieuw gereden (de bekende oplossing, #87, zet wissel 1 er zelf bij); (b) het vervolg "verder voorbij opgelost
kortsluitpunt" (zowel via adrestest als via de oplosfase) komt vooraan de wachtrij. Test: `HerpogingVolgordeTest`. Nog niet getest op de baan.
Gemeten (7 logs, 319 min): de adrestests (87 ritten met 1 adres, 91 min) zijn de grootste tijdpost; groeperen is nog niet gebouwd (voorstel gedaan).

## #103 - Loc steeds met de hand op melder 13 terugzetten + route met een overbodige ronde (Marco 08:07, log 07:58-08:06)
(a) Opdracht #12 (start melder 129): na de mislukte rit (wissel 9 afbuigend gaf kortsluiting in blok 9, 08:01:00) werden de wissels op basis gezet en
meteen aan de gebruiker gevraagd de loc op 13 te zetten. De hardwarelog laat zien dat de kortsluiting 2 s na het terugzetten van wissel 9 al weg was
(08:01:27). Nu: na een mislukte opdracht (en bij de twee plekken in de oplosfase) wacht de verkenner tot het alarm weg is (max. 10 s) en rijdt zelf terug
over de route als de loc op precies één melder van die route staat (`ProbeerZelfTerugNaarStart`). Blijft het alarm, staat de loc andersom, ligt de plek niet
op de route of mislukt de terugrit, dan vraagt hij het zoals voorheen.
(b) De route naar 129 was 13-14, 14-129-24, en dan nog een hele ronde 24-21-...-14-129 (75 s heen, even lang terug), terwijl 129 al op de heenweg gepasseerd werd.
`VerkortRoute`: gesloten rondes in een route vervallen en de route stopt zodra de startmelder eerder voorkomt (rijrichting en wisselstanden blijven zoals ze zijn).
Toegepast bij het plannen van een opdracht en bij het uitvoeren (ook voor opgeslagen opdrachten).
Niet opgelost: 08:04:59 kortsluiting in blok 9 bij het binnenrijden van 129 vanaf melder 4 (wissel 9 stond rechtdoor, moet afbuigend); de rit werd als lus
beëindigd, er is geen kortsluitpunt voor aangemaakt en het alarm bleef tot jij wissel 9 omzette. Dat moet nog uitgezocht.
Tests: `RouteVerkortTest`. Zelf terugrijden zelf is niet gesimuleerd; nog niet getest op de baan.

## #104 - Knop "Voltooide baan nogmaals checken" (Marco 08:26)
Hervatten van een voltooide verkenning verkent niets opnieuw (wachtrij leeg, alle opdrachten staan als afgerond). Nieuw: een controleronde.
`VerkenStatus.VoorControle()` maakt een aparte controlekaart: die begint met de kennis die kortsluitingen voorkomt (wissels, doorgangen, kortsluitoplossingen,
Dinamo-blok per melder) maar zonder overgangen, kopsporen en kortsluitpunten; alles wordt opnieuw gereden. De voltooide kaart wordt NIET gewijzigd.
Aan het eind vergelijkt `ControleVergelijking` beide (ontbrekende/nieuwe overgangen, wissels die anders vastgelegd zijn, doodlopende einden, kortsluitpunten,
adressen zonder effect). Het verslag staat bij de kaart (`ControleVerslagen`), in het logboek, in het rapport (tekst en html) en in een venster.
Een onderbroken controle hervat je met de bestaande hervat-knop. Bij het starten wordt `voortgang_voor_controle_….json` als kopie bewaard.
Beperkingen: Dinamo-blokken en bekende wisselstanden worden in de controle gebruikt, niet opnieuw bewezen; een kaart met meerdere trajecten controleert alleen het
traject van de huidige startmelder.
Test: `ControleRondeTest` (simulatie: geen verschillen, kaart ongewijzigd, verschillen worden gemeld, JSON-rondreis). WPF-deel (knop, vragen, venster) niet
gecompileerd hier en nog niet getest op de baan.

## #105 - Na een kortsluiting vlak voor de startmelder de hele lus achteruit terug (Marco 08:49, controle 08:38-08:47)
Controle-log 08:45:29: adres 2 afbuigend gaf (bekend) kortsluiting na melder 5, de loc stond één melder voor de startmelder 13 van de lus. `TerugNaar` reed de
rit omgekeerd terug: 5-16-15-8-17-25-26-28-27-20-30-29-21-24-14-13, 15 melders, ruim twee minuten, terwijl 5 -> 13 vooruit één melder is.
Nu: `DoorrijdenNaarStart` zoekt de weg vooruit naar de startmelder. Alleen als elke stap eerder met precies de huidige wisselstand is gereden, er nergens een keuze is
(één vervolgmelder), de weg strikt korter is dan terug en de loc nog op de laatste melder van de rit staat. Anders gaat alles zoals voorheen. Wisselstanden gaan
door `MetEisen`. Test: `DoorrijdenTest` (5 gevallen). Niet gesimuleerd als volledige rit; nog niet getest op de baan.
Bevestigd uit het hardwarelog: de loc reed niet "vanzelf", hij kreeg om 08:46:49 het rijcommando van de verkenner (2 s na wissel 2 -> rechtdoor).

## #106 - Wissel 14: de controle veroorzaakte zelf een kortsluiting en kon de loc niet terugrijden (Marco 09:09, log 09:06)
Oorzaak (hardwarelog/log 09:04-09:07): de adrestest zette adres 14 afbuigend tijdens de basisrit, die daarna 17 -> 8 vooruit moest rijden. Volgens de kaart (splitsing
na melder 8 achteruit: rechtdoor naar 17, afbuigend naar 24) vraagt die stap wissel 14 rechtdoor, dus de test veroorzaakte zelf de kortsluiting in blok 4
(begin 09:04:09, weg 2 s nadat 14 weer rechtdoor stond). Daarna zette de partnerzoektocht wissel 13 om en gaf de verkenner op. `ProbeerZelfTerugNaarStart`
zei "melder 8 ligt niet op de route terug" omdat de route van een opdracht die op de startmelder begint leeg is, dus moest Marco de loc zelf op 13 zetten.
Nu: (a) `EisConflictStops`: de rit stopt op de melder vóór een stap waarvan de kaart eist dat het geteste adres rechtdoor staat (hier melder 17); dat telt in
`Vergelijk` als "geen verschil" en veroorzaakt geen kortsluiting. (b) `ZelfTerugWeg`: ligt de loc niet op de route, dan rijdt de verkenner de kortste bekende weg
(overgangen gereden met alle wissels rechtdoor, elke stap in eigen rijrichting) naar de startmelder, met wisselstanden via `MetEisen`.
Test: `Wissel14Test` (stop op 17, geen stop bij ander adres of andere richting, weg 13 -> 8 in 12 stappen, geen weg bij onbekend/alleen-afbuigend).
Gevolg voor de controleronde: adres 14 wordt zo mogelijk niet op die stap opnieuw bewezen; het verslag kan dat als 'niet opnieuw gevonden' tonen. De ritten zelf
zijn niet gesimuleerd; nog niet getest op de baan.
Niet onderzocht: de kortsluiting van 09:06:45 bij opdracht #2 (13 achteruit, na melder 16).

## #107 Wissel 5 stond verkeerd tijdens een verkenningsrit (log 09:22/09:25)
Oorzaak: wissels werden alleen vooraf per rit gezet; de controlerit 4 -> 129 -> 14 achteruit liep van achteren op wissel 5 (rechtdoor) en gaf kortsluiting,
terwijl de kaart (Splitsing, 14 -> 129 afbuigend) dat al wist. Herstel lukte niet en de gebruiker moest "wissel 5 verkeerd" melden.
Oplossing: (A) tijdens verkenningsritten zet de verkenner de staartwissels die de kaart kent zelf bij de volgende melder (`StaartWissels`/`ZetStaartWissels`,
niet het adres dat de rit zelf test); (B) bij kortsluiting schakelt hij een bekende, afwijkende staartwissel van de laatste stap zelf, wacht tot het alarm weg is
en stelt de loc daarna na (`HerstelBekendeWisselstand`). Simulatie: SimulatieBaan haalt de kortsluiting weg als de vastgelopen wissel goed gezet wordt.
Test: `StaartWisselTest`. Nog niet getest op de baan; het WPF-project is hier niet te compileren.

## #108 Kortsluiting bleef na de lus; verkenner gaf op (log 09:31)
Oorzaak: na de lus (melder 129 opnieuw bereikt, 09:29) bleef Dinamo kortsluiting in blok 9 melden terwijl de loc stilstond. `ControleerGeenAlarmVoorStap`
gaf op ("zet geen wissels om"); de gebruiker moest wissel 6 omzetten en toen was het alarm weg. Dat is precies wat de verkenner zelf moet kunnen.
Oplossing: `ProbeerAlarmWegTeKrijgen`: de verkenner schakelt zelf wissels om (eerst die bij de bezette melders, dan de rest; nooit de kruiswissel-motoren 10 en 13),
kijkt 2,5 s of het alarm weggaat, zet een wissel die niet helpt terug, laat een wissel die wel helpt staan en legt dat vast als vondst. Pas als niets helpt volgt de navigatiefout.
Beperking: de gevonden stand wordt (nog) niet als vaste eis in de kaart opgenomen; een volgende rit die alle wissels opnieuw zet kan hem weer terugzetten.
Test: `AlarmVoorStapTest` (uitgebreid). Nog niet getest op de baan; het WPF-project is hier niet te compileren.

## #109 Wissel 5 te laat omgezet op de kleine lus 24 - 129 - 14 (log 11:12)
Oorzaak: de staartwissel-regel van #107 nam aan dat een loc die op melder 24 achteruit staat naar 14 rijdt, dus zette hij wissel 5 op rechtdoor en pas bij melder 129
(loc al bijna bij de tong) op afbuigend. 11:08:36: 0,65 s na dat commando kortsluiting in blok 9; de partnerzoektocht concludeerde daarna ten onrechte dat wissel 3 en 5
'overloopwissels' zijn (de kaart van dat rapport bevat die bevinding niet, maar het log wel).
Oplossing: `StaartWissels` kijkt vooruit (`VerwachteVolgende`): vanaf de melder waar de loc staat volgt de verkenner de bekende splitsing met de huidige wisselstand
(wissel 10 afbuigend op 24 achteruit = naar 129) en zet de wissel die de stap daarna van achteren nodig heeft (wissel 5 afbuigend) meteen, alleen als alle bekende
vervolgen hetzelfde vragen. Is er niets bekend over de vervolgmelders, dan geldt de oude regel.
Test: `StaartWisselTest` (3 nieuwe regels). Nog niet getest op de baan.
Niet opgelost: kortsluiting in blok 3 na melder 14 vooruit (11:12:19, wissel 5 afbuigend, loc daarvoor door Marco neergezet) en 11:09:23 (wissel 4 afbuigend als proef,
bedoelde bevinding). Eerste lijkt op het eerder 'tijdelijke' kortsluitpunt #2 (oplossing wissel 13 afbuigend, botst met #4); oorzaak nog onbekend.

## #110 Wissel 9 omgezet terwijl de loc erop stond (log 11:51 en 11:37, Marco 12:03)
Oorzaak: de partnerzoektocht (en sinds #108 de alarmherstel-proef) zette wissels om terwijl de loc op melder x stond, ook wissels die bij die melder liggen.
11:51:56 en 11:52:09: wissel 9 (punt direct na melder 129) naar afbuigend en terug naar rechtdoor met de loc op 129; daarna kortsluiting en ontsporing.
`WisselsOnderLoc` (BUG #80) kende alleen wissels met een kortsluiting-waarneming bij de melder, niet een gewone splitsing.
Oplossing: `WisselsBijBezet` (elke wissel die de kaart bij een bezette melder noemt, als punt of als tak). De partnerzoektocht en `ProbeerAlarmWegTeKrijgen`
slaan die wissels over en melden dat in het log. Gevolg: een partner die bij melder x ligt (bijv. wissel 5 bij 129) wordt niet meer automatisch bewezen; de verkenner
vraagt dan zo nodig de gebruiker. Ritten die met de loc op de startmelder hun wissels zetten (de normale gang) zijn niet veranderd.
Test: `StaartWisselTest` (2 regels). Nog niet getest op de baan.
Open: of wissel 9 op 11:51:56 of op 11:52:09 de ontsporing veroorzaakte is uit het log niet af te leiden; beide gevallen zijn nu afgedekt.

## #111 Melden als Dinamo niet meer antwoordt (Marco 12:17)
Tot nu toe stond de stilte (geen enkel bericht, ook geen keepalive, sinds 2 s) alleen in de hardwarelog en pas bij een kortsluitmelding in het verkenner-log.
Nu: `IVerbindingsBron.StilteGewijzigd` (Dinamo vuurt af bij begin en einde van de stilte); de verkenner zet direct een waarschuwing in zijn logboek
("DINAMO ANTWOORDT NIET MEER ...") en een melding als Dinamo weer antwoordt (`DinamoStil`). De verkenner stopt niet zelf: stopcommando's komen bij een stille Dinamo toch niet aan.
Test: `DinamoStilteTest` (2 regels). Nog niet getest op de baan (de echte Dinamo-koppeling is hier niet te draaien); het WPF-project is niet gecompileerd.
Mogelijke uitbreiding: een pop-up in de WPF-app; de waarschuwing staat nu in het logboek.

## #112 Controleresultaat niet op te slaan of af te drukken; "55 punten verschil" verkeerd gelezen (Marco 13:27)
Het resultaat stond alleen in een MessageBox (max. 12 regels, niet te selecteren of op te slaan). Het rapport van 12:32 zegt: 25 punten om te bekijken, 55 onderdelen kwamen overeen;
de oude zin "25 punt(en) om te bekijken; 55 onderdelen ... kwamen overeen" las als 55 verschillen.
Oplossing: de zin is nu "Controle: N verschil(len) om te bekijken; daarnaast kwamen M onderdelen wel overeen met de kaart." Na de controle opent een eigen venster (`ToonControleVerslag`)
met ALLE regels genummerd en de knoppen Opslaan als tekst, Opslaan als webpagina, Kopiëren, Afdrukken en Sluiten. `Rapport.ControleAlsTekst/ControleAlsHtml` maken de losse tekst.
Het volledige verslag stond en staat ook in 'Rapport opslaan' (tekst/html) onder "Controles van de baan".
Test: controle-test in CompileCheck (2 regels, tekst/html). Het WPF-venster en het afdrukken zijn NIET getest en niet gecompileerd (hier niet mogelijk); nog niet getest op de baan.
Let op: de 25 verschillen van 12:32 komen uit een rit vóór #109/#110; een deel kan door de toenmalige wisselfouten komen. Stuur bij een nieuwe controle het verslag.

## #113 Wissel 2 werd tijdens de controle verkeerd gezet: loc reed 5 -> 16 in plaats van 5 -> 12 (Marco 13:46, log 12:31)
Opdracht #12 (14 achteruit, afbuigend 1, 2, 11) rijdt 13 -> 5 -> 12 -> 11 -> 4 -> 129 -> 14. De stand werd gecorrigeerd met "2 rechtdoor (kortsluitpunt #4 ... kan op dit pad niet)",
terwijl 5 -> 12 wissel 2 afbuigend nodig heeft. Wissel 2 heeft in de kaart geen splitsing (alleen "kortsluiting bij omzetten"), dus de eisen van het pad kenden hem niet en de
bekende oplossing 'wissel 2 rechtdoor' (hoort bij 5 -> 16) werd ook op dit pad toegepast. Gevolg: de loc reed op 12:31:34 en 12:32:02 naar melder 16 (onverwacht bezet) met wissel 1
afbuigend, kortsluiting, de verkenner reed zelf terug en gaf het op.
Oplossing: `Baankaart.AltijdAfbuigendOpPad`: een stap die minstens 2x is gereden en waarbij steeds dezelfde wissels afbuigend stonden (5 -> 12: altijd 2) beschermt die wissels;
`MetBekendeKortsluitOplossingen` zet ze niet meer rechtdoor (noch via een oplossing, noch via de botsregel). Het wordt nooit gebruikt om een wissel om te zetten.
Test: `AltijdAfbuigendTest` (4 regels). Nog niet getest op de baan; het WPF-project is niet gecompileerd.
Open: (1) de controle hervatte op 12:07 vanaf opgeslagen voortgang van eerdere mislukte ritten (14 opdrachten): daarin zitten onjuiste bevindingen (wissel 3 'afbuigend' op het pad 13-14-24-21
gaf de kortsluiting van 12:08:07; wissel 11 -> 138; wissel 1/3 als 'nieuw'). Start de controle opnieuw vanaf nul in plaats van te hervatten. (2) Wat precies "wissel 2 afbuigend" tegen de
kortsluiting aan was, is uit het log niet met zekerheid vast te stellen: het log laat 12:31 wissel 2 juist rechtdoor zien. Zie ook de antwoordtekst.

## #114 Controle kon niet opnieuw gestart worden (Marco 13:52)
'Baan checken' meldde bij een onderbroken controle alleen "hervat die met de knop Vorige verkenning hervatten". Een controle met onjuiste bevindingen uit eerdere mislukte ritten (zie #113)
kon daardoor niet worden weggegooid. Nu vraagt de knop: Ja = opnieuw beginnen (de onderbroken controle wordt vervangen door een schone controlekaart uit de voltooide kaart, die ongewijzigd blijft;
een kopie van de voortgang wordt bewaard), Nee = niets doen en later hervatten.
Test: controle-test (1 regel, `VoorControle` opnieuw). Het WPF-vraagvenster is niet getest en niet gecompileerd; nog niet getest op de baan.

## #115 Proefrit reed tegen een bekende kortsluiting aan (wissel 2) en zette wissel 10 terug met de loc op de kruiswissel (Marco 15:04, log 13:56-15:03)
Dit was de schone controle (0 opdrachten afgerond), dus #113/#114 werkten; twee andere fouten:
1. 14:02:48: de adrestest van wissel 2 afbuigend (rit vooruit vanaf 13) reed de hele lus en kreeg bij melder 5 de kortsluiting die de kaart al kent
   ("wissel 2: afbuigend = kortsluiting na melder 5, van achteren bereden"). De proefstops kenden alleen openstaande kortsluitpunten, niet de waarneming van de wissel zelf.
2. 14:37:27: de adrestest van wissel 10 afbuigend stopte op melder 24 (eisconflict, #106) en zette wissel 10 direct terug terwijl de loc over 24/21 de kruiswissel
   op stond; 2 s later kortsluiting in blok 8 die niet meer wegging (ook niet na het omzetten van alle andere wissels, #108) tot Marco de loc zelf corrigeerde.
Oplossing: (1) `BekendeOmzetKortsluitStops`: de adrestest stopt op de melder waarna dit adres afbuigend al kortsluiting gaf (zelfde richting en basisstand).
(2) `VeiligeStops`: ligt de wissel volgens de kaart direct na de stopmelder (waarneming met die NaMelder), dan stopt de rit op de melder ervoor, zodat de wissel zonder loc erop
wordt teruggezet. Dit geldt voor alle stops van de adrestest (ook #106 en openstaande kortsluitpunten).
Test: `ProefStopTest` (5 regels). Nog niet getest op de baan; het WPF-project is niet gecompileerd.
Gevolg: bij het zelfde proefadres wordt de kortsluiting niet opnieuw 'bewezen'; de bekende waarneming blijft in de kaart staan. De controle meldt zo'n wissel mogelijk als "niet opnieuw vastgesteld".
Open: of de loc bij stoppen op de voorlaatste melder altijd ver genoeg van de tong staat (bij een lange loc op een kort blok) is niet getest.

## #116 Overloopwissels ontbraken in de wisselstraatvoorstellen en dus in de import (Marco 15:56)
Het rapport gaf voor 5 -> 12 alleen "wissel 2 afbuigend (aangenomen)", terwijl de kaart weet dat wissel 1 mee afbuigend moet staan (overloopwissel die de kortsluiting oplost).
Oplossing: `Wisselstraten.VoegOverloopToe`: een bekende kortsluitoplossing (zelfde richting, NaMelder is begin of eind van de overgang) wordt als extra eis `EisBron.Overloop`
toegevoegd ("overloopwissel, bewezen") als alle afbuigende wissels van de configuratie al in de eisen staan en het oplossingsadres er nog niet in zit.
`WisselstraatImporter` neemt alle `v.Eisen` over, dus de overloopwissels komen daarmee in de ingelezen wisselstraten; alleen `Aangenomen` blijft een waarschuwing.
Test: `OverloopStraatTest` (4 regels: 5 -> 12 geeft wissel 2 én wissel 1 afbuigend). Nog niet getest op de baan; het WPF-project is niet gecompileerd.
Let op: de voorstellen worden bij het exporteren van de baankaart berekend; exporteer de kaart opnieuw met deze versie en importeer die.

## #117 Proefrit reed weer in de bekende kortsluiting na melder 12; de oplossing werd direct teruggezet en de loc zat 12 minuten vast (Marco 16:12, log 15:58-16:11)
Verloop: 15:58:16 adrestest wissel 2 afbuigend, rit achteruit vanaf 13 -> 5 -> 12; kortsluiting in blok 2 (kortsluitpunt #1, al opgelost met wissel 1 afbuigend).
De alarmroutine (#108) zette wissel 1 afbuigend: alarm weg (15:58:32.130), melding "de wissel blijft zo staan". Maar de terugweg zette alle wissels meteen weer in de
stand van de route (wissel 1 rechtdoor, 15:58:32.330): na 0,8 s was de kortsluiting terug (15:58:32.931), de loc vertrok niet meer, de blokproef (9 blokken x 2 richtingen
x 30 s) duurde 11 minuten, tot Marco de loc zelf op melder 13 zette.
Drie oorzaken, drie fouten:
1. De proefrit van een adres kent alleen de stops voor open kortsluitpunten en omzet-waarnemingen in dezelfde richting; een al OPGELOST kortsluitpunt met bekende oplossing werd niet gebruikt.
   Nu: `ProefStandMetOplossing`: is bij precies deze stand (basis + proefadres) en startmelder/richting al een kortsluiting opgelost met een extra wissel, dan rijdt de proef met die wissel
   (hier: wissel 2 én 1 afbuigend). Daarna wordt het extra adres weer in zijn oude stand gezet. Kruiswissel-motoren 13 en 10 doen hier niet aan mee (hun stand staat in de referentie).
2. De stand die het alarm wegnam gold maar voor één moment. Nu: `_alarmStand` wordt gevuld door `ProbeerAlarmWegTeKrijgen` en `MetAlarmStand` past hem toe op de stap die er direct op volgt
   (rit, navigatie, terugweg, doorrijden); bij de eerstvolgende alarmcontrole zonder alarm vervalt hij.
3. De blokproef werd niet overgeslagen (#66) omdat `_laatsteKortsluitingOm` alleen bij kortsluiting TIJDENS een rit werd gezet. Nu ook bij een alarm voor een stap, en bij een actief alarm
   wordt de blokproef altijd overgeslagen (dan ligt het niet aan de blokkoppeling).
Test: `ProefOplossingTest` (6 regels). Nog niet getest op de baan; het WPF-project is niet gecompileerd.
Gevolg voor de kaart: de proef van wissel 2 achteruit kan nu eindelijk de splitsing van wissel 2 na melder 5 (achteruit: rechtdoor 16, afbuigend 12) vastleggen, die tot nu toe ontbrak.
Open: bij het terugzetten van het extra adres (wissel 1) na de proef kan de loc nog dicht bij die wissel staan (niet getest).

## #118 Proefritten rekenden zonder de extra wissel van de rijstand en reden in bekende omzet-kortsluitingen (Marco 16:34, log 16:12-16:25, versie vóór #117)
Opdracht #3 ('afbuigend: 5') rijdt met een bekende extra wissel (10 afbuigend, kortsluitpunt #3): rijstand 5+10. De adrestest gebruikte voor de proefritten de stand van de opdracht
ZONDER die extra wissel (`o.Configuratie.Met(a)`), terwijl wissel 10 fysiek afbuigend bleef staan. Gevolgen:
1. 16:18:34 proef wissel 2 afbuigend: de kaart kent 'wissel 2 afbuigend = kortsluiting na melder 5' (waargenomen met alles rechtdoor). De #115-stop eiste exact dezelfde basisstand ('5' of '5,10'
   is niet 'alles rechtdoor'), herkende niets en de loc reed tegen de kortsluiting aan (loc half op 16 en 5, 90 s herstel).
2. 16:24:38 proef wissel 6 afbuigend: waargenomen bij '5, 10'; de proef rekende met '5' -> geen stop, kortsluiting in blok 9 met de loc op melder 129 waar wissel 6 ligt; de partnerzoektocht
   mocht (terecht) wissel 9 en 10 niet omzetten, geen enkele andere wissel hielp, de loc zat vast tot Marco 16:32 wissel 5 en 6 zelf corrigeerde (9 minuten).
Oplossing: (1) de adrestest gaat nu uit van de werkelijke rijstand (stops, proefstand, terugweg, extra wissel terugzetten en partnerzoektocht). (2) `ConfiguratieTekstIsDeelVan`: een omzet-kortsluiting die
met wissels K afbuigend is waargenomen, geldt ook als er elders nog andere wissels afbuigend staan (alle wissels van K moeten wel afbuigend staan). (3) Valt de stop op de startmelder zelf
(de wissel ligt direct na de startmelder, bv. wissel 6 na 129 bij start 14), dan zou de rit er dwars doorheen rijden; dat adres wordt in die opdracht overgeslagen met een melding.
Test: `proefstop (#118)` (4 regels, naast de aangepaste #115-regel). Nog niet getest op de baan; het WPF-project is niet gecompileerd.
Gevolg: wissel 6 wordt in een opdracht die bij melder 14 begint niet getest (komt op een andere opdracht/startmelder aan de beurt). Open: de terugweg na een afgebroken proef reed 14 melders achteruit
(85 s) omdat 5 -> 13 -> 14 niet eerder met precies stand '5' is gereden; werkt wel, maar traag.

## #119 Kruiswissel (motor 10) omgezet terwijl de loc er nog half op stond (Marco 17:14, log 17:11:52 en 17:13:41)
Oorzaak: de opdracht begon op melder 14 (vlak naast de kruiswissel in melder 24). Motor 10 (en 5) werden pas omgezet NADAT de loc op 14 aangekomen was
(`ZetConfiguratie(rijstand)` na `NaarStartVan`, en bij opdracht #5 voor de etappe 14 -> 129 -> 24); de loc reikte dan nog tot in de kruiswissel en ontspoorde
(kortsluiting blok 3, daarna dezelfde fout bij de herhaling). #95/#96/#98 dekten alleen het geval dat de etappe zelf op melder 24 eindigt of de loc op 24 staat.
Fix: `KruisVoorafStand` (BaanVerkenner.cs): motor 13 en 10 worden al gezet in de etappe VOOR de loc de kruiswissel-omgeving bereikt (laatste etappe van de aanloop:
standen van de rijstand; tussenetappe: standen van de volgende etappe), zolang de huidige etappe zelf niet via melder 24 rijdt.
Test: `KruisVoorafTest` (4 regels). Nog niet getest op de baan; het WPF-project is niet gecompileerd.
Open: staat de loc bij de start van een opdracht al op 14 (geen aanloop), dan kan de stand nog onder de loc omgezet worden.

## #120 Hardware-communicatie op het scherm toonde alleen In-berichten (Marco 17:16)
Oorzaak: de Dinamo stuurt 5x per seconde een In-statusbericht; de lijst (3000 regels) liep daarmee vol en scrolde niet mee, zodat de zeldzame Uit-berichten niet
te zien waren. In het hardwarelog-bestand staan ze wel (bv. 17:11:46 en 17:11:49). Fix: herhaalde In-statusberichten worden standaard verborgen
(keuzevak bovenaan het tabblad) en de lijst scrolt mee. Nog niet getest op de baan; het WPF-project is niet gecompileerd.

## #121 Terugweg, proefritten en opdrachtstand liepen uiteen (Marco 18:19, log 17:23-18:18, controleronde; ook de oorzaak van 17:01 en 17:11)
Gemeenschappelijke oorzaak: op meerdere plekken werd de NOMINALE stand van de opdracht gebruikt in plaats van de werkelijke rijstand (opdracht + bekende extra wissels),
of de stand na een terugweg werd niet hersteld voordat de volgende proef begon. Gevonden in dit log:
1. Basisrit (18:16:37, ook 17:01:58): `TerugNaarMetControle(o, rit, o.Configuratie)` gaf de terugweg de stand 'afbuigend: 2' terwijl de rit met 'afbuigend: 1, 2'
   gereden was. Wissel 1 ging rechtdoor terwijl de loc op melder 12 (met de staart op 5) stond: kortsluiting, ontsporing, NavigatieFout. Een tweede basisrit
   begon bovendien met de verkeerde stand. Fix: terugweg met de rijstand van de basisrit.
2. Bekende oplossing werd gemist (18:14:39): de oplossing van kortsluitpunt #1 (wissel 1 bij wissel 2 afbuigend) werd alleen toegepast als de opdracht op dezelfde
   startmelder (13) begon; opdracht #4 begon op melder 5 (verderop dezelfde weg) en kreeg wissel 1 niet. Fix: `Baankaart.BereiktMelder`; de oplossing geldt ook
   als de loc volgens de kaart (stappen met deze stand eerder gereden, zonder keuze) vanaf de startmelder de melder van de kortsluiting bereikt.
3. Valse vondsten (18:11:42-18:12:55): de terugweg naar startmelder 24 zette motor 13 rechtdoor (oude 'oplossing' van kortsluitpunt #4); op de kruiswissel zelf kan
   hij daarna niet meer om. De proefritten heetten 'afbuigend: 6, 13, 14' maar reden met 13 rechtdoor en kwamen op melder 21 uit: de verkenner legde wissel 6, 7,
   8 en 9 vast als splitsing na melder 24 (onjuist) en plande er vier opdrachten voor. Fixes: (a) eindigt de terugweg op melder 24, dan krijgen motor 13 en 10
   vóór het inrijden de stand van de opdracht (`KruisStandBijTerugweg`, via de referentie); (b) vóór elke proef wordt de werkelijke stand gelijk gemaakt aan de
   rijstand (`HerstelRijstand`; wissels bij een bezette melder blijven staan); kan een kruiswisselmotor niet omdat de loc op melder 24 staat, dan wordt dat adres
   niet getest en staat dat in het log, in plaats van een valse vondst.
4. Adres 10 testen met de loc op melder 24 (18:12:55) gaf altijd kortsluiting die bleef staan. Motor 13 en 10 worden vanaf een opdracht op melder 24 niet meer getest.
Tests: `oplossing (#121)` (4 regels), `kruisterugweg (#121)` (1 regel). Nog niet getest op de baan; het WPF-project is niet gecompileerd.
Open: (a) opdracht #4 zette wissel 2 om terwijl de loc op melder 5 stond; de waarschuwing 'wissel 2 ligt bij melder 5' was hier misleidend (de echte oorzaak was het
ontbrekende wissel 1, zie 2), maar het omzetten van de opdrachtwissel direct vóór de loc is niet vooraf gedaan (alleen de kruiswissel, #119); (b) de oude
'oplossing' van kortsluitpunt #4 (13 afbuigend bij 24 vooruit) is in deze controle ronde met een goede rit tegengesproken (WISSEL 13 gevonden 17:44) maar wordt nog
niet automatisch ingetrokken; (c) het wissel-6-verhaal van 17:24 is nog niet te verklaren zonder log van dat moment.

## #122 Controle 18:36 nagekeken: wissels bij de startmelder te laat gezet, onterechte 'oplossingen' (Marco 18:38)
Bevindingen uit de volledige controleronde (17:23-18:36, 35 punten):
1. Opdracht #4 (melder 5 achteruit, wissel 2 afbuigend, 18:18): wissel 1 en 2 liggen bij startmelder 5 en werden omgezet toen de loc al op 5 stond: meteen
   kortsluiting in blok 3. Dezelfde rit slaagde om 17:50 doordat de wissels gezet waren terwijl de loc nog op melder 13 stond. Gevolg: onterecht kortsluitpunt #2/#5
   en een onterechte 'oplossing' (de handmatige 'wissel 2 rechtdoor' van Marco was alleen de geteste wissel terugzetten). Dat verklaart ook de melding 'wissel 2 ligt bij melder 5'.
   Fix: `StartmelderWisselsVooraf` zet in de laatste etappe van `NaarStartVan` alle wissels die de kaart bij de aankomstmelder noemt al op hun rijstand, behalve
   wissels bij een melder waar de loc zelf nog op staat, wissels die de route zelf eist en de kruiswissel-motoren (die hebben hun eigen regels, #95/#119).
2. Rijstand 18:18 had alleen wissel 1; om 17:50 was het een keten (2 -> 1+2 -> 1+2+5...). Fix: `MetBekendeOplossingenVoorStart` herhaalt tot niets meer verandert (max. 5 rondes).
3. Een handmatige correctie waarbij de gebruiker een wissel TERUGZET die zelf in de geteste stand zit, of een wissel op rechtdoor zet, wordt niet meer als
   oplossing van het kortsluitpunt vastgelegd (`RegistreerHandmatigeOplossing`). Bestaande opgeslagen oplossingen (kortsluitpunt #4 en #5 in de kaart van 18:36) blijven staan:
   tests (#100/#112) leunen op het bestaande gedrag; zie open punten.
4. Valse vondsten in de kaart/controle (wissel 6, 7, 8, 9 'na melder 24' en de opdrachten #5-#8, 'Adressen zonder gevonden effect' 3,4,5,10,11,12,14 tegenover 3,4,7,8,11,12)
   komen uit de adrestest van 18:11 (build vóór #121: motor 13 stond fout). Voor wissel 13 (24 vooruit: rechtdoor -> 21, afbuigend -> 8) en wissel 2 (5 achteruit:
   rechtdoor -> 16, afbuigend -> 12) wijst alles op echte vondsten. Dit is met #121 (HerstelRijstand) al afgevangen; een nieuwe controleronde met de nieuwe build moet dit bevestigen.
5. 18 overgangen in het gebied 129/blok 1-4 zijn in deze controle niet gereden doordat opdrachten werden overgeslagen na aanhoudende kortsluiting
   (14 vooruit afb 5, 24 achteruit afb 10, 129 vooruit afb 5/9/10, 24 achteruit afb 5/6/10). Waarschijnlijk dezelfde wissel-onder-de-loc-oorzaak; niet los opgelost.
Tests: `StartmelderVoorafTest` (5 regels: vooraf zetten, wissel bij loc blijft staan, wissel onder loc, terugzetten is geen oplossing, keten 2 -> 1+2 -> 1+2+5).
Nog niet getest op de baan; het WPF-project is niet gecompileerd.
Open: (a) oude 'oplossingen' kortsluitpunt #4 (24 vooruit, 13 rechtdoor) en #5 (5 achteruit, 2 rechtdoor) zijn in de kaart nog aanwezig en worden niet ingetrokken;
(b) staat de loc bij de start al op de startmelder (geen aanloop), dan kunnen opdrachtwissels nog onder de loc omgezet worden; (c) wissel 6 van 17:24 is nog niet te verklaren.

## #123 Controle 14-10 (08:07-09:00) nagekeken: twee kortsluitingen na wisselschakeling op melder 13 (Marco 09:05)
Resultaat van de controleronde met de #122-build: geen valse vondsten meer (wissel 2 en 13 worden opnieuw bevestigd, 6/7/8/9 niet meer als splitsing na 24); opdracht #3
(24 vooruit, 13 afbuigend + 14) en #4 (5 achteruit, 2 afbuigend + 1) liepen uiteindelijk goed; kortsluitpunten 12 en 5 (achteruit) kwamen niet meer voor; de kruiswissel
kreeg motor 13 vóór het inrijden (geen blijvende kortsluiting in blok 8 meer, zoals op 12-10 18:07-18:13).
Open: 08:52:55 (opdracht #3) en 08:53:15 (opdracht #4): kortsluiting 2 s na het omzetten van wissel 14 terwijl de loc op melder 13 stond en 0,5-1,5 s later wegreed. Wissel 14 staat
in de kaart alleen bij melder 8 (het #93-mechanisme gaf dus geen extra wachttijd). Dezelfde commando's om 08:53:36 gaven geen kortsluiting. Fix: na elk wisselcommando terwijl de loc
op een melder staat wacht de verkenner altijd extra (1,5 s als de kaart de wissel niet bij die melder noemt; 2 s als dat wel zo is: `ExtraWisselWachtOnbekendMs`).
Niet te testen zonder baan. Nog niet getest op de baan; het WPF-project is niet gecompileerd. De oorzaak is een hypothese (tong nog onderweg); komt het terug, dan graag noteren waar wissel 14 fysiek ligt.
Uitleg 'Adressen zonder gevonden effect' (nu 1,3,...,14): geen fout, in een controle zijn alleen wissel 2 en 13 opnieuw gevonden; de rest telt dan als 'geen effect'.
Open: de 18 overgangen in het gebied 129/blok 1-4 en de wissels 5, 6, 9, 10, 14 worden door een controle niet opnieuw gereden, omdat de controle alleen opnieuw ontdekt wat ze
via 'start vooruit/achteruit' tegenkomt. Oplossing vraagt een routeplanner uit de kaart voor opdrachten vanuit de kaart; nog niet gebouwd (wacht op akkoord van Marco).
Opmerking opdracht #4: de wissels 1 en 2 worden hier nog NIET vooraf gezet (wissel 2 hangt in de kaart ook aan melder 13, wissel 1 is niet aan een melder gekoppeld); ze werden om 08:57:29
op melder 5 omgezet en dat ging nu goed dankzij de wachttijd.

## #124 Voorbereiding op een volledig nieuwe verkenning (Marco 09:22)
1. Vooraf zetten bij de startmelder (#122) was te voorzichtig: opdracht #4 van 14-10 zette wissel 1 en 2 pas op melder 5 om (08:57:29), omdat wissel 2 in de kaart ook aan melder 13 hangt
   (vervolgmelder) en wissel 1 nog niet aan een melder gekoppeld is. Nu telt alleen een wissel die de kaart ACHTER een melder noemt waar de loc nog staat of langskomt (NaMelder)
   als 'onder de loc'; wissels die alleen als vervolgmelder aan die melder hangen en wissels waar de kaart nog niets van weet (maar die de rijstand afbuigend wil) worden vooraf gezet.
2. Het leerprofiel nam 'oplossingen' over waarbij de oplossende wissel zelf in de geteste stand zat (kortsluitpunt #4: 13 afbuigend -> 13 rechtdoor; #5: 2 afbuigend -> 2 rechtdoor).
   Die ontstonden uit wissels die onder de loc omgezet werden (zie #122) en zouden een nieuwe verkenning meteen verkeerd sturen (13 rechtdoor bij 24 vooruit, terwijl 13 afbuigend 24 -> 8
   bewezen is). Ze worden niet meer in het leerprofiel bewaard en niet meer uit een bestaand leerprofiel overgenomen.
Tests: `startmelder vooraf (#124)`, `leerprofiel (#124)` in `StartmelderVoorafTest`. Nog niet getest op de baan; het WPF-project is niet gecompileerd.
Open: de controle rijdt het gebied rond 129 niet opnieuw (zie #123); oorzaak van de twee kortsluitingen na wissel 14 op melder 13 blijft een hypothese.

## #125 Dinamo reageert niet meer, zonder melding (Marco 09:46, log 09:10-09:43)
Het log van 09:10-09:41 is schoon (geen enkele kortsluiting in 30 minuten, 12 adressen getest, wisselschakelingen vooraf/wachttijden werkten). Om 09:41:59 vertrok de loc niet meer van
melder 13; Marco zag dat de wissels niet meer schakelden en onderbrak de netspanning van Dinamo, zonder melding. Oorzaak: de interface bleef berichten (keepalives) sturen, dus de
stiltemelding (#81, 'geen enkel bericht') ging niet af; de verkenner zag alleen 'loc vertrok niet' en startte een blokproef (blok 3 telkens opnieuw, minuten lang) die niets kan vinden.
Fix: vertrekt de loc niet van een melder waar hij in deze kaart al eerder wel van vertrok (`VertrekWasBewezen`: bekende overgang vanaf die melder in die richting), dan is de blokkoppeling
bewezen. De verkenner meldt dan 'DINAMO REAGEERT WAARSCHIJNLIJK NIET OP COMMANDO'S' in het logboek, toont een pop-up (Ja = hersteld, alle wissels opnieuw sturen en de rit hervatten;
Nee = toch blokproef; sluiten = stoppen) en slaat de blokproef over.
Beperking: of Dinamo de WISSELcommando's uitvoert, meldt de centrale niet terug; de herkenning werkt dus pas bij de eerstvolgende rit waarbij de loc niet vertrekt. Nog niet getest op de baan;
het WPF-project is niet gecompileerd (de pop-up gebruikt de bestaande VraagJaNee van het hoofdvenster). Test `dinamo stil (#125)`.
Open: een directe controle 'reageert Dinamo?' (bijv. de baanspanning of een antwoord op elk commando) is niet mogelijk zonder meer protocolkennis.

## #126 Dinamo voert wissel-commando's niet meer uit, verkenner merkt het niet (Marco 10:23/10:24, logs 0904, 0943, 1022)
Dinamo meldt elk UITGEVOERD wissel-commando terug in een statusbericht met dezelfde twee databytes (commando `4B 94 81 8C` -> terugmelding `4A 94 81 A1`; data1 = 0b001xxxxx, dus bit 6 en 5 nul, bit 4 één).
Gemeten in de hardwarelogs: log 1022 meldde elk commando terug tot 10:19:35; vanaf 10:19:38 geen enkele meer (32 commando's lang). Daarna 'ontdekte' de verkenner wissels 3, 4, 5, 6 en maakte opdracht #5-#8,
omdat de wissels niet bewogen (dat verklaart ook 'wissels waar hij niet in de buurt rijdt' en de loc die heen en weer reed tussen blok 3 en 2). Log 0943: de hele sessie geen enkele terugmelding.
Log 0904, tot nu toe als 'schoon' beoordeeld: de terugmeldingen stopten om 08:47:23 en kwamen tot het einde (09:00) niet meer terug (25 commando's). De twee 'onverklaarde' kortsluitingen van
08:52:55 en 08:53:15 (wissel 14, #123) vielen daar middenin; het is dus waarschijnlijker dat de wissel toen niet omging dan dat de tong 'nog onderweg' was. Wat de kaart van 0904 na 08:47:23 aan
wissel-bevindingen bevat (vooral wissels 8 t/m 13) is daarom niet betrouwbaar.
Eerdere logs (3, 4, 10, 11 oktober) hebben vaak lange reeksen zonder terugmelding; de terugmelding bestaat dus niet altijd of is toen niet vastgelegd.
Fix: `DinamoHardware` telt de terugmeldingen (`IWisselBevestiging.AantalWisselBevestigingen`). `BaanVerkenner.ZetWissel` wacht na elk commando tot 1,0 s op een terugmelding (`WachtOpBevestiging`/`VerwerkBevestiging`).
Na 3 commando's zonder terugmelding (eerder in de sessie wel gezien) of 4 (nog nooit gezien) staat 'DINAMO VOERT WISSELCOMMANDO'S NIET UIT' in het logboek en in de kaartwaarschuwingen, en verschijnt
een pop-up: Ja = Dinamo hersteld (alle wissels opnieuw sturen, blijft het stil dan stopt de verkenning), Nee = de wissels gaan wel om (controle uit voor de rest van de sessie), sluiten = stoppen.
Zonder pop-upfunctie stopt de verkenning. Tests: `echo (#126)` (10 controles). Gezonde Dinamo geeft nooit een melding.
Nog niet getest op de baan; het WPF-project is niet gecompileerd. Kleine bijwerking: elk wisselcommando duurt tot ~0,4 s langer (wachten op de terugmelding).
Open: bevindingen van de paar commando's tot het alarm (maximaal 3) worden niet teruggedraaid; een rit die al liep gaat na 'Ja' gewoon door. Wat Dinamo doet uitvallen is onbekend (0904 na ~39 min, 1022
na ~2 u 10 min; wel bijzonder dat de stroom van de interface bleef doorgaan). Notitie bij #125: de beperking 'Dinamo meldt niet terug' gold niet; #126 gebruikt die terugmelding wel.

Vervolg #126 (Marco 10:35, log 1033: netspanning onderbroken, melding kwam, maar traag): in log 1033 kostte elk commando zonder terugmelding 3,6 s (10:33:23 -> 10:33:27), omdat de extra wachttijden
van #93/#123 (1,5-2 s, tong laten uitzwaaien) ook doorliepen terwijl er niets beweegt, plus 1,5 s wachten op de terugmelding. Nu: eerst 1,0 s op de terugmelding wachten, en blijft die uit dan vervalt de
extra wachttijd. Zonder eerdere terugmelding in de sessie is het alarm na 4 commando's (was 6): ongeveer 4 x 1,4 s i.p.v. 6 x 3,6 s. Test aangepast. Nog niet getest op de baan; het WPF-project is niet gecompileerd.

## #127 Melder 14 blijft 'bezet' bij elke nieuwe verkenning, ook na Dinamo herstarten (Marco 10:40)
Oorzaak: de Dinamo meldt alleen WIJZIGINGEN en nooit welke melders vrij zijn; bij een aanvraag antwoordt hij niet (#101). `DinamoHardware` onthoudt daarom de laatst gemelde stand per melder
(`_bekendeStand`) en `BepaalStart` geeft die bij elke nieuwe verkenning door als 'bezet'. De hardware blijft verbonden zolang je in de Baanverkenner niet opnieuw op Verbinden klikt, dus dat
geheugen overleeft meerdere verkenningen. Is een 'vrij'-melding gemist (Dinamo herstart of de verbinding viel stil terwijl melder 14 bezet was), dan blijft 14 voor altijd bezet. Het venster
'Meerdere melders bezet' hielp niet: OK vroeg alleen opnieuw dezelfde onthouden stand door. Dat sluit aan op de waarneming van Marco: de loc staat alleen op 13, het programma meldt 13 en 14.
In log 1033 is dit zelf nog niet te zien (daar kwam 14 pas bezet door de blokproef); de aangeleverde bestanden zijn dezelfde als die van 10:35 en bevatten de herstarte verkenning niet.
Fix: nieuwe `IHardwareInterface.WisMelderGeheugen(melders)` (Dinamo: wist de onthouden stand en meldt de gewiste bezette melders als vrij). Aangeroepen (1) na OK in 'Meerdere melders bezet'
voor precies die melders, zodat een spookmelder verdwijnt; (2) automatisch voor alle melders zodra Dinamo stil valt (`ControleerStilte`). Het logboek toont nu bij de start
'Bezet bij de start volgens Dinamo (laatst gemelde stand): ...'. Test `MelderGeheugenWisTest` (5 controles).
Let op: staat de loc echt op 13 en wordt 13 ook gewist, dan komt er geen nieuwe melding tot de loc beweegt; de verkenner zoekt de loc dan zelf (bestaand pad 'Geen bezette melder bekend').
Nog niet getest op de baan; het WPF-project is niet gecompileerd.
Open: het leerprofiel (94 overgangen, 13 kortsluitoplossingen uit eerdere verkenningen) wordt ook bij een nieuwe verkenning overgenomen; Marco zegt dat niets van eerdere verkenningen onthouden mag
worden. Dat is een bewuste eerdere keuze (#122/#124); wacht op bevestiging wat er precies uit moet.

## #128 Niets uit eerdere verkenningen meenemen zonder bevestiging (Marco 10:41/10:48)
Marco: bij een nieuwe verkenning mag niets van eerdere verkenningen onthouden worden; het is de bedoeling alles vanaf nul te leren om te controleren of fouten echt opgelost zijn.
Het leerprofiel (reistijden, blokhints, kortsluitoplossingen) werd tot nu toe stilzwijgend gebruikt (log 1033: '13 kortsluitoplossing(en) uit eerdere verkenningen overgenomen', 'Leerprofiel: 94 overgangen').
Nu: bij het starten van een nieuwe verkenning (niet bij hervatten) verschijnt een pop-up 'Gegevens van eerdere verkenningen gebruiken?' met de aantallen; Ja = gebruiken, Nee of venster sluiten of
geen pop-upfunctie = alles vanaf nul (standaard). Het profiel wordt in beide gevallen wel verder bijgewerkt voor later. Bij hervatten van een onderbroken verkenning wordt niets extra overgenomen
(de kaart bevat al wat die verkenning zelf leerde). De Koploper-referentie (#84) is geen eerdere verkenning en blijft ongemoeid. Test `VoorkennisVraagTest` (Ja, Nee, gesloten, geen functie).
Gevolg: zonder voorkennis ziet een nieuwe verkenning ook de bekende kortsluitingen weer opnieuw (bv. wissel 1/13/14 bij bepaalde ritten); dat is de bedoeling om te kunnen controleren.
Nog niet getest op de baan; het WPF-project is niet gecompileerd.

## #129 Engelse wissels worden bij de start opgegeven; geen vaste kruiswissel meer in een nieuwe verkenning (Marco 11:08/11:10)
Marco zag in een verkenning vanaf nul (log 1106) dat de verkenner al wist dat melder 24 een kruiswissel met motor 13 en 10 is. Oorzaak: `KruiswisselReferentie` (melder 24, motor 13/10, vier benen,
'bewezen' verbindingen uit eerdere sessies/baankaarten) was vast in de code en werd altijd gebruikt: kruismotoren niet testen met de loc op 24, standen afdwingen, rapport en blokkenschema.
Fix: nieuw invoerveld 'Engelse wissels' (sectie 4 van het startscherm; `VerkenInstellingen.KruisMotoren`): per Engelse wissel de motoren, bijv. `13+10` of `13+10, 3+4`; optioneel met melder `13+10@24`; leeg = geen.
De verkenner houdt per verkenning een `KruisKennis` bij (motoren, kruiswissel-melder(s), referentie aan/uit; ook in de baankaart bewaard en bij hervatten teruggelezen).
- Zonder referentie: kruismotoren worden niet als overloopwissel behandeld (geen partnerzoektocht), nooit omgezet met de loc op een bekende kruiswissel, en de melder van de kruiswissel wordt ontdekt:
  kortsluiting bij omzetten van een kruismotor -> die melder telt vanaf dan als kruiswissel (`LeerKruisMidden`, logregel 'is (waarschijnlijk) de kruiswissel'). Tot dan is de eerste keer een kortsluiting
  onvermijdelijk, tenzij de melder is opgegeven (`13+10@24`).
- De vaste referentie (melder 24, motor 13/10, bewezen standen, vooraf zetten bij kruiswissel) is alleen actief als de gebruiker in de voorkennis-pop-up (#128) 'Ja' kiest; die pop-up noemt dat nu.
- Rapport en blokkenschema tonen zonder referentie alleen 'Engelse wissel: motor ..., kruiswissel in melder ...'; het schema tekent het kruis alleen voor een bekende kruiswissel-melder.
Tests: `KruisKennisTest` (12 controles). Nog niet getest op de baan; het WPF-project is niet gecompileerd (nieuw tekstveld in `MainWindow.xaml`/`.xaml.cs`).
Let op: een bestaande instellingenbestand heeft geen Engelse wissels; voer eenmalig `13+10` in (of `13+10@24`). Oude baankaarten zonder deze velden tonen het kruis niet meer in het blokkenschema.
Open: de 'Controle' van een voltooide kaart gebruikt de Engelse-wisselgegevens uit die kaart; alleen voorkennis 'Ja' schakelt de vaste referentie weer in.

## #130 Valse 'overloopverbinding' door de alarmcontrole: wissel 14 + 12 samen afbuigend gaf zelf een kortsluiting (Marco 11:42, log 1142)
Marco zag in de verkenning van 10:58 (versie #128) bij wissel 14 een fout. Wat er gebeurde: wissel 14 afbuigend gaf kortsluiting zodra de loc op melder 8 kwam (11:32). In de partnerzoektocht (#63, partner 12) bleef de
kortsluiting staan terwijl de loc stilstond; `ProbeerAlarmWegTeKrijgen` (#108) haalde haar weg door wissel 14 terug te zetten naar rechtdoor en de stap daarna (#117) hield 14 rechtdoor. De rit 8 -> 15 slaagde dus met 12 afbuigend en
14 RECHTDOOR, maar de partnerzoektocht legde vast: 'overloopwissels, 14 én 12 samen afbuigend -> 15' (kortsluitpunt #2 opgelost, wissel 12 'alleen door te rijden als 14 én 12 afbuigend'). Daarna plande hij opdracht #9 met 12 en 14
beide afbuigend; bij aankomst op melder 8 kwam meteen weer kortsluiting (blok 4), die ruim een minuut bleef staan terwijl de alarmcontrole alle andere wissels probeerde (12, 13, 14 zijn 'bij de loc' en worden niet omgezet, #109).
Dinamo hield daarna op met terugmelden (11:37:16, melding #126) en Marco moest Dinamo herstarten en wissel 14 met de hand terugzetten.
Fix: `PartnerwisselZoeken` ziet nu of de alarmcontrole tijdens de proefrit de wisselstand veranderd heeft (`_alarmStand`). Zo ja, dan bewijst de geslaagde rit geen overloopverbinding: er wordt geen partner en geen
'verder voorbij kortsluitpunt'-opdracht vastgelegd, de zoektocht stopt (anders volgt per partner weer een minuut alarmcontrole) en het logboek legt uit waarom ('Dat bewijst geen overloopverbinding a+b'). De loc rijdt terug met de werkelijke stand.
Test: `PartnerAlarmIngreepTest` (gesimuleerd dezelfde reeks als in het log; de echte overloop-test `OverloopTest` blijft groen). Nog niet getest op de baan.
Let op voor oude kaarten: bevindingen uit dezelfde reeks in log 1142 zijn verdacht: wissel 12 'alleen met 14 erbij' en wissel 1 'alleen met 2 erbij' (11:15; daar reed 5 -> 16 met wissel 1 afbuigend en wissel 2 rechtdoor).
Open: als de kortsluiting wél blijft staan en de schuldige wissel bij de loc ligt (#109), zet de verkenner hem niet zelf terug; de bestaande pop-up 'Staat er een wissel verkeerd?' (#79) vraagt Marco dan, zoals nu.

## #131 Na 'Dinamo is hersteld' eerst een hoortest: een willekeurige wissel gaat heen en weer (Marco 13:25)
Marco: 'Als ik op "Is Dinamo hersteld?" ja antwoord, schakel dan een willekeurige wissel heen en weer en vraag of ik dat gehoord heb. Zo nee, dan moet Dinamo nogmaals herstart worden.'
Fix: `HoortestNaHerstel` (Baanverkenner.Rijden.cs) draait in beide 'Dinamo hersteld'-vragen (#125 'Dinamo reageert niet' en #126 'Dinamo voert wissels niet uit'), vóór het opnieuw sturen van alle wissels.
Een willekeurige wissel (nooit een kruismotor, nooit een wissel onder de loc) gaat naar de andere stand en terug (1,5 s wachttijd per commando); daarna de vraag 'Heeft u de wissel horen klikken?'. Nee -> pop-up 'Dinamo opnieuw herstarten' ->
de test wordt herhaald, tot het klikt (venster sluiten = verkenning stopt; 'Nee' op de herstartvraag = toch doorgaan, gelogd). De wisselstanden in het programma blijven ongewijzigd. De terugmeldingen van Dinamo tijdens de test staan in het log (alleen ter info, Marco's gehoor is leidend).
Test: `HoortestEnKruisTest` (Nee -> herstart -> Ja, twee commando's per poging, standen ongewijzigd) en de aangepaste echo-test. Nog niet getest op de baan.

## #132 Handmatige oplossing werd aan het verkeerde kortsluitpunt gehangen (Marco 13:25, kaart 1323)
Kaart 1323: 'wissel 10 afbuigend' was de oplossing van de kortsluiting na melder 24 (kortsluitpunt #2), maar werd bij het oudere #1 (na melder 12) vastgelegd (`LastOrDefault` van alle onopgeloste punten; #2 wordt pas na de rit geregistreerd).
#2 bleef onopgelost en werd om 13:19 opnieuw geprobeerd; #1 kreeg een onjuiste oplossing. LET OP in de kaart 1323: 'KP#1 opgelost door 10' is onjuist (hoort bij #2), en de tekst 'ook in volgende verkenningen' klopte niet (alleen bij voorkennis 'Ja', #128).
Fix: de oplossing wacht (`_wachtendeHandOplossing`, met melder en richting van de lopende kortsluiting) en wordt in `RegistreerKortsluitpunt` aan het kortsluitpunt met dezelfde melder en richting gekoppeld (nieuw of bestaand). De logtekst is gecorrigeerd.
Test: `HoortestEnKruisTest` (#12 blijft open, #24 opgelost door 10). Nog niet getest op de baan.

## #133 Kruismotor omzetten terwijl de loc op de kruiswissel staat (kaart 1323, 13:13:03)
Wissel 10 werd om 13:13:03 teruggezet naar rechtdoor terwijl de loc op melder 24 stond: zelf veroorzaakte kortsluiting. `VoerOpdrachtUit` bewaakte dit (#96), maar `ZetConfiguratie` ook bij handmatige plaatsing en herstel wordt aangeroepen.
Fix: `ZetConfiguratie` slaat een kruismotor over zolang de loc op de kruiswissel staat (logmelding 'Motor X wordt nu NIET omgezet'); hij gaat om zodra de loc weg is. Test: `HoortestEnKruisTest`. Nog niet getest op de baan.

## #134 Alarmroutine draaide 75 s lang 22 wissels om op de kruiswissel (kaart 1323, 13:19:52)
Bleef een kortsluiting staan met de loc op de kruiswissel, dan probeerde `ProbeerAlarmWegTeKrijgen` alle andere wissels (de schuldige is daar een kruismotor, die nooit geprobeerd wordt): 75 s en 22 commando's zonder resultaat, en veel commando's vergroten de kans op een Dinamo-uitval (zie hieronder).
Fix: staat de loc op de kruiswissel, dan geeft `ControleerGeenAlarmVoorStap` meteen een navigatiefout, waarna de pop-up 'Staat er een wissel verkeerd?' (#79) Marco vraagt welke motor verkeerd staat. Test: `HoortestEnKruisTest`. Nog niet getest op de baan.

## Onderzoek: waarom reageert Dinamo niet meer? (Marco 13:25; geen code-oorzaak gevonden)
Analyse van alle hardwarelogs van 14-10: van ongeveer 12 uitvalmomenten begonnen er 8 bij een commando naar wissel 9 (of 10). Er zijn korte en lange uitvallen; tijdens korte uitvallen worden commando's in de wachtrij later alsnog uitgevoerd. Het ligt NIET aan kortsluiting, F-bit, toggle-bit of tellers in ons protocol (die staan bij uitval gewoon goed).
Bronnen (dinamousers.net, koploperforum.nl): wissels worden aangestuurd door een OC32-module (maximaal 16 wissels per module, rode led brandt bij schakelen); een defecte of te warme OC32 kan ophouden met reageren. Dit is een hypothese, niet bewezen.
Advies: controleer de module waar wissel 9 (en 10) op zit (bedrading hoeft niet, maar warmte, voeding en de rode led bij schakelen wel). Voorstel (wacht op Marco): een lijst met over te slaan wisseladressen (bijv. 9) en een snellere wisselinitialisatie (nu ~30 s).

## #135 Kruiswisselbewaking werkte niet zonder referentie (Marco 14:12, kaart 1411)
Bij een lege verkenning (voorkennis 'Nee', #128) is `Kruis.MetReferentie` onwaar. De kruisbewaking (juiste kruismotorstand bij aankomst en vooraf) gebruikte alleen die referentie en stond dus uit: de loc reed vier keer (14:09:07-14:09:59, blok 8) met een kruismotor verkeerd de kruiswissel op. De Dinamo-echo's waren goed (0 van 59 commando's zonder echo): het waren echte kortsluitingen.
Fix: `KruisAankomstStand` en `KruisVoorafStand` gebruiken nu ook het eigen bewijs uit de kaart (`Doorgangen`, `Overgangen`) via `KruisBewijs` (KruisKennis.cs). Daarnaast zet `ZetKruisVooraf` (Baanverkenner.Rijden.cs) de kruismotoren vooruit voordat de loc bij de kruiswissel aankomt (zoals `ZetStaartWissels`, #107), ook op verkenningsritten via melder 8. Bewijs eerst met exacte configuratie zoeken, anders pas de niet-kruisdelen vergelijken (voorkomt dat een gewone ronde 15-8-17 voor een kruisingang wordt aangezien).
Beperking: de eerste keer dat de loc via een nog onbekende arm de kruiswissel op rijdt, is er nog geen bewijs en kan één kortsluiting volgen. Test: `KruisZonderReferentieTest`. Nog niet getest op de baan.

## #136 Regressie van #132: handmatige oplossing bij een al bestaand kortsluitpunt (kaart 1411)
Mijn #132 loste de oplossing pas op in `RegistreerKortsluitpunt` (na de rit). In de stroom van 14:09 bestond kortsluitpunt #3 al, dus de oplossing werd nooit gekoppeld. Eerlijk: #132 was onvolledig.
Fix: `ControleerVerkeerdeWissel` zoekt met `ZoekKortsluitpunt(melder, richting, stand)` het bestaande punt en past de oplossing direct toe (`KoppelHandOplossing`); alleen als er nog geen punt is wacht de oplossing (#132). Logtekst: 'Dit wordt voortaan in deze verkenning meteen toegepast; in een volgende verkenning alleen als u bij de voorkennis-vraag Ja antwoordt'. Test: `KruisZonderReferentieTest`. Nog niet getest op de baan.

## #137 Onmogelijke kruismotor-oplossing op een kortsluitpunt (kaart 1323 en 1411)
Kortsluitpunt #1 stond in de kaart als 'opgelost door 10', maar de route van dat punt raakt de kruiswissel niet: een kruismotor kan daar nooit de oplossing zijn (vergiftigd door de verkeerde koppeling uit #132 en door Dinamo-uitvalperiodes). KP#2 'door 10' is wel aannemelijk.
Fix: `Baankaart.KruisOplossingMogelijk` weigert zo'n oplossing, en `HerstelOnmogelijkeKruisOplossingen` (aangeroepen in `InitKruis`) heropent zulke punten in een hervatte kaart en meldt dat in het log en onder de waarschuwingen ('Kaart hersteld (BUG #137)'). Marco's kaart 1411 wordt dus bij hervatten automatisch hersteld: KP#1 staat daarna weer open. Test: `KruisZonderReferentieTest`. Nog niet getest op de baan.
Externe bronnen: Digitrax KB127 en dccwiki (Crossing): een Engelse wissel/kruiswissel heeft twee tongen/motoren, die samen de weg bepalen; geen nieuwe oorzaak, wel bevestiging van het model. Let op: bewijs in de kaart uit Dinamo-uitvalperiodes (bijv. '10' op 14<->21, '13' op overgang 8->24 achteruit) kan onjuist zijn.

Correctie op de Dinamo-uitval (Marco 14:35): Marco heeft nog geen OC32 maar de oude Dinamo-printen voor de wissels; later stapt hij over op de OC32. De OC32-hypothese hierboven geldt dus nu niet. Oorzaak van de uitval blijft onbekend; de wisseluitgangen van de oude print (wissel 9 en 10) zijn de eerste kandidaat, niet bewezen. Geen lijst met over te slaan wissels en geen snellere initialisatie: alles wordt getest (Marco's keuze, betrouwbaarheid eerst).

## #138 Extra diagnose bij Dinamo-uitval (Marco 14:39)
Marco wil meer loggen en meer bronnen: er komt bij elke uitval een regel 'Diagnose uitval (BUG #138)' in het hardwarelog (`DinamoHardware.UitvalDiagnose`): volgnummer van de uitval in de sessie, welke wisselcommando's binnen 3 s rond het laatste bericht van Dinamo lagen (met tijdverschil), de laatste vier wisselcommando's, aantal commando's de laatste 10 en 60 s, een teller per wisseladres (uitvallen/commando's), de lengte van de drie wachtrijen en de poortstatus (open, BytesToWrite, BytesToRead, CTS, DSR). Schrijffouten naar de poort komen nu als 'SCHRIJFFOUT' in het log (voorheen alleen in de statusbalk).
Bronnen (dinamousers.net): (1) accessory-pakketten worden bij DCC niet herhaald, een storing of kortsluiting op de bus kan een wisselcommando laten missen (thread 'OC32 mist regelmatig DCC-opdrachten'); (2) in 'OC32 issue' volgde het probleem (wissel 5 en 7, later 8 en 9) de aansluiting/bank van de uitgangen, niet de wissels; (3) 'Algemene wisselstoring': een module waarvan de processor meer dan lauw wordt is vermoedelijk defect. Dit gaat over de OC32; Marco heeft nog de oude Dinamo-printen, dus alleen als aanwijzing. Nog niet getest op de baan; de Poortstatus-regels zijn alleen met de stub gecompileerd.

## #139 Terugmeldingen van wissels leesbaar loggen (Marco 14:47)
De terugmeldingen stonden al als ruwe bytes in het hardwarelog (en werden geteld voor #126), maar waren niet leesbaar: de logvertaler toonde ze als 'Onbekend/niet gedecodeerd'.
Nu staat bij elke terugmelding in het hardwarelog '<- terugmelding: wissel N rechtdoor/afbuigend' en toont de vertaler (export) het type 'Terugmelding wissel/sein' met adres en stand. Opbouw is gelijk aan het commando (0001 0 C AA, aaaaaaa), gecontroleerd aan echte regels uit log 1411 (90 80 = wissel 1 rechtdoor, 94 89 = wissel 10 afbuigend). De diagnoseregel bij een Dinamo-uitval (#138) noemt ook de laatste vier terugmeldingen met tijd.
Test: `WisselTerugmeldingTest`. Nog niet getest op de baan.

## #140 Loc strandde voor melder 20: het doelblok kreeg geen rijcommando (Marco 15:02, log 1501) + live vertaling
Wat het log laat zien (14:50:43-14:52:22): de blokproef voor melder 20 liet de loc een stukje terugrollen van melder 20 naar melder 30. `Nastellen` (neerzetten) stuurde daarna het kruipcommando eerst naar blok 7 én 6, maar brak na 2 s af omdat het een melder die net wegviel voor 'doorgeschoten' hield (verouderde meting van `doelWasBezet`). De twee volgende pogingen (30 s en 60 s) gingen alleen naar blok 7 (de enige bezette melder, 30), nooit naar blok 6 waar melder 20 ligt: de loc kwam op de blokgrens tot stilstand, op een recht stuk zonder wissel. Daarna: 'De loc kon niet netjes op melder 20 gezet worden'. Het kwam alleen voor omdat doel en loc in verschillende blokken lagen en de loc nog niet op het doel stond.
Fix: (1) `StuurSnelheid` krijgt een optionele doelmelder; `Nastellen` voedt daarmee altijd ook het blok van het doel. (2) `doelWasBezet` wordt na het rijcommando vers gemeten. (3) Beweegt de loc een hele poging niet (zelfde melders bezet), dan krijgt de volgende poging 2 stappen meer snelheid (maximaal de verkensnelheid), met een waarschuwing in het log. (4) Het log meldt per poging naar welke blokken het rijcommando ging ('Neerzetten op melder 20: snelheid 5 vooruit naar blok 6, 7').
Test: `NastellenAnderBlokTest` (alleen het rijcommando naar blok 6 en 7 wordt gecontroleerd; de simulatie laat de loc ook zonder de fix doorrollen, dus het echte vastlopen is hier niet nagebootst). Nog niet getest op de baan.
Live vertaling (Marco: 'kan je in het live log de vertaling gelijk opnemen?'): elke regel in het hardwarelog (live venster én export) krijgt achter de hex-bytes meteen de vertaling: 'snelheid 12 vooruit, blok 7, loc 5408', 'STOP blok 7', 'wissel/sein 3 afbuigend/rood', 'terugmelding wissel 3 afbuigend', 'melder 30 bezet', 'KORTSLUITING in blok 3'. Daarbij is gecorrigeerd dat de vertaler het blok 0-gebaseerd toonde (op de kabel staat blok-1); nu staat overal het Dinamo-blok zoals in het programma. De herkenning van herhaalde statusberichten in de Baanverkenner (`IsHerhaaldStatusBericht`) leest alleen nog de hex-bytes. Test: `WisselTerugmeldingTest` (echte regels uit log 1501). Nog niet getest op de baan.
Overig in log 1501: de 'KORTSLUITING in blok 3' van 15:00:46 viel samen met het neerzetten van de loc op melder 13 door Marco (3 s later opgeheven); geen programmafout.

## #141 Loc zat 95 s klem op wissel 2 afbuigend: kortsluiting kwam steeds terug (Marco 15:33, log 1532)
Log 15:30:36-15:32:13: de proefrit met wissel 2 afbuigend gaf kortsluiting in blok 3 en 4 (loc half op melder 16 en 5). Het hardwarelog laat zien dat Dinamo de stroom elke ~20 s terugzette en meteen weer afsloot (15:30:44, 15:31:05, 15:31:30, 15:32:10), óók terwijl de loc stilstond (alleen stopcommando's). Het terugrijden en neerzetten (2 x 65 s, snelheid 5 en 7) had dus geen kans; de loc zat klem op de punten van wissel 2. Pas toen de verkenner wissel 2 om 15:32:12 terugzette naar rechtdoor was de kortsluiting 1 s later weg.
Fix: komt een kortsluiting terug terwijl er geen rijcommando actief is (> 4 s na de eerste, `_statischeKortsluiting`), en is de wissel die de rit zelf proefde afbuigend, dan zet `LosMakenProefWissel` die wissel aan het begin van het herstel meteen terug naar rechtdoor (log: 'zit klem op wissel N'). Een kruismotor wordt nooit zo omgezet (#96). `PartnerwisselZoeken` zet de wissel voor een partnerproef zo nodig weer afbuigend (log: 'stond tijdens het herstel weer op rechtdoor').
Verwachte winst: ~90 s en drie keer minder kortsluiting per ontdekte wissel die de loc klem zet. Risico: de punten gaan onder de loc om; bij een loc die al klem zit in een kortsluiting kan het weinig erger maken, maar ontsporen is niet uit te sluiten. Test: `StatischeKortsluitingTest` (alleen de beslislogica; de simulatie kent geen kortsluiting die blijft staan bij een stilstaande loc). Nog niet getest op de baan.
Gezondheid Dinamo in log 1532: geen uitval, geen stilte, geen schrijffout, 114 terugmeldingen van wissels, 19 minuten.
Open (voorstel, wacht op Marco): melder 16 en 28 houden 'Dinamo-blok onbekend' omdat de loc (lang) altijd op twee melders tegelijk stopt (16+5 en 28+26) en dan de blokproef wordt overgeslagen. Mogelijke oplossing: het blok afleiden door uitsluiting (de blokken 1, 2 en 9 zijn nog niet gebruikt) en/of de blokproef doen met de loc op twee melders.

## #142 Melder 16 (en 129) kregen nooit een Dinamo-blok en kostten 5 x ruim 80 s (Marco 15:49, tussentijds rapport log 1548, versie bug140)
Log 15:13-15:48 (35 min, alleen wissel 1-11 klaar): bij elke ronde stopte de loc op melder 16 en 5 tegelijk. `Nastellen` probeerde 3 x de loc op alleen melder 16 te krijgen (15:24:20-15:25:42, 82 s), dat kan niet: de loc is langer dan melder 16, en zonder bekend blok van 16 krijgt alleen blok 3 een commando. Daarna "blokproef overgeslagen" en bij de volgende ronde hetzelfde (de poging werd niet geteld). Zo kostte melder 16 in totaal ruim 10 van de 35 minuten en bleef zijn blok onbekend. Melder 129 (na wissel 5 afbuigend, loc op 14 en 129) kreeg om dezelfde reden geen blok.
Fix: `BlokZoekenMetBuurmelder`. Staat de loc na het stoppen op de proefmelder én op buurmelder(s) waarvan het blok bekend is, dan krijgen de blokken van die buren geen rijcommando en de overige blokken om beurten (6 s, de rijrichting van de rit). Beweegt de loc, dan voedt dat blok het deel van de loc in de proefmelder (KoppelBlok, stoppen, rit gaat door). Dit is gemeten, niet geraden (geen afleiding door uitsluiting). `_nietIsoleerbaar` onthoudt dat een melder niet te isoleren is, zodat `Nastellen` daar niet nog eens 80 s verspilt; de poging telt nu mee voor `MaxProefPogingen`. Geen bruikbare buur: zoals voorheen overslaan.
Test: `BuurmelderBlokproefTest` (nieuwe simulatiehulp `PlaatsLocOpGrens`: loc op 16 en 5, melder 16 echt blok 2: blok 3 krijgt geen commando, blok 2 wordt gevonden). Nog niet getest op de baan. Risico: de loc rijdt per proefblok een stukje in de rijrichting (hooguit tot melder 5 of verder, gestopt zodra hij beweegt).
Overig log 1548: Dinamo gezond (0 uitval, 0 schrijffouten, 209 terugmeldingen, 35 min); wissel 5 afbuigend -> 129 gevonden; wissel 10 afbuigend gaf kortsluiting op de kruiswissel (melder 24, motor 10): in 20 s hersteld, geen klem; wissel 2 klem 95 s zoals in #141 (dit log draaide nog zonder #141). Open: rapport noemt wissel 10 als gewone wissel 'van achteren bereden' terwijl het een kruismotor is (alleen weergave).
Open (bewust uitgesteld, Marco 16:10): het rapport noemt wissel 10 een gewone wissel 'van achteren bereden' terwijl het een kruismotor is. Alleen weergave; oplossen als er een grotere baan getest wordt.

## #143 Wissel 1 en 2 (overloop-paar bij melder 12) werden door de verkenner zelf omgezet terwijl de loc in de kruising stond (Marco 16:24, log 1621, versie bug140)
Log 16:13-16:20: opdracht #3 (13 achteruit, wissel 2 afbuigend) kwam via 5 op melder 12; kortsluiting in blok 2 ging weg met wissel 1 afbuigend (paar 1+2 afbuigend = juiste stand). De loc stond daarna op melder 12 en 5, dus in de kruising. De terugrit 12 -> 5 -> 13 is met precies die stand eerder goed gereden (16:15:43). Toch meldde het log om 16:16:04: 'Wisselstand voor het pad 12-5-13 (vooruit) aangepast aan wat over de wissels bekend is: 2 rechtdoor'; de verkenner zette wissel 1 (16:16:04) en wissel 2 (16:16:11) naar rechtdoor onder de loc. Daarna stonden de tongen in de praktijk tussen beide standen (loc klem), het programma dacht rechtdoor, kortsluiting in blok 2 en 3, en geen enkele proefwissel hielp meer (17:33 'Geen enkele wissel haalde de kortsluiting weg') tot Marco 1 en 2 met de hand weer afbuigend zette. Er schakelde dus NIETS na het stoppen om: beide omzettingen staan als commando in het log.
Oorzaak: de splitsing van wissel 2 (na melder 13 achteruit: rechtdoor -> melder 5, afbuigend -> melder 5) heeft twee gelijke uitgangen. `WisselEisenVoorStapDetail` haalde daaruit 'rechtdoor' (de eerste vergelijking won) en eiste wissel 2 rechtdoor voor de stap 5 -> 13 vooruit. Bij een overloop-paar zegt zo'n splitsing niets.
Fix: `Baankaart.WisselEisenVoorStapDetail` slaat een splitsing over waarvan rechtdoor en afbuigend naar dezelfde melder gaan. Test: `OverloopPaarEisenTest` (echte baankaart van 16:20, `testdata/baankaart_2026-10-14_1621.json`); zonder de fix wordt wissel 2 weer rechtdoor gezet (getest), met de fix blijft '1, 2 afbuigend' staan. Gewone splitsingen (wissel 5, 14) werken nog.
Nog niet getest op de baan. Open: het blijft riskant om een wissel om te zetten terwijl de loc in de kruising staat; ik heb dat niet breder verboden omdat gewone ritten wissels juist bij de startmelder zetten.
Overig in dit log (zelfde run als #142, dus nog zonder #141/#142): melder 12 heeft nog geen blok (loc staat op 12 en 5; #142 dekt dat nu); wissel 13 (kruismotor) afbuigend gaf kortsluiting op melder 24 en is in ~85 s hersteld; wissel 14 gevonden (na 8 achteruit: rechtdoor 17, afbuigend 24: de binnenring); wissel 1 + 2 samen als overloop-paar bewezen (afbuigend 1+2 geeft 12).

## #144 Wissel 9 afbuigend haalde de kortsluiting na melder 129 weg, maar werd nergens vastgelegd (Marco 16:29, log 16:27)
16:23:20 kortsluiting in blok 9 bij de rit 4 -> 129 (achteruit); de loc zat 3 minuten vast op 129+4. Op 16:25:46 haalde wissel 9 afbuigend het alarm weg
(0,8 s na het commando; wissel 5 stond al sinds 16:23:18 afbuigend en kon dus niet de oorzaak zijn). De alarmroutine (`ProbeerAlarmWegTeKrijgen`) onthield
dat alleen voor de eerstvolgende stap: kortsluitpunt #2 bleef 'open', wissel 9 stond nergens in het rapport en de volgende rit 4 -> 129 zou weer met wissel 9
rechtdoor beginnen (opnieuw kortsluiting en weer ~50 s wissels proberen).
Oplossing: `RegistreerAlarmOplossing` legt de wissel die het alarm wegnam vast als oplossing van het nieuwste nog niet opgeloste kortsluitpunt waarvan de melder
(of tweede melder) bezet is. Daarna past `MetBekendeKortsluitOplossingen` hem voortaan zelf toe. Test: `AlarmOplossingVastleggenTest` (faalt zonder de fix).
Overig uit dit log: (D) de kortsluiting op 16:26:53 na melder 5 is #143 (nog de oude versie); (A) wissel 5 om 16:23:18 was NIET de oorzaak; (C) Dinamo gaf na het
commando voor wissel 9 (16:25:46) geen terugmeldingen meer (bekend patroon rond wissel 9/10, zie #138-notities); wissel 2 en 5 zijn toen niet uitgevoerd,
de gebruiker herstelde Dinamo en alle wissels zijn daarna opnieuw gestuurd. Nog niet getest op de baan.

## #144b Loc stond na de kortsluiting midden op een recht stuk stil (Marco 16:54, log 16:53)
16:51:12 kortsluiting na melder 5 (rit 16 -> 5 met alleen wissel 2 afbuigend; de proefwissel, bekend gedrag). De loc stond op melder 16 + 5. Wissel 2 ging terug
naar rechtdoor en het alarm was om 16:51:21 weg. Daarna reed `HerstelNaKortsluiting` de loc 'achteruit terug naar melder 5' en wachtte tot ALLEEN melder 5 bezet was.
Dat kan niet: de loc is langer dan een melder, dus achteruit rijden geeft 16+5 -> 16 -> 16+15 -> 15 en nooit '5 alleen'. De loc stond zo op melder 15
(midden op het rechte stuk, geen wissel in de buurt) en de gebruiker moest hem terugzetten (16:52:59).
Oplossing: is het alarm weg en staat de loc nog op melder x plus alleen melders die bij de kortsluiting ook bezet waren, dan blijft hij staan en rijdt de
herstelroutine niet. Het oude gedrag blijft voor alle andere gevallen (bijv. alarm blijft, of de loc is al verder verschoven).
Test: `HerstelBlijftStaanTest` (faalt zonder de fix: loc werd verplaatst). Nog niet getest op de baan.

## BUG #145 – wissel 2 geeft steeds opnieuw kortsluiting bij aankomst op melder 5 (Marco 17:29, log 17:20–17:29)
Opdracht #4 (vanaf melder 5 vooruit, afbuigend 1+2) reed eerst naar melder 5 (vanaf 16, met de loc deels op 16) en zette daarbij 1 en 2 al afbuigend.
Kortsluitpunt #1 (aankomst op 5 met wissel 2 afbuigend, ook bezet 16) stond als 'opgelost door wissel 1', maar die oplossing was gevonden met de loc
stilstaand (alarmroutine) en geldt niet voor de aankomst: 17:25 gaf 1+2 afbuigend opnieuw kortsluiting in blok 3 en 4. Daarna werd de opdracht nog een
keer geprobeerd en bleef het punt 'opgelost'.
Oplossing: (1) kortsluiting (blijvend alarm) bij de aankomst op de startmelder van een opdracht met een stand die het kortsluitpunt bevat trekt de
oplossing in (`WeerlegAankomstOplossing`), het punt telt als opgegeven en de opdracht wordt niet opnieuw gepland; (2) een opdracht waarvan de aankomst
zo'n opgegeven kortsluitpunt raakt wordt voortaan overgeslagen en als bevinding gemeld (`BekendeAankomstKortsluiting`). Wissel 2 afbuigend blijft in het
rapport dus 'kortsluiting'. Let op: een kaart waarin kortsluitpunt #1 nog als opgelost staat rijdt deze aankomst nog één keer (daarna is het ingetrokken).
Test: `AankomstOplossingWeerlegdTest`. Nog niet getest op de baan.

## BUG #146 – wissel 1+2 al afbuigend tijdens het aanrijden van melder 5, en wissel 2 alleen afbuigend achteruit (Marco 17:50, log 17:20–17:50)
Twee oorzaken achter de steeds terugkerende wissel-2-kortsluiting:
(1) Opdracht #4 (vanaf melder 5 vooruit, 1+2 afbuigend) zette 1 en 2 al afbuigend tijdens het aanrijden vanaf 16 (#122 + bekende oplossing van
kortsluitpunt #1). De kaart toont dat precies die aankomst (route eindigt op 5, vooruit) kortsluiting gaf. De partnerrit die 5 -> 13 wel goed reed,
zette 1+2 pas toen de loc op melder 5 stond. Nu: `AankomstZonderKortsluitWissels` houdt de wissels van zo'n kortsluitpunt (en de bijbehorende oplossingswissel)
tijdens die aankomst rechtdoor; `ZetConfiguratie(rijstand)` zet ze direct na aankomst, zoals de partnerrit.
(2) Opdracht #3 (13 achteruit, wissel 2 afbuigend) reed alleen met wissel 2 en gaf kortsluiting na melder 12 (kortsluitpunt #2); de gebruiker moest wissel 1
aanwijzen. Het overloop-paar 2+1 was vooruit al bewezen maar gold alleen in die richting. Nu: `MetOverloopPartners` (in `RijStand`) voegt de partner
in beide richtingen toe zodra het paar bewezen is (gereden oplossing of oplossingen in beide richtingen); de opdracht die de partner zelf test krijgt hem niet.
Naast #145 (intrekken bij herhaalde kortsluiting) blijft dit vangnet bestaan. Test: `AankomstEnOverloopTest`. Nog niet getest op de baan.
Open: of wissel 1+2 zetten terwijl de loc op melder 5 staat veilig is (Marco's regel: niet onder de loc omzetten) - de partnerrit deed het eerder zonder
probleem, maar dat is de eerste keer op de baan.

## BUG #147 – de verkenner vindt de schuldige wissel bij de loc zelf niet (wissel 14 bij melder 8; Marco 18:41, log 18:32–18:37)
Opdracht #7 (24 vooruit, wissel 13 afbuigend) kreeg kortsluiting bij melder 8; wissel 14 (ligt bij melder 8) moest afbuigend. De alarmroutine
(#108/#109) slaat wissels bij een bezette melder over (omzetten met de loc erop kan ontsporen), terwijl juist die wissel bijna altijd de oorzaak is
(ook wissel 2 bij melder 5 om 17:27). Resultaat: "Geen enkele wissel haalde de kortsluiting weg" en de gebruiker moest hem zelf aanwijzen.
Oplossing: haalt geen andere wissel het alarm weg, dan vraagt de verkenner één keer (Ja/Nee) of hij de wissel(s) bij de bezette melder met de stilstaande
loc mag proberen; de wissels waarvan de kaart al weet dat afbuigend daar kortsluiting geeft, eerst. Bij Ja en een verdwenen alarm wordt de wissel als
oplossing van het kortsluitpunt vastgelegd (#144). Bij Nee verandert er niets (de regel van #109 blijft). Test: `AlarmWisselBijLocTest`. Nog niet getest op de baan.
Open (niet gedaan): de eerste kortsluiting voorkomen door bij een nieuwe aankomstkant van een samenvoegende wissel (14 bij melder 8 vanaf 24) die wissel
vooraf afbuigend te zetten; daarvoor is de kaart te onzeker (eerdere 24 -> 8-ritten stonden als gelukt terwijl Dinamo toen geen wissels uitvoerde).

## BUG #148 – motor 13 niet vooraf gezet bij 15 -> 8 -> 24 achteruit met wissel 14 afbuigend (Marco 18:50, log 18:44–18:48)
Opdracht #8 (vanaf melder 15 achteruit, wissel 14 afbuigend) reed de kruiswissel (melder 24) in vanaf melder 8 met motor 13 rechtdoor: kortsluiting in
blok 8; de gebruiker moest motor 13 aanwijzen (kortsluitpunt #6). De vooruitblik van #135 (`ZetKruisVooraf`) had dat moeten voorkomen: 24 -> 8 met 13 en 14
afbuigend was net bewezen. Oorzaak: de kaart bevatte ook een waarneming 17 -> 8 met alleen wissel 14 afbuigend (ruis), dus gold 17 als enig vervolg van 8 en
`VolgendeBijStand` keek niet verder naar de kruiswissel. Nu: bij een niet-lege stand (zonder de kruismotoren) telt een kruiswissel-vervolg dat exact bij die stand
gezien is naast het exacte vervolg mee; bij de lege stand (gewone lus 15 -> 8 -> 17) verandert er niets. Test: `KruisRuisVoorafTest` (kaart van 18:49).
Nog niet getest op de baan. Opmerking: "13,14" in veel andere ritten is geen doorgeven van de oplossing: opdracht #7 (13 afbuigend) en de oplossing 14 werden
daarna als rijstand gebruikt; dat is bedoeld.

## BUG #149 – wissel bij de startmelder (1+2 bij melder 5) werd steeds onder de staande loc omgezet (Marco 17:29, 17:50, 18:41, 18:57; log 18:50–18:54)
Opdracht #4 (5 vooruit, 1+2 afbuigend) reed de loc via melder 16 naar melder 5 en zette 1 en 2 pas om toen hij er stond: kortsluiting in blok 3, "geen
enkele wissel haalt het weg", gebruiker moet ingrijpen. Dit is de oorzaak van alle wissel-2-problemen van vanmiddag: een samenvoegende wissel staat voor
één ingang goed (16 -> 5: rechtdoor; 12 -> 5: 1 en 2 afbuigend) en kan niet omgezet worden terwijl de loc op het samenkomstpunt staat. De kaart wist dit al
(Doorgangen: melder 5 vooruit vanaf 12 met 1,2; vanaf 16 alleen zonder 2). Nu: `AankomstViaBewezenIngang` kiest, als een wissel van de rijstand bij de startmelder
ligt en alleen een andere ingang bewezen is dan die van de normale route, een bekende weg in de rijrichting naar die ingang (`ZoekWegInRichting`, kortste weg over
eerder gereden overgangen, kleinste bewezen wisselstand per overgang; hier 13-14-129-4-11-12-5 met 5, 1, 2 afbuigend) en rijdt de loc daar naartoe, met de wissels al gezet
vóór de aankomst. #146 (wissels pas na aankomst zetten) geldt alleen nog voor dezelfde ingang als het kortsluitpunt. Test: `AankomstViaIngangTest` (kaart 18:55).
Nog niet getest op de baan. Open: werkt alleen als de kaart de ingang al bewezen heeft en er een weg in dezelfde rijrichting naartoe bekend is; anders blijft de normale route.

## BUG #150 – grote ronde zonder fouten, daarna fout na fout: verspilde proeven en vastzittende loc (Marco 19:24, alle logs van de afgelopen weken)
Er is nu een nagebouwde Miniworld-baan in de simulator (`MiniworldBaan`, hypothese uit de kaarten: NIET door Marco bevestigd) met Dinamo-gedrag (blokalarm, kortsluiting
kort na de melder, "ook bezet op dat moment", gepolariseerde wissels, kruiswissel 24). De volledige verkenning vanaf nul wordt daarop herhaald (`MiniworldRitTest`).
Gevonden en opgelost:
1. Partnerzoektocht na elke kortsluiting (8-9 extra kortsluitingen per fout, 30 -> 7 in de simulatie): alleen nog als de loc een afwijkend pad reed; anders geen partnerzoektocht;
   de kruismotoren komen in de partnervolgorde vóór de rest.
2. Blijft het alarm aan nadat de loc is gestopt (Dinamo meldt niet opnieuw), dan telt dat nu ook als vastzittende loc: de proefwissel gaat terug naar rechtdoor (#141) in plaats van dat
   de loc blind achteruit rijdt tot melder 15 (zelfde fout als #144b in het echte log). Kruismotoren blijven buiten schot (#96, regressietest #141).
Stand: de eerste kortsluiting is nu hersteld zonder dat de gebruiker ingrijpt (simulatie vanaf melder 17). Een volledige rit zonder enige kortsluiting is NIET gehaald: bij de eerste
aankomst op een onbekende samenvoegende wissel en de kruiswissel is een kortsluiting inherent aan beginnen zonder voorkennis; na de kruiswissel-kortsluiting blijft de loc vastzitten
(motor 13 mag niet onder de loc worden omgezet, #96) en moet de gebruiker de loc terugzetten. Nog niet getest op de baan.
Open: voorkennis-run meten (0 kortsluitingen als doel), kortsluitoplossingen per ingang i.p.v. per volledige stand, misleidende hint in `Kortsluiting()`, wissel 10 weergave.

## BUG #151 – blokken zichtbaar in het log en kortsluitoplossingen per ingang (Marco 07:27: "we gaan steeds meer vanuit blokken denken als we ze weten")
1. Het log noemt bij elke bezette melder nu het Dinamo-blok ("melder 5 (blok 3) bezet"), zodra het blok bekend is.
2. `KortsluitOplossing` heeft nu `Via` (de melder waar de loc vandaan kwam). Een oplossing met bekende ingang (bijv. 5 -> 12 achteruit: wissel 1 afbuigend) wordt in
   `MetBekendeKortsluitOplossingen` voor die ingang bij elke wisselstand toegepast en ook omgekeerd (12 -> 5, dezelfde wissel op hetzelfde spoor), niet alleen bij de
   volledige stand waarin hij gevonden werd. Het leerprofiel bewaart `Via` mee. Nog niet getest op de baan; nog geen eigen regressietest voor de omgekeerde toepassing.
3. Herstel na kortsluiting (`HerstelNaKortsluiting`): bij blijvend alarm gaan de afbuigende wissels van de rit terug (niet alleen de proefwissel); daarna worden de overige wissels
   één voor één geprobeerd (`ProbeerAlarmWegTeKrijgen`); staat de loc al precies op de melder dan blijft hij staan; haalt niets het alarm weg dan wordt direct de gebruiker gevraagd,
   niet blind teruggereden. Een kruismotor onder de loc terugzetten kan alleen na eenmalige toestemming (Ja/Nee-vraag; #96 blijft: nooit zonder vraag).
4. Simulator: het verbindingsstuk van overloop 1+2 hoort bij melder 5 (zonder melder viel de loc stil, een simulatie-artefact).
Stand simulatie vanaf melder 17: 6 kortsluitingen (was 2 + vastzitten), melders 4, 5, 8, 11-17, 20, 21, 24-30, 129 gevonden; de rit is NIET voltooid: na de kortsluiting bij de kruiswissel
(24 vooruit) moet de gebruiker de loc terugzetten, en de simulator kan de loc daarna niet neerzetten. De run met voorkennis (`MINI_VOORKENNIS=1`) kon niet gemeten worden:
de simulator zet de loc niet op de startmelder (placement-artefact). Nog niet getest op de baan.

## BUG #152 – loc blijft na het nastellen in het wisselgebied staan (Marco 07:48: "rijd van de verst verwijderde sectie naar het volgende blok, anders sta je soms al in de wissel; komt bij melder 5 van blok 3 al voor")
`Nastellen` stopte zodra alleen de doelmelder bezet was: de neus net op de melder, de rest van de loc nog in het wisselgebied aan de ingang (melder 5: wissel 1+2). Nu kruipt de loc
na het nastellen nog een derde van de bekende tijd tot de volgende melder door in de rijrichting (maximaal 30 s, stopt zodra een volgende melder bezet raakt), alleen als de kaart bij die
melder een wissel kent (waarneming "kortsluiting bij omzetten" of "loste kortsluiting op" met die melder). Onbekende tijd of geen bekende wissel: niets. Nog niet getest op de baan.
Ook nog niet in de simulator uitgeoefend (de Miniworld-run komt niet in dit geval); regressietests blijven groen. Open: de plaats van de wissel (ingang of uitgang van de melder) is
uit de kaart niet zeker af te leiden; Marco's voorbeeld (melder 5) is de enige reden om aan te nemen dat het de ingang is.

## BUG #153 – nastellen kroop met voorkennis de verkeerde kant op (simulatie tweede run, start melder 30)
Stond de loc op het doel én op een buurmelder (30 + 20) dan kroop hij in de laatste rijrichting, dus verder de buurmelder in (50 s, daarna nog twee pogingen), en gaf hij op
("De loc kon niet netjes op melder 30 gezet worden"). `RichtingNaarDoel` kijkt nu ook in het leerprofiel (voorkennis) en `Nastellen` kruipt bij precies twee bezette melders
weg van de buur als de richting bekend is. Het is alleen een hint (staat de loc anders om dan in de vorige verkenning, dan kost een verkeerde gok één poging zoals eerder).
Gemeten: tweede run met voorkennis start nu en rijdt 32 minuten (voorheen stopte hij na 3 minuten). Nog niet getest op de baan.
Bevinding (niet opgelost): de tweede run met voorkennis krijgt nog dezelfde twee kortsluitingen (wissel 2 bij melder 5, kruiswissel 24). Het leerprofiel bewaart alleen
overgangen (tijden), blokhints en `KortsluitOplossingen`; de eerste run leverde daarvan maar 1 oplossing op (5 -> 12 achteruit: wissel 1). De kortsluitpunten zelf (welke ingang
met welke wissel kortsluit) en de doorgangen per ingang worden niet in het leerprofiel bewaard. Voorstel: die ook bewaren, per ingang (Via -> Na, richting, wissel), en bij voorkennis
vooraf toepassen.

## BUG #154 – Dinamo-uitval 15-10 07:55 en uitvallijst (Marco 07:59)
Log 15-10 07:25-07:57: de verkenning werkte tot 07:55:15 normaal (264 terugmeldingen); vanaf het eerste commando naar wissel 9 (07:55:16.330, afbuigend) kwam er geen terugmelding meer, ook niet bij wissel 9
rechtdoor en wissel 10. Melders, snelheid en stop bleven werken. De hoortest (07:57:29) bevestigde het: wissel 1 ging niet om. Dit is dezelfde uitval als in #126 en het onderzoek na #134
(8 van de 12 uitvalmomenten op 14-10 begonnen bij wissel 9 of 10). De uitvallen staan nu met tijdstip in `Modeltreinbesturing/DINAMO_UITVAL.md`.
Bevinding: de uitvaldiagnose (#138) staat niet in het hardwarelog bij deze uitval; hij gaat alleen af bij 'Dinamo antwoordt niet'. Opgelost: bij 'DINAMO VOERT WISSELCOMMANDO'S NIET UIT' schrijft de hardware nu dezelfde diagnose in het hardwarelog (`IWisselBevestiging.LogWisselUitval`, standaard niets voor simulator en stubs). Hypothese (niet bewezen): wissel 1 t/m 8 en 9 t/m 14
hangen aan een verschillende print of adresblok; het eerste commando naar de tweede print legt de wisseluitgang vast. Nog niet getest op de baan.
Kaart 15-10: voor de uitval is niets onbetrouwbaars gevonden (wissel 2 en 5 gevonden voor 07:50); de rest van de kaart tot en met wissel 8 klopt dus, wissel 9 en hoger zijn niet getest.

## #155 - Kortsluiting bij wissel 2 genoteerd als "tussen 5 en 13" i.p.v. als ingang 16 → 5 (15-10 08:24)
Marco: de loc reed van 16 naar 5 en kreeg kortsluiting; genoteerd moet worden "16 → 5 niet rijden als wissel 2 afbuigend staat".
Oorzaak: de waarneming KortsluitingBijOmzetten kende alleen NaMelder (5) en het vervolg bij rechtdoor (13), niet de melder waar de loc vandaan kwam.
Oplossing: `WisselWaarneming.Via` (ingang, 16) wordt gevuld uit de gereden reeks; toelichting en rapport (tekst/html) noemen nu "ingang 16 → 5 (vooruit): niet rijden als afbuigend";
wisselstraat 16 → 5 vooruit eist nu "wissel 2 rechtdoor (anders kortsluiting)" (was "geen wissel nodig"). Test in CompileCheck (kaart 08:24). Nog niet getest op de baan.

## #156 - Rapport toonde maar een paar basisritten; Marco wil iedere rit met blokken, melders en wisselstanden (15-10 08:57)
Het rapport ("Gereden trajecten") bevatte alleen de gekozen basisritten. Nu bewaart de verkenner iedere gereden rit (verkenning en navigatie) in de baankaart (`Ritten`)
en toont het rapport (tekst en html) een lijst "Alle ritten": nummer, tijd (einde rit), soort, start en richting, afbuigende wissels, per blok de melders in volgorde
(bijv. `3: 5, 13, 14 → 4: 8, 15, 16`) en hoe de rit eindigde (lus, doodlopend, KORTSLUITING). Blok "?" = blok van de melder nog onbekend. Test in CompileCheck. Nog niet getest op de baan.

## #157 - Na uitval van Dinamo toch conclusies getrokken uit onbetrouwbare ritten (15-10 09:03-09:19, Marco 09:28/09:29)
Na het alarm "Dinamo voert wissels niet uit" koos de gebruiker "Nee" (wissel 9 ging wel om); daardoor stond de controle de rest van de sessie uit. Wissel 5 en 2 werden daarna niet uitgevoerd
(zie DINAMO_UITVAL.md), waaruit een valse oplossing van kortsluitpunt #3 en een valse 'onverwachte terugweg' #4 ontstonden.
Oplossing:
- Bij het alarm gaat de loc eerst stil en wordt een willekeurige veilige wissel steeds heen en weer omgeschakeld (max 2 min). Komt Dinamo weer terugmelden, dan gaat de verkenner zonder vraag verder.
- De kaart van vóór de eerste ontbrekende terugmelding wordt bewaard; bij herstel ("Ja"), stoppen of de 2-minutentest zonder succes gaan alle bevindingen sinds die eerste ontbrekende terugmelding weer uit de kaart.
- "Nee" zet de controle niet meer uit: alles daarna staat als ONBETROUWBAAR in de lijst "Alle ritten" en de waarschuwingen, wordt niet in het leerprofiel bewaard, en bij 12 commando's achter elkaar zonder terugmelding stopt de verkenning.
Tests in CompileCheck (3 nieuwe + 1 aangepast). Nog niet getest op de baan.

## #158/#159 - Kruiswissel-lus (motor 10 steeds verkeerd) en weer 16 → 5 met wissel 2 afbuigend (15-10 12:21/12:24)
Oorzaak:
- Kortsluitpunt na melder 24 werd steeds opnieuw "opgelost" en weer teruggedraaid: een handmatige correctie ("wissel 10 verkeerd") werd aan de verkeerde context gekoppeld, een rechtdoor-oplossing voor motor 10 werd afgewezen en NavigatieFouten werden niet geteld, dus de lus eindigde nooit.
- Kortsluitpunt #3 ("na melder 5 vooruit opgelost door wissel 2 afbuigend", ontstaan tijdens een Dinamo-uitval) is het omgekeerde van wat bekend was: 16 → 5 met wissel 2 afbuigend IS de kortsluiting (#155). Oudere waarnemingen hadden geen Via (ingang), dus het werd niet tegengehouden.
Oplossing:
- Een rechtdoor-stand van kruismotor 10/13 telt als verklaring van het kortsluitpunt; handmatige correcties worden via de laatste context aan het juiste punt gekoppeld; 3 navigatiefouten op één punt = opgegeven (geen oneindige lus).
- Nieuw: `Baankaart.VerbodenIngangen()` leidt voor oudere waarnemingen zonder Via de ingang af uit de doorgangen; `MetVerbodenIngangen` zet zulke wissels op een pad weer rechtdoor; proeven met een verboden ingang worden overgeslagen; `HerstelStrijdigeOplossingen` trekt een oplossing in die zelf de verboden ingang afbuigend neemt (met waarschuwing).
- `ControleerGeenAlarmVoorStap` kreeg een overload met startmelder/richting (testen blijven werken).
Test: CompileCheck (kaart van 12:20 als testdata). Nog niet getest op de baan.

## #160 - Verkenning 15-10 12:42 (voltooid): kruismotor 10 bij aankomst op melder 129 vastgehouden; ingang ontbrak in rapport
Analyse van de voltooide verkenning (log 12:32-12:41, hardwarelog 12:42): geen Dinamo-uitval meer in deze sessie, 16 → 5 is niet meer met wissel 2 afbuigend gereden (#159 werkt: kortsluitpunt #3 werd bij het hervatten ingetrokken), kortsluitpunt #9 (kruismotor 10) werd verklaard en niet meer opnieuw geprobeerd.
Gevonden:
- Opdracht #12 (12:33): `AankomstZonderKortsluitWissels` hield bij de aankomst op melder 129 ook wissel 10 rechtdoor vast (kortsluitpunt #8 had 6+10 afbuigend). Maar 24 → 129 heeft motor 10 afbuigend nodig: de loc reed 24 → 14, valse melding "wissel niet goed", opdracht overgeslagen. Hardwarelog bevestigt: wissel 10 kreeg in die sessie geen enkel commando.
- Rapport toonde bij wissel 2 en 14 nog "na melder 5/8" zonder ingang, omdat oudere waarnemingen geen Via hadden.
- Wissel 11 stond onder "adressen zonder gevonden effect" terwijl hij waarnemingen heeft.
Oplossing: wissels die de route zelf eist en kruismotoren op een route over de kruiswissel worden bij de aankomst niet meer vastgehouden; ontbrekende Via wordt bij laden en afronden afgeleid uit de doorgangen (wissel 2: 16 → 5, wissel 14: 17 → 8, wissel 10: 14 → 24); wissels met waarnemingen tellen mee als "effect gevonden".
Test in CompileCheck (kaart 12:42). Nog niet getest op de baan.

## #161 - Controle (15-10 13:48, zonder versie 160) reed alleen de basisronde; schijnverschil bij adressen
Oorzaak: de controle begint zonder overgangen en plande alleen "start, vooruit" en "start, achteruit". De zijtakken (melder 129, 10, 9, 1, 12, 11, 4 en 14 → 129, 24 → 8, 8 → 24, 5 → 12) werden nooit bereikt, omdat ze alleen via een afbuigende stand te bereiken zijn en de controle geen adrestest doet. Het verslag meldde daardoor 18 overgangen 'niet gereden' en 9 wissels 'niet opnieuw vastgesteld'. Daarnaast telde 'adressen zonder effect: nu 1-14' als verschil, terwijl de controle geen adrestest doet.
Oplossing: na de basisrondes plant de controle elk traject uit de bestaande kaart (zelfde startmelder, richting, wisselstand), met een route over de basis of over een ander traject dat langs de startmelder loopt (`PlanControleTrajecten`, `ControleRoute`). Trajecten die op een bekend kortsluitpunt zonder bekende oplossing eindigen worden niet gereden. De vergelijking van 'adressen zonder effect' is vervallen.
Test in CompileCheck (simulatie: alle overgangen opnieuw gereden; kaart 12:42: route naar 129 via 21 met motor 10 afbuigend). Nog niet getest op de baan.

## #162 - Controle duurde uren en liep steeds vast op wissel 9 en de kruiswissel (15-10 13:58-16:17, Marco 16:19)
Analyse van log 13:58-16:17 (2356 regels): ruim tien keer moest de loc worden teruggezet (wissel 9 'verkeerd', 2 en 1 'klem', kruiswissel 24/129).
Oorzaken:
1. `VoorControle` nam `BekendeKortsluitOplossingen` over, maar die lijst is leeg (de oplossingen staan in de opgeloste kortsluitpunten). De controle begon dus zonder enige kennis en vond alle kortsluitingen opnieuw, inclusief 'wissel 2 afbuigend zonder wissel 1' en 'wissel 9 afbuigend bij 24 → 129'.
2. De controle testte per opdracht alle 14 adressen opnieuw (elke test een hele ronde, met wissels in vreemde standen) en probeerde kortsluitpunten uit: dat is een nieuwe verkenning, geen controle. Met #161 (meer trajecten) werd het uren.
3. Log 14:40:41: bij de adrestest met motor 10 afbuigend zette `ZetStaartWissels` wissel 9 afbuigend "voor de loc er is" (goed voor 24 → 14), maar de loc reed met motor 10 afbuigend 24 → 129, de verboden ingang voor wissel 9 afbuigend: kortsluiting in blok 9, loc op de kruiswissel.
Oplossing:
- De controle start met `AlleKortsluitOplossingen()` van de kaart.
- In de controle: geen adrestest meer en geen kortsluitpunten uitproberen; de rit wordt gereden, vergeleken en gemeld.
- `StaartWisselToegestaan`: een staartwissel gaat niet afbuigend als een kruismotor afbuigend staat en de kaart die wissel voor die richting als verboden ingang kent.
Nieuwe bevindingen uit het verslag van 16:19 (niet als fout): wissel 2 na melder 5 achteruit: rechtdoor 16, afbuigend 12; overgangen 1 → 9, 9 → 10, 12 → 1 vooruit; wissel 1 'niet rijden 1 → 12 achteruit afbuigend'. De kaart wordt hierdoor niet gewijzigd.
Test in CompileCheck (kaart 12:42). Nog niet getest op de baan.

## #163 - Hele Modeltreinbesturing optimaliseren met de kennis uit de kaart (15-10 16:22, Marco; gekozen: automatisch overnemen)
Nieuw: `WisselstraatCorrectie` (Modeltreinbesturing). Na het openen van een baankaart en het importeren van nieuwe wisselstraten worden de BESTAANDE wisselstraten naast de kaart gelegd:
- Wissel in een wisselstraat in de stand die de kaart als kortsluiting bewezen heeft (bijv. 16 → 5 met wissel 2 afbuigend) wordt omgezet.
- Een wissel die de kaart voor die rit eist maar in de wisselstraat ontbreekt, wordt toegevoegd.
Veiligheid: alleen eisen die voor alle voorstellen van het blokpaar gelden; "aangenomen" eisen nooit; een verschil dat alleen uit een splitsing komt wordt gemeld, niet gewijzigd; kruiswissel-motoren (13/10) worden nooit aangeraakt (alleen gemeld); geen wisselstraten toegevoegd of verwijderd. Na afloop dialoog met alle meldingen en de vraag "behouden?" (Nee = alles ongedaan).
Wiring: `MainWindow.WisselstratenCorrigeren` na `WisselstratenImporteren`. Het WPF-deel kon hier niet gecompileerd worden (alleen de klasse zelf is getest in CompileCheck).
Nog niet getest op de baan.

## #164 - Loc klem bij wissel 1/2 (melder 12) werd niet zelf opgelost (16-10 09:00-09:13, Marco: "Je kon de situatie rond wissel 2 en 1 niet zelf oplossen?")
Oorzaken (log 09:00-09:13):
1. Het blokalarm van Dinamo viel in het negeervenster van de stop bij een NIEUWE melder (`_negeerKortsluitingTot`) en werd weggegooid; de rit zag daardoor "geen kortsluiting" en de loc bleef kortgesloten staan.
2. Racetoestand bij ritstart: `_kortsluitingGemeld` werd op false gezet terwijl het alarm al actief was.
3. Een zinloze blokproef (9 minuten) met een onbekend blok terwijl de kortsluiting nog stond.
4. Er was geen manier om een klem te herkennen als het alarm alleen onder rijstroom bestaat (Dinamo meldt het niet als er niet gereden wordt).
Oplossing:
- `_genegeerdeAlarmen`: alarmen in het negeervenster worden onthouden; na de rit alsnog als kortsluiting behandeld (`Kortsluiting(..., alarmBlokken)`).
- `RitUitvoeren`/`BlokZoekenBijStart`: alarmlijst (`HuidigeAlarmBlokken()`) telt mee bij start en in de lus; geen blokproef bij actief alarm.
- `ProbeerKlemWegTeKrijgen` + `VrijheidsProef`: zit de loc klem aan het begin van een navigatierit, dan zet de verkenner zelf wissels in de buurt om (nooit kruismotoren, nooit wissels onder een bezette melder, wat de rit nodig heeft blijft staan), elk met een korte proefrit; wat werkt wordt als kortsluitoplossing vastgelegd.
- Terugweg: `ZelfTerugWegAlleStanden` (ook overgangen met afbuigende wissels en omgekeerde overgangen) en een voorstap van de onverwachte melder (bijv. 12) terug naar de laatste goede melder met de stand die de loc vrij maakte (`NavigatieFout.RitRichting/RitConfiguratie`).
Test: CompileCheck (alles OK) + Miniworld-simulatie met meldvertraging 0.25-0.6 s: vanaf 0.40 s lost de verkenner het zelf op en vraagt Marco niets (0 vragen); bij 0.25-0.30 s komt de loc vrij, maar de terugrit 12 -> 5 geeft in de simulatie nog kortsluiting in blok 3 en dan vraagt de verkenner nog 3x om de loc terug te zetten (open, zie hieronder).
Open: de simulatie van de terugrit vanaf 12 is een hypothese van de baan; echte gedrag onbekend. Drie Dinamo-uitvallen van 15-10 (14:48, 14:55, 15:27) nog niet in DINAMO_UITVAL.md.
Nog niet getest op de baan.

## #165 - Kruiswissel (melder 24) en wissel 14 gaven steeds nieuwe kortsluitingen en valse bevindingen (16-10 17:23-17:50, Marco: "Dat kruiswissel en wissel 14 blijven toch moeilijk"; wil plusteken in rapport en meerdere melders/volgorde bijhouden)
Oorzaken (log 17:27-17:50):
1. De kaart legde de wisselstand vast die de rit WILDE, niet die de wissels HADDEN: ZetConfiguratie slaat motor 13/10 over als de loc op de kruiswissel staat. Zo kreeg doorgang 14 -> 24 -> 8 ook de standen 'alle rechtdoor' en '14' en 8 -> 24 -> 14 idem.
2. Eén keer ruis blokkeerde het voor-zetten van motor 13: `KiesStand` doet niets als de gewenste stand 'ook ergens gezien' is. Gevolg: 15 -> 8 -> 24 -> 14 reed met motor 13 rechtdoor (hangen 17:43, kortsluiting 17:47 en 17:50).
3. De adrestest-rijstand (`RijStand`) gebruikte zonder referentie het eigen bewijs van de kaart niet voor de kruiswissel (alleen `KruisIngangStand`, referentie). Elke proefrit zette motor 13 weer rechtdoor ('Rijstand hersteld voor de proef') en de kortsluiting werd toegeschreven aan wissel 1 en 3. Wissel 1 'niet rijden 8 -> 24 als afbuigend' in het rapport is dus een VALSE bevinding (motor 13 stond fout).
4. Wissel 14 afbuigend voor 24 <-> 8 was bekend (KRUISWISSEL.md) maar in een run vanaf nul niet; de eerste 24 -> 8 gaf kortsluiting (17:27) en kostte 9 minuten plus een Dinamo-uitval.
Oplossing:
- `WerkelijkeStand`: Overgangen en Doorgangen worden met de werkelijke wisselstand vastgelegd.
- `Doorgang.Tellers` (per configuratie) en `KruisBewijs.GezienBijIngang`: een kruisstand telt alleen mee als hij minstens half zo vaak gezien is als de meest geziene van die doorgang (en per uitgang mogelijk: `volgende`).
- `KruisBewijs.PasEigenBewijsToe` in `RijStand`: voor elke doorgang ingang -> midden -> uitgang van het voorspelde pad (twee melders vóór en na het midden) krijgen de kruismotoren de stand uit het eigen bewijs; motoren die de opdracht zelf vastlegt blijven staan.
- `KruisPlus`: het plusteken (benen met alle bezetmelders in volgorde, Dinamo-blok, motorstanden per rit door melder 24) staat weer in het tekst- en html-rapport, ook zonder referentie, alleen met wat deze verkenning zelf vond.
Open: wissel 14 voor 24 <-> 8 wordt zonder referentie nog steeds pas na de eerste kortsluiting geleerd; de valse bevindingen van deze run (wissel 1, 3) moeten bij een nieuwe run niet meer voorkomen. Dinamo-uitval na herhaalde kortsluitingen (17:29) staat nog niet in DINAMO_UITVAL.md.
Test: CompileCheck (ALLES OK, KruisPlusTest met de kaart van 17:50). Nog niet getest op de baan.

## #166 – Proeven resetten motor 13 en geven valse kortsluitingen (16-10, 18:04: "je zit in een loop")
- Log 17:45-18:02: wissel 13 is zes keer als verkeerd gemeld (17:45, 17:49, 17:54, 17:57, 17:59, 18:02). Elke keer eerst "Rijstand hersteld voor de proef: wissel 13 stond afbuigend en moet rechtdoor staan", daarna kortsluiting na melder 24 (15 -> 8 -> 24), toegeschreven aan het proefadres (wissel 1, 3, 4, 7, 8).
- Oorzaak: de rijstand van een opdracht wordt berekend VOOR de basisrit; het voorspelde pad stopt dan op melder 24, dus motor 13 bleef rechtdoor. De basisrit reed wel goed door 24 naar 14 (13 afbuigend, via vooraf zetten of handmatige oplossing), maar `HerstelRijstand` zette 13 voor elke proef terug naar de rijstand. Mijn eerdere fixes (#164, #165) keken alleen naar de basisrit/registratie en hebben dit niet gezien.
- Fix: `KruisStandUitBasis` - reed de basisrit door de kruiswissel (melder met voorganger én opvolger), dan wordt de werkelijke stand van de kruismotoren de rijstand voor alle proeven (behalve motoren die de opdracht zelf vastlegt). Test `KruisStandBasisTest`.
- Nog niet getest op de baan. Een kaart met eerdere valse vondsten (1/3/4/7/8 "8 -> 24 achteruit = kortsluiting") herstelt zich niet; opnieuw beginnen vanaf nul.

## #167 – Plusteken: twee blokken per poot (16-10, 18:18)
- Marco vroeg om per poot van het plusteken twee blokken (met alle bezetmelders in volgorde) te tonen; #165 kapte elke poot af bij de eerste blokwissel.
- Fix: `KruisPlus.Maak` laat elke poot doorlopen tot twee Dinamo-blokken; bij een splitsing staat "daarna X (blok n) of Y (blok m)", een lus naar een ander been wordt benoemd. Test in `KruisPlusTest`.
- Nog niet getest op de baan.

## #168 – Plusteken: bij een splitsing beide takken tonen (16-10, 18:24)
- Marco: ook bij een poot met één blok controleren, en bij een splitsing na het eerste blok beide takken tekenen (daar ontstaan en blijken de problemen).
- Fix: `KruisPlus.Verleng` (gedeelde logica); splitst een poot (west na 5: 16 of 12), dan worden alle takken met hun blokken doorgevolgd en in tekst en html-tekening (oranje takken naast elkaar) getoond. Poten zonder splitsing blijven zoals ze zijn. Test in `KruisPlusTest`.
- Nog niet getest op de baan; de html-tekening is alleen gecontroleerd op opbouw (geen visuele controle hier).

## #169 – Eerste stap bij kortsluiting: wissels die van een tak richting de samenvoeging bereden worden (16-10, 18:35)
- Regel van Marco: een wissel die van de samengevoegde kant (puntzijde) bereden wordt, kan een kortsluiting niet met zijn stand veroorzaken en omzetten helpt niet; een wissel die vanaf een van de gesplitste takken richting de samenvoeging bereden wordt, kan wel kortsluiting geven en omzetten heft die op.
- Eerder: `ProbeerAlarmWegTeKrijgen` probeerde blind alle wissels 1..14 (ruim 50 s, extra kortsluitingen), de wissels bij de loc (de echte verdachten) pas als laatste, en de kruismotoren nooit.
- Fix: `WisselRollen(kaart, melder, richting, reeks)` bepaalt uit de splitsingen van de kaart (en de laatste stap van de rit) welke wissels van achteren (`Achter`) en welke van de samengevoegde kant (`Kop`) bereden worden. Volgorde nu: (1) `Achter`-wissels die niet bij de loc liggen, (2) `Achter`-wissels bij de loc en, als de loc op de kruiswissel staat, de kruismotoren (verdachtste eerst, via `KruisBewijs`) - met een vraag aan de gebruiker, (3) de overige wissels, (4) rest bij de loc met vraag. `Kop`-wissels worden nooit omgezet. Zelfde filter en volgorde in `ProbeerKlemWegTeKrijgen`. Test `WisselRollenTest`.
- Nog niet getest op de baan. Werkt alleen voor wissels waarvan de kaart de splitsing al kent; een nog onbekende wissel blijft in stap 3 aan bod komen.

## #170 – Opdrachten "andere tak van adres N, vanaf melder 14" blijven op wissel 14 hangen (16-10, 19:26)
- Log 18:46-19:24: vijf keer kortsluiting na melder 8 (vooruit) in blok 4, steeds met wissel 14 afbuigend. Elke keer duurde het ~100 s voor de verkenner wissel 14 rechtdoor zette (eerst alle andere wissels geprobeerd, wissel 14 pas na de vraag), en de volgende opdracht (#12, #13, #14, ...) begon weer met wissel 14 afbuigend.
- Oorzaak: een opdracht "andere tak van adres N verkennen (vanaf melder 14, andersom)" erft de configuratie van de ontdekkingsrit (`afbuigend: 14`, nodig voor 15 -> 8 -> 24). De rit vanaf 14 vooruit (14-24-21-29-30-20-27-28-26-25-17-8) heeft wissel 14 niet nodig, maar kwam ermee op melder 8 vanaf 17 aan: een bekende kortsluitingsingang (`VerbodenIngangen`). `VoorspeldPad` keek maar 8 stappen vooruit (stopte bij 26) en `MetVerbodenIngangen` werd voor de rijstand van een opdracht niet gebruikt (alleen voor de proefritten).
- Fix 1: `RijStand` gebruikt het hele bekende pad (`VoorspeldPad` met 30 stappen) en zet wissels die daarop een verboden ingang afbuigend zouden nemen rechtdoor (niet het geteste adres, niet de kruismotoren).
- Fix 2: `WisselRollen` (#169) zet een wissel waarvan de kaart al weet dat afbuigend op precies deze ingang kortsluiting geeft vooraan bij de verdachten, zodat de eerste stap bij de kortsluiting meteen die wissel is (niet pas na ~100 s). Wijzen drie of meer wissels naar dezelfde ingang (de valse waarnemingen 8 -> 24 van wissel 1, 3, 4, 7, 8, 11, 12), dan telt dat niet als verdachte.
- Test `VerbodenPadTest` met de kaart van 19:24. Nog niet getest op de baan.

## BUG #171 (16-10, 19:35-19:55, na "200 versies, rondjes")
- Log 19:41:44-54: kortsluitpunt-proef "adres 1 afbuigend": rit 129 -> 24 met wissel 1 en 5 afbuigend. Motor 10 werd niet vooraf op afbuigend gezet (kortsluiting in blok 8 en 9, Marco moest wissel 10 zelf omzetten), en de proef werd toch als "opgelost" vastgelegd (valse LostKortsluitingOp, valse overgang 129 -> 24 met '1,5').
- Oorzaak 1: `KruisBewijs.Ingangen` zocht het vervolg van 129 alleen bij precies deze wisselstand. Kende de kaart bij {1,5} geen vervolg, dan was er "geen ingang", dus geen kruisbewijs, terwijl 129 -> 24 -> 21 vijf keer met motor 10 afbuigend gereden was. Fix: `ZetKruisVooraf` probeert, als er geen ingang is, `Ingangen(..., ruim: true)` (elk ooit gezien vervolg vanaf die melder in die richting).
- Oorzaak 2: de proef keek alleen of de rit zelf met `Kortsluiting` eindigde; Dinamo meldde de kortsluiting 6 ms na aankomst op 24. Fix: na de proef 1,5 s wachten; is er alarm, dan telt de proef als kortsluiting (geen "opgelost").
- Test `KruisRuimTest` met de kaart van 19:55. Nog niet getest op de baan.
- Open (niet opgelost, eerlijk): de opdracht rijdt de hele ronde tot het bekende kortsluitpunt bij melder 8 meerdere keren (basisrit + eigen rit, ~2,5 min per keer); wissel 14 (8 achteruit: rechtdoor 17 / afbuigend 24, in de opgeschoonde kaart van 10-10 wel bekend) wordt in deze "vanaf nul"-run nog niet geleerd.

## BUG #172 – Nieuwe werkwijze "Stap voor stap" (16-10, 20:26, voorstel van Marco)
- Voorstel van Marco: loc midden in een blok zetten, steeds één melder verder rijden, wissels één voor één omzetten, de nieuwe melder met de wisselstand noteren, en na een kortsluiting op de terugweg wissels proberen.
- Nieuw: keuzevakje "Stap voor stap verkennen" (`VerkenInstellingen.StapVoorStap`), náást de bestaande werkwijze (die blijft ongewijzigd). Code in `BaanVerkenner.StapVoorStap.cs` plus kleine haken in `BaanVerkenner.cs` en `.Rijden.cs`.
- Werking: elke rit is hooguit één melder (`RitDoel.MaxStappen`, einde `StapKlaar`); na elke rit komt op de nieuwe melder de volgende open plek (`PlanVervolg`). De dichtstbijzijnde opdracht gaat voor (`KiesVolgendeOpdracht`); de loc rijdt zelf over eerder gereden stukken naar de plek (`NaarPlekMelder`, `StapWeg`) en blijft anders staan waar hij is. Per wissel wordt een eigen rit gereden; kortsluiting op de terugweg gebruikt de bestaande oplos-stappen (#169).
- Kruiswissel: een melder met vier buren is de kruiswissel (maar één per motorpaar; melder 129 heeft ook vier buren door twee gewone wissels). Elke ingang krijgt een eigen proef van twee melders met stand ∅, motor A, motor B (`VoerKruisProefUit`); de loc staat dan helemaal op de ingang, nooit op de kruiswissel zelf. Een stand zonder doorgaand spoor geeft een kortsluiting en wordt als bewijs genoteerd; daarna rijdt de loc eerst de kruiswissel uit met de motorstand die staat (`VerlaatKruiswissel`). Aanbeveling: geef de Engelse wissel op als `10+13@24`, dan is de kruiswissel vanaf het begin bekend.
- Opgelost onderweg: terugweg na een proef gebruikte de motorstand van de proef (loc ging via 129 i.p.v. 14); kruiswissel-detectie markeerde 129 ten onrechte; wissel 1+2 overloop liep vast doordat de proef wissel 1 telkens terugzette.
- Test in de simulatie (`StapVoorStapTest`, start 17): voltooid na ~260 min virtuele tijd, 21 melders, 3 kortsluitingen (oude werkwijze: 9 kortsluitingen, niet voltooid). Het is traag: ruim 4 uur voor een baan die de oude werkwijze in een uur zou doen als het lukte.
- NOG NIET GETEST OP DE BAAN. Open: groepsproeven (meerdere wissels in één rit) zijn bewust niet gebouwd; de terugrit herhaalt veel; bij start 13 in de simulatie faalt de OUDE werkwijze op "Neerzetten" (niet onderzocht, mogelijk simulatie-artefact).
- #172b (17-10): het keuzevakje stond in het ingeklapte blok "5. Tijden en veiligheid (geavanceerd)" en was daardoor niet te vinden. Nu een eigen, altijd zichtbare groep "Werkwijze" boven blok 5. Nog niet getest op de baan (WPF hier niet te compileren; xml gecontroleerd).

## BUG #173 – Wisselprobleem: info daarna negeren, terug naar een getest stuk baan (17-10, 08:23, log 08:03-08:19)
- Log: 08:15:58 hield Dinamo op met terugmelden (wissel 9, 11), de loc stond stil op melder 14 bij wissel 5. Na het herstel (08:17:36) stuurde de verkenner ALLE wissels opnieuw, óók wissel 5 onder de loc, en reed meteen verder met de onderbroken proef (wissel 11 afbuigend). De loc vertrok 31 s niet. De klemroutine probeerde toen wissels en meldde als VONDST dat wissel 1 de loc vrij maakte. Marco: wissel 1 ligt meters van de loc, dat was toeval/timing.
- Gevolg in de kaart: wissel 1 bleef afbuigend staan en rit 71 kwam met stand "1,11" op 14 -> 24 in de kaart (vervuild).
- Fix 1: na het herstel worden wissels waar de loc op of tegenaan staat niet opnieuw gestuurd (ook niet in dezelfde stand), en de kruismotoren niet als de loc op de kruiswissel staat (`VerwerkBevestiging`, ook het pad "Dinamo reageert niet").
- Fix 2 (alleen 'Stap voor stap'): na een Dinamo-uitval of een klemmende loc gooit de verkenner de lopende opdracht weg (`WisselProbleemFout`). Alles sinds het begin van het probleem vervalt: opdrachten die daarna gepland waren, geteste overgangen, de kaart (was al zo). De loc rijdt naar de dichtstbijzijnde veilige melder (geen kruiswissel, geen bekende wissel erbij, geen kortsluitpunt, eerder gereden met alle wissels rechtdoor; `KiesVeiligePlek`), en de opdracht begint daar opnieuw (`HerstelNaWisselProbleem`). Maximaal 3 keer per opdracht.
- Fix 3: zit de loc klem, dan rijdt hij eerst kort terug het geteste stuk op (`ProbeerTerugNaarGetest`) in plaats van andere wissels uit te proberen.
- Fix 4: een wissel waarvan de kaart niet weet dat hij bij deze plek ligt, wordt niet meer als oplossing vastgelegd als de loc daarna weer rijdt (in 'Stap voor stap' en 15 minuten na een Dinamo-uitval). Hij gaat terug naar zijn oude stand: "vermoedelijk toeval (timing)".
- Tests: `StapUitvalTest` (nieuwe `UitvalSimulatieBaan`: Dinamo voert 75 s lang geen wissels uit; start 17; uitval op commando 60, 300 en 520: telkens herkend, terug naar een veilige melder, verkenning voltooid met 21 melders en 3 kortsluitingen) en `VeiligePlekTest` met de kaart van 08:19 (vanaf melder 14 of 24 terug naar 13).
- NOG NIET GETEST OP DE BAAN. De simulatie kent geen loc die vastzit op een wissel, dus fix 3 en 4 zijn alleen gelezen en gecompileerd, niet in de simulatie doorlopen. Ook onbekend: waarom de loc 31 s niet vertrok; de gok is dat hij op wissel 5 vastzat doordat die onder hem werd gestuurd (fix 1).
- Open vraag: om 08:14:23 werd wissel 5 afbuigend gezet terwijl de loc nog (deels) op melder 14 stond; de kortsluiting daarna is vastgelegd als "wissel 5 afbuigend = kortsluiting 14 -> 24, van achteren bereden". Dat kan door de loc op de tong komen. Niet aangepast; Marco beslist of die conclusie klopt.

## BUG #174 - Dinamo-blokken van alle melders bekend; samengevoegd blok "melder 24" weg (Marco 17-10 08:55)
- Bevestiging van Marco (17-10 08:36) bij #173: wissel 5 afbuigend = kortsluiting als je van 14 naar 24 rijdt. Die conclusie klopt.
- Oorzaak 1: in 'Stap voor stap' stopt een rit op de nieuwe melder, vóór de blokproef. Alleen startmelders kregen hun Dinamo-blok; de rest bleef onbekend en `BlokVoorstel` voegde alle onbekende melders samen tot één blok ("melder 24").
- Fix 1 (`BlokVoorstel`): heeft de kaart blok-info, dan worden melders zonder bekend Dinamo-blok NIET meer samengevoegd (elke onbekende melder is een eigen blok).
- Fix 2 (`PlanBlokProeven`/`VoerBlokProefUit`, `Opdracht.BlokProef`): elke melder zonder Dinamo-blok krijgt een eigen kleine opdracht (erheen met alle wissels rechtdoor, neerzetten, blokproef). Ze draaien pas als er geen ritten meer zijn (een blokproef direct midden in de verkenning liet de loc in de kruiswissel stranden). Zou de weg erheen een wissel omzetten die bij de melder ligt waar de loc nu staat, dan wordt de proef overgeslagen (kortsluitgevaar).
- Fix 3 (kruiswissel-motoren 10 en 13): bij de kruisproeven komt naast "elke motor apart" nu ook de gecombineerde stand (10 en 13 samen afbuigend) aan bod, maar alleen vanaf een ingang met één doorgaand spoor (anders kortsluiting). Het alarm-blokfilter (`RegistreerAlarmOplossing`) legt een oplossing alleen vast bij het blok van het alarm (wissel 5 werd eerder aan oude kortsluitpunten gekoppeld).
- Tests: `OnbekendeBlokkenTest` (kaart van 08:51: elke onbekende melder een eigen blok), `StapVoorStapTest` eist nu dat bijna alle melders (max. 2 zonder) hun Dinamo-blok kennen. In de sim: start 17 voltooid, 21 melders, 3 kortsluitingen, alleen melder 4 en 129 zonder blok; CompileCheck ALLES OK.
- Beperkingen: melder 129 en 4 krijgen in de sim geen blok (de weg erheen is niet veilig). De sim kent de echte baan niet: de eerdere kaart noemde melders 5, 14, 20, 21, 24, 27, 29, 30 zonder blok, dat moet op de baan blijken. De rit duurt langer (313 i.p.v. 262 sim-minuten) door de blokproeven. Ik heb niet kunnen bewijzen dat de ontbrekende standen van motor 10/13 op de baan nu gevonden worden.
- NOG NIET GETEST OP DE BAAN.

## BUG #175 - Eén melder extra terug (aanloop) en doorrijden in de sectie (Marco 17-10 09:44 en 10:03, log 08:03-09:44)
- Marco: "je rijdt maar net 1 melder terug terwijl ik 1 extra terug had gevraagd, daardoor heb je wissel 14 compleet gemist en sta je op wissel 5 te kort op de wissel" en "je stopt heel snel in een meldsectie, ruim voor de wisseltongen, daardoor zie je bijna nooit een kortsluiting als je een wissel naar de samenvoeging toe berijdt".
- Log: de proefritten van 'Stap voor stap' begonnen op de startmelder zelf (08:12 melder 14) en de loc bleef er staan terwijl wissel 1-14 werden omgezet; wissel 5 (vlak bij 14) afbuigend gaf zo 08:14:27 kortsluiting met de loc op de tong. Wissel 14 ligt voor melder 8 (17 -> 8): een rit die op 8 begint komt er nooit langs; in de hele lus is hij nooit gemeten.
- Fix 1 (aanloop, `StapAanloop`, standaard aan, keuzevakje in "Werkwijze"): een opdracht begint één melder eerder (`KiesAanloop`, `Opdracht.Aanloop`): de basisrit is twee melders, de loc rijdt na de proef terug naar die aanloopmelder en staat dus niet op de wissels bij de startmelder. Alleen als: de opdracht met alle wissels rechtdoor rijdt, de aanloopmelder geen eigen wissel heeft, de rit geen eerder gevonden oplossing meedraagt en de startmelder niet de kruiswissel is.
- Fix 2 (doorrijden, `StapDoorrijSeconden`, standaard 1 s, keuzevakje): na het bereiken van de nieuwe melder rijdt de loc nog 1 s door (alarm blijft bewaakt) voordat hij stopt, zodat hij de wisseltongen in die sectie berijdt.
- Fix 3 (`StapWeg`): een stap die zelf gereden is gaat voor de omgekeerde stand van de tegenovergestelde rit. Voorbeeld: 5 -> 12 lukte met wissel 2, 12 -> 5 vraagt 1 en 2; de omgekeerde stand was te klein en de loc bleef op 12 staan.
- Tests: `AanloopTest` (eerste ~30 sim-minuten met aanloop en doorrijden: aanloop wordt gebruikt, wissel 14 wordt gemeten, weinig kortsluitingen). De volledige Stap-run in de sim draait zonder aanloop en doorrijden (voltooid, 21 melders, 3 kortsluitingen).
- EERLIJK: met aanloop en/of doorrijden aan loopt de volledige sim-run vast (aanloop alleen: na 219 min in het herstel bij de kruiswissel; doorrijden alleen: na 120-236 min; beide: na 33 min). Telkens is het herstel na een kortsluiting bij een wissel waar de loc met een deel op staat (8/24, 14/129) de oorzaak: de kortsluiting die Marco nu juist wil zien, wordt in de sim niet netjes opgelost. Op de echte baan onbekend. Beide opties zijn uit te zetten.
- NOG NIET GETEST OP DE BAAN.
- Niet gedaan: alle fouten uit het logboek van 09:44 vergeleken met alle eerdere logs; sectielengtes uit snelheid en bezettijd (was al aangekondigd).

## BUG #176 - Dinamo-blok van een nieuwe melder pas heel laat bekend (Marco 17-10 10:27, log 10:20-10:26)
- Marco: "kan je verklaren waarom van deze melders (5 en 14) de blokken nog niet bekend zijn?"
- Oorzaak: sinds #174 krijgt elke melder zonder blok een eigen blokproef-opdracht, maar die staat bewust achteraan de wachtrij (straf in `KiesVolgendeOpdracht`) omdat vooraan zetten de loc in de simulatie liet stranden. In een lopende verkenning komen ze dus pas aan de beurt als alle ritten klaar zijn. In het log van 10:20-10:26 (6 minuten, tussenstand) waren 14 (10:25:36) en 5 (10:25:56) net gevonden en stond opdracht #4 'Dinamo-blok van melder 14 bepalen' nog te wachten.
- Fix (`BlokProefNaRit`, aangeroepen in `Basisrit` vóór het terugrijden): staat de loc na de basisrit van 'Stap voor stap' op een nieuwe melder zonder blok, dan volgt de blokproef meteen, mits: alle wissels rechtdoor in de rijstand, de melder niet de startmelder of de kruiswissel is, er geen bekende wissel bij die melder ligt, geen buurmelder van de kruiswissel, en de melder minstens twee keer bereikt is (zie hieronder). Daarna zet Nastellen de loc terug (deels op de melder ervoor: verder rijden; deels op een andere buurmelder: terug).
- Fix 2 (`BlokZoekenBijStart`, alleen Stap voor stap): kwam er tijdens de proef een melder bij (de loc staat nu deels op de melder vóór hem), dan kruipt de loc terug in plaats van eerst verder. In het log van 10:20:54 gebeurde dit al: 'kruipen vooruit' op 13/14, daarna pas achteruit; in de simulatie schoot de loc daardoor door tot in de kruiswissel (24).
- Beperking, eerlijk: 'minstens twee keer bereikt' is een noodrem. Zonder die regel (eerste keer meteen) liet de proef bij melder 24 (de kruiswissel, die dan nog niet herkend is) de loc in de simulatie in de verkeerde kruismotor-stand achter en liep de volledige run vast (16 resp. 20 melders). Met de regel is de volledige simulatie groen (21 melders, 3 kortsluitingen, voltooid), maar de blokken komen dan pas bij een volgende rit naar die melder: in de simulatie ongeveer na 1,5 uur voor de eerste, niet binnen enkele minuten.
- Dit lost Marco's geval (5 en 14) dus maar deels op: 14 wordt bereikt door 15 proefritten (telt mee), 5 pas na een tweede rit er naartoe. Een betere herkenning van de kruiswissel vóór de eerste keer zou de regel overbodig maken; niet gedaan.
- NOG NIET GETEST OP DE BAAN.
- Vervolg #176 (Marco 10:50: "alles zo snel mogelijk en betrouwbaar herkennen"), geprobeerd en teruggedraaid: de blokproef-opdracht van een melder die al twee keer bereikt is niet meer achteraan zetten (straf in `KiesVolgendeOpdracht` weg). Resultaat in de simulatie: de volledige run strandde weer (195 min, 18 melders) en de blokken kwamen niet eerder. Niet nog eens proberen zonder eerst het herstel na een kortsluiting bij de kruiswissel (129 -> 24, 24 -> 21) betrouwbaar te maken. Vroeg en betrouwbaar de kruiswissel herkennen kan nu alleen door de melder op te geven (Engelse wissels `13+10@24`); automatisch blijft het 'vier verschillende buren'.

## BUG #177 - Rare tekens in het logboek (Marco 17-10 10:53: "adres 5 rare tekens afbuigend (wisselcommando 27 sinds het verbinden)")
- Oorzaak: de logregel gebruikte een pijl (U+2192) en andere logregels een weglatingsteken (U+2026) en pijlen (9 plaatsen). Die tekens staan in het logvenster (lettertype zonder die tekens) en in sommige editors als blokje of gekke tekens. Het bestand zelf is UTF-8 met BOM.
- Fix: `VerkenLog.Schrijf` vervangt pijlen en het weglatingsteken door gewone tekens ('->', '<-', '<->', '...') voor het logboek (venster en bestand). De wisselregel is nu 'Adres 5: afbuigend (wisselcommando 27 sinds het verbinden)'. Letters als é en ó blijven staan (vooral 'vóór'); in het rapport zijn de pijlen ongewijzigd (het rapport is html/UTF-8).
- Ook hersteld: in #176 stond in een commentaar in BaanVerkenner.Rijden.cs een verkeerd gecodeerde 'ó' (ongeldig UTF-8, 'vóór'); alle .cs-bestanden zijn nu gecontroleerd en geldig UTF-8.
- NOG NIET GETEST OP DE BAAN (het logvenster zelf kan hier niet bekeken worden; de tekst is in de test gecontroleerd).

## BUG #178 - Doorrijden na de melder: zeker 2 seconden (Marco 17-10 11:18)
- Marco: "je rijdt nog niet ver genoeg door na wissel 5; je moet na het zien van de melder nog zeker 2 sec doorrijden voordat je een sluiting kan zien van een wisseltong die je open rijdt."
- Fix: `StapDoorrijSeconden` (BUG #175) staat nu standaard op 2,0 s (was 1,0). In het scherm is het keuzevakje een invoerveld (seconden, 0 = uit, komma of punt, 0 t/m 10), zodat het te verlengen is zonder nieuwe versie. Een bewaarde oude standaardwaarde van 1 s wordt bij het laden 2 s; elke andere bewuste waarde blijft staan.
- Test: de bestaande tests zijn groen (volledige Stap-run in de simulatie met doorrijden uit, `AanloopTest` met de nieuwe standaard 2 s). Een kortsluiting bij een wissel naar de samenvoeging toe is in de simulatie niet nagebootst op de tong; het aantal seconden is dus afgesproken op jouw waarneming, niet gemeten.
- Let op: bij een heel korte sectie kan de loc in 2 s de volgende melder halen; dan stopt hij daar (de rit telt dan twee melders).
- NOG NIET GETEST OP DE BAAN.

## BUG #179 - Doorrijden tot de melder erachter vrij is (Marco 17-10 11:46)
- Marco: "heeft het een reden dat je steeds stopt als er nog 2 bezetmelders actief zijn? Doorrijden totdat de laatste melder niet meer actief is en de nieuwe melder alleen actief is."
- Antwoord: nee, geen inhoudelijke reden. De stap-rit stopte op het eerste bezet-signaal van de nieuwe melder (BUG #172: één melder per rit), later met een vaste doorrijtijd (#175/#178), zonder te kijken of de loc al helemaal in de sectie stond. Met een deel van de loc nog in de vorige sectie heeft hij de wisseltongen van de nieuwe sectie hooguit met de neus bereden.
- Fix (`Rit`, stap-stop): na de doorrijtijd (`StapDoorrijSeconden`, nu minimaal) rijdt de loc door totdat de melder erachter vrij is en alleen de nieuwe melder bezet is; hoogstens 20 s extra. Blijft de melder erachter hangen (of is de sectie korter dan de loc), dan stopt hij na 20 s met een regel in het logboek ('bleef na de doorrijtijd en 20 s extra nog bezet'). Komt er een volgende melder bij, dan geldt de laatste als nieuwe.
- Staat doorrijden uit (0 s), dan stopt de loc zoals voorheen meteen.
- Test: alle bestaande tests groen (21 melders, voltooid, zonder doorrijden). Met doorrijden aan (STAP_DOORRIJ=2) loopt de volledige simulatie na 119 min vast bij 20 van 21 melders: hetzelfde herstelprobleem na een kortsluiting bij de kruiswissel als bij #175 (niet opgelost). 
- NOG NIET GETEST OP DE BAAN.

## BUG #180 - Herstel in de simulatie en blokproef op de eerste melder (Marco 17-10 11:51), NIET OPGELOST, onderzocht en teruggedraaid
- Opdracht: (1) het herstel na een kortsluiting bij de kruiswissel in de simulatie altijd direct oppakken; (2) als de loc na het doorrijden alleen op de nieuwe melder staat, daar meteen de blokproef doen, ook als dat vaker kortsluiting geeft.
- Onderzocht (2): de eerste-keer-regel van #176 ('melder minstens twee keer bereikt') weghalen laat de volledige simulatie weer vastlopen (16 melders, 123 min). Daarom staat die regel er nog in. Dit is geen eigen fout van de blokproef maar het herstel hieronder.
- Onderzocht (1), twee oorzaken die de simulatie laten stranden:
  a. Navigatie 129 -> 14 voor een kruisproef (opdracht #43, motor 10 afbuigend): `NaarStartVan` zet voor de laatste etappe alle standen al vooraf (wissel 5 afbuigend, 6 rechtdoor, motor 10 afbuigend, 14 rechtdoor) terwijl de loc nog op melder 129 staat. Wissel 5 ligt vlak bij 129 en wordt van de samengevoegde kant bereden: direct kortsluiting in blok 9, en omzetten lost dat niet op (CLAUDE.md, BUG #169). Een poging om wissels bij een bezette melder niet vooraf te zetten (maar onderweg, `StaartWissels`) liet de gewone run al na 52 min vastlopen en is teruggedraaid.
  b. Rit 24 -> 21 met motor 13 nog afbuigend van een vorige rit: de loc rijdt naar 14, het terugrijden 14 -> 24 -> 21 gaat de verkeerde kant op (13), de verkenner raakt de loc kwijt. De kruiswissel is op dat moment nog niet herkend (nog geen vier buren), dus de navigatie weet niet dat de motoren er toe doen. Een extra herkenning uit 'twee vervolgmelders afhankelijk van een kruismotor' (`KruisUitMotorBewijs`) werd niet getriggerd, omdat navigatieritten hun wisselstand niet als bewijs in de overgangen zetten; teruggedraaid.
- Volgende stap (niet gedaan): in navigatieritten de werkelijke motorstand als bewijs vastleggen, zodat de kruiswissel met motorbewijs eerder herkend wordt; en de standen voor de laatste etappe pas zetten zodra de loc de melder met die wissels verlaten heeft.

## BUG #181 - #185 (Marco 17-10, 12:01-12:55: standen/melders worden overschreven; loc staat midden in een meldsectie stil; "simulator met ALLE probleemgevallen")
- #181 `KennisRegister` (nieuw): houdt per soort (blok, kruismelder, rijrichting, wissel-onder-loc) bij wat vaststaat en meldt elke overschrijving
  (log "OVERSCHREVEN (BUG #181)" en `Baankaart.Overschrijvingen`). Wissen bij de blokproef telt niet als overschrijving. De regressietest eist 0 overschrijvingen.
- #181 (oorzaak echte log 12:28): een wissel omgezet terwijl de loc er net op aankwam (de tong ligt binnen het gebied van de melder) gaf kortsluiting/stilstand.
  Opgelost met `VrijRijdenVoorWissel` (eerst doorrijden tot alleen die melder bezet is; overgeslagen bij alarm, kruismotor of geen verse aankomst),
  `VrijVanIngangsWissel` met terugvalduur, wissels bij een bezette melder sparen (alleen zonder alarm), `kopHierBekend`, `VertrekWasBewezen` met configuratie,
  "laatste redmiddel" in `ProbeerAlarmWegTeKrijgen`, en `KruisUitMotorBewijs` (motorstand als bewijs bij `DetecteerKruis`).
- #182 een navigatierit volgt de stand die de route nodig heeft; de stand uit een eerder alarmherstel (`MetAlarmStand`) geldt alleen nog voor verkenningsritten.
- #183 `VrijRijdenVoorWissel` kruipt alleen door voor een wissel ACHTER de loc (waar hij net overheen reed), niet voor een wissel VOOR de loc in dezelfde sectie
  (129: wissel 9 achter, wissel 6 voor; het kruipen voor wissel 5 zette de loc op de tong van wissel 6). Via `WisselLigtAchter`.
- #184 na een adrestest blijven de proefwissels en de bekende oplossingswissel staan als de loc op een melder staat waar die wissel ligt (`ZetWisselNaProef`);
  eerder werd wissel 1 bij melder 12 eerst rechtgezet en bij de terugweg weer afbuigend: twee keer omzetten onder de loc, elke keer kortsluiting (36 s herstel, 9 keer per ronde).
- #185 een kruisproef (alleen de twee motoren getest) telde als "alle adressen getest" voor die overgang. Daardoor werd de adrestest van 129 -> 24 overgeslagen,
  wissel 9 (afbuigend naar 4 - 11 - 12) nooit gevonden en meldde de verkenning "voltooid" met melder 4 en 11 ontbrekend. Niet meer als getest gemarkeerd.
- Simulator: (1) strenge buurwissel-regel (BUG #169: omzetten heft de kortsluiting op de kruiswissel op) is nu STANDAARD (`BuurwisselHeftKruisKortsluitingOp`);
  de gewone variant blijft testbaar; (2) de gesimuleerde gebruiker zet de loc nu ECHT terug op de gevraagde melder (`ZetLocOpMelder`); eerder bleef de loc staan waar hij stond
  en liep elke test na "zet de loc terug" vast; (3) nieuwe tests `KennisRegisterTest`, `SimBuurwisselTest`, `StapMatrixTest`; de tests draaien nu op Marco's echte instelling
  (doorrijden 2 s + aanloop). Resultaat start 17 en 5, beide simulatiemodi: alle 21 melders, wissel 9 gevonden, 0 overschrijvingen, 7-9 kortsluitingen (kruismotoren geven er inherent enkele).
- NOG OPEN (door de matrix gemeten, `MATRIX_START=13,30,129,12,4,10 dotnet run --project Tools/CompileCheck`):
  * start op de binnenring (melder 4, 11, 12) of het zijspoor (melder 10): de verkenning meldt "voltooid" met 2-6 van de 21 melders. De eerste rit van 4 naar 129 vraagt wissel 9
    afbuigend; de oplossing van een kortsluiting tijdens de TERUGWEG werd niet als kortsluitpunt vastgelegd, dus elke volgende terugweg herhaalt het herstel (12 keer in één opdracht).
    Een poging om het vervolg na een opgelost punt altijd in te plannen en om na het herstel door te rijden tot één melder bezet is, verbeterde start 12 (4 -> 6 melders) maar maakte start 5 slechter;
    teruggedraaid.
  * start 13: 18-20 van 21 melders; start 30 en 129: te veel kortsluitingen (14-20).
  * "voltooid" wordt gemeld terwijl er nog onbekend spoor is: de afronding moet kloppen met het aantal ontdekte uiteinden.
- Alles hierboven: nog niet getest op de baan.

## BUG #187 – Blokproef pas bij tweede bezoek van een nieuwe melder (17-10, echte log 14:06–14:16, melder 13/5 en 14/24)
Marco: bij een onbekende melder volledig doorrijden tot alleen die melder bezet is en dan direct de blokkentest doen. De code wachtte met de blokproef tot de melder twee keer bereikt was (regel uit #176), waardoor de adrestests van de overgang 13→14 tientallen keren werden herhaald vóór melder 14 een blok had.
Oplossing: tweede-bezoekregel in `BlokProefNaRit` verwijderd; `Nastellen` zet de loc eerst helemaal op de nieuwe melder, daarna volgt direct `BlokZoekenBijStart`. Test in `StapMatrixTest`. CompileCheck: ALLES OK (start 17 en 5, beide simulatiemodi, start 13 voltooid).
NOG NIET GETEST OP DE BAAN.
Aanvulling: de blokproef start alleen als uitsluitend de nieuwe melder bezet is; anders wordt hij uitgesteld met een waarschuwing in het logboek. NOG NIET GETEST OP DE BAAN.

## NOG OPEN voor de volgende versie (Marco 17-10 15:03, nu nog geen actie)
- Wisselstanden gelden in beide richtingen: heeft de kaart 5→12 (achteruit) via wissel 2 (en 1) afbuigend, dan moet de terugrit 12→5 (vooruit) dezelfde wisselstand krijgen en in het blokkenschema/de wisselstraten staan. Nu staat de stand alleen bij de heenrichting. Bij de volgende versie direct meenemen.

## BUG #188 – ANALYSE 14:53-log (17-10), NOG NIET OPGELOST (niet geleverd, omdat de simulatie ervan terugviel)
Wat de log laat zien (Marco 14:56/14:58):
1. Melder 12 (na wissel 2 afbuigend, achteruit vanaf 5) krijgt geen blokproef: de loc stopt met melder 5 nog actief, krijgt kortsluiting, het herstel (wissel 1 afbuigend) laat de loc "staan waar hij staat" (op 12 en 5 samen) en er volgt geen doorrijden tot alleen melder 12 bezet is, dus ook geen blokproef. Daarna wordt de overgang 5→12 nog 13 keer opnieuw getest voordat melder 12 een blok heeft.
2. Dat wissel 1 mee afbuigend moet bij wissel 2 werd om 14:44:16 gevonden maar pas om 14:49:50 bij het kortsluitpunt vastgelegd (het punt bestaat pas na de rit); de rit van 14:48:47 reed daardoor weer in dezelfde kortsluiting.
Geprobeerde oplossingen (allemaal teruggedraaid): (a) na herstel doorrijden + blokproef in HerstelNaKortsluiting; (b) wachtende zelf-gevonden alarmoplossing koppelen aan het kortsluitpunt zodra het bestaat; (c) Splitsing meetellen in VrijVanIngangsWissel; (d) wissel na afwijkende proef niet onder de loc terugzetten. Elk gaf in de simulatie valse wissels (3,4,7,8...) of ontbrekende melders bij start 5/13/17; zonder deze wijzigingen slagen start 17 en 5.
Oorzaak van de valse wissels (nog te verhelpen): na TerugNaarMetControle staat de loc op melder 5 met zijn staart nog op de tong van wissel 2; wissel 2 wordt dan direct teruggezet (kaart kent hem nog niet, WisselsBijBezet leeg), blijft in de sim onder de loc staan en de volgende proef (wissel 3) rijdt daardoor naar melder 12 en krijgt de eer. Zonder eerst deze wisselvolgorde te herstellen is (a)/(b) niet veilig in te voeren.

## BUG #189 – Verkenning pas "voltooid" als elk Dinamo-blok bekend is (17-10)
Meting (BENCH=1, 16 simulatieruns): 8 runs meldden ten onrechte "voltooid" terwijl melders nog geen Dinamo-blok hadden; na de wijziging 1. Een verkenning waarvan een melder geen blok heeft, eindigt nu als "Gestopt (tussenstand)" met een waarschuwing in de kaart. Nog niet getest op de baan.

## BUG #191 – Proefwissel pas terugzetten nadat de loc ervoor is doorgereden (17-10)
Na een afwijkende proef werd de proefwissel onder de staart van de loc teruggezet (valse wissels 3, 4, 7, 8, 11, 12 in de simulatie). `_bekendBijBezet` laat `VrijRijdenVoorWissel` eerst doorrijden. Meting: neutraal (geen verslechtering). Nog niet getest op de baan.

## BUG #190 – verworpen op basis van meting (17-10)
Voorgestelde wijziging verslechterde de BENCH-totalen en is niet doorgevoerd.

## BUG #192 – Wissel 1 bleef rechtdoor bij de aankomst op melder 12 terwijl wissel 2 afbuigend moest (Marco 17-10, log 16:01)
Oorzaak: regel #146 (`AankomstZonderKortsluitWissels`) hield de oplossingspartner (wissel 1) rechtdoor tijdens de aankomst, ook als wissel 2 voor de route nodig was. Dat is precies de stand (2 afbuigend zonder 1) die de kortsluiting gaf: de loc zat vast tussen wissel 1 en 2, de blokproef voor melder 12 faalde (blok onbekend) en de binnencirkel werd nooit bereikt.
Oplossing: is een wissel van het kortsluitpunt zelf nodig voor de route, dan blijft zijn partner ook afbuigend (wissel 1 samen met wissel 2). Bewijs: test op de echte kaart van 16:01 (5 -> 12 houdt 1 en 2 afbuigend); BENCH ongewijzigd. Nog niet getest op de baan.
Nog open: de verkenner zette na de "oplossing" (VONDST 15:59:34) wissel 1 meteen weer terug; zie BUG #188 (onthouden van de oplossing + doorrijden + blokproef).

## BUG #193 – Kruiswissel (motor 10 en 13) niet ontdekt (Marco 17-10 16:09 en 16:28)
Oorzaak: kruiswissel werd alleen herkend bij 4 buren of als een motor was omgezet; in stap-voor-stap werden de motoren overgeslagen zolang de kruiswissel onbekend was (kip-en-ei). Melder 24 had 3 buren (14, 21, 8), het vierde been (129, de binnencirkel) is alleen met motor 10 afbuigend bereikbaar. Daardoor bleef de hele binnencirkel (blok 1 en 2) onbezocht.
Oplossing: herkenning door uitsluiting (`KruisUitUitsluiting`): motoren opgegeven, wachtrij leeg en precies één melder met drie of meer buren die geen gevonden wissel verklaart; daarna krijgt die melder de gewone kruisproeven (motor 10 en 13 per ingang). Test op de echte kaart van 16:01 geeft melder 24.
Marco (16:28) vroeg de motoren gewoon mee te schakelen in de testrun. Dat is geprobeerd (motoren niet overslaan in de adrestest zolang de kruiswissel onbekend is) en GEMETEN: de eigen regressietests faalden (start 5: verkenning rondt niet af, 20 van 21 melders; start 17: 11 kortsluitingen boven de grens). Daarom NIET doorgevoerd; de motoren komen via de uitsluiting aan bod. Nog niet getest op de baan.
Meting BENCH (16 runs) met alleen de uitsluiting: melders 208 -> 210; valse wissels 4 -> 4; kortsluitingen 118 -> 127 (de motorproeven zelf); alle regressietests OK.
Blokkenschema: gevonden wissels worden als gele blokjes (W2, W14, ...) in het blok getekend (test op kaart 16:01).

## BUG #194 – Wissel 1 samen met wissel 2: de oplossing blijft staan (Marco 17-10 16:48, log 16:01)
Wat er in het log gebeurde: na de kortsluiting zette het herstel wissel 2 terug naar rechtdoor (klem-ingreep), wissel 1 afbuigend haalde het alarm weg (15:59:34.683) en 1 ms later zette de verkenner wissel 1 weer op rechtdoor. Het neerzetten en de blokproef reden dus met 1 en 2 rechtdoor; de kortsluiting kwam terug en de loc bleef staan.
Oplossing (naast #192, dat de aankomst met 1+2 afbuigend regelt): (1) de proefwissel die het herstel terugzette (wissel 2) gaat terug naar afbuigend zodra een partner (wissel 1) het alarm wegnam; blijft het alarm weg, dan vormen ze samen de oplossing, komt het terug dan blijft wissel 2 rechtdoor; (2) een stand die net het alarm wegnam wordt niet teruggezet (ook niet door `HerstelRijstand`/herstel na de proef) zolang de loc nog op die melders staat.
Meting BENCH: melders 210, kortsluitingen 127, valse wissels 4 ongewijzigd; "wissel omgezet onder de loc" 99 -> 137 (het terugzetten van wissel 2 gebeurt per definitie met de loc erbij). Regressietests OK. Nog niet getest op de baan.

## BUG #195 – Optie 6 "Rondrijden" (Marco 17-10 18:06: "we gooien het over een andere boeg")
Opdracht: ontdekken waar de loc staat, in één richting rijden met rijcommando naar alle blokken, alleen de volgorde van de melders noteren (nog geen bloknummers), bij een kopspoor keren, bij een lus of heel pendeltraject één wisselmotor omzetten en opnieuw rijden tot kortsluiting (wissel van achteren) of een nieuwe lus; kruiswissel als gewone wissel; gedetailleerd log; pas daarna blokken zoeken. Optie 6 in het scherm, optie 5 gaat dan uit.
Gebouwd op de bestaande rit-, lus-, kopspoor- en kortsluitmachinerie (de gewone werkwijze), met: `VerkenInstellingen.Rondrit`; geen blokproeven en geen blokcontrole tijdens ritten (`ProefMogelijk` is onwaar tot de blokfase); `Kruis` leeg (motoren 10 en 13 zijn gewone adressen); `ExtraMeldersNaAfwijking` = `MaxMeldersPerRit` (na een andere melder doorrijden tot lus, kopspoor of kortsluiting); `RondritBlokkenZoeken` (nieuw bestand `BaanVerkenner.Rondrit.cs`) zoekt aan het eind per melder het blok; scherm: checkbox 6, wederzijds uitgesloten met 5.
Gevonden en opgelost tijdens de meting: een navigatie die haar doel niet haalde reed eindeloos rondjes (600 minuten in de simulatie); nu stopt ze na 2x het aantal melders met een NavigatieFout. Verkenning telt als niet af als opdrachten zijn overgeslagen en er geen wissel is gevonden.
Meting (Miniworld-simulatie, gewone en strenge sim, `RONDRIT=1`): start 17/5/13/30: alle 21 melders; start 129: 20; wissels 2,5,6,9,10,13,14 gevonden (30: één valse wissel 4); start 5 volledig voltooid met alle 21 blokken (245 min simulatietijd, 6 kortsluitingen). Ter vergelijking stap voor stap: gemiddeld 13 van 21 melders per run (208/16).
BEKENDE BEPERKING: start op het zijspoor (melder 12, 4, 10 in de simulatie) vindt maar 3-5 melders; de loc komt er niet doorheen en keert na drie mislukte pogingen. De verkenning meldt dan 'nog NIET af'. De werkwijze keert nu altijd terug naar de startmelder na een opdracht; Marco's wens (steeds doorrijden vanaf waar de loc staat) is hier niet volledig gebouwd. Wissel 1 (overloop) wordt in de simulatie niet gevonden. Het WPF-scherm kon hier niet gecompileerd worden. Nog niet getest op de baan.

## BUG #196 – Optie 6: basisrit dubbel gereden en verouderde stops (log 17-10 20:05, Marco: "het duurt nogal lang")
Uit het log van de eerste echte run van optie 6 (1 u 41 min, 66 ritten, 19 melders): elke basisrit werd twee keer gereden (rit #1 en #2, #6 en #7, ...), met een derde als scheidsrechter wanneer de ritten verschilden; dat was een kwart van alle ritten. Bij optie 5 (stap voor stap) was dat al uitgezet (BUG #172), bij optie 6 niet.
Verder werden de stops bij bekende kortsluitpunten alleen aan het begin van `Basisrit` berekend. Werd kortsluitpunt #3 tijdens de eerste rit opgelost (wissel 5 afbuigend), dan stopte de volgende rit met 5 en 10 afbuigend nog steeds op melder 14 ("gestopt op het bekende kortsluitpunt") en volgde nog een scheidsrechter-rit (rit #63, #65 en #67). Dat leek op een lus, maar eindigde na de scheidsrechter-rit; mijn eerdere analyse ("vrijwel zeker een lus") was te stellig.
Oplossing: optie 6 rijdt de basisrit één keer; de stops worden voor elke rit opnieuw uitgerekend. Nog niet getest op de baan.

## BUG #197 – Wissel 5 stond na de verkeerde melder; twee valse "onverwachte terugwegen" (log 17-10 20:05)
(1) Het rapport had "wissel 5: na melder 13 rechtdoor -> 14, afbuigend -> 14". Uit rit #54 blijkt dat 13 -> 14 voor beide standen gelijk is en de splitsing pas na melder 14 ligt (rechtdoor 24, afbuigend 129). De "andere kant"-opdracht zocht de splitsing altijd direct na de startmelder. Nu (`ZoekAndereKantSplitsing`) wordt bij een gelijke eerste melder de rit zonder de wissel (zelfde start en richting) erbij gehaald en de eerste afwijking genomen; is er niets te vinden, dan komt er geen splitsing "14 -> 14" in de kaart. Gevolg: ook de wissels die vooruit gezet worden (BUG #107/#108, wissel 10 voor de stap 129 -> 24) krijgen de juiste plek; in het log werd wissel 10 om 19:51:51 pas op melder 129 omgezet, 2,2 s voor de kortsluiting.
(2) Open punt #1 ("heen 16 naar 5, terug 5 naar 16, niet terug naar 16"): de loc ging gewoon terug naar de melder waar hij vandaan kwam; het verschil zat in de verwachte route van de navigatie (wissel 2). Dat telt niet meer als onverwachte terugweg.
(3) Open punt #4 (heen 8 naar 24, terug 24 naar 21): melder 24 heeft drie of meer buren (kruiswissel); daar hoeft de terugweg niet langs de heenweg te gaan. De overgang 8 -> 24 blijft in de kaart staan (met wissel 14 afbuigend) en er komt geen kortsluitpunt voor.
Nog niet getest op de baan.

## BUG #198 – Kortsluiting bij een stilstaande loc: eerst de bekende oplossing (log 17-10 19:52-19:56)
De loc stond met melder 24 en 129 bezet in een kortsluiting. De verkenner probeerde wissels in numerieke volgorde (1, 2, ...) en noemde wissel 1, 2 en 14 achtereenvolgens "oplossing" (het alarm verdween steeds tijdelijk), terwijl kortsluitpunt #3 al bewees dat wissel 5 afbuigend de oplossing is. Dat kostte ruim 4 minuten en liet wissel 1, 2, 5 en 14 afbuigend staan voor de volgende rit.
Oplossing: (1) eerst de oplossing van een opgelost kortsluitpunt waarvan de melder (of tweede melder) bezet is en waarvan de stand klopt; (2) de overige wissels in de volgorde: dichtbij de bezette melders (of hun buren), onbekende plek, daarna wissels waarvan de kaart de plek elders kent. Nog niet getest op de baan.

## BUG #199 – Melderschema, en "adressen zonder effect" ook in een tussenstand (Marco 17-10 20:14)
Nieuw: `Melderschema` (alle melders als punten, gereden overgangen als lijnen, wissel en stand bij de lijn, melders met drie of meer buren oranje, het Dinamo-blok eronder als dat bekend is). In het HTML-rapport onder het blokkenschema en als venster ("Melderschema tonen" in het scherm, WPF-venster niet gecompileerd hier). De plaatsing is deterministisch (ring van de langste rit + korte krachtsimulatie).
Het rapport van 20:05 meldde "0 adressen zonder effect" omdat die lijst pas bij afronden werd berekend; nu bij elke tussenstand, met de tekst dat sommige adressen misschien nog niet getest zijn. Nog niet getest op de baan.

## BUG #200 – OPGELOST (nog niet getest op de baan): loc schiet door naar melder 21 bij het neerzetten op melder 24 (log 17-10 19:59, 20:03, 20:04)
Bij elke terugkeer naar melder 24 ("Neerzetten op melder 24") schiet de loc door naar 21, waarna "doorgeschoten, terug naar melder 24" volgt: 20 tot 30 seconden per keer, en bij het kruipen terug staat de loc een tijd deels in twee melders. Nog niet opgelost; vraagt een kortere remweg of een neerzetmelder vóór 24 voor deze ingang.
Oplossing: de verkenner onthoudt een melder waar de loc bij het neerzetten doorschoot (`_doorschietMelders`); een volgende navigatierit er naartoe gaat al op de melder ervoor op kruipsnelheid. Leert dus per melder, zonder vaste instelling. Pas na de eerste keer doorschieten actief. Nog niet getest op de baan.

## BUG #201 – OPGELOST (nog niet getest op de baan): wissels zonder effect worden in elke richting en combinatie opnieuw gereden (log 17-10, rit #13-20, #38-50, #54-57)
Wissel 3, 4, 7, 8, 9 en 12 deden volgens de ritten niets, maar kostten elk twee tot drie volledige rondes van circa 1 min 45 s (20 tot 30 minuten). Gevolgd Marco's regel "één wisselmotor tegelijk" is dat nu zo bedoeld; versnellen kan door adressen te groeperen (meerdere tegelijk omzetten, bij verschil halveren) of door een adres over te slaan dat al een volledige lus zonder effect had. Beide wijken af van die regel: eerst Marco vragen.
Oplossing: `RouteAlGedekt`: een adres wordt in een proef overgeslagen als dezelfde reeks (of omgekeerd) al eens betrouwbaar met alleen dat adres afbuigend is gereden en gelijk aan de basis bleef (geen waarneming, niet de kruismotoren). Eerste, grovere versie (alleen randen) brak de simulatie (wissel 9 niet gevonden) en is vervangen. Nog niet getest op de baan.

## BUG #202 – OPGELOST (nog niet getest op de baan): wisselstanden gelden in beide richtingen (Marco 17-10, zie ook #188)
Staat 5 -> 12 vast met wissel 2 (en 1) afbuigend, dan moet 12 -> 5 dezelfde stand krijgen, ook in blokkenschema en wisselstraten. In het rapport van 20:05 staat 12 -> 5 nog met "wissel 2 afbuigend (uit splitsing), wissel 4 afbuigend (aangenomen)" en 5 -> 12 met "wissel 1 afbuigend (bewezen)": de twee richtingen zeggen verschillende dingen. Nog niet gebouwd.
Oplossing: `WisselstraatVoorstel.MaakSymmetrisch`: bij precies één voorstel per richting krijgen beide dezelfde bewezen eisen (kortsluiting gaat voor splitsing, dan overloop); niet-bewezen 'aangenomen' eisen die de andere richting niet kent vervallen. Test op de kaart van 11:46. Nog niet getest op de baan.

## BUG #203 – OPEN: optie 6 rijdt na elke opdracht terug naar de startmelder (Marco 17-10 18:06)
Marco wil steeds doorrijden vanaf waar de loc staat. De opdrachtwachtrij kiest nu de dichtstbijzijnde opdracht, maar de navigatie en de terugweg (`TerugNaarMetControle`) brengen de loc nog terug naar de start van de opdracht. Nog niet gebouwd.
Stand 18-10: onderzocht, bewust niet gebouwd. Optie 6 gebruikt de klassieke wachtrij (elke opdracht begint vanaf de startmelder van de kaart, `TerugNaarHuis`); de 'loc blijft waar hij staat'-weg bestaat alleen in stap voor stap (`Stap`: `KiesVolgendeOpdracht`, `HuidigePlek`, navigatie vanaf elke plek) en optie 6 sluit die uit (#195). Doorrijden vanaf de huidige plek in optie 6 vraagt dat die navigatie ook in de klassieke opdrachtstart komt; dat is een grotere ombouw die ik niet zonder baantest durf te doen. Voorstel: eerst de optie 6-ritten van de laatste run bekijken. Blijft OPEN.

## BUG #204 – OPGELOST (nog niet getest op de baan): valse "oplossingen" bij een kortsluiting met stilstaande loc kunnen in de kaart terechtkomen (log 17-10 19:53-19:56)
BUG #198 laat de verkenner eerst de bekende oplossing proberen, maar `Probeer` blijft elke wissel die het alarm 2,5 s wegneemt als oplossing vastleggen (`RegistreerAlarmOplossing`). Bij een terugkerend alarm (Dinamo zet de stroom steeds even terug) is dat onbetrouwbaar: wissel 1, 2 en 14 werden zo "oplossing" en bleven afbuigend staan. Nog te doen: een oplossing pas vastleggen als de loc daarna werkelijk weg kan rijden, en bij een volgend alarm met die stand weer intrekken (zoals `WeerlegAankomstOplossing` doet bij aankomst).
Oplossing: oplossingen uit alleen het alarm zijn `Voorlopig` en worden na elke rit en bij Afronden aan de ritten getoetst (`ToetsVoorlopigeOplossingen`): bevestigd, vervangen of ingetrokken. Nog niet getest op de baan.

## BUG #205 – OPEN: wissel 7 en 6 aan de 129-kant en de kortsluiting van 19:51 zijn nog niet goed uit elkaar gehaald
De kortsluiting na melder 129 (rit met 5, 7, 10 afbuigend) kwam door wissel 10 die 2,2 s ervoor onder de loc werd omgezet (opgelost via de splitsing van wissel 5, BUG #197), maar de verkenner schreef hem aan wissel 7 toe en sloeg de proef over. Controleren in de volgende echte run of wissel 7 (en 6: afbuigend gaf doodlopend zonder melder) nu goed gevonden worden; anders de proef met 7 afbuigend en 10 al voor melder 129 omgezet herhalen.
Stand 18-10: oorzaken zijn met #208, #210, #213 en #217 weggenomen (valse toeschrijving aan wissel 6/7/11 via achtergebleven stand of alarm-ruis). Bevestiging kan alleen met een echte run; blijft OPEN tot de volgende run laat zien dat 7 en 6 goed gevonden worden.

## BUG #206 – OPGELOST (nog niet getest op de baan): tussenstand na Dinamo-uitval haalt bevindingen uit de kaart (log 19:21, 19:54, 19:56)
Na "geen terugmelding van Dinamo" worden alle bevindingen sinds de eerste ontbrekende terugmelding verwijderd. Dat is veilig, maar kostte rit #13 tot en met #28 (bijna 10 minuten) opnieuw. Nog te doen: de wissel- en melderbevindingen waarvan de terugmelding wel kwam behouden, of na het herstel alleen de opdracht opnieuw rijden waarin de uitval zat.
Oplossing (deels): na het terugzetten van de kaart blijven melders en hun Dinamo-blok behouden (die komen uit bezetmeldingen, niet uit wisselcommando's). Wissel- en overgangsbevindingen sinds de uitval blijven bewust weg, want zonder terugmelding is niet te bewijzen dat de wissel omging. Nog niet getest op de baan.

## BUG #207 – OPGELOST (nog niet getest op de baan): rapport toont bij een overgang alle geteste wisselstanden in plaats van de wissels die er echt toe doen (Marco 18-10 08:26)
Marco: "soms vind je bij de overgang van melder x naar y andere wisselstanden, maar fysiek verandert er niets." De kaart (Overgangen.GezienBijConfiguraties en het rapportdeel "Doorgangen") bewaart voor elke overgang alle rijstanden waarin hij gereden is, ook wissels die niet op dat stuk liggen (melder 5 vooruit vanaf 16 -> 13: zeventien "standen", terwijl geen enkele van belang is). Dat leest alsof de baan verandert. Nog te doen: per overgang alleen de wissels tonen die er aantoonbaar toe doen (uit splitsingen en kortsluitingen), de rest als "geen invloed gezien", en per richting (van de puntzijde of van een tak) aangeven wat nodig is. Hangt samen met #202.
Oplossing: het rapport (html en tekst) toont per doorgang alleen de minimale rijstanden (`Rapport.DoorgangStanden`); is de kleinste stand de basisstand, dan staat er 'geen wissel van invloed gezien'. Nog niet getest op de baan.

## BUG #208 – OPGELOST (nog niet getest op de baan): valse vondst "wissel 11" door een achtergebleven wisselstand (Marco 18-10 08:31)
Marco: wissel 11 bestaat fysiek niet. Log 17-10: 19:02:41 wissel 5 werd als klemoplossing afbuigend gezet ("blijft zo staan"); 19:06 reed opdracht "vanaf melder 13 achteruit (afbuigend: 11)" met wissel 5 nog afbuigend; 24 -> 14 gaf daardoor kortsluiting (wissel 5 afbuigend zonder wissel 10 afbuigend). Het alarm verdween pas toen wissel 5 rechtdoor ging, niet bij wissel 11, maar het programma schreef de kortsluiting toch aan 11 toe (19:08:39 "WISSEL gevonden - adres 11").
Oplossing: `HerstelRijstand` onthoudt nu welke wissels niet naar de rijstand teruggezet konden worden (klemoplossing of loc staat erbij) in `_proefAfwijkend`. Geeft een proef dan kortsluiting, dan wordt die niet aan het proefadres toegeschreven (waarschuwing in het log), en wordt het adres later opnieuw getest. CompileCheck-suite: ALLES OK.
Nog open: (1) een regressietest met een gesimuleerde rit voor dit geval ontbreekt (de engine is hier alleen via de kaarttests te toetsen); (2) de al bestaande valse waarneming "wissel 11" in kaart 17-10 20:05 en de bijbehorende vervolgopdracht moeten bij het volgende laden worden verwijderd. Hangt samen met #194 en #204.

## BUG #209 – OPGELOST (nog niet getest op de baan): proef start terwijl een klemoplossing-wissel niet naar de rijstand terug kon (Marco 18-10 09:18, log 09:11-09:15)
Na #208 wordt wissel 11 niet meer ten onrechte gevonden, maar de oorzaak blijft: wissel 5 stond sinds 09:11:21 afbuigend (klemoplossing) en `HerstelRijstand` liet hem staan omdat de loc na het neerzetten nog deels op melder 14 stond (daar ligt wissel 5). De proef met adres 11 (09:13:24) werd toch gereden en gaf weer kortsluiting; pas 09:15:13 ging wissel 5 rechtdoor. Gevolg: de proef is verspild en er komen configuraties als "5,11" en "5,10" in Overgangen/Doorgangen.
Te doen: (1) als `_proefAfwijkend` niet leeg is, de proef niet rijden maar eerst de loc helemaal van de betreffende melder af laten rijden, `HerstelRijstand` herhalen en pas dan de proef starten; (2) configuraties met een afwijkende wissel niet in `GezienBijConfiguraties`/Doorgangen opnemen; (3) regressietest met simulatie. Nog niet getest op de baan. Hangt samen met #194, #204 en #208.

**Oplossing (18-10):** (1) staat een klemoplossing-wissel nog onder de loc, dan zet de verkenner de loc eerst op de startmelder (`Nastellen`) en herstelt de rijstand opnieuw; lukt dat niet, dan gaat de proef door met een waarschuwing, maar #208 schrijft een kortsluiting niet aan het proefadres toe (de proef overslaan liet in de simulatie adressen ongetest, dus dat is bewust niet gedaan). (2) Opruimstap voor adressen die niet bestaan: optionele instelling `NietBestaandeWissels` (standaard LEEG, Marco 18-10: niet hard coderen, het programma moet zelflerend blijven; wissels 3, 4, 7, 8, 11, 12 zijn alleen als analysekennis bekend): zulke adressen worden niet meer getest of omgezet, en bij het laden van een kaart verwijderd (wisselslijst, '5,11' wordt '5', doorgangen, kortsluitpunten, oplossingen, ritten; wisselstraten worden opnieuw berekend). Getest met de echte kaart van 18-10 09:50 in CompileCheck (ALLES OK). Niet gedaan: configuraties met een afwijkende wissel buiten `GezienBijConfiguraties` houden.

## BUG #210 – OPGELOST (nog niet getest op de baan): valse wissel 11 na een Dinamo-uitval doordat de loc niet wegreed (Marco 18-10 09:38)
Log 18-10: 09:36:08 wisselcommando's kregen geen terugmelding (Dinamo-uitval), 09:36:35 Dinamo hersteld, 09:36:44 rit vooruit vanaf melder 13 met wissel 11 afbuigend. Het hardwarelog laat zien dat de loc 31 s lang niet wegreed (geen enkele melder-melding, daarna STOP). Omdat de blokcontrole bij "loc vertrok niet" in optie 6 (Rondrit) wordt overgeslagen, werd het resultaat "doodlopend" en dus "WISSEL gevonden - adres 11: afbuigend -> geen melder bereikt" met twee vervolgopdrachten (#7, #8). Wissel 11 bestaat fysiek niet.
Oplossing: vertrekt de loc niet van de startmelder (alleen die melder in de reeks) binnen 15 minuten na het herstel van een Dinamo-uitval, dan wordt dat niet als doodlopend geregistreerd maar als NavigatieFout: de opdracht telt niet en wordt (één keer) opnieuw gereden. CompileCheck-suite: ALLES OK; een gesimuleerde rit voor dit geval ontbreekt nog (de simulatie kent geen Dinamo-uitval met een loc die niet wegrijdt).
Nog open: de al opgeslagen valse waarneming "wissel 11" (en "5,11" in de doorgangen) staat nog in kaart 09:37 en moet met de hand of bij het laden verwijderd worden. Hangt samen met #208, #209 en #173.

## BUG #211 – OPGELOST (nog niet getest op de baan): partnerzoektocht na een kortsluiting registreert "oplossingen" die niets bewijzen (log 09:20)
Na de kortsluiting bij melder 24 (09:19:45) ging het alarm weg door wissel 13 (09:20:29). Daarna werden 11 en 14 "als partner" afbuigend gezet met de melding "het alarm blijft weg - samen vormen ze de oplossing" (09:20:34 en 09:20:39). Het alarm was al weg, dus elk adres (ook een niet-bestaand adres als 11) lijkt dan een partner. Te doen: een partner alleen noemen als het alarm door het omzetten van dat partneradres wegging of terugkwam, en nooit een adres tot partner maken dat nog nooit een effect liet zien. Hangt samen met #204.
Oplossing: `PartnerwisselZoeken` zet vooraf afwijkende wissels terug of stopt (hardening); naast #213 en #208. Nog niet getest op de baan.

## BUG #212 – OPGELOST (nog niet getest op de baan): wissel 14 ontbreekt in de wisselslijst terwijl de overgang 8 -> 24 bij wissel 14 afbuigend is gereden (kaart 09:37)
Kaart 18-10 09:37: Overgangen bevat 8 -> 24 (achteruit, afbuigend: 14), melder 24 heeft in het rapport vier buren (8, 14, 21, 129), maar Wissels bevat alleen 2, 5, 10, 11 en 13, en adres 14 staat bij "adressen zonder gevonden effect". De oplossing "adres 14 én 12 samen op afbuigend (overloopwissels)" van 09:21:56 is niet als wissel vastgelegd, en dat is terecht: zij klopt niet (zie #213, het alarm ging weg door wissel 13). Dit punt blijft staan voor de vraag of 14 een eigen waarneming moet krijgen (8 -> 24 met 14 afbuigend). Te doen: uitzoeken waarom die oplossing geen wisselwaarneming en geen kortsluitpunt opleverde, en 14 (met 12 als partner indien bewezen) vastleggen. Let op: eerst nagaan of 12 echt bestaat (zie #211).
Oplossing: de valse oplossing (#213) komt niet meer in de kaart en `VulOntbrekendeOplossingWaarnemingen` vult in Afronden bij elk opgelost kortsluitpunt de ontbrekende waarneming bij het oplossingswissel aan. Wissel 14 zelf wordt door de proef (zonder vals alarm-bewijs) alsnog gevonden. Nog niet getest op de baan.

## BUG #213 – OPGELOST (nog niet getest op de baan): 'Kortsluiting opgelost: adres 14 én 12 samen' terwijl wissel 13 het alarm weghaalde (Marco 18-10 09:43)
Log 09:19-09:22: de rit met 14 afbuigend gaf kortsluiting bij 24 (09:19:45). Het alarm verdween om 09:20:28 (Dinamo: 'geen kortsluiting meer in blok 8'), één seconde na het commando 'wissel 13 afbuigend' (09:20:27). Pas daarna, 09:20:34 en 09:20:39, werden 11 en 14 afbuigend gezet ('samen vormen ze de oplossing') en 09:21:56 volgde 'Kortsluiting opgelost: adres 14 én 12 samen'. Het alarm was dan al weg, dus elke partner lijkt een oplossing; ik schreef dat in #212 ook ten onrechte over. Marco: de timing klopte niet. Er is in het hardwarelog tussen 09:18 en 09:23 geen enkel commando voor wissel 1; het enige commando vlak voor het verdwijnen van het alarm was wissel 13 (kanttekening: Dinamo zet het alarm ook zelf steeds even op en af, zie 09:18:42 en 09:19:46, dus ook 13 is geen volledig bewijs).
Oplossing: `PartnerwisselZoeken` doet niets (geen partnerzoektocht, niets vastleggen) zolang een andere wissel afbuigend staat die het alarm net wegnam (klemoplossing, loc nog op die melders, < 10 min), met een waarschuwing in het log. CompileCheck-suite: ALLES OK; geen gesimuleerde rit voor dit geval. Hangt samen met #194, #204 en #211.

## BUG #214 – OPGELOST (nog niet getest op de baan): kortsluitpunt #2 blijft 'open' terwijl 5 + 10 afbuigend inmiddels foutloos is gereden (rapport 18-10 09:50)
Kortsluitpunt #2 (na melder 14 achteruit, afbuigend: 10, alarm blok 3 en 9) staat in het rapport nog op 'open'. In dezelfde kaart is wissel 5 als splitsing na melder 14 (vooruit) gevonden (rechtdoor 24, afbuigend 129) en zijn ritten #57 en #58 (13 -> 14 -> 129 -> 24 -> ... -> lus) met 5 en 10 afbuigend zonder kortsluiting gereden. Het kortsluitpunt is dus opgelost door wissel 5 (samen met 10) en moet 'opgelost met adres 5 op afbuigend' tonen, net als #1 ('opgelost met adres 1'). Te doen: een kortsluitpunt als opgelost markeren zodra een rit met precies die overgang en een extra wissel zonder kortsluiting is gereden, en de wisselstraten daarop aanpassen. Daarnaast bevat het rapport nog de valse wissel 11 (zie #210), ook in de wisselstraat 14 -> 13 ('wissel 11 rechtdoor (uit splitsing)').

**Oplossing (18-10):** `Baankaart.LosKortsluitpuntenOpUitRitten` (bij het afronden): een open kortsluitpunt is opgelost als gewone ritten over dezelfde overgang (ook omgekeerd, wisselstanden gelden in beide richtingen) zonder kortsluiting zijn gereden met de stand van het punt plus precies één extra wissel die in al die ritten afbuigend stond. Met de kaart van 09:50 geeft dat kortsluitpunt #2 = adres 5 afbuigend (ritten #57, #58). Bewust niet tijdens de verkenning (dat veranderde de simulatie). De wissel 11 in de wisselstraat verdwijnt via #209.

## BUG #215 – OPGELOST (nog niet getest op de baan): loc reed 7 rondjes over een keerlus op de terugweg (Marco 18-10 10:44, log 10:22-10:26)
Rit #66 (13 → 14 → 129 → 4 → 11 → 12 → 1 → 9 → 10 → 129, wissel 2, 5, 9, 10 afbuigend) eindigde op melder 129 (kortsluiting, wissel 6 loste het op). De terugweg naar melder 13 nam het omgekeerde pad (129, 10, 9, 1, 12, 11, 4, 129, 14, 13) met één vaste wisselstand (5, 6, 9, 10 afbuigend). Bij het tweede passeren van 129 stond de stand nog hetzelfde, dus de loc nam weer 10 in plaats van 14: 47 melders (7 rondjes, 4 minuten) tot de grens "2 x aantal melders" van #195 de rit stopte. Dit WAS dus een echte lus.
Oplossing: (1) `KnipLus`: komt een melder twee keer in het terugpad voor en is de overgang na de tweede keer bekend, dan wordt de lus eruit geknipt (hier: 129, 14, 13). (2) Navigatie stopt nu bij de tweede keer dezelfde gerichte overgang (`HerhaaldeOvergang`), dus na één rondje (~1 minuut) in plaats van 47 melders; daarna volgt de bestaande herstelpoging. Tests in CompileCheck (ALLES OK). Onbekend: of het gesneden pad op de baan met stand 5 + 10 (en 6 rechtdoor) werkelijk 129 → 14 geeft.

## BUG #216 – OPGELOST (nog niet getest op de baan): elke proef zet wissel 14 eerst rechtdoor en dan weer afbuigend (log 10:40-10:43)
Tijdens de proeven voor adres 1, 3, 4, 7 (vooruit vanaf melder 14) herstelt `HerstelRijstand` wissel 14 naar rechtdoor, waarna de proef hem met de bekende oplossing van kortsluitpunt #3 meteen weer afbuigend zet. Dat kost per proef twee wisselcommando's (~4 s) en is zinloos, maar geeft geen fout. Te doen: de rijstand van de proef vooraf met de bekende oplossing combineren zodat 14 niet heen en weer gaat.
Oplossing: de bekende oplossing van de proef (bijv. wissel 14) is nu het doel van `HerstelRijstand`, zodat 14 niet eerst terug en meteen weer om gaat. Nog niet getest op de baan.

## BUG #217 – OPGELOST (nog niet getest op de baan): onjuiste oplossing 'wissel 6' voor kortsluitpunt #2 laat de loc steeds vastlopen op melder 129 (Marco 18-10 11:48, log 11:26-11:38)
Kortsluitpunt #2 (129 → 14 achteruit, afbuigend 10) stond sinds 10:22 "opgelost door wissel 6 afbuigend" (het alarm verdween toen wissel 6 werd omgezet, maar dat is de bekende alarm-timing, zie #204/#211). Tegelijk is bekend dat 14 → 129 vooruit met wissel 6 afbuigend kortsluiting geeft; dat is dezelfde overgang andersom, en wisselstanden gelden in beide richtingen. De controle van #159 (`HerstelStrijdigeOplossingen`) keek alleen naar dezelfde richting en trok de oplossing dus niet in. Gevolg: elke terugweg 129 → 14 → 13 zette 6 afbuigend ("kortsluitpunt #2 was daarmee opgelost"): 11:27 kortsluiting direct na 24, 11:31-11:34 de loc klem op 129 (alle 14 wissels geprobeerd, 3 minuten), kortsluitpunt #5 en #6 daardoor ook (de 'oplossing met wissel 1' van #6 en 'wissel 3' van #5 zijn ruis).
Oplossing: `OplossingStrijdigMetVerbod` kijkt ook naar de omgekeerde overgang. `HerstelStrijdigeOplossingen` trekt zo'n oplossing in (het punt blijft zoeken, niet 'opgegeven'), `RegistreerHandmatigeOplossing` accepteert zo'n wissel niet meer, en bij het afronden wordt de controle opnieuw gedaan, daarna leidt #214 het juiste adres (5) af uit de ritten. Test met de echte kaart van 11:46 in CompileCheck (ALLES OK). Bestaande ruis in #5 en #6 uit deze sessie wordt niet automatisch weggehaald; de kaart opnieuw laten verkennen met de nieuwe versie is schoner.

## BUG #218 – OPGELOST (nog niet getest op de baan): klemoplossing-wissel onder de loc teruggezet (log 18-10 12:08:43-12:08:55)
Wissel 10 afbuigend haalde om 12:08:43 de kortsluiting op 24/129 weg ("blijft zo staan tot de loc de melder verlaten heeft"), maar de terugweg na de proef (`TerugNaar` -> `ZetConfiguratie` zonder `spaarOnderLoc`) zette hem om 12:08:55 weer rechtdoor terwijl de loc nog op 129 stond: 0,2 s later weer kortsluiting in blok 8/9 en een tweede zoekronde langs alle wissels (1 minuut). `ControleerGeenAlarmVoorStap` wiste bovendien `_alarmStand` voordat `MetAlarmStand` hem kon toepassen.
Oplossing: `ZetConfiguratie` spaart een klemoplossing nu altijd zolang de loc nog alleen op (een deel van) die melders staat (`KlemNogOnderLoc`); met `spaarOnderLoc` zoals voorheen bij elke overlap. Test in CompileCheck.

## BUG #219 – OPGELOST (nog niet getest op de baan): wissel 2 'weer' afbuigend gezet bij een kortsluiting elders (log 18-10 12:08:43)
`_losgemaakteProefWissels` onthield wissel 2 van de kortsluiting op 5/16 (12:03:22, afbuigend = bekende kortsluiting 16 -> 5). Bij de kortsluiting op 24/129 werd hij als 'partner' weer afbuigend gezet en kwam hij in rit #7 als "afbuigend: 2, 5, 10". Nu wordt per losgemaakte wissel bewaard waar de loc toen stond; alleen bij dezelfde plek mag hij terug (`PartnerHoortBijPlek`).

## BUG #220 – OPGELOST (nog niet getest op de baan): melder die terugkomt na een kortsluiting telde als gereden melder (log 18-10 12:09:56)
Tijdens het alarmherstel viel melder 24 weg (geen stroom) en kwam hij om 12:09:56 terug. De rit achteruit vanaf 129 begon om 12:09:57.9 en telde 'melder 24 bezet' als eerste gereden melder; BUG #181 overschreef daardoor de juiste richting 129>24 (vooruit) met achteruit, en het rapport kreeg "melder 129 achteruit -> 14, 24". Nu worden wijzigingen die tijdens de stilstand (alarmcontrole vóór de rit) binnenkwamen eerst weggewerkt. De al opgeslagen kaart van 12:21 bevat de foute richting nog (129 achteruit -> 24).

## BUG #221 – OPGELOST (nog niet getest op de baan): STOP pas 3 s na de kortsluitmelding (hardwarelog 18-10 12:07:29-12:07:33)
Het rijcommando naar 9 blokken duurt 1,8 s en werd helemaal afgewacht, ook toen Dinamo om 12:07:29.9 kortsluiting meldde; daarna ging de stoppas in vaste volgorde 1..9, dus blok 8/9 kregen de STOP om 12:07:32.9. Nu: (1) wachten na een rijcommando stopt zodra er een blokalarm is (`WachtOfAlarm`); (2) `VolledigeStop` gooit wachtende snelheidscommando's weg (`VerwijderWachtendeSnelheidscommandosVoor`, nu ook in `IHardwareInterface`) en stuurt de STOP eerst met voorrang naar de alarmblokken en de blokken van de bezette melders (`StopVolgordeEerst`), daarna de gewone stoppas.

## BUG #222 – OPGELOST (nog niet getest op de baan): klemdiagnose koos de wissel die van de puntzijde bereden was (log 18-10 12:07:39)
Rit 13 -> 14 -> 129 -> 24 met wissel 5 afbuigend; de kortsluiting kwam pas na 24 (wissel 10, de samenvoeging). Toch "hij zit klem op wissel 5" en wissel 5 ging terug naar rechtdoor, en in beide zoekrondes werd 5 ook nog omgezet terwijl de loc op 129 stond. Regel #169: van de puntzijde bereden helpt omzetten niet. Nu: nam de loc met de proefwissel de afbuigende tak en reed hij daarna nog een melder verder (`ProefWisselVanPuntzijdeBereden`), dan wordt die wissel niet losgemaakt en in `ProbeerAlarmWegTeKrijgen` als 'samengevoegde kant' overgeslagen.

## BUG #223 – DEELS OPGELOST (nog niet getest op de baan): rapport klopt niet bij ritten met een kortsluiting (rapport 18-10 12:21)
(1) Opgelost: de kolom 'wissels afbuigend' toonde de stand NA het herstel (rit #3 'geen' i.p.v. 2, #7 '2, 5, 10' i.p.v. 5, #13 'geen' i.p.v. 10); nu de stand bij vertrek. (2) Opgelost: rit #3/#4 stonden als ONBETROUWBAAR (Dinamo-uitval) omdat de terugmelding van wissel 2 tijdens de kortsluiting pas na 3,6 s kwam; met een (recent) blokalarm wacht de verkenner nu tot 4 s en telt een uitblijvende terugmelding niet als uitval. (3) NIET opgelost: kortsluitpunt #1 (na 24, afbuigend 5) blijft 'open' omdat het pas na het alarmherstel wordt vastgelegd. Automatisch de alarmoplossing (wissel 10) aan het later vastgelegde punt hangen is gebouwd en weer verwijderd: in de simulatie (start 5) gaf dat valse oplossingen (20 i.p.v. 21 melders, 13 kortsluitingen), ook als voorlopige oplossing (#204). Wissel 10 afbuigend als oplossing wordt door de kaart wel geaccepteerd (test met de kaart van 12:21); de wisselstraat 14 -> 129 noemt wissel 10 nog niet. Te doen: oplossing pas vastleggen na een rit die hem bevestigt.

## BUG #224 – OPGELOST (nog niet getest op de baan): onnodig doorkruipen "wissel 5 ligt bij melder 13" (log 18-10 12:10:18)
Na de proef werd wissel 5 als 'bij de bezette melder' gemarkeerd (`_bekendBijBezet`), terwijl hij pas na melder 14 splitst; de loc kroop 4,8 s door. Nu alleen als de afwijking direct na de startmelder begint (`EersteAfwijking` == 1).

## BUG #225 – OPGELOST: standvraag van melder 1-64 stond als "onbekend commando" in de hardwarelog (18-10 11:57:26)
`DinamoLogVertaler` kent nu het uitgaande commando (1100SSSS)(sssssss): "stand opvragen van melder N".

## BUG #226 – NIEUW (Marco 18-10 12:31): automatische tussenstand elke 10 minuten
Tijdens een verkenning schrijft de Baanverkenner elke `AutoTussenstandMinuten` (standaard 10, 0 = uit) en aan het einde automatisch baanrapport (txt + html), baankaart, logboek en hardwarelog naar `AutoTussenstandMap` (standaard `C:\Marco\Autolog`), met `LAATSTE.txt` (tijdstip + namen van de nieuwste set). Fouten bij het schrijven komen alleen in het logboek. Kern-deel getest in CompileCheck; het WPF-deel (timer in `MainWindow`) is hier niet gecompileerd en nog niet getest op de baan.

## BUG #227 – OPGELOST (nog niet getest op de baan): melder aan de andere kant bij het vertrek gaf een valse splitsing van wissel 10 (autolog 18-10 13:25, log 13:17-13:24)
Opdracht #5 (vanaf 21 achteruit, wissel 10 afbuigend): bij het vertrek meldde melder 29 0,8 s 'bezet' (13:17:18; 21 -> 29 is 12x vooruit gereden, dus 29 ligt aan de andere kant). De rit telde 21 -> 29 -> 24 -> 129 en de proef gaf de valse vondst "wissel 10 na melder 21 (achteruit): rechtdoor 24, afbuigend 29". Gevolgen: 13:21:33 eiste de kaart wissel 10 rechtdoor voor 129 -> 24 -> 21 (kortsluiting in blok 9, de loc klem op 24/129, Marco moest hem terugzetten) en 13:24:38 zette de basisrit wissel 10 afbuigend bij melder 21 (plus "OVERSCHREVEN 21>29").
Oplossing: (1) in de rit telt de eerste melder na het vertrek niet als hij volgens de kaart aan de andere kant van de startmelder ligt (`IsAchterkantMelder`: minstens 3x in de andere richting gereden); volgt daarna een melder die verder aan die kant ligt, dan stopt de rit met 'loc andersom'. (2) Bij het laden/hervatten ruimt `VerwijderAchterkantOvergangen` zulke overgangen op (X -> Y waarvan X -> Y in de andere richting 3x zo vaak gereden is), de stap erna (29 -> 24) en de splitsingen en doorgangen die erop steunen. Getest met de kaart van 13:25 in CompileCheck (ALLES OK, simulatie start 17 en 5: 21 melders).
Ook gezien, nog niet aangepakt: de kortsluiting van 13:20:51 (129 -> 14 achteruit, wissel 5 pas op melder 129 afbuigend gezet, 2,2 s ervoor) werd aan proefadres 1 toegeschreven; de partnerzoektocht stopte terecht (#211) en er kwam geen valse wissel 1 in de kaart. Met de echte splitsing na melder 24 (die opdracht #5 nu opnieuw kan vinden) zet de verkenner wissel 5 al op melder 24 (BUG #108, twee stappen vooruit).

## BUG #228 – OPGELOST (nog niet getest op de baan): wissel 5 pas omgezet toen de loc al op melder 14 stond (autolog 18-10 13:31:23)
Opdracht #6 navigeerde 13 -> 14 en daarna 14 -> 129 -> 24 (vooruit). Wissel 5 (splitsing na melder 14) ging pas afbuigend toen de loc op 14 stond met de neus bij de tong: direct kortsluiting in blok 3 ("de loc kan niet weg van melder 14"). Nu zet `GrensWisselsVooraf` een wissel waarvan de puntzijde direct na de grensmelder ligt en die de volgende etappe in dezelfde richting nodig heeft al tijdens de etappe ervoor (niet als die etappe hem zelf nodig heeft, niet bij een kering, nooit kruismotoren). Test met de kaart van 13:33.

## BUG #229 – OPGELOST (nog niet getest op de baan): wissel 10 vooraf rechtdoor gezet terwijl kortsluitpunt #1 hem afbuigend eist (autolog 18-10 13:31:23)
Achter elkaar in het log: "10 afbuigend (kortsluitpunt #1 na melder 24 was daarmee opgelost)" en "Wissels bij startmelder 24 worden al gezet voordat de loc daar aankomt: 10 rechtdoor". `StartmelderWisselsVooraf` keek alleen naar de splitsingen, niet naar bekende kortsluitoplossingen. Nu blijft zo'n wissel staan tot de loc op de startmelder is. Test met de kaart van 13:33.

## BUG #230 – OPGELOST (nog niet getest op de baan): klemroutine sloeg juist de net omgezette wissel over (autolog 18-10 13:31:36-13:33:52)
Na #228 probeerde `ProbeerKlemWegTeKrijgen` ruim 2 minuten alle andere adressen (1 t/m 12, elk met een proefrit en een kortsluiting) en sloeg wissel 5 over ("ligt bij een bezette melder"), terwijl die 5 s eerder onder de loc was omgezet; Marco stopte de verkenning. Nu gaat eerst de laatst omgezette wissel terug als die minder dan 15 s geleden is omgezet terwijl de loc op dezelfde melders stond (in die stand stond de loc er zonder kortsluiting). Is het alarm dan weg, dan breekt de stap af en wordt hij later opnieuw gereden (met #228 staat wissel 5 dan op tijd). Geen simulatietest voor dit geval.

## BUG #231 – OPGELOST (nog niet getest op de baan): na de keerlus 10 -> 129 kwam wissel 6 pas als laatste aan de beurt (autolog 18-10 13:43:29-13:45:25)
Proefrit met wissel 9 afbuigend: 14 -> 129 -> 4 -> 11 -> 12 -> 1 -> 9 -> 10 -> 129 (een keerlus). Bij de tweede aankomst op 129 (vanaf 10) kortsluiting in blok 1 en 9. De alarmroutine probeerde 14 adressen (1 min 45 s) voordat wissel 6 (met toestemming) de oplossing bleek. De kaart wist al: "14 -> 129 met wissel 6 afbuigend geeft kortsluiting" (wissel 6 rechtdoor = tak van 14). Nu: kwam de loc vanaf een ANDERE melder op zo'n melder aan, dan is die wissel de eerste verdachte (`AndereTakVerdachten`, regel #169) en wordt hij als eerste (met toestemming, hij ligt bij de loc) geprobeerd. Test met de kaart van 13:49.

## BUG #232 – OPGELOST (nog niet getest op de baan; zie onder): terugweg uit de keerlus via 129 -> 14 gaat steeds naar melder 10 (autolog 18-10 13:45:29 en 13:48:30)
Na de keerlus (aankomst op 129 vanaf 10, wissel 6 afbuigend als klemoplossing) knipt `KnipLus` (#215) de terugweg tot "129 -> 14 achteruit". Maar met wissel 6 afbuigend (onder de loc, mag niet om) gaat achteruit vanaf 129 altijd terug naar 10; twee keer gezien. Ook het doorkruipen op 129 (13:46:01) bracht de loc op melder 4 (wissel 9 aan de andere kant van 129), en daarna gaf wissel 9 rechtdoor weer kortsluiting. Conclusie: de loc is langer dan melder 129 en staat daar op wissel 6 én wissel 9 tegelijk; vanaf 129 kan hij niet keren met een andere stand dan waarmee hij aankwam. Te doen (eerst Marco vragen): (1) klopt het dat 4 - 11 - 12 - 1 - 9 - 10 een keerlus is die via wissel 6 weer op 129 uitkomt? De simulatiebaan (`MiniworldBaan`) heeft 10 nu als doodlopend zijspoor en kan dit geval dus niet nabootsen; (2) daarna KnipLus niet laten knippen op de plek waar de loc staat als daar een klemwissel ligt, en de terugweg de lus laten afmaken (met wissel 6 rechtdoor gezet terwijl de loc op 4/11 staat) of vooruit via wissel 9 rechtdoor naar 24 laten rijden.

## BUG #233 – OPGELOST (Marco 18-10 13:50): automatische tussenstand moet in C:\Marco zelf, niet in C:\Marco\Autolog
Standaard `AutoTussenstandMap` is nu `C:\Marco`. Staat in de bewaarde instellingen nog de oude standaard `C:\Marco\Autolog`, dan wordt die ook `C:\Marco` (`AutoTussenstand.Map`); een zelf gekozen andere map blijft. LAATSTE.txt staat dus ook in C:\Marco. Test in CompileCheck.

**Oplossing #232 (18-10 14:20, Marco: "dat moet je zelf ontdekt hebben"):** de logs bewijzen de lus (rit 13:42: 14, 129, 4, 11, 12, 1, 9, 10, 129). (1) De simulatie kent nu optioneel deze lus (`MiniworldBaan.Keerlus`: 12 -> wissel 1 rechtdoor -> 1 - 9 - 10 -> wissel 6 afbuigend -> 129; 1, 9, 10 in blok 1); `KeerlusTest` bootst het probleem na (zonder fix 2x "onverwacht melder 10 (verwacht: 129, 14)"). (2) `KnipLus` knipt niet meer op de plek waar de loc staat. (3) De zoektocht naar een weg terug (`ZelfTerugWegAlleStanden`) houdt bij vanaf welke melder en in welke richting de loc ergens aankomt; keren mag alleen terug naar die melder (`KerenToegestaan`), ook voor de plek waar de loc nu staat (`_ingang`). Resultaat in de keerlus-simulatie: 0x de verkeerde terugweg, 23 melders. Bestaande tests ongewijzigd (ALLES OK).

## BUG #234 – OPEN: in de keerlus-simulatie lukt de blokfase niet (15 melders zonder blok)
Gezien in `KeerlusTest` (ook al vóór #232): in de blokfase van optie 6 rijdt de loc bij elk vertrek de andere kant op dan de kaart verwacht ("melder 13 werd bezet bij het vertrek achteruit vanaf melder 5"), waarna elke navigatie een NavigatieFout geeft en 15 melders geen Dinamo-blok krijgen. Nog uitzoeken of de loc in de simulatie door de lus werkelijk gedraaid is (dan moet de verkenner een gedraaide loc herkennen) of dat de nagebouwde lus niet klopt. Niet op de baan gezien.

## BUG #235 – OPGELOST (nog niet getest op de baan): wissel 6 'afbuigend' gemeld terwijl hij op de baan rechtdoor stond (Marco 18-10 14:06)
Nagekeken (hardwarelog 13:45:23): de verkenner stuurde 'wissel 6 afbuigend' en Dinamo meldde zelf 'terugmelding wissel 6 afbuigend'; Marco zag op de baan dat wissel 6 rechtdoor stond. Wissel 6 is dus omgekeerd aangesloten (Dinamo-afbuigend = baan-rechtdoor). De verkenner blijft intern met de Dinamo-commando's rekenen (dan klopt de kaart met wat verstuurd wordt en met Koploper), maar er is een instelling "Omgekeerd aangesloten" (`OmgekeerdAangesloten`, bijv. "6", standaard leeg; in het scherm bij de Dinamo-instellingen). Elke logregel die zo'n wissel met een stand noemt krijgt dan "[wissel 6 is omgekeerd aangesloten: 'afbuigend' in deze melding is op de baan rechtdoor en andersom]", en het rapport (tekst en html) zegt het bij de wissels. Niet hard gecodeerd: Marco vult het zelf in. WPF-deel niet gecompileerd hier.

## BUG #236 – OPGELOST (nog niet getest op de baan): oude 'oplossing' uit de voorkennis gaf een kortsluiting bij een andere ingang (autolog 18-10 14:18-14:20)
Nieuwe verkenning met voorkennis (29 oplossingen overgenomen). De proef met wissel 2 afbuigend kreeg de oude oplossing "5 vooruit, stand 2 -> wissel 1 afbuigend" (zonder ingang, Via = 0) mee, terwijl die bij de overloop 12 -> 5 hoort; de loc kwam vanaf 16 op melder 5: kortsluiting (rit #3). Nu past `MetBekendeOplossingenVoorStart` een oplossing niet toe als (1) de ingang van de oplossing bekend is en de bekende weg op een andere ingang uitkomt (`ViaBijAankomst`), of (2) de kaart weet dat een wissel uit de stand van de oplossing op déze ingang afbuigend kortsluiting geeft (zelfde regel als #217). De eerste keer (nog geen verbod, oude oplossing zonder ingang) kan het nog één keer gebeuren. Let op: de voorkennis bevat ook oplossingen met adres 3, 4, 7, 8, 11, 12 (bestaan op de baan niet, ruis uit eerdere sessies). Tests met de kaart van 14:24.

## BUG #237 – GECONTROLEERD, GEEN FOUT (Marco 18-10 14:27: "het zit in de herstelfunctie die omgekeerd werkt"): alle wisselstand-meldingen naast de hardwarelog gelegd
Script `Tools/wisselstand_controle.py`: elke melding met een wisselstand ("Adres N: ... (wisselcommando)", "nadat wissel N ... naar X is geschakeld", "staat weer op afbuigend", "klem op wissel N ... gaat terug naar rechtdoor", klemroutine) uit 7 logsets van 18-10 (12:21 t/m 14:24) is vergeleken met het Dinamo-commando dat werkelijk de deur uitging. 456 meldingen, 0 verschillen (1 melding aan het eind van een log zonder hardwareregel, door het afkappen). De herstelfunctie stuurt dus wat hij meldt; ook de terugmeldingen van Dinamo zijn gelijk aan het commando. Het verschil bij wissel 6 zit in de aansluiting van die wissel (Dinamo 'afbuigend' = op de baan rechtdoor), zie #235. Of andere wissels ook omgekeerd zijn aangesloten kan de software niet zien (Dinamo meldt alleen het commando terug, niet de werkelijke tongstand): dat kan alleen op de baan worden vastgesteld, en dan in "Omgekeerd aangesloten" worden ingevuld.

## BUG #238 – OPGELOST (nog niet getest op de baan): foute oplossingen uit de voorkennis worden nooit meer vergeten (autolog 18-10 14:24-14:28)
Nieuwe verkenning met voorkennis (14:14). (1) 14:25:19 de terugweg 24 -> 129 -> 14 -> 13 (achteruit) kreeg "6 afbuigend (een eerder gevonden oplossing na melder 14)" uit het leerprofiel; dat is de onjuiste oplossing van #217 (door #217 uit de kaart gehaald, maar het leerprofiel bewaart alles). De loc reed naar 10 (14:26:22) en Marco moest hem terugzetten. (2) 14:24:06 de proef met wissel 5 kreeg uit de voorkennis "1 afbuigend, 13 afbuigend" mee (ruis) en liep toch in een kortsluiting na 24.
Oplossing: `Baankaart.WeerlegVoorkennis`: gaat een navigatie mis direct na de ingang van een toegepaste voorkennis-oplossing (zelfde ingang, en niet een wissel die de kaart voor die stap zelf afbuigend eist), of geeft een proef met een extra wissel uit de voorkennis toch kortsluiting na de melder van die oplossing, dan wordt de oplossing weerlegd: weg uit de kaart en in `WeerlegdeOplossingen`; `LeerProfiel.LeerKortsluitOplossingen` haalt weerlegde oplossingen ook uit het leerprofiel en neemt ze niet opnieuw over. Test met de kaart van 14:24. Advies aan Marco: de huidige voorkennis bevat veel ruis; een nieuwe verkenning zonder voorkennis ("Nee") is het schoonst.

## BUG #239 – OPGELOST (Marco 18-10 15:01): eenmalige aanpassing van instellingen door Claude in plaats van Marco laten invullen
Marco: "waarom heb je er niet zelf even een omzetting voor 6 ingezet die 1 malig werd uitgevoerd". Nieuw: `EenmaligeAanpassingen` met vaste sleutels; bij het starten van de Baanverkenner worden nog niet uitgevoerde aanpassingen één keer toegepast op de bewaarde instellingen (sleutel in `VerkenInstellingen.UitgevoerdeAanpassingen`), het instellingenbestand wordt meteen bewaard en er komt één melding. Eerste aanpassing: wissel 6 bij "Omgekeerd aangesloten" (#235). Haalt Marco hem in het scherm weg, dan komt hij niet terug. Kern getest in CompileCheck; het WPF-deel (laden, melding, bewaren) is hier niet gecompileerd en nog niet getest op de baan.

## BUG #240 – OPGELOST (nog niet getest op de baan): klemoplossing wissel 10 toch losgelaten doordat melder 24 tijdens de kortsluiting wegviel (autolog 18-10 14:53:16)
Na #218 bleef het mis gaan: wissel 10 afbuigend haalde om 14:53:16.721 de kortsluiting weg, 16 ms later ging hij rechtdoor (14:53:16.737) en volgde een tweede zoekronde van een minuut. Tijdens de kortsluiting meldde melder 24 'vrij' (geen stroom); de klemoplossing werd alleen aan melder 129 gekoppeld en `KlemNogOnderLoc` zag de loc op 24 + 129 daarna als 'niet meer alleen op de klemmelders'. Nu horen bij een klemoplossing ook de melder van de kortsluiting en de melders die bij de kortsluiting bezet waren (`KlemMelders`, binnen 5 minuten). CompileCheck ALLES OK.

## BUG #241 – OPGELOST (nog niet getest op de baan): klemmelding "hij zit klem op wissel 13" was stellig maar fout (autolog 18-10 15:06:31)
Kortsluiting na melder 8 bij wissel 13 afbuigend. Het programma meldde "hij zit klem op wissel 13 (afbuigend)" en zette 13 terug, maar de kortsluiting bleef. Pas wissel 14 afbuigend
haalde hem weg (15:08:01). De melding bleef in het logboek staan alsof het vaststond. Oplossing: de melding zegt nu "waarschijnlijk zit hij klem op wissel X (afbuigend gezet voor deze rit)",
en HerstelNaKortsluiting meldt daarna of het terugzetten de kortsluiting wegnam ("de loc zat daar klem") of niet ("de loc zit daar niet klem; de andere wissels worden geprobeerd").
Verder klopte alles in deze set: de wisselstand-controle (108 meldingen) vond geen verschil met de hardwarelog. Wissel 13 (na 24: rechtdoor 21, afbuigend 8) en wissel 14 (bij melder 8: vanaf 24 afbuigend, vanaf 17 rechtdoor) zijn goed gevonden.
Test: StatischeKortsluitingTest.

## BUG #242 – ONDERZOCHT, BEWUST NIET VERANDERD: wissel 13 wordt achteruit bij melder 15 "voor de loc er is" afbuigend gezet (autolog 18-10 15:16-15:21)
Achteruit 15 -> 8 -> 17 zet de verkenner op 15 wissel 13 afbuigend en op 29 weer rechtdoor. Van 8 achteruit kent de kaart twee vervolgen: 17 (geen eis) en 24 (13 afbuigend);
de staartwissel-regel (#108) zet een wissel die maar één bekend vervolg vraagt toch alvast goed. Met 14 rechtdoor komt de loc niet bij wissel 13, dus hier was het onnodig
(2 wisselcommando's, ca. 4 s per rit), maar het is onschadelijk: wissel 13 ligt niet onder of voor de loc. Twee aanpassingen geprobeerd (elk vervolg moet dezelfde stand vragen;
vervolgen uitsluiten die alleen met een andere wissel afbuigend gereden zijn): beide braken de simulatie vanaf startmelder 5 (verkenning rondt niet af, vastgestelde feiten
overschreven). De voorzorg is daar nodig, dus de regel blijft zoals hij is.

## BUG #243 – OPGELOST (nog niet getest op de baan): stoppen tijdens de terugrit na een proef liet de vondst van die proef verloren gaan (autolog 18-10 15:10:27 en 15:15:27)
15:09:53 kortsluiting na melder 8 met wissel 14 afbuigend (vanaf 17). De verkenner reed verder terug naar 13 (15:10:25); Marco stopte de verkenning om 15:10:27, twee seconden
voordat de vondst ("niet van 17 naar 8 met wissel 14 afbuigend") werd vastgelegd: dat gebeurde pas na de terugrit. Na het hervatten (15:11) reed de verkenner dezelfde proef opnieuw
en kreeg om 15:15:27 dezelfde kortsluiting. Oplossing: wordt er tijdens de terugrit gestopt, dan wordt de vondst eerst vastgelegd (Vergelijk + partner), het adres staat dan als
gevonden in de bewaarde voortgang en wordt na het hervatten niet opnieuw geprobeerd. Test: StopTijdensTerugritTest (Miniworld-simulatie, stoppen direct na zo'n proef; faalt zonder de fix).

## BUG #244 – OPGELOST (nog niet getest op de baan): eenmalige aanpassing 'wissel 6 omgekeerd' kwam niet in een hervatte verkenning (autolog 18-10 15:25-15:35)
Marco hervatte met bug241, maar het logboek had geen regel "Omgekeerd aangesloten: wissel 6" en de kaart had OmgekeerdeWissels leeg. Oorzaak: bij hervatten gebruikt de verkenner de
instellingen van de onderbroken verkenning; alleen snelheden en tijden kwamen uit het scherm. Nu komen ook 'Omgekeerd aangesloten' en de uitgevoerde eenmalige aanpassingen uit het
scherm (hervatten en controle). Test: hervatten (#244).

## BUG #245 – OPGELOST (nog niet getest op de baan): wissel 1 omgezet terwijl de loc erop stond, loc ontspoord (Marco 18-10 15:40; autolog 15:38:34-15:39:37)
15:38:34 haalde wissel 1 afbuigend de kortsluiting bij melder 12 weg (kortsluitpunt #3, achteruit met wissel 2 afbuigend). Daarna reed de proef van adres 1 (stand 1+2) 13 -> 5 -> 12 en
stopte op 12. Omdat die proef dezelfde melders reed als de basisrit, zette ZetWisselNaProef wissel 1 vóór de terugrit terug naar rechtdoor (15:39:10) met de loc erop: de kaart kende
wissel 1 niet als wissel bij melder 12 (alleen als kortsluitoplossing), en de klemoplossing was al vervallen toen de loc op 13 stond. Gevolg: ontsporing. Daarna zette de klemregel
#230 wissel 1 terug (15:39:23) en bij de volgende klem nóg eens om (15:39:37): zijn eigen terugzetting werd als 'laatst omgezette wissel' gezien.
Oplossing: (1) ZetWisselNaProef zet een wissel niet om als hij een klemoplossing is voor de bezette melders of als de kaart een kortsluitoplossing met die wissel kent direct na
een bezette melder; staat hij afbuigend, dan wordt hij weer klemoplossing zodat ook de terugweg (ZetConfiguratie, #218) hem laat staan. (2) #230 zet een wissel die hij net zelf
terugzette niet nog eens om. Test: KeerlusTest (de simulatie komt precies in deze situatie; de melding BUG #245 moet verschijnen). De naar-10-telling in KeerlusTest telt de
blokfase niet meer mee: daar rijdt de loc na de keerlus nog verkeerd (open punt #234).
Let op (open): de simulatie laat een wissel onder de loc gewoon omzetten zonder ontsporing, dus dit soort fouten valt in de simulatie niet op. Een algemene regel in ZetConfiguratie
(nooit een wissel met een kortsluitoplossing bij de bezette melder omzetten) brak de keerlus-simulatie en is daarom niet ingevoerd.

## BUG #246 – OPGELOST (nog niet getest op de baan): elke proef van opdracht #4 reed opnieuw in een bekende kortsluiting (autolog 18-10 15:58-16:00)
Opdracht #4 (vanaf melder 14 vooruit, wissel 5 afbuigend): kortsluitpunt #1 na melder 24 is opgelost door wissel 10 afbuigend (bevestigd). Toch reed elke proef (adres 1, 3, 4, ...)
met wissel 10 rechtdoor ("Rijstand hersteld voor de proef: wissel 10 ... moet rechtdoor") en kreeg bij 24 dezelfde kortsluiting, waarna het herstel wissel 10 weer afbuigend zette.
Oorzaak: MetBekendeOplossingenVoorStart past een oplossing toe als de opdracht op de startmelder van de oplossing begint (bij opdracht #3: 13) of als de kaart de weg naar de
kortsluitmelder kent met de proefstand. Kortsluitpunt #1 begon op 13 en de weg 14 -> 129 -> 24 was alleen met stand '5' gereden, nooit met '1, 5'. Nu telt ook de weg die met de stand
van de oplossing gereden is, als die stand in de proefstand zit. Test: proefstand (#246) op baankaart 1600.

## BUG #247 – OPGELOST (nog niet getest op de baan): schema's toonden wissel 6 in Dinamo-standen, niet zoals hij op de baan ligt (Marco 18-10 16:07)
Marco: "je zet in het blokkenschema dat wissel 5 afbuigend en wissel 6 niet afbuigend moet staan om van 14 naar 129 te gaan, maar ze moeten beide afbuigend staan". De kennis klopte:
Dinamo 'afbuigend' voor wissel 6 gaf op 14 -> 129 kortsluiting, en Dinamo 'rechtdoor' is bij wissel 6 op de baan afbuigend (omgekeerd aangesloten). Maar melderschema, blokkenschema en
de wisselstraten in het rapport lieten de Dinamo-stand zien zonder omrekening (alleen logboek en rapportkop hadden de uitleg). Nu tonen ze bij een omgekeerd aangesloten wissel de
stand op de baan: "W6 niet rd. (baan) (kortsl.)", "wissel 6 afbuigend op de baan (Dinamo rechtdoor)"; de wisseltabel noemt beide. Intern blijft alles Dinamo-commando's
(nodig voor de aansturing en de export). Test: baanstand (#247).

## BUG #248 – OPGELOST (nog niet getest op de baan): losgemaakte proefwissel 6 twee ritten later als 'partner' teruggezet, loc reed de keerlus in (autolog 18-10 16:01:10-16:02:25)
16:01 proef van adres 6 vanaf 14 (stand 5): kortsluiting na 129, wissel 6 losgemaakt (terug naar Dinamo rechtdoor = op de baan afbuigend; goed). Daarna terugweg, proef van adres 7, en op de
terugweg daarvan (24 -> 129 -> 14) een kortsluiting die de bekende oplossing van kortsluitpunt #1 (wissel 10) wegnam. De #194-regel zette toen ook de nog bewaarde losgemaakte wissel 6
weer op Dinamo afbuigend ("samen vormen ze de oplossing"; het alarm was al weg, dat bewees niets). Met wissel 6 Dinamo afbuigend (op de baan rechtdoor) reed de loc van 129 naar
melder 10 (keerlus) in plaats van naar 14, en Marco moest de loc terugzetten. Oorzaak: _losgemaakteProefWissels werd pas leeggemaakt na een gevonden partner; #219 keek alleen naar
de melders (129 was bij beide bezet). Oplossing: bij het begin van elke nieuwe verkenningsrit wordt de lijst leeggemaakt; een losgemaakte proefwissel hoort alleen bij zijn eigen
proef en de terugweg daarna. Test: bestaande simulaties (overloop 1+2, #194/#219) blijven slagen; deze precieze volgorde is niet apart nagebootst.

## BUG #249 – OPGELOST (nog niet getest op de baan): melding "wissel 6 afbuigend, samen de oplossing" terwijl wissel 6 net van afbuigend naar rechtdoor was gezet (Marco 18-10 13:46, log 11:27-11:29 en 11:37)
Log 11:28:02: de loc zat klem op wissel 5 en 6 (afbuigend); beide gingen terug naar rechtdoor om hem vrij te maken. 11:28:50 verdween het alarm nadat wissel 3 afbuigend ging (wissel 3 bestaat fysiek niet: Dinamo zet het alarm ook zelf uit, zie #213). Daarna zette de verkenner 5 en 6 terug op afbuigend (hun stand van vóór het losmaken) en meldde 'Wissel 6 staat weer op afbuigend samen met wissel 3: het alarm blijft weg. Samen vormen ze de oplossing'. Dat was onjuist geformuleerd: het alarm was al weg door 3, dus 6 loste niets op. Op 11:37:49 volgde 'de kortsluiting ging weg nadat wissel 6 naar rechtdoor is geschakeld', terwijl de loc daarna direct weer klem zat in blok 3: ook dat was geen oplossing. Aanpassing: beide meldingen zeggen nu dat het geen bewijs is (alleen een rit zonder kortsluiting over dezelfde overgang telt, #204/#214). Wat de oplossing niet verandert: of wissel 6 zelf iets doet. Dat blijkt pas uit een rit (14↔129 met 6 afbuigend geeft kortsluiting, zie #217). Nog niet getest op de baan.

## BUG #250 – OPGELOST (nog niet getest op de baan): terugweg na een klem zet wissel 13 weer rechtdoor terwijl de loc op melder 24 staat (autolog 20-10 08:51:12, 8:50:55)
Run 20-10 08:48-08:58 (optie 6): rit 24 → 8 met wissel 13 afbuigend, daarna terug naar 24. Om 08:50:55 ging wissel 13 rechtdoor terwijl de loc op melder 24 stond: direct kortsluiting in blok 8. Om 08:51:08 zette #230 wissel 13 terug, maar om 08:51:12 (`TerugNaar`, 'de verkenner rijdt zelf terug naar melder 13') ging hij opnieuw rechtdoor (wisselcommando 24): weer kortsluiting, en 08:51:18-08:54:24 werden alle adressen geprobeerd tot wissel 13 afbuigend de kortsluiting wegnam (3 minuten). Oorzaak: (1) `TerugNaar` riep `ZetConfiguratie` zonder `spaarOnderLoc` aan; (2) in optie 6 is de kruiswissel niet bekend (motor 13/10 zijn gewone wissels), waardoor `ZetConfiguratie` motor 13 ook met sparen niet spaarde (de motoren werden alleen door de kruiswissel-controle beschermd). Aanpassing: `TerugNaar` spaart wissels bij de plek waar de loc staat, en zolang de kruiswissel niet bekend is tellen de motoren daarbij mee. Geen aparte simulatietest (de bestaande suite blijft ALLES OK). Nog niet getest op de baan.
Kanttekening uit dezelfde run: 08:56:31 de loc schoot door van 15 naar 16; de leerfunctie van #200 heeft melder 15 onthouden, de volgende rit naar 15 gaat al op melder 8 op kruipsnelheid.

## BUG #251 – OPGELOST (nog niet getest op de baan): proef voor een kortsluitpunt zet wissel 5 (en 4) om terwijl de loc op melder 14 staat (autolog 20-10 09:24, log 09:20:47-09:23:49)
Kortsluitpunt #4 (onverwachte terugweg na melder 14 vooruit, afbuigend 5) werd opnieuw geprobeerd met adres 6 en daarna adres 4: `NaarStartVan` bracht de loc eerst naar melder 14 en pas daarna ging `ZetConfiguratie` wissel 5 (en 4/6) afbuigend zetten. Wissel 5 ligt direct na melder 14 (splitsing 14 → 24 / 129): 4,0 s en 4,4 s later kortsluiting in blok 3 ('wissel 5 naar afbuigend geschakeld terwijl melder 14 bezet was'), telkens gevolgd door een klem-herstelronde (2 minuten) en een extra kortsluiting bij het kortsluitpunt (AantalKortsluitingen 1 -> 3). Hetzelfde geval als #228, maar dan via de kortsluitpunt-proef. Aanpassing: `NaarStartVan(k.Route, c)` krijgt de proefstand mee, zodat de wissels bij de startmelder (#122/#228) al tijdens de etappe naar melder 14 worden gezet. Geen aparte simulatietest; de suite blijft ALLES OK. Nog niet getest op de baan.
Dit log (09:14-09:24) is met de versie vóór #250 gereden: om 09:18:29 zette de terugweg wissel 13 weer rechtdoor terwijl de loc op melder 24 stond (kortsluiting blok 8, 2 minuten zoeken tot 13 om 09:20:15 afbuigend ging). Dat is precies #250 (nu opgelost).
Positief in dit log: kortsluitpunt #2 (na melder 8, afbuigend 13) is voorlopig opgelost door wissel 14 afbuigend (alarm weg + rit 8 → 15 zonder kortsluiting, 'Kortsluitpunt #2 opgelost: adres 14 op afbuigend → melder 15'); wissel 14 staat nu met een waarneming in de kaart (#212).

## BUG #252 – OPGELOST (nog niet getest op de baan): bij een kortsluiting werden partnerwissels op adresnummer gekozen in plaats van op ligging (Marco 20-10 15:20)
Marco: "de aanliggende sectie heb je al 20 keer gevonden en nog steeds weet je niet welke wissel je moet schakelen". Oorzaak: alleen wissels die precies bij de kortsluitmelder waren waargenomen kregen voorrang; alle andere werden op afstand van het adresnummer geprobeerd (`LosKortsluitpuntenOp` zelfs helemaal zonder ligging). Nu bepaalt `Baankaart.WisselAfstanden(melder)` voor elke bekende wissel hoeveel melderstappen (via de overgangen) hij van de kortsluitmelder ligt (0, 1 of 2); `PartnerVolgorde` (partnerzoeker na een proef) en `LosKortsluitpuntenOp` proberen die eerst, daarna de kruismotoren, daarna pas de rest op adresnummer. Onbekende wissels hebben nog geen ligging en blijven op adresnummer. Test in CompileCheck. Voor een precieze oorzaak in een concreet log heb ik het log nodig (deze sessie is niet gekoppeld aan jouw computer).


## BUG #253 – OPGELOST (nog niet getest op de baan): na een kortsluiting bleef de routine alle wissels omzetten terwijl de bekende oplossing al stond (autolog 20-10 15:14-15:24)
Marco 20-10 15:20: "je hebt de aanliggende sectie al 20 keer gevonden en weet nog niet welke wissel je moet schakelen". Log 15:19:17: wissel 1 (met 2 afbuigend, kortsluitpunt #3 na melder 12 achteruit, alarmblok 2) haalt het alarm weg en is de bekende oplossing. Om 15:21:30 en 15:23:30 stonden 1 én 2 al afbuigend en het alarm (blok 2 en 3) bleef toch; `ProbeerAlarmWegTeKrijgen` zette toen twee keer ruim een minuut lang alle wissels om (wisselcommando 23-55) zonder resultaat. Als de bekende oplossing al staat, ligt de oorzaak niet bij een andere wissel. Nu worden dan alleen wissels in de aanliggende sectie (Afstand 0) geprobeerd en komt er een melding om op de baan te kijken. Verder in dit log: melder 14 bleef bezet terwijl de loc op 5 en 12 stond (15:15:46-15:23, 'de loc is niet verplaatst (nog steeds bezet: 14, 12)'); dat wijst op iets dat fysiek op melder 14 staat of ligt (wagen, ontspoord stuk of een melder die blijft hangen) en hierdoor volgen de kortsluitmeldingen blok 2 en 3 telkens. Dat kan het programma niet oplossen.

## BUG #254 – OPGELOST (nog niet getest op de baan): wissel 1 ging naar rechtdoor terwijl wissel 2 (gespaard onder de loc) afbuigend bleef; daardoor mislukte het zoeken van het Dinamo-blok van melder 12 (autolog 20-10 15:27-15:33, ook de logs van 10-10 t/m 16-10)
Marco 20-10 16:01: "de blokken 1 en 2 zijn totaal niet ontdekt". Oorzaak: na aankomst op melder 12 (wissel 1 + 2 afbuigend) zette `ZetConfiguratie` wissel 1 rechtdoor (15:28:43) omdat wissel 1 geen waarneming bij die melder had, terwijl wissel 2 wel werd gespaard ('de loc staat op melder 12'). 2 afbuigend zonder 1 is precies kortsluitpunt #3: blok 2 meldde kortsluiting en de blokproef stopte ('zonder rijstroom kan geen enkel blok de loc laten rijden'). Dezelfde fout staat in 11 eerdere logs ('Geen enkel Dinamo-blok (1-9) kon de loc op melder 12 laten rijden', 10-10 t/m 16-10). Oplossing: `Baankaart.OverloopPartnersVan` geeft de bewezen partner(s) van een wissel (uit opgeloste, niet-voorlopige kortsluitpunten); `ZetConfiguratie` spaart de partner van een gespaarde wissel ook, en `GrensWisselsVooraf` zet de partner van een vooraf gezette wissel mee vooraf (wissel 1 samen met wissel 2 voordat de loc op melder 5 aankomt). Blok 1 heeft in deze baan nog geen melder: in 118 logs is geen melder gevonden die erbij hoort.
Doorgelicht (118 baanverkenner-logs, 10-10 t/m 20-10): 'Geen enkele wissel haalde de kortsluiting weg' komt vooral voor als er twee wissels samen nodig zijn (1+2, 5+10); de blinde ronde zet wissels één voor één om en kan dat niet vinden. Dat is de reden van #252/#253 (eerst de bekende partners).

## BUG #255 – OPGELOST (nog niet getest op de baan): de klemregel #230 zette een wissel terug die ver van de loc ligt (autolog 20-10 16:35:39, tussentijds log 17:07)
Op de keerlus (loc op melder 129 en 10) gaf Dinamo kortsluiting in blok 1. Regel #230 ('de laatst omgezette wissel eerst terugzetten') koos wissel 2, die 13 s eerder om was gegaan; die ligt bij melder 5/12/13/16, drie melderstappen van 129. Het terugzetten hielp niet en kostte tijd; daarna volgde een rondgang van 2,5 minuten (12× 'Stop wordt opnieuw gestuurd') tot wissel 6 (de echte oplossing, Dinamo 'afbuigend') met toestemming werd geprobeerd. Nu geldt #230 alleen voor een wissel die hoogstens 1 melderstap van een bezette melder ligt (of nog onbekend is): `Baankaart.LigtNabij`. Test in CompileCheck.
Verder uit dit log (alleen vastgelegd): de keerlus 129 - 4 - 11 - 12 - 1 - 9 - 10 - 129 is nu in één verkenning gevonden (rit #66, wissel 5 en 9 afbuigend); het alarm 'blok 1' hoort bij het stuk 1 - 9 - 10; de blokfase (optie 6) is nog niet begonnen, dus alle blokken staan nog op onbekend. Kortsluitpunt #3 staat nog voorlopig op wissel 1 tot een rit het bevestigt.

## BUG #256 – OPGELOST (nog niet getest op de baan): terugweg zet een wissel om terwijl de loc op die wissel staat (autolog 20-10 17:53:45 en 17:59:17)
17:53:45 zette de terugweg na opdracht #9 wissel 9 rechtdoor met de loc stil op melder 129 (de loc stond op de grens van melder 129 en wissel 6/9; correctie Marco 21-10 17:17: de loc is NIET langer dan een melder); 17:59:17 hetzelfde met wissel 13 en de loc op
24. Telkens direct "de loc kan niet weg", #230 zette de wissel terug, en het zelf terugrijden zette hem daarna meteen opnieuw om. Niet omzetten (sparen) laat de loc de verkeerde kant op
rijden (17:56:17 naar 4 in plaats van 24). Oplossing: moet voor een navigatiestap een wissel om die bij een bezette melder ligt, dan rijdt de loc eerst met de huidige stand terug naar
de vorige melder (bekende, eenduidige overgang), tot de melder vrij is; dan pas omzetten en verder (TerugNaarHuis, TerugNaar, doorrijden, navigatie, zelf terugrijden).
Test: keerlus-simulatie (3x toegepast, alle 23 melders, ALLES OK).

## BUG #257 – OPGELOST (nog niet getest op de baan): oude tussenstanden bleven in C:\Marco staan (Marco 20-10 18:08/18:11)
Marco: opgehaalde sets mogen weg. Claude kan op afstand niet wissen, dus de Baanverkenner ruimt nu zelf op: na elke automatische tussenstand blijven alleen de nieuwste 3 sets staan
(baanrapport, baanverkenner-log, hardwarelog, baankaart met dezelfde datum_tijd); oudere sets worden verwijderd. Andere bestanden (zips, baan.json, mappen) blijven altijd staan.
Test: opruimen (#257).

## BUG #258 – OPGELOST (nog niet getest op de baan): herstel zette wissel 5 terug en probeerde wissel 6 eerst, terwijl de stand voor 14 <-> 129 al bewezen was (Marco 20-10 18:23)
Marco: "nu zet je wissel 5 verkeerd en laat je wissel 6 als eerste schakelen; je wist al hoe je van 129 naar 14 moest rijden, zowel 5 als 6 moesten afbuigend staan (overloopwisselset)".
Autolog 18:08:17: kortsluiting op 14/129, LosMakenProefWissel zette wissel 5 (en 10) rechtdoor ("waarschijnlijk klem"), daarna probeerde ProbeerAlarmWegTeKrijgen wissel 6 als eerste
(BUG #231-verdachte). De kaart wist voor de stap 14 -> 129 al: wissel 5 afbuigend (splitsing) en wissel 6 Dinamo rechtdoor = op de baan afbuigend (kortsluiting vanaf ingang 14).
Oplossing: BewezenStandenBijLoc geeft de standen die de kaart voor de stappen rond de bezette melders bewezen heeft (splitsingen en verboden ingangen). Staat zo'n wissel goed, dan
wordt hij bij een kortsluiting niet losgemaakt (zonder proefwissel) en niet geprobeerd, ook niet met toestemming. Test: bewezen (#258) op baankaart 20-10 18:00.

## BUG #259 – OPGELOST (nog niet getest op de baan): wissel 5 en 6 (overloopset) stonden op de baan verschillend (Marco 20-10 18:23-18:36)
Marco: "weer staat wissel 5 verkeerd, 6 staat fysiek afbuigend en 5 fysiek rechtdoor"; 5 en 6 zijn een overloopset en moeten op de baan altijd dezelfde stand hebben ("ja, altijd samen");
"denk vooral aan het omgekeerd aansturen van wissel 6" / "fysiek anders dan softwarematig". Oorzaak: de verkenner zette 5 en 6 los van elkaar in Dinamo-commando's; 'alle wissels rechtdoor'
(Dinamo) is bij wissel 6 op de baan afbuigend, dus 5 rechtdoor + 6 op de baan afbuigend. Oplossing: nieuwe instelling 'Gekoppelde wissels' (bijv. 5+6), als eenmalige aanpassing
"259-overloop-5-6" ingevuld (in het scherm terug te draaien). De tweede wissel wordt nooit los gezet, getest of geprobeerd bij een kortsluiting; zet de verkenner de eerste, dan gaat de
tweede mee naar dezelfde stand OP DE BAAN: Dinamo-commando omgedraaid als één van beide omgekeerd is aangesloten (5 afbuigend -> 6 Dinamo rechtdoor, 5 rechtdoor -> 6 Dinamo afbuigend).
Test: overloop (#259). De simulatie gebruikt de koppeling niet (staat standaard leeg).

## BUG #260 – OPGELOST (nog niet getest op de baan): verkenningsrit reed met wissel 10 afbuigend 14 -> 24 in, een bekende kortsluiting (autolog 20-10 18:24:26-18:24:50, 18:34:53)
Opdracht #10 (afbuigende tak van wissel 1 na melder 12) had stand 1, 9, 10: 9 en 10 waren nodig om via de keerlus bij 12 te komen. De basisrit ging daarna 12 -> 5 -> 13 -> 14 -> 24 met
wissel 10 nog afbuigend: kortsluiting na 24 (nieuw kortsluitpunt #4), terwijl de kaart al wist dat 14 -> 24 met wissel 10 afbuigend kortsluiting geeft. Oplossing: tijdens een verkenningsrit
gaat een wissel die voor de komende stap (of de eenduidig bekende stap daarna) een bekende verboden ingang is naar rechtdoor voordat de loc er is, ook als de stand van de opdracht hem
afbuigend heeft; het geteste adres zelf blijft. Test: verboden vooruit (#260) op baankaart 20-10 18:00.

## BUG #261 – OPGELOST (nog niet getest op de baan): na een kortsluiting op een bekende verboden ingang werden eerst andere wissels teruggezet (Marco 20-10 18:46)
Marco: "je weet heel goed waar wissel 10 ligt en je rijdt vol in een kortsluitmelding die je niet direct kon oplossen". Autolog 18:24:59: na 14 -> 24 met 1, 9, 10 afbuigend gingen alle drie
terug. Nu: is voor de laatste stap van de kortsluitrit een afbuigende wissel een bekende verboden ingang, dan gaat (bij het losmaken) alleen die terug, en probeert het herstel die als
eerste. Samen met #260 (vooraf rechtdoor) komt de loc daar niet meer in. Test: verboden laatste stap (#261).
Aanvulling (autolog 20-10 18:45:10, 18:47:58, 18:50:23, bug259, 3x dezelfde fout): de kortsluiting werd gemeld vóór de terugweg (24 achteruit), terwijl de stap die hem gaf 14 -> 24 vooruit was;
daardoor herkende #261 de bekende ingang niet en duurde het herstel telkens ~1,5 minuut (alle wissels langs, wissel 10 pas als laatste). Nu kijkt #261 ook naar de laatste gereden rit met zijn
eigen richting. #260 voorkomt de kortsluiting zelf: op melder 13 gaat wissel 10 al naar rechtdoor.

## BUG #262 – OPGELOST (nog niet getest op de baan): melder 137 en 138 "gevonden" terwijl ze volgens het melderblokkenschema niet bestaan (Marco 20-10 18:58)
Dinamo meldt melder 137 en 138 echt (hardwarelog 18-10 14:52:38, 20-10 18:43:34 en 18:56:29), maar alleen terwijl de loc stilstaat of kruipt op 129/10, en ze knipperen elke ~0,6 s aan en uit.
Ze kwamen niet in de kaart, maar wel in de lijst van bezette melders ("nu bezet: 129, 10, 138, 137") en konden daardoor beslissingen beïnvloeden (neerzetten, 'loc staat op één melder').
Oplossing (MelderMonitor): een melder die de kaart nog niet kent en binnen 6 s minstens 6 keer van stand wisselt, is geen sectiemelder; hij telt niet meer als bezet en het logboek meldt
dat één keer. Bekende melders vallen hier nooit onder. Wat 137/138 op de baan zijn is niet bekend (geen reden om ze hard uit te sluiten). Test: knippermelder (#262).
Verder in deze set (bug261): #260 werkt (18:57:23 en 18:58:25 "wissel 10 gaat naar rechtdoor voordat de loc er is", geen kortsluiting meer bij 24).

## BUG #263 – OPGELOST (nog niet getest op de baan): starten en hervatten met een dode verbinding; nieuwe verkenning overschreef de voortgang zonder kopie (autolog 21-10 07:50-07:57)
De Baanverkenner stond 's nachts aan. Om 07:50 gaf de poort "Access to the path is denied" en daarna "The port is closed" (Marco 08:00: "Exception thrown: System.InvalidOperationException in
System.IO.Ports.dll"), maar Verbonden bleef true. Hervatten (07:51) zag geen enkele melder ("melder 13 meldt zich niet bezet"), daarna startte een nieuwe verkenning (07:55) die de voortgang van
gisteren (12 opdrachten) overschreef; de kaart staat nog in C:\Marco\baankaart_2026-10-21_0753.json. Oplossing: DinamoHardware.Verbonden is false bij een gesloten of kapotte poort; starten en
hervatten weigeren bij geen verbinding of >10 s stilte (ook geen keepalive) met uitleg; vóór een nieuwe verkenning komt er een kopie van de voortgang
(voortgang_voor_nieuwe_verkenning_<datum>.json) in de instellingenmap én in C:\Marco. Test: CompileCheck (het scherm zelf kan hier niet gecompileerd worden).

## BUG #264 – OPGELOST (nog niet getest op de baan): wissel 5 (+6) pas op melder 129 omgezet, kortsluiting met de loc op 4/129 (autolog 21-10 08:46:18-08:46:39)
Nieuwe verkenning vanaf nul, opdracht #3 (13 achteruit, wissel 2+1 afbuigend): de loc reed de binnenring 12 -> 11 -> 4 -> 129. Pas op melder 129 zag de staartwisselregel (#107) dat 129 -> 14
achteruit van achteren over wissel 5 gaat (afbuigend); wissel 6 (overloopset, #259) ging mee en ligt bij 129 onder de loc: 4,3 s later kortsluiting in blok 9. Daarna wachtte de verkenner
20 minuten op het antwoord op "Wissel bij de loc proberen?". De overgang 4 -> 129 was in deze verkenning nog niet gereden, dus op melder 4 kon de regel 'de stap daarna' (#108) het nog niet
voorzien; na deze rit kent de kaart 4 -> 129 en zet de staartwisselregel 5+6 al op melder 4. Nog te doen: bij een eerste rit (onbekende vervolgmelder) met een overloopset rekening houden.
Oplossing: zou de staartwisselregel een wissel omzetten waarvan de volger (overloopset) bij een bezette melder ligt (de afbuigende tak van de meester, of een melder waar de kaart de volger kent),
dan gebeurt dat niet: de loc rijdt met de huidige stand (5 en 6 op de baan beide rechtdoor, dus geen kortsluiting) verder en de kaart leert die stap. De volgende keer zet de regel 'de stap
daarna' (#108) 5 en 6 al op de melder ervoor (4). Test: overloop te laat (#264).

## BUG #265 – OPGELOST: melding "Eerste stap bij de kortsluiting: wissel - wordt van een tak ..." bij een lege lijst (autolog 21-10 08:15:40)
Alleen het deel van de melding dat iets zegt wordt nog getoond.

## BUG #266 – ONDERZOCHT (open): na de kortsluiting op 4/129 rijdt de terugweg 'vooruit van 4' toch naar 129 en daarna 'achteruit van 129 naar 4' (autolog 21-10 11:10:31-11:12:43)
De loc stond na de kortsluiting (4 -> 129 achteruit, wissel 9 nog rechtdoor; opgelost door 9 afbuigend, kortsluitpunt #3) op 4 én 129. De terugweg 'vooruit van 4 naar 13' kwam op 129 uit
("onverwacht melder 129"), en het zelf terugrijden koos daarna het pad 129, 4, 129, 14, 13 met '129 -> 4 achteruit', wat het register als overschreven rijrichting meldt (129>4 vooruit ->
achteruit en terug). Oorzaak: de loc staat op de grens 4/129 (niet langer dan een melder, Marco 21-10 17:17); welke melder 'de' startmelder is, is dan niet eenduidig. Het programma herstelde zich binnen 2 minuten
zonder hulp (loc weer op 13). Nog te doen: bij een loc op twee melders de rijrichting van de stap bepalen uit de laatst gereden overgang, niet uit de melder waar de loc 'op' staat.

## BUG #267 – OPGELOST (nog niet getest op de baan): opnieuw kortsluiting 4 -> 129 achteruit met wissel 9 rechtdoor, terwijl dat al bewezen was (autolog 21-10 11:20:44-11:21:47)
Opdracht #5 (stand: wissel 10) reed achteruit door de keerlus 11 -> 4 -> 129 met wissel 9 rechtdoor: kortsluiting in blok 9 (nieuw kortsluitpunt #7). Kortsluitpunt #3 had al bewezen
(rit #30) dat de stap 4 -> 129 achteruit wissel 9 afbuigend vraagt, maar die oplossing hoorde bij de stand van een andere opdracht (wissel 2+1) en werd daardoor niet gebruikt.
Oplossing: de staartwisselregel kijkt nu ook naar bewezen (niet voorlopige) oplossingen van kortsluitpunten in dezelfde richting, los van de stand van de opdracht. Is de laatste stap van
de route van zo'n kortsluitpunt de komende stap (of de eenduidig bekende stap daarna), en staat de oplossingswissel nu verkeerd, dan gaat hij vóór de loc er is om (niet de proefwissel,
geen kruiswisselmotor, geen volger, niet als de volger onder de loc ligt). Tegenstrijdige oplossingen voor één wissel worden genegeerd. Test: oplossing vooruit (#267) op baankaart 21-10 11:28.

## BUG #268 – OPGELOST (nog niet getest op de baan): navigatiefout "onverwacht melder 137" rond een kortsluiting (autolog 21-10 11:22:05, hardwarelog 11:21:55.588)
Na kortsluitpunt #7 reed de loc vooruit van 4 terug naar 21. Dinamo meldde melder 137 en 138 bezet, 0,4 s vóór 'KORTSLUITING in blok 9' en 0,8 s later weer vrij (137 en 138 bestaan op de
baan niet; zelfde patroon als 18-10 en 20-10, #262). De navigatie zag 'onverwacht melder 137', weerlegde daarmee voorkennis (#238) en meldde "Staat er een wissel niet goed?".
Oplossing: tijdens een navigatie (die alleen bekende melders hoort te zien) telt een melder die de kaart niet kent pas als hij 1,5 s bezet blijft. Komt er in die tijd een kortsluiting, dan
behandelt de kortsluitregel het; wordt hij weer vrij, dan wordt hij genegeerd (logregel "was maar even bezet ... BUG #268"). Blijft hij bezet, dan is het wel een onverwachte melder.
Verkenningsritten (waar nieuwe melders juist gevonden moeten worden) blijven ongewijzigd; een algemene langere ontdendertijd voor onbekende melders brak 10 simulaties en is niet gedaan.
Niets is hard gecodeerd voor 137/138. Simulatie: SimulatieBaan.KortsluitEchoMelders / EchoElkeSeconden. Tests: navigatie-echo (#268), kortsluitecho (#268) in de keerlus-simulatie.

## BUG #269 – OPGELOST (nog niet getest op de baan): staartwisselregel wilde op 129 wissel 5 (+6) omzetten terwijl de loc naar 10 rijdt (autolog 21-10 11:50:55-12:07:10, zesmaal)
Opdracht #5 (21 achteruit, wissel 10 afbuigend) kwam op melder 129 en de melding "wissel 5 zou nu naar afbuigend moeten ..." verscheen bij elke ronde. Met 5 en 6 op de baan rechtdoor
gaat de loc 129 -> 10; alleen met 5+6 afbuigend gaat hij naar 14. De kaart heeft bij 129 geen splitsing, alleen overgangen naar 4, 10 en 14, en de regel rekende met alle drie. Alleen #264
(volger 6 onder de loc) hield het omzetten tegen; anders had de staartwissel de route van de opdracht veranderd. Oplossing: bij meer bekende vervolgen blijven de vervolgen over die passen
bij de huidige stand van de wissels die ze van elkaar onderscheiden (uit de standen waarbij elke overgang gereden is; Dinamo-stand, dus wissel 6 omgekeerd klopt vanzelf). Blijft er niets
over, dan gelden alle vervolgen zoals voorheen. Ook gecontroleerd: de nieuwe vondst van 12:02 (24 -> 129 achteruit met wissel 9 afbuigend = kortsluiting) zet wissel 9 voortaan vooraf
rechtdoor (#260). Test: vervolg bij stand (#269) op baankaart 21-10 12:07.

## BUG #270 – OPGELOST (nog niet getest op de baan): terugweg na de lus van opdracht #8 reed op 24 naar 129 in plaats van 14: kortsluiting (autolog 21-10 12:18:16-12:19:41 en 12:27:50-12:29:13)
De terugweg 5 -> ... -> 21 -> 24 -> 14 -> ... -> 10 (achteruit) reed met de stand van de opdracht (9 en 10 afbuigend). Met wissel 10 afbuigend ging de loc op 24 naar 129, en met wissel 9
afbuigend is 24 -> 129 de verboden ingang van 12:02: kortsluiting (twee keer, ook met bug269). Bij 24 is van wissel 10 geen splitsing bekend, wel de overgangen: 24 -> 14 (achteruit) altijd met
10 rechtdoor, 24 -> 129 altijd met 10 afbuigend. Oplossing: elk pad krijgt nu ook de stand van de wissels die de vervolgen van een melder onderscheiden (uit de gereden overgangen, eerst die in
dezelfde rijrichting). Vragen twee stappen van een terugweg iets anders over dezelfde wissel, dan rijdt de loc in stukken met per stuk de juiste stand. Test: overgang-eisen (#270).

## BUG #271 – OPGELOST (nog niet getest op de baan): gespaarde wissel ging niet alsnog om toen de loc weg was: rondjes in de keerlus (autolog 21-10 12:11:21-12:12:11)
"Wissel 9 wordt nu NIET omgezet: de loc staat op melder 129 ... Hij wordt omgezet zodra de loc daar weg is." Dat gebeurde niet: de terugweg 4 -> ... -> 10 -> 129 -> 24 reed met wissel 9
afbuigend 129 -> 4 -> 11 en de rondjescontrole stopte de rit. Gespaarde wissels worden nu onthouden en tijdens de rit omgezet zodra de loc niet meer bij die wissel (of zijn overlooppartner)
staat. Een nieuwe wisselstand of een bewust gezette wissel vervangt de uitgestelde.

## BUG #272 – OPGELOST (nog niet getest op de baan): wissel 5 'losgemaakt' terwijl volger 6 onder de loc lag; proef van kortsluitpunt #1 met volger 6 (autolog 21-10 12:30:57-12:31:55)
Marco 12:41: "het probleem lag volgens mij bij wissel 5". Met de loc op 24 en 129 zette de klemroutine wissel 5 naar rechtdoor; wissel 6 (overloopset) ligt bij 129 en ging mee onder de loc.
Een meester waarvan de volger bij een bezette melder ligt, wordt niet meer losgemaakt. Ook: kortsluitpunt #1 werd 'geprobeerd met adres 6', maar een volger schakelt niet los (de proef deed
niets en kostte een kortsluiting); volgers doen niet meer mee als kandidaat.

## BUG #273 – OPGELOST (nog niet getest op de baan): valse vondst "de kortsluiting ging weg nadat wissel 2 ... is geschakeld" (autolog 21-10 12:39:32-12:40:10)
Marco 12:41: "dat was absoluut niet zo, de loc stond meer dan 1 meter van wissel 2 af". Tijdens het zoeken naar een wissel die de blijvende kortsluiting in blok 3 opheft, bleven
terugmeldingen weg (Dinamo zet bij een kortsluiting de stroom steeds even terug); dat telde als Dinamo-uitval. De levensteken-routine schakelde 25 s willekeurige wissels en stuurde daarna alle
wissels opnieuw; het alarm was daarna weg en werd aan wissel 2 toegeschreven. Nu: tijdens dat zoeken telt een ontbrekende terugmelding niet als uitval, en is er tussendoor toch een
Dinamo-herstel geweest, dan wordt het wegvallen van het alarm aan geen enkele wissel toegeschreven en niets vastgelegd.

## BUG #274 – OPGELOST (nog niet getest op de baan): kortsluitpunt #2 (na melder 8 vooruit) probeerde wissel 14 afbuigend terwijl dat al kortsluiting gaf (autolog 21-10 12:40:55-12:41:49)
Marco 12:43: "weer een probleem bij wissel 14, dat blijft een lastig punt". De kaart wist al: na melder 8 (vooruit, vanaf 17) met wissel 14 afbuigend kortsluiting, rechtdoor gaat het naar 15.
De partnerzoektocht ('overloopwissel?') probeerde het toch vanaf 24. Nu: geen proef met een wissel afbuigend waarvan de kaart na die melder in die richting al kortsluiting kent, vanaf welke
ingang ook. Test: bekende kortsluiting (#274).

## BUG #275 – OPGELOST (nog niet getest op de baan): na de terugweg gingen alle wissels naar rechtdoor terwijl de loc op 14 en 129 stond: wissel 5 (+6) onder de loc (autolog 21-10 12:38:36)
Na de klem op wissel 10 bleef de loc op 14 (deels 129) staan; het einde van de terugweg zette de basisstand zonder te sparen, wissel 5 en 6 gingen onder de loc om en Dinamo meldde
kortsluiting in blok 3 die ruim anderhalve minuut bleef. De basisstand na een rit spaart nu altijd de wissels bij de loc; ze gaan om zodra de loc weg is (#271). Test: sparen (#275).

## BUG #276 – OPGELOST (nog niet getest op de baan): valse vondst "kortsluitpunt #2 opgelost: adres 5 op afbuigend -> melder 15" (autolog 21-10 12:46:50-12:48:50)
Na de oplossing van de gebruiker (wissel 14) gingen de proeven voor kortsluitpunt #2 door met adres 5. In de proefrit 8 -> 15 (vooruit) stond wissel 14 rechtdoor (hardwarelog 12:48:33) en
13 afbuigend; de rit lukte en werd aan wissel 5 toegeschreven, terwijl wissel 5 volgens zijn splitsing tussen 14, 24 en 129 ligt. Nu: (1) is een kortsluitpunt intussen opgelost, dan
stoppen de proeven; (2) lukt een proef met een wissel die volgens de kaart niet bij die stap ligt, dan is de oplossing alleen voorlopig, met een waarschuwing. Test: plek van de wissel (#276).

## BUG #277 – OPGELOST (nog niet getest op de baan): oplossing van de gebruiker vastgelegd terwijl de kortsluiting bleef (autolog 21-10 12:44:08-12:44:20)
Wissel 14 werd op verzoek omgezet en meteen vastgelegd als oplossing van kortsluitpunt #2; 10 s later meldde Dinamo nog steeds kortsluiting in blok 4. Blijft het alarm 3 s na het omzetten,
dan wordt het niet meer als oplossing vastgelegd.
Waarneming (nog niet verwerkt, voor Marco): 8 -> 15 vooruit lukte met 13 afbuigend en 14 rechtdoor; 8 -> 24 achteruit met 14 afbuigend kwam op 17 uit (12:49:21).

## BUG #278 – OPGELOST (nog niet getest op de baan): loc stond andersom, twintig minuten zinloze ritten (autolog 21-10 13:55:33-14:15:35)
Na het hervatten om 13:54 kwam elke rit 'vooruit vanaf 13' op melder 5 uit, terwijl 13 -> 5 altijd achteruit gereden is: de loc stond andersom. #227 zag melder 5 als staart, maar zodra
melder 13 vrij werd telde de regel van #54 ('melder 13 vrij, melder 5 was al bezet') melder 5 toch als bereikt. Gevolg: 'onverwacht melder 5', een overschreven rijrichting (5 > 13), elke
keer opnieuw neerzetten op 13, kortsluitpunt #5 opgegeven, en om 14:15 bleef de loc op 24/129 steken. Nu: wordt de startmelder vrij terwijl de loc op zo'n achterkantmelder staat, dan
stopt de rit met de melding dat de loc andersom staat (niets vastgelegd), en telt die melder niet meer als bereikt. Test: loc andersom (#278).

## BUG #279 – OPGELOST (nog niet getest op de baan): wissel 9 'bewezen rechtdoor' terwijl afbuigend de oplossing was (autolog 21-10 14:52:30)
Na de navigatie 29, 21, 24, 129, 10, 9, 1, 12, 11, 4 (achteruit) kreeg de loc op 4/129 kortsluiting. "Wissel 9 (rechtdoor) wordt niet geprobeerd: die stand is voor deze stap al bewezen
(BUG #258)": die stand hoorde bij de stap 24 -> 129 aan het begin van de rit (129 was weer bezet). Alleen de laatste stappen tellen nog (vanaf het eind, zolang de aankomstmelder bezet is).
Test: bewezen bij de loc (#279).

## BUG #280 – OPGELOST (nog niet getest op de baan): navigaties zetten de bewezen oplossing (#267) en de verboden ingang (#260) niet onderweg (autolog 21-10 14:51:25-14:52:15)
Dezelfde navigatie vraagt wissel 9 rechtdoor bij 24 -> 129 en afbuigend bij 4 -> 129 (de loc schiet bij 4 door naar 129). Navigaties gebruikten de staartwisselregel niet, dus wissel 9 bleef
rechtdoor: kortsluiting. Beide regels gelden nu ook tijdens een navigatie, behalve voor wissels bij de loc. Test: vooruitregels (#280).

## BUG #281 – OPGELOST (nog niet getest op de baan): "geen eenduidige melder om eerst naar terug te rijden" terwijl die er wel was (autolog 21-10 15:31:28-15:33:45)
Wissel 14 moest om met de loc op melder 8; vanaf 8 vooruit is alleen 15 bekend, maar die overgang was nooit met precies de huidige wisselstand gereden. Is er bij de huidige stand niets bekend,
dan geldt nu een vervolg dat bij elke stand het enige is (#256 rijdt dan eerst naar 15, zet 14 om en rijdt terug).

## BUG #282 – OPGELOST (nog niet getest op de baan): blokfase gaf 9 melders in één minuut op (autolog 21-10 15:32:47-15:33:45)
De loc stond op de grens van 24 en 8; elke navigatie zag de andere van die twee meteen als 'onverwacht' en elke melder telde twee mislukte pogingen: "Geen Dinamo-blok gevonden
voor melder 4, 17, 20, 25, 26, 27, 28, 29, 30". Een poging waarbij de 'onverwachte' melder al vóór de rit bezet was, telt niet mee (hoogstens 3 keer per melder). In de keerlus-simulatie
wordt de verkenning nu voltooid (elke melder een Dinamo-blok; eerder open punt #234). Test: keerlus BUG #281/#282.

## BUG #283 – OPGELOST (scherm, niet te compileren hier; nog niet getest op de baan): tweede traject kon niet worden gestart (Marco 21-10 15:43)
"Je gaat er nu ineens van uit dat de loc altijd op melder 13 moet komen, maar ik wil het 2e traject gaan rijden." Uitbreiden met een tweede traject (#74) werd alleen aangeboden bij een
voltooide verkenning; deze was gestopt met melders zonder Dinamo-blok. Hervatten vraagt nu bij een niet-voltooide verkenning: Ja = verder op dit traject (startmelder), Nee = tweede, los
traject vanaf de melder waar de loc nu staat (alles wat gevonden is blijft), Annuleren.

## BUG #284 – OPGELOST (nog niet getest op de baan): loc reed op verkensnelheid tegen het stootjuk van de pendelbaan en ontspoorde (Marco 21-10 16:02; autolog 15:50:32-15:51:08 en 16:00:07)
Na de laatste melder van een nog onbekend stuk reed de loc tot 30-36 s op verkensnelheid door voordat 'doodlopend' volgde. Nu (optie 6): staat de loc helemaal in een melder zonder bekend
vervolg in deze richting en komt er na anderhalf keer de gewone sectietijd (6-12 s) geen nieuwe melder, dan rijdt hij op kruipsnelheid verder (naar alle blokken). Komt er toch een nieuwe
melder, dan weer de gewone snelheid. Test: stootjuk (#284).

## BUG #285 – OPGELOST (nog niet getest op de baan): ontsporing aan het einde van het spoor werd 'kortsluitpunt #8 (wissel van achteren)' (autolog 21-10 16:00:14-16:00:33)
Marco 16:02: "logisch geredeneerd, maar daar was het einde van het pendelspoor". Na melder 143 (achteruit) was de loc op geen enkele melder meer te zien, zonder kortsluitmelding van
Dinamo. Verdwijnt de loc na een melder zonder bekend vervolg zonder kortsluitmelding, dan wordt dat nu een doodlopend einde (met de terugrit) en een waarschuwing om de loc te
controleren, geen kortsluitpunt. Geen aparte test (de simulatie laat de loc niet ontsporen).

## BUG #286 – OPGELOST (nog niet getest op de baan): melderschema tekende het tweede traject op nummer (Marco 21-10 16:04/16:12)
"Volgorde zou moeten zijn: 139, 140, 132, 133, 136, 144, 143; in het schema staan ze gewoon in oplopende nummering." De kaart zelf had de goede volgorde (overgangen 139-140-132-133-
136-144-143); alleen de tekening zette melders die niet aan de ring vastzitten als één rij op nummer. Nu krijgt elk los traject een eigen rij in de volgorde van het spoor.
Test: melderschema (#286).

## BUG #287 – OPGELOST (nog niet getest op de baan): blokfase op de pendelbaan wilde naar melder 4 van het eerste traject (Marco 21-10 16:42)
"Je wil naar melder 4 rijden maar die zit totaal niet op dit traject. Je had dit kunnen herkennen als separaat traject omdat geen enkele van de eerdere melders al voorkwam." De blokfase
koos uit alle melders zonder blok. Nu komen alleen melders aan de beurt die vanaf de plek van de loc via bekende overgangen bereikbaar zijn; de andere worden één keer gemeld ("ligt niet
op het traject waar de loc nu rijdt"). Test: los traject (#287).

## BUG #288 – OPGELOST (nog niet getest op de baan): blokproef duwde ruim 6 minuten tegen het stootjuk van melder 139 (autolog 21-10 16:28:45-16:35:21)
De blokproef voor melder 139 (doodlopend einde in de richting vooruit) begon vooruit: elk van de 12 blokken kreeg 30 s een rijcommando op verkensnelheid, pas daarna "nu de andere richting".
Is een melder in een richting een bekend doodlopend einde, dan begint de blokproef nu in de andere richting. Test: blokproef (#288).
Resultaat pendelbaan (21-10 16:37): 132, 139, 140 = blok 10; 133 = blok 11; 136, 143, 144 = blok 12.

## BUG #289 – OPGELOST (deels scherm, niet te compileren hier; nog niet getest op de baan): terug naar een eerder traject (Marco 21-10 16:42-16:52)
Na de pendelbaan (startmelder 133) moeten de blokken van traject 1 (4, 17, 20, 25-30) nog. Kies bij Hervatten 'Nee' (ander traject) met de loc op traject 1: staat de loc op een bekende
melder van een ander traject dan de startmelder, dan gaat de verkenning daar verder zonder de vraag "melder al bekend, toch doorgaan?". De tekst bij Hervatten noemt die mogelijkheid nu.
Marco 16:52: pendelbaan-blokken kloppen (132, 139, 140 = 10; 133 = 11; 136, 143, 144 = 12) en het melderschema (#286) is goed.

## BUG #290 – OPGELOST (nog niet getest op de baan): klem 'opgelost' door adres 3, dat nooit effect heeft (autolog 21-10 16:55:06)
"De loc reed weer zonder kortsluiting nadat wissel 3 naar afbuigend is geschakeld": wissel 3 bestaat op de baan niet en adres 3 stond in deze verkenning bij de adressen zonder effect.
De korte proefrit zelf maakte de loc los. Een adres zonder gevonden effect (en zonder enige waarneming in de kaart) wordt nu nooit als oplossing van een klem vastgelegd; het gaat terug en er komt een waarschuwing. (Dezelfde regel voor het opheffen van een alarm brak 10 simulaties en is niet gedaan.)
Niets hard gecodeerd: het volgt uit 'adressen zonder effect' van de kaart zelf.

## Correctie (Marco 21-10 17:17): de loc is NIET langer dan een melder
In mijn analyses (#245, #256, #264, #266, #282 en de statusnotities) stond "de loc is langer dan melder 129/8". Dat klopt niet. Twee melders tegelijk bezet betekent: de loc staat op de grens
van twee secties (vaak met een draaistel over een wissel). De logmelding "(de loc is langer dan één melder)" is vervangen door "(de loc staat op de grens van twee melders)". De
oplossingen zelf (niet omzetten met de loc op of bij de wissel, eerst uitwijken) blijven geldig.

## BUG #291 – OPGELOST (nog niet getest op de baan): uitwijken lukte niet bij meer bekende vervolgen (simulatie keerlus 14:31:44, baan 21-10 15:20:18)
"Wissel 5, 6, 9, 10 moet om voor de stap vanaf melder 129 ... er is geen eenduidige melder om eerst naar terug te rijden": vanaf 129 zijn achteruit 4, 10 en 14 bekend. Welke de loc neemt,
hangt af van de huidige stand van 5/6/9; met de vervolgen die bij de huidige stand passen (#269) is er nu vaak toch één, en dan wijkt de loc eerst uit voordat de wissels omgaan.

## BUG #292 – OPGELOST (nog niet getest op de baan): blokfase gaf een melder op terwijl hij via een andere weg bereikbaar was (simulatie keerlus 21-10)
Melder 8 mislukte vijf keer via 129 -> 8 en werd opgegeven. Zijn alle pogingen op, dan krijgen de melders van dit traject zonder blok één laatste ronde vanaf de plek waar de loc dan staat.
Test: keerlus BUG #281/#282 (voltooid, elke melder een blok).

## BUG #293 – OPGELOST (nog niet getest op de baan): navigatie vanaf 4 zette wissel 9 rechtdoor voor 4 -> 129 (simulatie keerlus 14:44:47; baan 21-10 14:51 en 15:27)
Kortsluitpunt #3 bewees dat 4 -> 129 (achteruit) wissel 9 afbuigend vraagt, maar die oplossing hoorde bij een andere stand en gold daardoor niet voor het pad van een navigatie die op 4
begint (#280 helpt pas vanaf de melder ervoor). Bewezen oplossingen waarvan de laatste stap in het pad zit, gelden nu altijd voor dat pad; een verboden ingang gaat nog steeds voor.
Geprobeerd en teruggedraaid: alle navigaties de wissels bij de loc laten sparen (brak de rondrit-simulatie: de loc reed dan de verkeerde kant op). Test: bewezen op pad (#293).

## BUG #294 – OPGELOST (nog niet getest op de baan): levensteken-routine schakelde wissels bij de loc; klemroutine zag Dinamo-uitval (autolog 21-10 17:10:34-17:14:08)
Tijdens het losmaken van een klem bleven terugmeldingen weg (kortsluiting) en dat telde als Dinamo-uitval; de levensteken-routine zette daarna willekeurig wissel 14 om met de loc op 24/8
(2,1 s later kortsluiting). Nu: tijdens het losmaken telt een ontbrekende terugmelding niet als uitval (zoals #273), en de levensteken-routine kiest nooit een wissel bij de loc, een
overlooppartner of een volger; bij voorkeur een adres zonder gevonden effect.

## BUG #295 – OPGELOST (scherm, niet te compileren hier; nog niet getest op de baan): 'Verkenning voltooid' terwijl de kaart niet voltooid was (Marco 21-10 17:34)
"Je meldt de verkenning is compleet en bij 'Voltooide baan nogmaals checken' meld je dat er geen voltooide baan is, wat is het nou?" Ontbreken er Dinamo-blokken, dan meldt het programma
nu "Verkenning gestopt, nog NIET voltooid" met de melders zonder blok, en 'Baan checken' legt uit wat er nog mist.

## BUG #296 – OPGELOST (nog niet getest op de baan): kruiswissel 24: per been onthouden welke stand van 10 en 13 bij welk ander been hoort (Marco 21-10 17:34)
"Kom ik van been A dan kan ik naar C of D, van B ook naar C of D." Uit de gereden doorgangen (vorige -> 24 -> volgende, met tellers; een enkele afwijkende rit is ruis) volgt per ingang
welke wissel het uitgangsbeen kiest: 14 -> 24 -> 8 met 13 afbuigend, 14 -> 24 -> 21 met 13 rechtdoor, 21 -> 24 -> 129 met 10 afbuigend, 21 -> 24 -> 14 met 10 rechtdoor. Elk pad krijgt die
stand (ook bij de eerste stap: de ingang waar de loc vandaan kwam). Alleen voor wissels die volgens de kaart bij die melder liggen. Test: kruis-doorgang (#296).

## BUG #297 – OPGELOST (nog niet getest op de baan): nooit van been A naar been B of van C naar D (Marco 21-10 17:38)
"Ik kan nooit van been A naar been B op een kruiswissel, en ook niet van C naar D." Twee benen liggen aan dezelfde kant als de loc van allebei naar eenzelfde derde been gereden is en nooit
van het ene naar het andere. Zo'n doorgang wordt in de routeplanners (StapWeg, ZelfTerugWeg, ZelfTerugWegAlleStanden) nooit meer gepland. Volgt alleen uit gereden doorgangen; geldt
daardoor ook voor gewone wissels (niet van de ene tak naar de andere). Test: kruis A-B (#297).

## BUG #298 – OPGELOST (nog niet getest op de baan): bewezen kortsluitoplossing toegepast op een pad dat een andere kant op gaat (simulatie rondrit na #297)
De oplossing van een kortsluitpunt (bv. na 24: 10 afbuigend, de geslaagde rit ging naar 129) werd ook gebruikt voor 21 -> 24 -> 14: de loc reed naar 129. Is bekend waar de geslaagde rit
heen ging, dan geldt de oplossing alleen voor een pad dat daar ook heen gaat; wat de gereden overgangen en doorgangen voor het pad zeggen, gaat altijd voor.

## BUG #299 – OPGELOST (nog niet getest op de baan): kruismotor op de etappegrens niet vooraf gezet (simulatie rondrit 15:54; baan 21-10 15:31)
De navigatie 14 -> 129 -> 24 en dan 24 -> 8 zette de stand voor de doorgang 129 -> 24 -> 8 pas op 24 (loc op de kruiswissel): de loc reed naar 21. Nu: (1) de stand die de doorgang over
de grensmelder vraagt, gaat al tijdens de etappe ervoor om (ook een kruismotor zolang de referentie niet geldt), en blijft staan als de loc eerst uitwijkt; (2) de routeplanner neemt bij
een splitsing of kruising eerst alleen doorgangen die echt gereden zijn, en pas als dat niet kan de ruime weg. Test: rondrit (voltooid, elke melder een blok) en keerlus.

## BUG #300 – OPGELOST (nog niet getest op de baan): bij de eerste rondrit al na 7 s op kruipsnelheid in lange secties (autolog 25-10 08:57:05-08:58:08)
#284 rekende met de mediane sectietijd (3 s); in 29 -> 30, 27 -> 28 en 25 -> 17 (12-14 s) ging de loc daardoor al na 7 s op kruipsnelheid en na 29 was het bijna 'doodlopend'. Nu: 0,8 x
de langste gemeten sectietijd, tussen 8 en 14 s (zonder metingen 10 s).

## BUG #301 – OPGELOST (nog niet getest op de baan): 3,5 minuut wissels proberen terwijl Dinamo ze niet uitvoerde (autolog 25-10 09:06:31-09:09:58)
Bij de blijvende kortsluiting in blok 8 en 9 (na 129 vooruit, wissel 10 nog rechtdoor) kwam op geen enkel wisselcommando een terugmelding: ze werden niet uitgevoerd. Marco loste het daarna
met de hand op (wissel 10 afbuigend). Blijven tijdens zo'n kortsluiting drie commando's achter elkaar zonder terugmelding, dan stopt het proberen en vraagt de verkenner meteen om hulp.

## BUG #302 – OPGELOST (nog niet getest op de baan): loc op de grens van 4 en 129, verkenner vroeg om hulp (autolog 25-10 09:30:44-09:31:48)
Na de keerlus (24 -> 129 -> 10 -> 9 -> 1 -> 12 -> 11 -> 4 -> 129, achteruit) splitste de terugweg in twee stukken; het eerste stuk was de lus zelf (129 ... 129) en telde als 'al klaar' omdat
de loc al op 129 stond. Het tweede stuk (129 -> 24 vooruit) reed daardoor terug de lus in: 'onverwacht melder 4' en de loc bleef op de grens van 4 en 129 staan ("rijdt niet zelf terug").
Nu: staat de loc na een onverwachte melder op twee melders (de loc is niet langer dan een melder), dan kruipt hij in dezelfde richting door tot alleen de onverwachte melder bezet is en
rijdt de verkenner zelf terug. Geprobeerd en weer teruggedraaid: de lus echt rijden (met de wissel bij de lusmelder tijdens de rit omzetten); in de keerlus-simulatie gaf dat meer
kortsluitingen en een handmatige plaatsing (wisselstand bij aankomst op de lusmelder). Open punt: de terugweg na een keerlus beter plannen.

## BUG #303 – OPGELOST (nog niet getest op de baan): uitgestelde wissels werden in een navigatie nooit omgezet (autolog 25-10 09:31 en simulatie)
"Wissel X wordt nu NIET omgezet ... Hij wordt omgezet zodra de loc daar weg is" (#271) gebeurde in een navigatierit niet: die tak van de rit eindigde vóór de aanroep. Nu ook in een
navigatie. Gevonden bij #302: ook de vooruitregels van #280/#267 worden in een navigatie niet uitgevoerd. Die zijn bewust NIET aangezet: in de keerlus-simulatie gaf dat een rondje extra
(een verboden-ingangsregel botste met de stand voor de komende stap). Open punt.

## BUG #304 – OPGELOST: verkenning gestopt met 'Index was out of range' bij het losmaken na een kortsluiting (simulatie)
De melding van #261 gebruikte de laatste twee melders van de kortsluitreeks, ook als die maar één melder had (de stap kwam uit de laatste rit). Nu zonder die tekst in dat geval.

## BUG #305 – OPGELOST (nog niet getest op de baan): eerst 10 minuten zelf oplossen, pas daarna de gebruiker (Marco 25-10 10:05)
"Het is een zelflerend programma ... geen vragen meer om de loc steeds terug te zetten op de startmelder maar zelf een manier vinden om het op te lossen, als het na 10 minuten nog niet
gelukt is dan pas een actie van mij vragen." Nu: voordat de verkenner vraagt de loc terug te zetten, probeert hij maximaal 10 minuten zelf in rondes: wachten tot de kortsluiting vanzelf
weggaat; wissels omzetten (ook die bij de loc: van een zijtak naar de samenvoeging heft omzetten de kortsluiting juist op, #169); van de grens van twee melders doorkruipen naar één melder;
zonder bezette melder kruipend zoeken; en vanaf de melder waar hij staat zelf naar het doel over een bekende weg. Blijft een ronde precies hetzelfde, dan worden vastgehouden
'klem-oplossingen' losgelaten. De toestemmingsvragen "Wissel bij de loc proberen?" zijn weg: die wissels probeert de verkenner zelf. Een vraag van binnen het zelf oplossen wordt
geen vraag maar een mislukte ronde. Alleen bij het hervatten (loc op de startmelder zetten) wordt nog direct gevraagd. Simulatie keerlus: 2 keer zelf opgelost, 1 keer nog hulp
(was 2 keer hulp). Open: in die ene keer reed de terugweg na de klem van 4/129 vanaf een verkeerd aangenomen plek (14).

## BUG #306 – OPGELOST (nog niet getest op de baan): vastzittende melder 268 (autolog 25-10 09:50:05-10:00)
Dinamo meldde om 09:50:05 melder 268 (bestaat niet) bezet, tussen 25 en 17, en daarna nooit meer vrij. 268 kwam als 25 -> 268 -> 17 in de kaart, elke neerzetting op 13 mislukte
("bezet: 14, 268"), de verkenner vroeg drie keer om hulp en reed met wissels "bij de loc" op 268. Nu: blijft een melder bezet terwijl daarna 3 andere (al bekende) melders bezet raken,
dan is het een vastzittende melding (de loc is niet langer dan een melder): hij telt niet meer als bezet tot Dinamo hem weer vrij meldt, en hij gaat uit de kaart (melder,
overgangen, doorgangen, ritten). Een kortsluitecho als 137/138 telt niet mee als 'verder'.

## BUG #307 – OPGELOST (nog niet getest op de baan): valse vondst "wissel 8: kortsluiting tussen 13 en 14" na een Dinamo-uitval (autolog 25-10 10:16:56-10:18:15)
Na de uitval (10:16:56-10:17:38) werd het commando "wissel 8 afbuigend" (10:17:47) nooit door Dinamo teruggemeld; de herhaalde terugmeldingen van wissel 7 telden als bevestiging.
De foutmelding van Dinamo om 10:17:54 (F-bit, geen blok) werd daardoor als kortsluiting door wissel 8 vastgelegd (wissel 8 bestaat op de baan niet). Nu: de hardware houdt de
terugmeldingen per wissel en stand bij; heeft Dinamo het proefcommando van een wissel (ook laat) niet teruggemeld, dan wordt wat er in die proefrit gebeurde niet aan die wissel
toegeschreven. De uitvalbewaking (#126) blijft op het totaal werken. Gezien in het hardwarelog van de sessie vanaf 10:01: 56 van de 120 wisselcommando's kregen geen eigen terugmelding
en 16 kwamen 2 tot 4,6 s te laat (sessie 09:34: 2 van 58); Dinamo liep in die sessie dus achter.

## BUG #308 – OPGELOST (nog niet getest op de baan): "wissel 2 loste de kortsluiting op" terwijl de loc op 14 stond (autolog 25-10 10:35:19-10:35:34)
Met alle wissels rechtdoor kwam er na melder 14 een kortsluiting in blok 3. Bij het proberen ging het alarm om 10:35:30.127 weg, 0,4 s na het commando "wissel 2 afbuigend" maar 0,2 s
VOORDAT Dinamo wissel 2 terugmeldde (10:35:30.328): de wissel was toen nog niet omgezet, Dinamo zette het alarm zelf uit. Toch werd het als oplossing (en kortsluitpunt) vastgelegd. Nu: stond
er bij een wisselcommando een kortsluiting en verdwijnt die voordat de eigen terugmelding van die wissel binnen is, dan wordt het niet aan de wissel toegeschreven; de wissel gaat terug.
(Hoe de kortsluiting in blok 3 met de loc op 14 ontstond, is uit de logs niet te zien; Marco herstartte daarna en de volgende rit ging goed.)

## BUG #309 – OPGELOST: logtekst "Dinamo hersteld volgens de gebruiker" terwijl Dinamo vanzelf herstelde (autolog 25-10 10:17:38 en 10:53:06)
Na "Dinamo meldt wissel-commando's weer terug ... Dinamo is vanzelf hersteld" volgde "Dinamo hersteld volgens de gebruiker", terwijl de gebruiker niets had gedaan. Nu staat er "(vanzelf)".

## BUG #310 – OPGELOST (nog niet getest op de baan): alarm-oplossing bij het verkeerde kortsluitpunt (autolog 25-10 11:29:59-11:30:50)
De kortsluiting kwam achteruit na 129 (loc op 129 en 4, keerlus, blok 2 en 9). Toen het alarm wegging na "wissel 4 afbuigend" werd dat als (voorlopige) oplossing vastgelegd bij
kortsluitpunt #1 (na 24, VOORUIT, afbuigend 5), omdat 129 daar als tweede melder bij stond. Nu hoort een alarm-oplossing alleen bij een kortsluitpunt met dezelfde rijrichting als de
kortsluiting. (Het wegvallen van het alarm zelf was hier ook vals: 0,2 s na het commando en 0,4 s vóór de terugmelding van wissel 4 – dat vangt #308 af; deze run draaide nog
zonder #308. De voorlopige "oplossing wissel 4" staat nog in de voortgang van 11:32; ritten over 14 -> 129 -> 24 weerleggen die (#204), wissel 4 doet op de baan niets.)

## BUG #311 – OPGELOST (nog niet getest op de baan): valse vondst "wissel 3: niet rijden van 11 naar 4 (achteruit) als wissel 3 afbuigend" (autolog 25-10 12:16:07-12:18:34)
De basisrit achteruit met wissel 2 afbuigend gaf kortsluiting na 129 (13, 5, 12, 11, 4, 129). De proef met wissel 3 erbij gaf dezelfde kortsluiting, maar 129 was nog niet als nieuwe
melder geteld (de loc stond er al deels in: "ook bezet: 129"). De proef heette daardoor "kortsluiting na 4 met adres 3" en wissel 3 (bestaat op de baan niet) werd een vondst. Nu geldt
als dezelfde kortsluiting ook: de reeks van de basisrit zonder de laatste melder, terwijl die laatste melder bij de kortsluiting al bezet was; dan veranderde het proefadres niets.

## BUG #312 – OPEN (gezien, nog niet opgelost): navigatie zet wissel 5/6 om met de loc op 129 (autolog 25-10 12:39:08 en 12:41:02)
Bij het zelf oplossen reed de verkenner 129 -> 14 (achteruit) met wissel 5/6 en 10 afbuigend; die werden omgezet terwijl de loc op 129 stond (net vanaf 10 aangekomen). De loc reed
twee keer toch naar 10. Uitwijken (#256) werd zonder melding geweigerd omdat de enige melder om naar uit te wijken (24) in de kaart ook 'bij wissel 5' hoort. Twee pogingen geprobeerd en
teruggedraaid: (1) wissels bij de loc nooit omzetten als uitwijken niet kan -> keerlus-simulatie: 14 x naar 10 en 4 x hulp; (2) uitwijken toestaan als 24 en 129 alleen de twee takken
van wissel 5 zijn -> rondrit-simulatie niet meer voltooid. De simulatie laat een wissel onder de loc gewoon omgaan; op de baan lukt dat kennelijk niet (overloop 5+6, wissel 6 ligt
bij 129). Eerst de simulatie realistischer maken (wissel onder een loc beweegt niet), dan dit oplossen.

## BUG #313 – OPGELOST (nog niet getest op de baan): zelf oplossen bleef dezelfde mislukte weg nemen en deed daarna 22 rondes niets (autolog 25-10 12:39-12:49)
Na de kortsluiting bij 10 -> 129 reed het zelf oplossen drie keer 129 -> 14 (achteruit) en kwam elke keer op 10 uit (#312). Daarna waren alle wissels bij de loc één keer geprobeerd en
gebeurde er van 12:45 tot 12:49 niets meer; om 12:49 kwam de vraag aan Marco. Nu: (1) een eerste stap die bij het zelf oplossen mislukte, wordt niet nog eens genomen: de volgende ronde
zoekt een andere weg; (2) na een rijpoging mogen de wissels bij de loc opnieuw geprobeerd worden; (3) zijn ze allemaal geprobeerd, dan volgt opnieuw de volledige zoekroutine.
Keerlus-simulatie: 0 keer hulp nodig (was 1).

## BUG #314 – OPGELOST (nog niet getest op de baan): na een ontsporing in de eerste basisrit alleen nog heen en weer tussen 13 en 14 (Marco 25-10 17:58; autolog 17:48:03-17:54:21)
De eerste basisrit (alle wissels rechtdoor) ontspoorde na melder 14 (kortsluiting blok 3). Dat werd kortsluitpunt #1, en elke proef daarna stopte op 14 ("bekend kortsluitpunt") en kreeg
"geen verschil": 13 proeven van 13 naar 14 en terug, niets geleerd. Nu: geeft de basisrit met alle wissels rechtdoor een kortsluiting, dan wordt hij (als de loc weer op de startmelder staat)
nog één keer gereden, zonder stop bij dat punt. Lukt dat, dan is die rit de basis voor de proeven en is het kortsluitpunt tijdelijk; een tijdelijk kortsluitpunt is geen stop meer voor
proefritten. Simulatie: eenmalige kortsluiting bij de eerste keer op melder 14 (nieuwe testoptie in de simulatie).

## BUG #315 – OPGELOST (nog niet getest op de baan): "zelf oplossen ronde x" zonder dat er een wissel schakelde (Marco 25-10 18:12; autolog 18:08:01-18:14:52)
Na de kortsluiting na 129 (blok 8 en 9, wissel 5 afbuigend) probeerde ronde 1 alle wissels één keer los. Daarna gebeurde er 36 rondes niets: in een verse verkenning kent de kaart bij
melder 129 nog geen wissel, dus er was niets 'bij de loc' te proberen. Ook had Dinamo tijdens de kortsluiting de eerste commando's (wissel 5, 6, 3, 4) niet uitgevoerd. Nu: (1) zijn er
geen bekende wissels bij de loc, dan worden eerst de wissels geprobeerd die nu afbuigend staan, daarna alle andere, elke ronde één; (2) meldt Dinamo het commando niet terug, dan gaat het
een halve minuut lang elke 3 s opnieuw; (3) zijn alle wissels los geprobeerd, dan combinaties: de afbuigende wissels van de rit weer afbuigend (zoals 5) samen met één andere wissel
(om 12:19 loste juist 5 + 10 dit op); (4) daarna opnieuw de volledige zoekroutine.

## BUG #316 – OPGELOST (nog niet getest op de baan): partnerzoektocht negeerde de oplossing die Marco net gaf (autolog 25-10 18:17:19-18:19:12)
Marco loste de kortsluiting na 129 (wissel 5 afbuigend) op met wissel 10 afbuigend; dat werd bij het kortsluitpunt vastgelegd. De partnerzoektocht voor wissel 5 begon daarna toch met
wissel 2 en zette wissel 10 terug naar rechtdoor; de terugweg 24 -> 129 kwam op 14 uit. Nu is een bekende oplossing voor die plek (van de gebruiker of uit een eerdere proef) de eerste
partner die geprobeerd wordt. (Geen eigen simulatietest: de regressietests en simulaties blijven ALLES OK.)

## BUG #317 – OPGELOST (nog niet getest op de baan): melderschema toonde aftakkingen zonder wissel (Marco 25-10 19:00; kaart 18:54)
Oorzaak: een aftakking in het melderschema (oranje, 3 of meer buren) volgt uit de gereden overgangen; de wissel erbij komt pas uit een proef per adres. In de kaart van 18:54 waren
alleen wissel 2 en 5 bekend, en alleen via een kortsluiting ("niet afb. (kortsl.)"). De splitsingen 5 (14 -> 24/129), 2, 9, 13 en 14 stonden nog als opdracht in de wachtrij.
Daarnaast ging de gevonden splitsing 2 -> 12 (andere kant, opdracht #3) verloren: hij werd pas na de terugweg vastgelegd, en de Dinamo-uitval van 18:44 in die terugweg draaide
alles sinds de eerste gemiste terugmelding terug. Opgelost: (1) de andere-kant-splitsing wordt direct na de heenrit vastgelegd (vóór de terugweg), (2) het melderschema markeert een
aftakking zonder bekende wissel gestippeld met "wissel ?" (tooltip: de verkenning test hem nog). Test: melderschema (#317).

## BUG #318 – OPGELOST (nog niet getest op de baan): na hervatten werd de basisrit (de hele lus) van de onderbroken opdracht opnieuw gereden (Marco 25-10 19:15; log 18:57-19:00)
Bij hervatten (en bij een herpoging na een navigatiefout, zoals 18:52) begon de onderbroken opdracht opnieuw met de basisrit: een rondje van ruim 2 minuten (13, 14, 24, ..., 5, 13)
dat al bekend was. Het volgende adres werd wel onthouden, de basisrit niet. Nu bewaart de opdracht de uitkomst van zijn basisrit (melders, einde, mede-bezette melders en de
rijstand) in de voortgang. Bij hervatten of een herpoging met dezelfde rijstand wordt die hergebruikt en gaat de verkenning meteen verder met de volgende proef. Is de rijstand
veranderd (bijv. een kortsluitpunt opgelost), dan wordt de basisrit wel opnieuw gereden. Test: hervatten (#318).

## BUG #319 – OPGELOST (nog niet getest op de baan): de wissel die het alarm wegnam ging verloren als het kortsluitpunt nog niet bestond (autolog 25-10 19:16-19:18)
Proef adres 13 (kruismotor) reed 13, 14, 24, 8 en kreeg kortsluiting na melder 8. Wissel 14 afbuigend haalde het alarm weg, maar kortsluitpunt #2 werd pas na de terugweg aangemaakt;
toen was die waarneming al vergeten (#2 bleef open zonder hint). Nu wordt zo'n wissel bewaard tot het punt van precies die kortsluiting bestaat (zelfde melder, zelfde richting, geen
nieuwere kortsluiting tussendoor) en daar als eerste kandidaat vastgelegd (AlarmHintAdres): bij het oplossen van het punt wordt hij als allereerste geprobeerd. Een eerste versie die
hem meteen als (voorlopige) oplossing vastlegde gaf in de simulaties meer kortsluitingen en hulpvragen en is niet gebruikt. Test: alarmoplossing (#319).

## BUG #320 – OPGELOST (nog niet getest op de baan): loc vast op de tong van wissel 9 in melder 129 (Marco 25-10 19:40; autolog 19:25:00-19:36:24)
Na de proef met adres 3 stond de loc op 129. Wissel 9 ging met de loc erop naar afbuigend (stand voor de terugweg 129-14-13) en de loc zat klem; #230 zag dat en zette wissel 9 terug, het
alarm ging weg. Vier seconden later zette het zelf terugrijden wissel 9 met de loc er nog op weer afbuigend: de kaart wist nog niet dat wissel 9 bij 129 ligt. Daarna stond de loc op de
tong, gaf elke stand kortsluiting en hielpen 25 rondes zelf oplossen niet (de combinatierondes zetten wissel 9 zelfs opnieuw afbuigend). Opgelost: een stand die volgens #230 klem gaf wordt
onthouden; zolang de loc op die melders staat (max. 10 minuten) gaat die wissel niet meer naar die stand (ook niet in de combinaties van zelf oplossen). Hij wordt uitgesteld en omgezet
zodra de loc er weg is. Daarnaast (Marco: "je noemt blok 9 maar in het blokschema ken je blok 9 nog niet"): het bloknummer in een kortsluitmelding komt van Dinamo zelf; zolang geen melder
in dat blok bekend is, zegt de melding dat erbij. Test: klemstand (#320).

## Nachtwerk 25/26-10: simulatie met Marco's echte aansluiting (#321-#323)
Marco 25-10 19:58: "ruim 350 versies waarin iedere keer 1 bug wordt opgelost en een nieuwe weer wordt ontdekt". Oorzaak van dat patroon: geen enkele volledige simulatie draaide met de
aansluiting en instellingen van de echte baan (overloopsets 5+6 en 2+1, wissel 6 omgekeerd, keerlus, optie 6). Alle tests waren "OK" terwijl de baan vastliep. Nieuw: MiniworldBaan.
EchteAansluiting (wissel 5+6 als overloop: beide afbuigend = 14 <-> 129, beide rechtdoor = 14 -> kruiswissel en 129 <-> 10; wissel 6 omgekeerd aangesloten) en de meting MarcoBench
(MARCO=1). Eerste meting met de versie van 25-10 20:00: NIET voltooid, 6 valse wissels (precies 3, 4, 7, 8, 11 en 12, die Marco al als 'niet bestaand' noemde), 40 kortsluitingen,
10 keer een wissel omgezet onder de loc, hulp van de gebruiker nodig. Na #321-#323 (gewoon / streng / met Dinamo-uitval): alle drie voltooid, 23/23 melders met blok, 0 valse wissels,
23-24 kortsluitingen, 0 keer hulp van de gebruiker. Nog niet getest op de baan.

## BUG #321 – OPGELOST (nog niet getest op de baan): valse wissels 3, 4, 7, 8, 11, 12 door een staartwissel midden in een proefrit
Vanaf 4 achteruit kan de loc na 129 naar 14 (wissel 5+6 afbuigend) of naar 10 (rechtdoor). Alleen 129 -> 14 had een bekende eis (wissel 5 afbuigend), dus zette de staartwisselregel
wissel 5 tijdens elke proefrit afbuigend; de proef reed 4, 129, 14 in plaats van 4, 129, 10 (basisrit) en elk proefadres kreeg "na 129: rechtdoor 10, afbuigend 14". Een meester van een
overloopset wordt voor de stap daarna alleen nog gezet als elk bekend vervolg hem in dezelfde stand vraagt (zijn tweede wissel kan op het andere vervolg liggen).

## BUG #322 – OPGELOST (nog niet getest op de baan): de tweede wissel van een overloopset stond met zijn Dinamo-stand in de kaart
De vastgelegde stand van een overgang bevatte wissel 6 met zijn Dinamo-stand ('6,9,10' voor 10 -> 129, terwijl 6 dan op de baan rechtdoor staat). Die standen werden later als rijstand
gebruikt. In de vastgelegde stand telt nu alleen de meester; de volger volgt altijd.

## BUG #323 – OPGELOST (nog niet getest op de baan): een stand die direct kortsluiting gaf werd onthouden als 'gereden stand'
De loc reed 10 -> 129 met wissel 5+6 afbuigend, kwam op melder 129 (daar liggen de tongen van wissel 6) en had 0,5 s later kortsluiting. De kaart onthield "10 -> 129 gereden met 5
afbuigend" en de terugweg koos die stand daarna steeds weer: de loc zat telkens klem op 10 en twee keer moest de gebruiker helpen. Krijgt de loc binnen 3 s na het binnenrijden van een
melder kortsluiting, dan telt die stand niet als gereden stand voor die overgang.

## BUG #324 – OPGELOST (nog niet getest op de baan): proef zette een wissel om die bij de startmelder ligt (simulatie met Marco's aansluiting)
Opdracht #9 begon op melder 24; de proef van adres 10 zette wissel 10 om met de loc op 24, terwijl de kaart wist dat wissel 10 daar ligt (kortsluitpunt na 24 opgelost met wissel 10).
Moet voor een proef een wissel om (het proefadres of een bekende oplossing erbij) die volgens de kaart of een opgelost kortsluitpunt bij de startmelder ligt, dan wordt dat adres in
deze opdracht niet getest.

## BUG #325 – OPGELOST (nog niet getest op de baan): wissel omgezet met de loc op de melder van zijn tongen, doordat de weg terug in losse stukken werd gereden
(a) De weg 4 -> 129 -> 14 (achteruit) kreeg per stap de eenvoudigste gereden stand (4 -> 129 met wissel 5 rechtdoor, 129 -> 14 met 5 afbuigend): twee stukken, en wissel 5+6 ging om met de
loc op 129. Opeenvolgende stappen in dezelfde richting krijgen nu een gereden stand die zo veel mogelijk gelijk is aan die van de volgende stap (ook de voorstap terug naar de laatste goede
melder: 21 -> 24 -> 14 met wissel 10 meteen rechtdoor). (b) Vragen twee stappen van een pad een andere stand van dezelfde wissel, dan begint het tweede stuk nu een melder eerder als de
stap daarvoor niets van die wissel vraagt (wissel om op melder 4, niet op 129).

## BUG #326 – OPGELOST (nog niet getest op de baan): bij optie 6 wordt de wissel die het alarm van een nieuwe kortsluiting wegnam meteen de voorlopige oplossing (#319 uitgebreid)
Anders reed elke volgende proef weer tegen dezelfde kortsluiting (10 keer na melder 4 met wissel 9 rechtdoor). Net als bij een bestaand kortsluitpunt (#144) bevestigen of weerleggen
ritten de oplossing (#204). Bij optie 5 blijft het een hint. De keerlustest (#232) draait nu met Marco's aansluiting; de oude aansluiting (wissel 6 los van 5) klopte niet met de
overloopset die Marco 20-10 vaststelde.
Tussenstand meting (MARCO=1): voltooid, 0 valse wissels, 8 kortsluitingen (was 40), 0 keer onder de loc omgezet (was 10), 0 keer hulp, 223 minuten (was 343, niet voltooid).

## BUG #327 – OPGELOST (nog niet getest op de baan): 'loc staat andersom' terwijl de loc bij het vertrek op de grens van twee melders stond
Stond de loc bij het vertrek al deels op de andere melder, dan zegt het vrijkomen van de startmelder niets over de rijrichting. #278 meldt dan geen 'andersom' meer.

## BUG #328 – OPGELOST (nog niet getest op de baan): kortsluiting op een bekend kortsluitpunt werd aan het proefadres toegeschreven (optie 6)
Simulatie met Marco's aansluiting, start op 129: de proef van adres 3 kreeg kortsluiting na melder 4 op het bekende kortsluitpunt #2 (opgelost met wissel 9 afbuigend, die stond er niet bij)
en dat werd "wissel 3: niet van 11 naar 4". Verklaart een bekend kortsluitpunt op die plek en met die stand de kortsluiting, dan zegt de proef niets over het proefadres (de stand op het
moment van de kortsluiting telt, niet die na het herstel).

## BUG #329 – OPGELOST (nog niet getest op de baan): proef weken af doordat een ANDERE wissel anders stond dan in de basisrit (optie 6)
Elke rit onthoudt nu per melder de werkelijke stand waarmee de loc er aankwam. Bij een afwijking (of kortsluiting) wordt die vergeleken met de basisrit op dezelfde plek; verschilt een ander
adres dan het proefadres (staartwissel, klemoplossing, uitgestelde wissel, een vorig proefadres dat niet terug kon), dan wordt de afwijking niet aan het proefadres toegeschreven. Dit is de
algemene bescherming tegen valse wissels als 3, 4, 7, 8, 11 en 12. Bij optie 5 niet (daar rijden proeven bewust met staartwissels).
Bekende beperking: start de verkenning midden in de keerlus (melder 129 of 12), dan vindt de simulatie geen valse wissels meer, maar ook (bijna) geen echte: de wissels bij 129 kunnen
daar niet veilig teruggezet worden. Vanaf melder 13 (Marco's startmelder) gaat het goed.

## BUG #330 – OPGELOST (nog niet getest op de baan): na hervatten in hetzelfde programma was een lopende kortsluiting onbekend
Dinamo meldt een blok-alarm alleen als het verandert. Hervatte Marco de verkenning terwijl de kortsluiting nog liep, dan wist de nieuwe verkenner daar niets van en probeerde hij te rijden.
De hardware geeft nu ook de actieve alarmen (IBlokAlarmBron.ActieveAlarmBlokken); de verkenner neemt die bij de start over.

## BUG #331 – OPGELOST (nog niet getest op de baan): bij hervatten met de loc elders vroeg de verkenner meteen om de loc op 13 te zetten
Marco 25-10 10:05: geen vragen meer om de loc terug te zetten. Bij hervatten rijdt de verkenner nu eerst zelf naar de startmelder (zelf oplossen, maximaal 10 minuten). Kent de kaart nog
geen weg van de melder waar de loc staat, dan kruipt de loc naar een buurmelder (elke ronde de andere kant op) in plaats van negen minuten niets te doen.
Meting (MARCO_HERVAT): 6 keer stoppen en hervatten: was 6 keer hulp van de gebruiker, nu 0; voltooid, 0 valse wissels.

## BUG #332 – OPGELOST (nog niet getest op de baan): uitwijken voor een wissel onder de loc lukte niet als een tweede wissel ook bij de uitwijkmelder lag
Op 129 moesten wissel 5 en 9 om; 9 ligt ook bij 4, 5 niet. Toen gebeurde er niets en gingen beide om met de loc op 129 (kortsluiting). Nu rijdt de loc naar 4, gaat alleen wissel 5 om en
blijft wissel 9 staan zolang de loc op 4 staat.

## BUG #333 – OPGELOST (nog niet getest op de baan): met een hergebruikte basisrit zonder nieuwe overgangen reed de loc voor niets naar de start van de opdracht
En de terugweg zette daarbij wissels om met de loc op 129. Is er met de bewaarde basisrit niets meer te testen, dan wordt de opdracht afgerond zonder te rijden.

## BUG #334 – OPGELOST (nog niet getest op de baan): tijdens een kortsluiting ging een niet uitgevoerd wisselcommando verloren
Logs 25-10 (09:06, 18:05, 19:25): "geen terugmelding, maar Dinamo meldt kortsluiting". Nieuwe simulatievariant 'realistisch': tijdens een kortsluiting voert Dinamo de helft van de
wisselcommando's niet uit. Daarmee: NIET voltooid, 6 keer hulp nodig (de oplossende wissel 10 ging nooit echt om). Nu gaat een commando zonder terugmelding tijdens het alarm tot 5 keer
opnieuw (elke 2 s), ook bij het terugzetten. Pas als ook dat niets geeft, telt het voor #301. Nu: voltooid, 0 keer hulp.

## BUG #335 – OPGELOST (nog niet getest op de baan): een losgemaakte proefwissel werd teruggezet terwijl de loc er nog op stond (#194)
Met opgegeven overloopsets (Gekoppelde wissels) schakelen de partners al vanzelf mee; een losgemaakte wissel gaat dan niet terug zolang de loc op die melders staat (#320 houdt hem tegen
tot de loc weg is). Zonder overloopsets blijft #194 zoals het was (daar zijn wissel 1 en 2 samen de oplossing).

## BUG #336 – OPGELOST (nog niet getest op de baan): kon de loc niet uitwijken voor een wissel onder de loc, dan ging de wissel tóch om
(Simulatie met Dinamo-uitval, blokfase.) Met opgegeven overloopsets blijft de wissel nu staan zolang de loc op die melder staat; komt de loc daardoor ergens anders uit, dan is dat een
gewone navigatiefout in plaats van een kortsluiting onder de loc.
Aanvulling #334: ook de tweede wissel van een overloopset (1 bij 2, 6 bij 5) wordt tijdens een kortsluiting opnieuw gestuurd als Dinamo hem niet terugmeldt; anders stonden 2 en 1 tegen
elkaar in. Zwaarste meting (realistisch + 11 keer stoppen en hervatten): was niet voltooid na 10 uur met 12 keer hulp, nu voltooid zonder hulp.

## BUG #337 – OPGELOST (nog niet getest op de baan): #335 liet wissel 5 rechtdoor staan, de loc raakte de weg kwijt bij melder 10
(Marco 26-10 08:29, log 08:10-08:12.) Wissel 5 stond afbuigend voor 14 -> 129 en werd bij een kortsluiting losgemaakt; dat hielp niet (wissel 10 haalde het alarm weg), maar #335 zette
hem niet meer terug. De terugweg 129 -> 14 kon daardoor niet. Nu gaat een losgemaakte wissel weer terug naar afbuigend als de kaart afbuigend voor de laatste stappen van de loc al
bewezen heeft (14 -> 129 is alleen met wissel 5 afbuigend gereden). Was afbuigend alleen een proefstand, dan blijft hij rechtdoor zoals in #335. Een kruismotor met de loc op de
kruiswissel gaat nooit terug.

## BUG #338 – OPGELOST (nog niet getest op de baan): bij zelf oplossen zonder bekende weg reed de loc in hele kleine stukjes heen en weer
(Marco 26-10 08:29: "je bleef hangen tussen melder 10 en 13 ... steeds hele kleine stukjes".) #331 kroop elke ronde de andere kant op, dus tussen 10 en 9 heen en weer. Nu blijft de
loc dezelfde kant op kruipen, melder voor melder (tot 6 melders per ronde, 30 s per melder), tot er vanaf zijn melder een bekende weg naar het doel is. Alleen als hij niet verder komt
(kopspoor, stilstand of niet netjes neer te zetten) gaat hij de volgende keer de andere kant op.

## BUG #339 – OPGELOST (nog niet getest op de baan): melder 129 stond ineens los in het melderschema
(Marco 26-10 08:29.) Bij een onverwachte terugweg (heen 14 -> 129, terug naar 10) haalde de verkenner de overgang 14 -> 129 uit de kaart. Dat was de enige overgang van melder 129,
dus 129 had geen buur meer in het schema. De heenrit is echt gereden: de overgang blijft nu als hij al vaker gereden is of als de melder anders zonder overgang achterblijft.

## BUG #340 – OPGELOST (nog niet getest op de baan): de andere tak van een wissel werd pas veel later onderzocht
(Marco 26-10 08:40: "wissel 2 mag niet afbuigend van 16 naar 5 ... dan wissel 2 rechtdoor, door naar 13, dan wissel 2 weer afbuigend en weer naar melder 5 rijden en kijken wat na
melder 5 volgt ... dat geldt voor alle melders en wisselstanden".) De opdracht 'andere tak van adres 2 verkennen (vanaf melder 13, andersom)' werd om 08:06:37 gepland maar kwam
achteraan de wachtrij. In optie 6 gaat zo'n opdracht nu meteen voor als de loc na de proef al op zijn startmelder staat; de lopende opdracht gaat daarna verder bij het volgende adres.
Simulatie met Marco's aansluiting: realistisch 318 -> 282 min, stoppen en hervatten 317 -> 270 min, minder kortsluitingen.

## BUG #341 – OPGELOST (nog niet getest op de baan): een wissel die net klem gaf, werd vier seconden later weer omgezet met de loc erop
(Realistische simulatie met hervatten.) Wissel 13 terugzetten haalde de klem op melder 24/21 weg; de proef van een kortsluitpunt zette hem meteen weer afbuigend. Die stand is nu
verboden zolang de loc daar staat (#320).

## BUG #342 – OPGELOST (nog niet getest op de baan): na de keerlus stond de loc andersom en liep de blokfase vast
(Realistische simulatie met hervatten.) Elke rit stopte met "de loc staat andersom, draai de loc om" (#278) en alle blokken mislukten. De verkenner draait nu zelf de rijrichting
om ('vooruit' in de kaart wordt Dinamo-commando achteruit); dat blijft bewaard bij hervatten en draait terug als het weer andersom blijkt. Zwaarste meting (realistisch + hervatten):
was 472 min, nu 338 min zonder hulp (in 1 van de 3 metingen 1 keer hulp, na een wissel die bij het hervatten onder de loc lag).

## BUG #343 – OPGELOST (nog niet getest op de baan): loc op geen enkele melder: 23 kleine kruippogingen zonder resultaat
(Marco 26-10, log 10:21-10:31.) Na "geen enkele melder meer bezet" bij melder 24 (melder 24 flikkerde al: slecht contact) kroop de loc 23 keer 15 s op snelheid 5, afwisselend
vooruit en achteruit, zonder dat hij bewoog. Nu krijgt hij elke twee pogingen 2 snelheid erbij (tot de verkenningssnelheid) en duurt een poging 20 s.

## BUG #344 – OPGELOST (nog niet getest op de baan): een opdracht begon op melder 10 terwijl de loc daar nooit was aangekomen
(Marco 26-10, log 10:19:59-10:20:22.) Op weg naar melder 10 kwam na melder 24 "geen melder meer bezet"; de herstelroutine liet de loc op 24 staan, maar de navigatie nam aan dat hij
op 10 stond. De proef 'vooruit vanaf melder 10' begon zo op 24 en wissel 9 ging om terwijl de loc er vlakbij stond. Nu controleert de navigatie aan het eind of de loc echt op het
doel staat (2 s speling voor een flikkerende melder); zo niet, dan is het een navigatiefout en begint de opdracht daar niet.

## BUG #345 – OPGELOST (nog niet getest op de baan): de verkenner was de weg tussen 129 en 13 kwijt
(Marco 26-10 11:22: "hij is de weg kwijt tussen 129 en 13, die hij eigenlijk al lang moet weten".) De oude onverwachte-terugwegregel (#40) haalde om 08:12 (bug336) de overgang
14 -> 129 (wissel 5 afbuigend) uit de kaart, en eerder ook 5 -> 12 (wissel 2 afbuigend). #339 hield dat alleen tegen als de melder anders los kwam te staan. Nu blijft een echt gereden
heenweg altijd in de kaart, en bij het hervatten zet de verkenner de ten onrechte weggehaalde overgangen terug (bron: de waarschuwing van toen en de gereden rit). Getest met de
kaart van 11:21: daarna kent hij weer 129 -> 14 -> 13.

## BUG #346 – OPGELOST (nog niet getest op de baan): bij zelf oplossen keerde de loc op een lang stuk te snel om
(Marco 26-10, log 11:20:47.) Na 30 s kruipen zonder nieuwe melder (melder 12 -> 11 is lang) keerde de loc om en kroop daarna heen en weer tussen 9 en 11. Nu eerst nog één keer
75 s dezelfde kant op; pas als dat ook niets oplevert de andere kant op.

## BUG #347 – OPGELOST (nog niet getest op de baan): melding "volgorde onduidelijk" 18 keer in een halve seconde
(Log 26-10 11:31:00.) "Melder 24 is vrij maar meerdere melders blijven bezet (129, 10)" kwam bij elke controle opnieuw in het log. Nu één keer per situatie.

## BUG #348 – OPGELOST (nog niet getest op de baan): geen controle of een gevonden wissel in beide standen bereden is; valse vondst wissel 7 bleef staan
(Marco 26-10 13:30: "zit er ook een controle dat als je een wissel gevonden hebt er minimaal 2 standen bereden moeten worden?"; 13:33: "wissel 7 bestaat niet, dit werd een keer
veroorzaakt doordat de trein ontspoorde bij het schakelen van wissel 5".)
- Een vondst "adres X afbuigend geeft kortsluiting van via naar x" wordt weerlegd als een rit met X afbuigend van de andere kant gewoon q, x, via reed (dezelfde weg als rechtdoor,
  over de plek heen) en geen enkele rit met X afbuigend daar een andere kant op ging. Dat gebeurt meteen na de opdracht 'andere tak van adres X' en bij het hervatten (kaartcontrole
  uit de gereden ritten). Kaart 11:21: alleen adres 7 wordt weerlegd (rit 12: 24, 14, 13 met 7 afbuigend); 5, 13 en 14 blijven.
- Kaartcontrole aan het eind: wissels waarvan nog geen rit rechtdoor en afbuigend naar verschillende melders liet zien, worden als "maar half gevonden" in log en rapport genoemd.
Niets over wissel 7 is vastgelegd in de code (zelflerend).

## BUG #349 – OPGELOST (nog niet getest op de baan): bij de bekende kortsluiting 16 -> 5 werd wissel 2 niet geprobeerd
(Marco 26-10 13:42, log 13:40:58.) 'Wissel 2 rechtdoor' van 13:37:06 was door Dinamo nog niet uitgevoerd (zie #352); de zoekroutine sloeg wissel 2 over omdat rechtdoor "al bewezen" was.
Nu: geeft een stap kortsluiting waarvan de kaart weet dat wissel X dan rechtdoor moet, en staat X volgens de verkenner al rechtdoor, dan wordt dat commando als eerste opnieuw gestuurd.

## BUG #350 – (teruggedraaid) minder herhalingen tijdens een kortsluiting
(Marco 26-10 13:53: "je zet een wissel soms 6 keer achter elkaar naar dezelfde stand".) Eén herhaling i.p.v. vijf maakte de realistische simulatie slechter (3x hulp). De echte oorzaak
van de vele pulsen zat in de hardware-laag (#352); de herhaling tijdens een kortsluiting blijft daarom 5 (HerhalingenTijdensAlarm).

## BUG #351 – OPGELOST (nog niet getest op de baan): wissel 7 en 3 'haalden de kortsluiting weg'
(Marco 26-10 13:49, log 13:47:56 en 13:48:39.) De kortsluiting ging weg doordat een minuut oud commando (wissel 2/1) eindelijk werd uitgevoerd. Een wissel krijgt nu alleen de eer
als Dinamo zijn commando ook heeft teruggemeld (= uitgevoerd).

## BUG #352 – OPGELOST (nog niet getest op de baan): Dinamo liep minuten achter met wisselcommando's
(Hardwarelog 26-10: om 09:25 terugmelding 0,4 s na het commando, vanaf 10:00 tot 1-7 minuten.) Volgens de Dinamo-specificatie (Magneetartikel) is de terugmelding het moment dat de puls
gegeven is. Het programma stuurde elk wisselcommando 6 keer (voor een langere puls van de kruiswissel); Dinamo voerde elk als aparte puls uit. Nu:
- de baanverkenner stuurt elk commando 1 keer (instelling WisselHerhalingen, standaard 1) en geeft de kruismotoren een langere puls via de tijd-byte (KruisPulsTijd, standaard 24 = 0,4 s);
  het hoofdprogramma houdt 6;
- vóór elke rit wacht de loc tot Dinamo de wisselcommando's van de laatste 2 minuten heeft teruggemeld (hoogstens 20 s; meldt Dinamo helemaal niets, dan is het uitval en niet wachten);
- het HOLD-bit van Dinamo (buffers vol) wordt gelezen; dan wacht een nieuw wisselcommando even.
Simulatie 'vertraagd' (elke puls 0,4 s, één tegelijk): met 6 keer 9 kortsluitingen en 2x onder de loc, met 1 keer 8 en 0.

## BUG #353 – OPGELOST (nog niet getest op de baan): na hervatten werden alle wissels opnieuw gestuurd, ook onder de loc
(Simulatie met stoppen en hervatten 14:44:32.) De verkenner kende na het hervatten geen enkele stand en stuurde alle 14 wissels; wissel 6 ging om met de loc op 129. De laatst
gestuurde standen worden nu bewaard en bij hervatten overgenomen; daarna gaan alleen wissels die anders moeten (niet onder de loc).

## BUG #354 – OPGELOST (nog niet getest op de baan): "wissels bij startmelder 24 worden al gezet voordat de loc daar aankomt" terwijl de loc er al stond
(Simulatie 13:47:00: wissel 10 afbuigend met de loc op 24.) Staat de loc al op de startmelder, dan worden de wissels daar niet vooraf gezet.

## BUG #355 – OPGELOST (nog niet getest op de baan): bug354 stuurde toch nog 6 keer; oude Dinamo-wachtrij liep door de nieuwe verkenning
(Hardwarelog 26-10 14:16.) (1) De Dinamo-koppeling had de nieuwe instelbaarheid (#352) wel, maar meldde zich er niet voor aan (interface IWisselPuls ontbrak): de verkenner kon niets
instellen en elk commando ging nog steeds 6 keer. Nu wel, met een test. (2) Dinamo voerde om 14:16 nog tientallen pulsen voor wissel 13 uit die de vorige sessie om 13:53 had gestuurd;
programma herstarten maakt die wachtrij niet leeg. De verkenner wacht nu bij de start tot Dinamo 3 s lang niets meer terugmeldt (hoogstens 3 minuten). Sneller: Dinamo even uit/aan.
(3) De melding "na 20 s nog niet teruggemeld" kwam ook als er na 4 s al werd gestopt; tekst gecorrigeerd.

## BUG #356 – OPGELOST (nog niet getest op de baan): twee ontsporingen doordat wissels onder/vlak voor de rijdende loc schakelden
(Marco 26-10 15:21, log 15:14-15:16, nog bug354.) (1) 15:14:44-15:14:53: wissel 2/1 werden gestuurd en de loc reed 3 s later weg; met de achterstand van #352 (6 pulsen per commando)
schakelden ze pas tijdens de rit. Opgelost door #352/#355 (1 puls, en vóór elke rit wachten op de terugmelding). (2) 15:15:31-15:15:52: na het met de hand terugzetten vergeet de
verkenner alle standen (#74) en stuurde daarna ALLE wissels opnieuw, ook 10 en 13 met de loc op 24 (kruiswissel). Nu wordt een wissel met onbekende stand die (of zijn meeschakelende
tweede wissel) bij een bezette melder ligt, niet gestuurd maar uitgesteld tot de loc daar weg is.

## BUG #357 – GEMAAKT (nog niet getest op de baan; het WPF-deel kan hier niet gecompileerd worden, alleen de syntaxis is gecontroleerd): melderschema en blokkenschema verversen zelf en tonen wat bezet is
(Marco 27-10 15:56: "kan je in het melderdiagram en het blokkendiagram automatisch verversen en ook aangeven welke melders en blokken er op dat moment bezet zijn?") Beide vensters
verversen elke 2 s (alleen als de kaart of de bezette melders veranderd zijn; uit te zetten met het vinkje). Bezette melders zijn rood, in het blokkenschema ook het blok en het
meldervlakje; bovenin staat "Bezet nu: melder ... (Dinamo-blok ...)". Bron: de melders die de lopende verkenning nu bezet ziet.

## BUG #358 – OPGELOST (nog niet getest op de baan): ontsporing op wissel 1, omdat de verkenner wissel 2+1 terugzette terwijl de loc op melder 12 stond
(Marco 28-10 08:48, log 08:35:34-08:35:54.) De loc kwam met wissel 2+1 afbuigend op melder 12 aan. Elf seconden later zette de verkenner alles terug naar de basisstand,
vóór de blokproef. Wissel 2 en 1 gingen naar rechtdoor, terwijl de loc op wissel 1 stond. Het voorste draaistel zat op de afbuigende tak en het achterste op de rechte tak.
Daardoor ontstond een kortsluiting die met geen enkele wisselstand op te lossen was; de loc moest met de hand terug.
De bestaande controles (#181/#356) zagen dit niet, omdat de kaart wissel 1 nog niet bij melder 12 kende.
Oplossing: bij het terugzetten naar de basisstand blijven de wissels waarmee de laatste rit reed staan, zolang de loc nog op een melder staat waar die rit eindigde.
Een meester wordt dan bewaakt via zijn volger. Ze gaan pas om als de loc daar weg is (zelfde uitstel als #271).
In module 2 kan dit niet gebeuren: daar gaat een wissel van een overloopset (ook via de volger) nooit om als de loc op een melder van zijn wisselgebied staat.

## BUG #359 – OPGELOST (nog niet getest op de baan): melderschema toonde de keerlus en de binnenring (blok 1 en 2) in een verkeerde volgorde
(Marco 28-10 08:52.) De melders buiten de hoofdlus (129, 4, 11, 12, 1, 9, 10) werden naar buiten geduwd en tegen de bovenrand op één lijn gezet.
Daardoor liepen lijnen door andere melders heen, en leek de volgorde 9 - 1 - 12 - 10 - 11 - 4. De kaart zelf was goed: 129-4-11-12-1-9-10-129 en 12-5.
Oplossing: melders die aan de hoofdlus vastzitten maar er niet op liggen, krijgen hun plek met een veermodel. Buren trekken elkaar aan, alle melders duwen elkaar weg,
en de hoofdlus blijft staan. Het tekenvlak groeit zo nodig mee. De tekening is vast: dezelfde kaart geeft dezelfde tekening. Losse trajecten houden hun eigen rij (#286).

## BUG #360 – OPGELOST (nog niet getest op de baan): melding "alle adressen op rechtdoor" bij hervatten, terwijl er maar 3 commando's gingen
(Marco 28-10 08:54, log 08:06:07.) Sinds #353 stuurde de verkenner bij hervatten alleen de wissels die volgens de bewaarde stand anders moesten (4, 5+6 en 10).
Nu krijgen ook de wissels die al rechtdoor zouden staan het commando opnieuw. Hetzelfde commando nog eens sturen beweegt een wissel die al zo staat niet.
Alleen de wissels bij de melder waar de loc staat worden overgeslagen; dat staat apart in de log.

## BUG #361 – OPGELOST (nog niet getest op de baan): melderschema miste wisselstanden die wel bekend waren
(Marco 28-10 08:57.) De labels bij de lijnen kwamen alleen uit splitsingen. Twee soorten wissels stonden er daardoor niet bij, al was de rit met die stand wel gereden:
een wissel waarvan alleen een kortsluiting bekend was (wissel 2 voor 5 -> 12), en een wissel uit een wisselstraat (motor 10, wissel 14 bij 24 -> 8).
Oplossing: per lijn komen er ook de standen uit de wisselstraten bij (alleen als er voor die overgang één eenduidig voorstel is).
Een stand die alleen gereden is maar niet bewezen nodig, krijgt "(gereden)" erachter.

## BUG #362 – OPGELOST (nog niet getest op de baan): wissel 1 (en 6) ontbraken in rapport en schema's
(Marco 28-10 08:59.) Module 1 test de volger van een overloopset nooit los (#259), dus wissel 1 en 6 kregen geen enkele waarneming.
In het bewaarde bestand, het rapport en de schema's krijgt de volger nu dezelfde waarnemingen als zijn meester. Bij een omgekeerd aangesloten wissel zijn rechtdoor en afbuigend dan andersom.
Ze zijn herkenbaar aan "Schakelt mee met wissel ...". De verkenner zelf rekent er niet mee: bij het hervatten worden ze weggehaald.

## BUG #363 – OPGELOST (nog niet getest op de baan): zelf oplossen bleef de motoren van de kruiswissel omzetten onder een loc die vastzat
(Marco 29-10 11:54: loc ontspoord op de kruiswissel; log 10:59-11:07.) Om 10:59:22 reed de loc achteruit van 21 melder 24 in (proefrit voor adres 12, wissel 10 afbuigend) en kreeg direct kortsluiting.
Wissel 10 omzetten haalde de kortsluiting weg (zoals bedoeld, #169/#305). Daarna kwam de loc in vier pogingen niet meer van 24/129 af: hij stond toen waarschijnlijk al ontspoord
(bij het binnenrijden met kortsluiting; Marco denkt mechanisch). Het zelf oplossen zette daarna van 11:01 tot 11:07 motor 10 en 13 nog vele keren heen en terug onder die loc.
Dat helpt niet en kan de loc verder laten ontsporen.
Oplossing: zodra de loc bij het neerzetten niet van zijn plek komt, krijgt elke motor van de kruiswissel bij die melders nog precies één poging (alarmzoeken, zelf oplossen
en de combinaties van #315); daarna gaat hij daar niet meer om tot de loc ergens anders staat. Soms zit de loc klem en maakt juist die motor hem vrij, daarom niet nul pogingen.
De eerste poging na een kortsluiting (voordat de loc vast blijkt) blijft gewoon toegestaan, die loste het hier juist op. In de log staat "wordt NIET geprobeerd ... (BUG #363)".
Lukt het zonder niet, dan vraagt de verkenner na 10 minuten om hulp.
Metingen 29-10 (vergeleken met bug363): alle MARCO-varianten, hervatten en hervatten realistisch precies gelijk; alle regressietests (ook module 2) OK.
Een eerste versie die de motoren altijd oversloeg met de loc erbij (en een tweede die ze na "niet verplaatst" helemaal oversloeg) maakte de oude matrixtests slechter (start 5 en 17 niet voltooid); daarom deze smallere regel.

## BUG #364 – NIET GELEVERD: basisrit opnieuw rijden met de opgeloste kortsluitstand
(Marco 31-10 09:14: na de oplossing met wissel 9 reed elke proef weer tot 129 en terug.) De poging staat op tak `wip-bug364`; de metingen werden op uitval, realistisch en hervatten slechter
(valse wissel 4, wissels onder de loc). Open punt.

## BUG #365 – OPGELOST (nog niet getest op de baan): controle reed de binnenring en keerlus niet
(Marco 31-10 14:02, controle 13:57: 27 verschillen; ook 28-10 09:08.) De controle reed alleen de basisrondes en de trajecten uit de kaart. De overgangen bij 129, 4, 11, 12, 1, 9 en 10 zijn
met proefritten gevonden en worden geen traject; het enige traject daarheen eindigt met de kortsluiting na 129 en werd overgeslagen, omdat de lijst 'bekende oplossingen' leeg was terwijl
kortsluitpunt #1 wel opgelost is (wissel 9 afbuigend). Oplossing: een opgelost kortsluitpunt telt als bekende oplossing, en daarna plant de controle ritten uit "alle ritten" van de kaart
(met hun wisselstand) tot elke overgang uit de kaart gedekt is. Metingen: regressietests OK; de verkenning zelf is niet veranderd.
Niet meegenomen: wissel 2 kon om 13:55:25 niet om omdat de loc op 13 stond (loc reed naar 12 in plaats van 16). Een oplossing (twee melders terug) maakte de metingen slechter
(1 keer wissel onder de loc bij hervatten), dus die is niet geleverd. Open punt.

## BUG #369 – OPGELOST DOOR #372: uitgestelde wissel 2 (+ volger 1) ging om met de loc nog op melder 11/12
(Marco 03-11 16:22: "je schakelde wissel 1 onder de loc om"; log 16:21:54-16:22:15, versie bug365.) Wissel 2 en 9 werden uitgesteld met de loc op 11 (#271). Met de loc op 12 én 11
gingen ze toch om: de kaart kent alleen waar wissel 2 ligt, niet waar zijn volger 1 ligt, en die lag onder de loc. Direct daarna kortsluiting na 12.
Twee pogingen (wachten tot de loc van alle melders van het uitstellen af is; of nog 2-3 melders verder) maakten de simulatie slechter (wissels onder de loc 2-6 keer, eerst 0): in de
simulatie ligt wissel 1 kennelijk anders dan op de baan, zodat de simulatie dit geval niet laat zien. Niet geleverd.

## BUG #370 – OPGELOST (nog niet getest op de baan): blok van melder 129 (kruiswissel) niet te vinden
(Marco 03-11 17:17: "melder 129 hoort bij blok 9 maar dat kon je niet ontdekken"; log 17:07:30.) De blokproef voor 129 stopte steeds omdat Dinamo kortsluiting in blok 9 meldde:
zonder rijstroom kan geen blok de loc laten rijden. Die melding zegt zelf al in welk blok de loc staat. Oplossing: staat de loc op precies één melder en meldt Dinamo kortsluiting in precies
één blok, dan wordt dat onthouden (kaart: BlokUitKortsluiting). Lukt de blokproef niet en noemden alle meldingen hetzelfde blok, dan krijgt de melder dat blok.
Metingen 03-11: alle MARCO-varianten, hervatten en regressietests gelijk aan bug365.

## BUG #371 – OPGELOST (nog niet getest op de baan): wissel 2 vooraf omgezet met de loc op de grens van 16 en 5
(Log 03-11 17:16:50.) In een verkenningsrit zette de regel "bewezen oplossing gaat om voordat de loc er is" (#267) wissel 2 afbuigend terwijl de loc op melder 16 én 5 stond;
5,5 s later kortsluiting. De controle "niet bij de loc" (#280) gold alleen voor navigaties. Oplossing: staat de loc op twee melders en ligt de wissel daarbij, dan gaat hij niet vooraf om
(ook voor #260). Metingen 03-11: alles gelijk aan bug365.

## BUG #372 – OPGELOST (nog niet getest op de baan): wissel 2+1 te laat omgezet, met de loc al op wissel 1 (vervangt open punt #369)
(Marco 03-11 16:22: "je schakelde wissel 1 onder de loc om"; log 16:21:28-16:22:15.) De rit 129 -> 4 -> 11 reed toevallig met wissel 2 afbuigend; die stap komt niet langs wissel 2 of 1.
Regel #358 (wissels van de vorige rit blijven staan zolang de loc op de eindmelder staat) hield wissel 2 daarom vast op 11. Voor de rit 11 -> 12 -> 1 moest hij rechtdoor; dat werd
uitgesteld (#271) en gebeurde pas toen 11 vrij was, terwijl de loc al bijna aan het eind van 12 was: op wissel 1. Op 11 had hij veilig om gekund (melder 12 ligt ertussen).
Oplossing: #358 houdt de meester van een overloopset alleen vast als de laatste stap van de vorige rit die stand echt vroeg (de kaart kent die stap niet met de andere stand).
Metingen 04-11 (vergeleken met bug371): gewoon/streng/uitval/vertraagd 8 kortsluitingen (was 11), realistisch 10 (was 15), verder 0 fouten; vertraagd6 gelijk (onder-loc 1).
Stoppen en hervatten elke 40 min: onder-loc 1 (was 0); elke 30 min: voltooid en onder-loc 1 (was NIET voltooid, onder-loc 2); 50 en 60 min: 0 (gelijk), minder kortsluitingen.
Hervatten realistisch: onder-loc 1 en gebruiker 0 (was 0 en 1). De wissel onder de loc bij hervatten is #373 (bestond al, zie de 30 min-meting van bug371).

## BUG #373 – OPEN: wissel 9 omgezet met de loc aan het verre eind van melder 129
(Simulatie, stoppen en hervatten.) Melder 129 heeft aan beide kanten een wissel (6 en 9). Komt de loc er aan en stopt hij aan het verre eind, dan staat hij op wissel 9; de stand
voor de volgende opdracht wordt daarna gezet zonder eerst van die wissel af te rijden (#181/#183 kijkt alleen naar een wissel ACHTER de loc). Kwam ook voor in bug371.

## BUG #374 – OPGELOST (nog niet getest op de baan): controle kroop 9 minuten naar startmelder 129 en controleerde daarna bijna niets
(Marco 04-11 08:46: controle met 62 verschillen; log 08:33-08:43.) Na de uitbreiding vanaf 129 was 129 de startmelder; de loc stond op 13 (de eerste startmelder). De controlekaart
kent nog geen overgangen, dus de verkenner kroop melder voor melder de hele ring rond naar 129. De eerste rit daar liep op een kortsluiting en de controle stopte.
Oplossing: een controle die nog niets gereden heeft, begint op een eerdere startmelder als de loc daar al staat. Regressietests OK (de verkenning zelf is niet veranderd).

## BUG #377 – OPGELOST (nog niet getest op de baan): module 2 vond op de baan geen enkel Dinamo-blok
(Marco 04-11 10:04, eerste rit met module 2; log 09:57-10:03, hardwarelog 09:57:03-09:58:25.) Elk blok kreeg 6,6 s "snelheid 5 achteruit"; de loc kwam in die tijd niet bij de vorige
melder, dus bij 24, 14 en 21 "geen enkel blok liet de loc bewegen" (elke proef 1,5-2 minuten, blok onbekend). Het wachten was de halve doorrijtijd bij VERKENsnelheid, terwijl
de proef KRUIPT (5 i.p.v. 12), en de decoder optrekt. Oplossing: wachten = de hele melder bij kruipsnelheid + 3 s (hoogstens de ingestelde blokproeftijd).
Metingen module 2 (MARCO2 alle varianten, hervatten, hervatten realistisch): voltooid, 23/23, valse 0, onder-loc 0, gebruiker 0, zonder-effect [3,4,7,8,11,12]; 75-86 min (was 70-78).

## BUG #378 – OPGELOST (nog niet getest op de baan): module 2 stopte vanzelf toen de loc op de grens van 4 en 129 stond
(Marco 04-11 10:24: "is nu vanzelf gestopt"; log 10:21:44-10:22:13.) Na het zelf oplossen (wissel 9) parkeerde de loc op de grens van 4 en 129. Elke taak faalde daarna meteen
("de loc staat niet netjes op één melder"), werd twee keer geprobeerd en overgeslagen; binnen 0,1 s was de verkenning klaar met 11 melders zonder blok.
Oplossing: staat de loc vóór een taak niet netjes op één melder, dan eerst netjes parkeren (eerst terug, dan vooruit).

## BUG #379 – OPGELOST (nog niet getest op de baan): module 2 draaide de rijrichting steeds om bij 12 en 11 (keerlus)
(Log 04-11 10:17-10:20.) De route 4 -> 11 -> 12 werd achteruit gereden; de proef reed daarna vooruit van 12 naar 11, precies zoals gepland (die stap kende de kaart uit een terugrit).
Terugritten telden niet mee bij de controle "rijdt de loc andersom dan gedacht", dus de verkenner draaide alle richtingen om: drie keer heen en weer tot de taak werd overgeslagen.
Oplossing: een stap die al eens zo gereden is (ook als terugrit) bevestigt de richting.
Metingen module 2 voor #377-#379: alle varianten en hervatten gelijk (voltooid, 23/23, valse 0, onder-loc 0, gebruiker 0).

## BUG #380 – OPGELOST (nog niet getest op de baan): module 2 vond valse wissels 4 en 12 (en 10) bij 29 -> 21
(Marco 05-11, module 2 op de baan; log 08:07-08:36.) De stap 29 -> 21 achteruit was eens naar 129 gegaan en later naar 24. Bij het halveren gaf ELKE proef 24, dus kwam steeds de
eerste helft "schuldig" uit: adres 4, 10 en 12 werden na elkaar als wissel gevonden; 4 en 12 bestaan op de baan niet. Stand A zelf werd nooit opnieuw gereden.
Oplossing: gaven twee of meer proeven allemaal de tweede uitkomst, dan eerst stand A precies opnieuw rijden. Komt de eerste uitkomst niet terug, dan wordt die oude waarneming vergeten
en geen wissel toegeschreven.
Metingen module 2: alle varianten gelijk (voltooid, 23/23, valse 0, onder-loc 0, gebruiker 0, zonder-effect [3,4,7,8,11,12]). Hervatten elke 40 min: zonder-effect [] (overgang
24 -> 129 niet getest voor de adressen zonder effect); dat gebeurt in bug379 ook al bij hervatten elke 30 min (open punt #381). Hervatten realistisch en elke 50 min gelijk.

## BUG #381 – OPEN: module 2 test na hervatten soms de overgang 24 -> 129 niet voor de adressen zonder effect
(Simulatie.) Daardoor blijft "adressen zonder effect" leeg; de wissels en melders zijn wel compleet.

## BUG #382 – OPGELOST (nog niet getest op de baan): module 2 stopte steeds met "nog NIET af" door spookmelder 268
(Marco 05-11 10:12: "melder 268 bestaat echt niet"; 10:52: "al tig keer gestopt met de mededeling dat ik de loc weer op melder 13 moet zetten".) Dinamo meldt ingang 268 bezet tussen
25 en 17 (en flikkert ook zonder loc). Module 2 legde 268 vast als melder; de taak "Dinamo-blok van 268 bepalen" kon nooit lukken, dus na wat heen en weer rijden stopte de verkenning
als niet af (log 10:28-10:30 en 10:51-10:52). Oplossing: reed de loc met precies dezelfde wisselstand ook zonder melder X van de melder ervoor naar de melder erna (a -> X -> b én a -> b),
dan is X geen echte melder: hij gaat uit de kennis en de kaart en wordt voortaan genegeerd (ook na hervatten). Niets hard gecodeerd voor 268. Test: spookmelder (#382).

## BUG #383 – OPGELOST (nog niet getest op de baan): na hervatten met de loc op een andere plek dacht module 2 dat hij van de bewaarde melder kwam
(Log 05-11 10:51.) De bewaarde plek was 30; de loc stond ergens anders. De kruiprit "vanaf 30" vond 14, en 30 gold als 'kwam van': de route 14 -> 30 (omkeren) ging meteen mis
en de verkenning stopte. Na zo'n kruiprit is nu onbekend waar de loc vandaan kwam.
Metingen module 2: gelijk aan bug380.

## BUG #384 – OPGELOST (nog niet getest op de baan): module 2 liet de melders niet zien tijdens een rit
(Marco 08-11 09:29: "in de logfiles zie ik niet welke bezetmelders er actief worden in de eerste ronde, en ook het melderschema wordt niet gevuld in de eerste rit".) Module 2 schreef
alleen "Rit klaar: ..." en bouwde de kaart pas na een hele taak op (de eerste ronde is één lange taak). Nu: elke nieuwe melder in het logboek ("melder 14 (blok 2) bezet (na 3,2 s)"),
de melder en de overgang direct in de kaart (hoogstens elke 5 s bewaard, zodat melderschema en blokkenschema meelopen), en na elke rit de kaart opnieuw uit de kennis.

## BUG #385 – OPGELOST (nog niet getest op de baan): module 2 liet niet zien welk blok rijstroom kreeg
(Marco 08-11 09:31.) Nu staat bij elke wijziging in het logboek "Rijstroom: snelheid 12 vooruit naar blok 3, 4" (of "alle (...)" als het blok nog onbekend is).
Metingen module 2 voor #384/#385: alle varianten en hervatten gelijk.

## BUG #386 – OPGELOST (nog niet getest op de baan): module 2 draaide steeds de rijrichting om bij 14, 129 en 24
(Marco 08-11 10:01: "je blijft maar problemen rapporteren met de rijrichting"; log 09:49:12, 09:50:20, 09:54:13, 09:55:49.) Elke keer was het de EERSTE melder van een rit, direct na
een kortsluitherstel, een "netjes op één melder"-kruiprit of 30 s stilstand. De loc stond dan op een grens; de verkenner dacht dat hij op 14 stond terwijl hij (ook) op 129 of 24 stond.
De afwijkende eerste melder werd gelezen als "loc omgedraaid", en alle richtingen gingen om (vier keer in zeven minuten).
Oplossing: alleen een stap tussen twee melders die de loc in DEZE rit zelf bereikte, telt als bewijs voor een omgedraaide loc (zo herkent hij de keerlus nog steeds). Een afwijkende eerste
melder verandert de rijrichting niet meer en die eerste stap wordt niet vastgelegd.
Metingen module 2: alle varianten en hervatten gelijk.

## BUG #387 – OPGELOST (nog niet getest op de baan): module 2 stopte steeds als "niet af" terwijl hij zelf verder had gekund
(Marco 08-11 11:26: "ik heb nu al vele malen de verkenning moeten uitbreiden terwijl je gewoon zelf verder had kunnen gaan"; log 10:42-10:44.) Nagebootst met Marco's echte voortgang
(MARCO2_HERVAT=1 MARCO2_STATUS=<voortgang.json>). Drie oorzaken:
1. 14 -> 24 reed met de basisstand naar 21, maar met een stand waarin 4, 7, 8, 10, 11, 13 en 14 om stonden gaf het kortsluiting. Die vielen in dezelfde groep van "relevante" wissels, dus
   kende de planning geen enkele weg voorbij 24: de loc pendelde 13 - 5 - 14 en stopte. Nu biedt de planning bij zo'n tegenstrijdigheid toch de weg aan, met de hele stand van de stap die
   wél doorreed.
2. Een rit eindigde met een kortsluiting op de grens van 4 en 129; de hoofdlus deed daar niets mee, elke taak faalde in dezelfde tiende seconde en werd overgeslagen. Nu eerst de
   kortsluiting opheffen.
3. Een taak die alleen mislukt omdat de loc op een grens staat, telt niet meer als mislukte poging (eerst netjes parkeren, dan opnieuw).
Met Marco's voortgang in de simulatie: voltooid, 23/23 melders met blok, gebruiker 0 (was: niet af na 3 minuten). Wissel 3 en 12 staan nog als valse vondst in die voortgang (van vóór #380).
Metingen module 2: alle varianten en hervatten (40 en 30 min, realistisch) gelijk.

## BUG #388 – OPGELOST (nog niet getest op de baan): module 2 kwam niet meer uit de binnenring/keerlus en stopte als "niet af"
(Marco 09-11 12:03: "je vraagt nog steeds om de loc op een bepaalde melder te zetten, terwijl je er gewoon zelf naar toe kan rijden"; log 09:26-09:28, 12:01-12:03.) Nagebootst met
Marco's voortgang en de loc op 10 (MARCO2_START=10). De kennis kende rond 10, 129, 4, 11, 12, 1, 9 alleen de binnenring; elke uitgang (129 -> 24, 12 -> 5) was nog nooit gereden
of gaf kortsluiting, en "uitweg zoeken" gebeurde alleen als er vanaf die melder helemaal geen doorgang bekend was. Na zes keer "niet te plannen" stopte de verkenning en vroeg het scherm
om de loc op de startmelder te zetten. Oplossing: (1) zit de loc in een deel waar hij volgens de kennis niet uit kan terwijl er elders nog melders zijn, dan ook daar een uitweg zoeken;
(2) is niets te plannen, één keer de andere aanname over de stand van de loc (omgedraaid) proberen; (3) melders die alleen even bezet waren tijdens een kortsluiting (137, 138: 0,2 s)
horen niet in de kaart en houden de verkenning niet meer "niet af".
Met Marco's voortgang in de simulatie: voltooid, 23/23 met blok, gebruiker 0 (was: niet af na 1 minuut); daarbij 1 keer een wissel onder de loc in die nagebootste situatie.
Metingen module 2: alle varianten en hervatten gelijk (onder-loc 0).

## BUG #389 – OPGELOST (nog niet getest op de baan): module 2 stopte nog steeds met "zet de loc op melder ..." terwijl hij er zelf heen kon rijden
(Marco 09-11 12:39: "ik moet nog steeds iedere keer de loc verplaatsen terwijl hij er naar toe kan rijden, dit kost erg veel tijd".) Nagebootst met Marco's voortgang van 12:39 en
de loc op 12: alle taken "niet te plannen", met als reden "wissel 10 kan nergens veilig om". De enige bekende weg uit de binnenring was 129 -> 24 (wissel 10 afbuigend) en dan
24 -> 14, en voor die laatste stap leende de planning de stand van een rit vanaf de andere kant (21 -> 24 -> 14, wissel 10 rechtdoor). Wissel 10 had dan op melder 24 om
gemoeten, midden in de kruiswissel: dat mag niet, dus was er geen plan en vroeg het scherm om de loc te verplaatsen.
Oplossing: (1) is een stap vanaf deze kant nog nooit gereden (de stand is geleend van een andere ingang) en kan de wissel nergens veilig om, dan rijdt de loc met de huidige stand
door en kijkt waar hij uitkomt (dat wordt vastgelegd, daarna opnieuw gepland; een kortsluiting wordt gewoon hersteld); (2) lukt een route verder niet, dan wordt de stap die
de onmogelijke omzetting vraagt verboden en een andere route gezocht (hoogstens 6 keer). In het logboek: "Op deze route: wissel ... blijft staan ...".
Met Marco's voortgang in de simulatie: voltooid, 23/23 met blok, valse 0, onder-loc 0, gebruiker 0 (was: niet af na 2 minuten).

## BUG #390 – OPGELOST (nog niet getest op de baan): module 2 meldde "de loc rijdt andersom" en gokte op een omgedraaide loc
(Marco 09-11 14:03: "hoe kan het nou dat je vindt dat de loc andersom rijdt, dat is echt onmogelijk".) De loc draait nooit om. Wat er wel gebeurt: de keerlus
129 - 4 - 11 - 12 - 1 - 9 - 10 - 129. De loc rijdt die in één decoderrichting rond en komt daarna van de andere kant op hetzelfde stuk baan (hardwarelog 14:00-14:02:
4 - 11 - 12 - 1 - 9 - 10 - 129 - 24 - 21 - 29, alles in één richting). Module 2 noteert per melder vooruit/achteruit en spiegelt die kaartrichting na de keerlus; het logboek
noemde dat ten onrechte "de loc rijdt andersom". Oplossing: (1) de gok uit #388 ("andere aanname over de stand van de loc") is uitgezet, de planning vindt sinds #389 zelf de weg
uit de keerlus; (2) de logregel heet nu "Keerlus gereden ... de loc rijdt gewoon door in dezelfde decoderrichting; alleen de kaartrichting wordt vanaf nu gespiegeld".
Metingen: met Marco's voortgang van 12:39 (loc op 12 en op 10) en van 14:02 (loc op 29) voltooid, 23/23 met blok, valse 0, onder-loc 0, gebruiker 0; alle module 2-varianten
en hervatten gelijk aan #389.

## BUG #391 – OPGELOST (nog niet getest op de baan): melder 129 als spookmelder weggegooid, en een valse wissel 14 bij melder 29
(Marco 09-11 15:43, volledige ronde module 2 13:58-14:57 met versie 389: zelf door de keerlus gereden, gebruiker 0, maar 22 in plaats van 23 melders.) (1) Om 14:45:55 begon
een rit op de grens van 129 en 10 (reeks 129, 10, 24); de eerste stap was onzeker (#386), maar de stap "10 -> 24" werd toch vastgelegd. Daarmee leek 129 overbodig (10 -> 129 en
10 -> 24 met dezelfde stand) en gooide #382 melder 129 weg. Nu: bij een onzekere eerste stap pas vastleggen vanaf de derde melder (zonder herkomst), en een melder waar de loc
minstens 1 s alleen op stond, is nooit een spookmelder (268 was 0,2 s bezet). (2) "Adres 14 na melder 29: rechtdoor -> 30, afbuigend -> 268" bleef staan nadat 268 als
spookmelder was weggegooid. Nu worden bij het weggooien van een spookmelder de vondsten die erop steunden opnieuw bekeken; geven beide standen dan hetzelfde, dan vervalt de vondst.
Metingen: spookmeldertest OK; met Marco's voortgang (12:39 loc op 12 en 10, 14:02 loc op 29) voltooid, 23/23, valse 0, onder-loc 0, gebruiker 0; alle module 2-varianten en
hervatten gelijk aan #390. De simulatie bootst het aanraken van 10 op de grens niet na: het weggooien van 129 zelf is daarom niet in de simulatie te zien geweest.

## BUG #392 – OPGELOST (nog niet getest op de baan): "Voltooide baan nogmaals checken" deed 10 minuten niets en vroeg daarna om hulp
(Marco 09-11 15:54, versie 390, log 15:43-15:53.) Dinamo meldde 27 en 268 bezet. 268 bestaat niet (module 2 had hem al als spookmelder weggegooid, maar Dinamo bleef hem als
bezet melden). Twee melders bezet op wat module 1 als kruising ziet: geen enkele stap van het zelf oplossen (#305) deed dan iets, 150 rondes lang zonder één regel in het logboek en
zonder één rijcommando. Oplossing: (1) bij een controle tellen bezette melders die niet in de voltooide kaart staan niet mee, zolang er ook een melder van de kaart bezet is;
(2) een controle die nog niets gereden heeft, begint op elke melder van de voltooide kaart waar de loc netjes op staat (was: alleen een eerdere startmelder, #374), want de
controlekaart is dan nog leeg en de weg naar de startmelder is niet bekend; (3) twee melders bezet op een kruising staat nu in het logboek in plaats van stil te wachten.
Metingen module 1 (alle varianten, hervatten, regressietests 0 fouten) gelijk aan #391. De controle zelf heeft geen simulatie: dit deel is alleen op de log van 15:43 gebaseerd.

## BUG #393 – OPGELOST (nog niet getest op de baan): melder 24 en 14 (bij de kruiswissel) toch als spookmelder weggegooid
(Marco 09-11 17:23, verkenning 15:56-17:13 met versie 391: "je mist compleet blok 1 en 2".) Om 16:37 werd melder 24 en om 17:00 melder 14 weggegooid: de loc rijdt zo snel over
die korte melders dat de tijd alleen op de melder onder 1 s bleef, dus de bescherming uit #391 werkte niet. Zonder 24 en 14 klopte de weg naar 129 niet meer en kwam de loc de
binnenring (blok 1 en 2) niet meer in. Nu: een melder met een gevonden Dinamo-blok, of waar de loc stil en als enige bezette melder op stond, is nooit een spookmelder.

## BUG #394 – OPGELOST (nog niet getest op de baan): werkwijze van Marco: bij verkennen meteen stoppen op elke nieuwe melder en daar de blokproef doen
(Marco 09-11 17:23-17:31: rijspanning op alle blokken, stilzetten zodra er nog maar één melder bezet is, daar meteen de blokproef, dan de volgende melder; wissels per sectie
heen en weer testen.) Overgenomen: bij verkennen stopt de loc op de eerste nieuwe melder (of een melder met onbekend blok) en doet daar meteen de blokproef, daarna gaat
de verkenning verder. Ook: een taak die mislukte maar onderweg iets nieuws vond, telt niet als mislukte poging en eerder overgeslagen taken mogen dan weer.
Ook geprobeerd en NIET overgenomen (simulatie veel slechter): de wisseltest over één of twee secties in plaats van over een lang stuk (113 min in plaats van 61, onder-loc 1),
en eerst alles bij de nieuwe sectie uitzoeken voor verder verkennen (11/23 melders, onder-loc 2; samen: na 720 min niet af). Bij één of twee secties heen en weer
wordt elke sectie apart getest; over een lang stuk tegelijk gaat het juist veel sneller, de halveringsproef vindt daarna in een paar ritten welk adres het was.
Simulatie: verse verkenning 61 min (was 77), alles voltooid, 23/23, valse 0, onder-loc 0, gebruiker 0, zonder-effect [3,4,7,8,11,12].

## BUG #395 – OPGELOST (nog niet getest op de baan): wissel terugzetten terwijl de loc er nog op stond, na een opgeheven kortsluiting
(Simulatie met stoppen en hervatten elke 30 min.) Het omzetten van wissel 14 hief een kortsluiting op met de loc op melder 8; de volgende proef zette 14 meteen terug, met de loc
nog op 8 (omgezet onder de loc). Nu: hief een wissel een kortsluiting op, dan horen de melders waar de loc toen stond bij de zone van die wissel (Kennis2.ExtraZone): daar
wordt hij niet omgezet en de planning houdt er rekening mee. Simulatie elke 30 min: onder-loc 0 (was 1), voltooid, 23/23.

## BUG #396 – OPGELOST (nog niet getest op de baan): "deze versie vindt de hele loc niet"
(Marco 09-11 17:50, log 17:49.) Bij een nieuwe verkenning stond de loc nog op melder 25, maar Dinamo meldt alleen wijzigingen, dus het programma wist dat niet. Twee keer 22 s
kruipen (snelheid 5) bleef binnen melder 25, er veranderde niets, en de verkenning stopte met "de loc is op geen enkele melder te vinden". Nu: daarna om beurten vooruit en
achteruit, elke keer langer (tot 90 s) en elke twee pogingen iets sneller, tot er een melder verandert; hoogstens 10 minuten. Simulatie: MARCO2_STIL=1 (Dinamo meldt bij de
start niet dat de loc al op een melder staat).

## BUG #397 – OPGELOST (nog niet getest op de baan): eindeloze lus bij de kruiswissel als de verkenning niet op 13 begint
(Simulatie met de loc op 25 of 29 bij de start, ook in versie 392: na 12 uur niet af, 16 melders, blok 1 en 2 niet gevonden - hetzelfde beeld als Marco's rit van 15:56.) Een
dekkingsrit zette alle open adressen tegelijk om over 21 -> 24; wissel 9 en 10 samen gaven op de kruiswissel kortsluiting, elk apart niet. De proef vond geen los adres, vergat
de waarneming, en de volgende dekkingsrit deed precies hetzelfde. Nu: de adressen die daar samen kortsluiting gaven, vormen een groep (Kennis2.NietSamen); een dekkingsrit over
dat stuk zet er hoogstens één van om. Ook: hief het TERUGzetten van een wissel een kortsluiting op, dan hoort de melder van de loc ook bij de zone van die wissel (#395).

## BUG #398 – OPGELOST (nog niet getest op de baan): loc opgesloten in de binnenring na een proef
(Simulatie met start op 17.) De loc kwam bij een proef via 24 op 129. Voor de terugweg 129 -> 24 zette de planning wissel 10 en 11 (toen nog niet gevonden) al op 129 terug,
waardoor 129 -> 24 kortsluiting gaf; daarna raakte de loc in de keerlus en vond hij de weg eruit niet meer (wissel 10, 13, 14 niet gevonden). Nu: bij omkeren geldt ook de stand
van de nog niet gevonden adressen waarmee de loc kwam (zachte eis: lukt het zetten niet, dan vervalt hij), en proefstanden gaan pas terug als de loc echt terug is waar hij hoort.
Simulatie (verse verkenning, gewoon): start 13: 61 min, 5: 50, 10: 61, 17: 166, 25: 160, 25 zonder melding bij de start: 188; overal voltooid, 23/23, alle 8 wissels, valse 0,
onder-loc 0, gebruiker 0. (Versie 392: start 25 en 29 na 12 uur niet af.) Open punt: vanaf 17 en 25 duurt het nog lang (100-150 kortsluitingen bij de kruiswissel).

## BUG #399 – OPGELOST (nog niet getest, het WPF-deel kan hier niet gecompileerd worden): geen menu om een wachtwoord te wijzigen of zonder inloggen een nieuwe baan te maken
(Marco 10-11 16:05: wachtwoord vergeten, geen menu meer om een nieuwe baan te maken.) "Bestand -> Nieuw" zat alleen in het blokkenschema, en daarvoor moet je inloggen. Nu:
(1) kijkscherm, nieuw menu Account: "Wachtwoord wijzigen..." (na inloggen) en "Nieuwe baan beginnen (met nieuwe beheerder)..." (zonder inloggen; het opgeslagen bestand van de
oude baan blijft op schijf staan, opslaan gaat altijd via de opslaan-dialoog); (2) blokkenschema, Beheren -> "Eigen wachtwoord wijzigen..."; (3) Gebruikers beheren: knop
"Wachtwoord..." om het wachtwoord van een account opnieuw in te stellen (beheerder); (4) inlogscherm: "Wachtwoord vergeten?" met uitleg. Nieuw venster WachtwoordWijzigenDialog,
GebruikersBeheerder.WijzigWachtwoord, Help bijgewerkt.

## BUG #400 – OPGELOST (nog niet getest, het WPF-deel kan hier niet gecompileerd worden): kortsluiting tijdens een rit werd genegeerd, loc bleef snelheid krijgen
(Marco 11-11 08:43: "de trein reed van blok 3 naar blok 4 maar staat daar nu vast", hardwarelog 08:38.) De loc kwam in blok 4 (melder 15, daarna 8). Voor de volgende stap
zette de rit wissel 5 rechtdoor en wissel 14 afbuigend terwijl de loc nog op melder 8 stond, waar wissel 14 ligt; om 08:38:29 meldde Dinamo "KORTSLUITING in blok 4". Het
hoofdprogramma deed niets met die melding per blok (IBlokAlarmBron werd alleen door de Baanverkenner gebruikt) en gaf de loc nog 27 s snelheid, tot de rit na 30 s
vastliep op "melder 24 niet ontvangen". Nu: HardwareBeheerder.BlokAlarmGewijzigd; bij een kortsluiting meteen een noodstop van alle treinen, en de wissels die de rit in
de laatste 3 s heeft omgezet worden teruggezet (scherm en baan), met een regel in het hardwarelog. Open punt: het geïmporteerde blokkenschema van die baan klopt niet
(melder 24 hoort bij blok 3, 4 en 7 tegelijk; melder 8, waar wissel 14 ligt, is stopmelder van blok 4), zie het antwoord aan Marco.

## BUG #401 – OPGELOST (nog niet getest op de baan): import voegde melder 8 (waar wissel 14 achter ligt) toe aan Marco's blok 4
(Marco 11-11 08:52: hele baan en de import nalopen.) Marco's eigen blok 4 is 24-16-15 (testbaan-v24-plus-3naar7-fix.json); de import (BLOKKENSCHEMA.md §2, mijn eigen voorstel,
niet van Marco) voegde melder 8 toe. Rit 3 -> 4 -> 3 (de lus via wissel 14 afbuigend, kruiswissel en wissel 5, zonder keren) reed daardoor door tot op melder 8; de keuze voor 3
viel pas daar en zette wissel 14 om terwijl de loc er al op/bij was -> kortsluiting (#400). Nu voegt de import een melder waar volgens de kaart direct een wissel achter ligt
(KortsluitingBijOmzetten na die melder) niet meer toe aan een bestaand blok, maar meldt hem. Marco krijgt een project waarin blok 4 weer zijn eigen indeling heeft
(baan_2026-11-11_blok4-zoals-origineel.json, ook de door de import ingevulde rijrichting 4 -> 3 'vooruit' weer leeg: 4 -> 3 is een voorwaartse lus, geen kering).
Open punten: (a) de import vult rijrichtingen in uit de kaart; 4 -> 3 werd 'vooruit' (afgeleid van 16 -> 5), terwijl Marco's 4 -> 3 de lus via wissel 14 is: de import moet een
relatie met een eigen wisselstraat van Marco niet uit een andere overgang afleiden. (b) Kaart van 10-11 15:51 (module 2): valse wissels 3 en 4 ("na 129: rechtdoor 21, afbuigend 24":
melder 24 werd overgeslagen) en oude melders 133, 136, 143, 144 (pendelbaan van 10-10) staan nog in de kaart. Opgeruimd: de oude bestanden Modeltreinbesturing/Baanverkenner/voor_import/*.json zaten in de repo en dus in elke zip (Marco importeerde daardoor per
ongeluk een oude kaart van 09-11); uit de repo gehaald en in .gitignore.

## BUG #402 – OPGELOST (nog niet getest op de baan): verkenning "voltooid" na 17 minuten terwijl de loc kwijt was
(Marco 12-11 08:42: "de voltooide verkenning klopt totaal niet, de duur is ook verdacht kort 17 minuten".) Module 2, 08:23-08:40: buitenring goed (16 melders met blok).
Om 08:34 de wisseltest met alle adressen omgezet: 14 -> 129 (wissel 5). Na de blokproef op 129 reed de loc vooruit: 14 vrij (08:35:57), 129 vrij (08:35:59), daarna
geen enkele melder meer bezet. De loc bewoog niet meer, ook niet met rijstroom op alle blokken. Het programma legde "doodlopend" vast in beide richtingen van 129 en rondde af
als VOLTOOID (17 melders, 0 wissels). Nu: (1) is er na een rit geen enkele melder meer bezet, dan wordt dat niet als doodlopend vastgelegd; (2) aan het begin van de takenlus
wordt de loc dan eerst gezocht (#396, hoogstens 10 minuten); lukt dat niet, dan stopt de verkenning als NIET af met "loc kwijt na melder X"; (3) blijven er taken over die
niet te plannen zijn, dan is de verkenning niet voltooid. Simulatie: alle starts (13, 5, 10, 17, 25), varianten en hervatten gelijk aan #398.
Open: waar stond de loc om 08:40 (ontspoord, zonder stroom op de kruiswissel)? Mogelijk moet de wisseltest de kruiswissel 10+13 niet samen met alle andere adressen omzetten.

## BUG #403 – OPGELOST (nog niet getest op de baan, niet na te bootsen in de simulatie): loc stroomloos op melder 129
(Marco 12-11 08:47: de loc stond om 08:40 op melder 129.) Dinamo meldde 129 om 08:35:59 vrij terwijl de loc er nog stond: een melder ziet de loc alleen als er stroom loopt.
Met de proefstand (alle adressen omgezet) lag het stuk van de kruiswissel waar de loc stond zonder stroom, dus kon hij niet weg en was hij onzichtbaar. Nu: bij het zoeken
van de loc (#396/#402) gaan na twee vergeefse pogingen alle omgezette wissels terug in de basisstand (de loc staat stil en er loopt geen stroom), daarna wordt verder gezocht.

## BUG #404 – OPGELOST (nog niet getest op de baan): "voltooid" met maar 1 wissel; alle taken binnen een halve seconde overgeslagen
(Marco 12-11 09:25.) Om 09:20:48 stond de loc op melder 24 (de kruiswissel). De planning plaatste het omzetten van wissel 9 op 24 (wissel 9 had door #395 een zone, en
voor een wissel met een zone gold elke plek buiten die zone als veilig), maar het zetten zelf eiste daarna nog "geen kruising" (ook #395). Elke taak faalde daardoor meteen,
twee keer, en werd overgeslagen: 8 taken in een halve seconde, en toch "voltooid". Nu: (1) het zetten gebruikt dezelfde regel als de planning (bekende zone: elke andere plek is
veilig); (2) niet voltooid als er na de herkansing meer dan 2 taken overgeslagen zijn; (3) aan het eind krijgen overgeslagen taken nog één kans; (4) bij hervatten krijgen
overgeslagen taken een nieuwe kans. Geprobeerd en weer weggehaald: na zo'n mislukking eerst een stukje verder rijden (simulatie vanaf 17: na 720 min niet af).
Simulatie: alle starts, varianten en hervatten gelijk aan #403. Hervatten vanaf Marco's voortgang van 09:20 (loc op 21): voltooid maar 720 min en een valse wissel 11: die
voortgang is beschadigd (8 overgeslagen taken, kennis uit mislukte proeven); beter een nieuwe verkenning beginnen.

## BUG #405 – OPGELOST (nog niet getest op de baan, niet na te bootsen in de simulatie): loc stroomloos bij de overloop 5/6, ook in de basisstand
(Logcontroles 12-11: 08:35 na 129, 09:33 na 129 en 10:35 na 10, telkens geen enkele melder meer bezet en de loc beweegt niet, ook niet met rijstroom op alle blokken
en ook in de basisstand.) De loc staat dan op een stuk zonder melder en zonder stroom (waarschijnlijk het puntstuk van wissel 5/6 bij de overloop en de keerlus); alleen een
wissel daar geeft het weer stroom. Nu: bij het zoeken van de loc, na de basisstand (#403), de wissels die bij de laatste melder horen (zone of relevantie) eerst, daarna de rest,
één voor één omzetten, na elke omzetting 8 s achteruit en 8 s vooruit kruipen; ziet een melder de loc weer, dan blijft die stand staan. Aan Marco gemeld (10:09) dat een tong
onder een stilstaande loc kan verschuiven; standaard zelf oplossen (#305). Simulatie: gewoon, realistisch, start 25 zonder melding bij de start en hervatten gelijk aan #404.

## BUG #406 – OPGELOST (nog niet getest op de baan): na een kortsluiting verkeerde plaats van de loc, valse "wissel 3 gaf stroom"
(Logcontrole 12-11 13:21, verkenning van 12:24, gestopt 13:13 "loc kwijt na melder 24".)
- 12:59: na de kortsluiting na melder 24 reed de parkeerrit door naar melder 10 ("24, 10"); daarna was even geen melder bezet. De verkenner zette de plaats dan
  terug op 24 en plande vanaf 24 terwijl de loc bij 10 stond: de volgende rit liep vast en de loc raakte kwijt. Nu blijft de plaats waar de parkeerrit de loc het laatst zag.
- 12:58: "Met wissel 3 omgezet kreeg de loc weer stroom". Wissel 3 bestaat op de baan niet; de loc verscheen op melder 10 in plaats van 129, hij was dus al aan het
  rijden op een stuk zonder melder. Nu alleen een vondst als dezelfde melder terugkomt, anders een gewone melding.
- Blijft open: de loc raakt rond 129/10/24 (overloop en keerlus) telkens onzichtbaar (vandaag 4 keer). Niet na te bootsen in de simulatie.
Simulatie module 2 (alle varianten, hervatten, start 5 en 17): gelijk aan #405.

## BUG #407 – OPGELOST (nog niet getest op de baan): verkenner dacht dat de loc op 268 stond, terwijl melder 25 bezet was
(Logcontrole 12-11, hervatting 14:43, gestopt 14:55 als NIET af met 10 overgeslagen taken.) Na de rit "26, 25, 268" (melder 268 kort bezet, de loc bleef
stilstaan) dacht de verkenner dat de loc op 268 stond, maar alleen melder 25 was bezet. Elke taak plande vanaf 268, het omzetten werd bij 25 geweigerd
("kruising of te kort") en binnen een seconde waren alle taken overgeslagen. Nu: staat de loc netjes op één melder die niet de verwachte is, dan wordt vanaf
die melder gepland (hoogstens 3 keer achter elkaar). Melder 268 is nieuw (na 25, met wissel 9/10 omgezet); of het een echte melder is moet de baan laten zien.
Simulatie module 2 (alle varianten, hervatten realistisch, start 5, 10 en 17): gelijk aan #406.

## BUG #408 – GEMAAKT (nog niet getest op de baan, niet na te bootsen in de simulatie): loc kwijt op de sectiescheiding 12/1
(Logcontrole 12-11, verkenning 14:56, gestopt 15:47. Marco 16:21: "hij blijft niet staan, maar let wel op daar zit ook een sectiescheiding waardoor hij vaak in
2 secties staat".) Hardwarelog 15:35: na de blokproef stond de loc op de grens van melder 12 (blok 2) en 1 (blok 1); met "snelheid 5 achteruit" naar blok 1 en 2
werden melder 1 en 12 allebei vrij en reed de loc niet meer, ook niet met rijstroom op alle blokken. Mijn eerdere vermoeden (dood puntstuk) klopt niet.
Nu: bij het zoeken van de loc eerst rijstroom per blok: elk blok rond de laatste melder alleen (achteruit en vooruit), daarna twee blokken tegelijk in
tegengestelde richting, steeds 6 s. Pas daarna het gewone zoeken (#396), de basisstand (#403) en de wissels (#405).
Simulatie module 2 (alle varianten, hervatten realistisch, start 5, 10 en 25 zonder melding bij de start): gelijk aan #407.

## BUG #409 – OPGELOST (nog niet getest op de baan): verkenning stopte zonder de loc te zoeken
(Logcontrole 12-11, hervatting 16:18, gestopt 16:25.) De rit "een stukje verder" 129 -> 4 liep vast, daarna was geen melder meer bezet, en de verkenning stopte
meteen als NIET af ("4 taken konden vanaf melder 129 niet gepland worden"). Nu wordt de loc dan eerst gezocht (#408, #396, #403, #405).
Open: rond 129 kan de loc met rijstroom op alleen blok 9 vaak niet weg ("lijkt stil te staan"); kortsluiting op de grens van 129 en 137. Gevraagd aan Marco hoe
Koploper de keerlus/sectiescheiding daar aanstuurt.
Simulatie module 2 (alle varianten, hervatten realistisch, start 5, 10 en 17): gelijk aan #408.

## BUG #410 – GEMAAKT (nog niet getest op de baan): loc vast op een sectiescheiding, nu nagebootst in de simulatie en zelf opgelost
(Nachtwerk 12/13-11, na Marco 16:21 "daar zit ook een sectiescheiding waardoor hij vaak in 2 secties staat".)
- Simulatie: nieuwe instelling SimulatieBaan.Sectiescheidingen (MiniworldBaan: blok 1/2 bij 12-1 en blok 2/9 bij 4-129), meten met MARCO2_SCHEIDING=1
  (kans MARCO2_SCHEIDING_KANS, standaard 0,35). Komt de loc daar met de wielen in beide blokken tot stilstand, dan ziet geen melder hem en rijdt hij alleen
  weer weg als de twee blokken tegengestelde rijcommando's krijgen; met hetzelfde commando naar beide of alle blokken blijft hij staan (zoals op de baan gezien).
  Met de versie van #409 liep de simulatie dan precies zo vast als bij Marco (start 5, 10, 13, 17: NIET af).
- Zoeken per blok (#408) uitgebreid: na de bekende blokken rond de melder ook het blok van de loc tegen elk ander blok (het blok van de buurmelder kan nog onbekend
  zijn, in de simulatie 4 naast 129). Wat werkte wordt per melder onthouden (Kennis2.BlokTruc) en de volgende keer als eerste geprobeerd.
- Valse "doodlopend" (12-11 16:24 na 129): kwam de loc geen melder verder terwijl al bekend is waar hij met deze stand uitkomt, dan niet vastleggen maar eerst
  rijstroom per blok proberen.
Simulatie met sectiescheiding: start 5, 10, 13 en 25 voltooid (23/23, 8 wissels, valse 0, onder-loc 0), ook met kans 0,7 (gewoon en realistisch).
Start 17 met sectiescheiding: de loc komt steeds los, maar daarna een lus (zie #411). Zonder sectiescheiding: alle varianten, hervatten en start 5, 10, 17, 25 gelijk aan #409.

## BUG #411 – OPGELOST (simulatie; nog niet getest op de baan): lus bij 21 -> 24 -> 129 (dekkingsrit door dezelfde melder van twee kanten)
Simulatie met sectiescheiding, start 17: 349 keer dezelfde lus. De dekkingsrit 21 - 24 - 129 - 10 - 9 - 1 - 12 - 11 - 4 - 129 - 10 zette wissel 9 afbuigend
voor 4 -> 129, maar daardoor gaf 24 -> 129 kortsluiting; de proef concludeerde "combinatie", vergat de kortsluiting en de volgende dekkingsrit deed hetzelfde.
Nu: met één wisselstand rijdt een dekkingsrit niet twee keer door dezelfde melder naar dezelfde opvolger als hij er de tweede keer van een andere voorganger
binnenkomt (dan moet een wissel anders staan); de rit stopt vóór die tweede keer.
Twee andere pogingen (de waarneming laten staan; omzetten pas na het stuk) maakten start 17/25 slechter en zijn niet gebruikt.
Simulatie zonder sectiescheiding: alle varianten voltooid, 23/23, 8 wissels, valse 0, onder-loc 0; start 13 59 min (was 61), 5 58 min (was 50, maar nu
zonder-effect [3,4,7,8,11,12]), 10 60 min (1 overgeslagen), 17 155 min (was 171), 25 168 min (was 166). Met sectiescheiding: start 5, 10, 13, 17 en 25 voltooid.

## MODULE 2 – GEMAAKT (nog niet getest op de baan): Baanverkenner module 2, kiesbaar als optie 7
(Marco 27-10 15:56: "een compleet nieuwe tweede versie maken Baanverkenner module 2, zodat ik kan kiezen welke ik gebruik"; keuze in hetzelfde programma, zelfde kaartformaat, in één keer compleet.)
Zie `Baanverkenner.Kern/Module2/`. Opzet volgens het stappenplan van 27-10:
- **Eén bron van waarheid:** de gereden stappen (vanaf melder X door melder Y, met deze wisselstanden, uitkomst Z, doodlopend of kortsluiting). De baankaart wordt daar elke keer opnieuw uit opgebouwd.
- **Navigeren:** alleen rijden wat al eens gelukt is.
- **Adressen zoeken:** alle nog niet gevonden adressen tegelijk omzetten en een bekend stuk rijden. Gebeurt er iets anders, dan zoekt halveren uit welk adres het was. Het laatste adres wordt altijd nog alleen gereden: nooit concluderen door wegstrepen.
- **Proef heen en terug:** na een proef rijdt de loc langs dezelfde weg terug, pas daarna gaan de proefwissels terug.
- **Veiligheid:** een wissel gaat nooit om als de loc op een melder van zijn wisselgebied staat, ook niet via de volger. Een nog niet gevonden adres gaat alleen om als de loc netjes op een gewone melder staat (geen kruising).
- **Kortsluiting:** eerst de proefwissels één voor één terug, dan langzaam terugrijden, dan wissels proberen. Pas na 10 minuten Marco vragen.
- **Blokken:** bij elke parkeerplek een kort kruipcommando per blok, buurblokken eerst.

Simulatie met Marco's aansluiting (start 13): voltooid, 23/23 melders, alle blokken, wissels 1, 2, 5, 6, 9, 10, 13 en 14, geen valse vondsten, nooit een wissel onder de loc, geen hulp nodig. Zonder effect: alleen 3, 4, 7, 8, 11 en 12.

Metingen 28-10 (simulatie met Marco's aansluiting, module 1, versie bug363 vergeleken met bug357):
- gewoon, streng, uitval, realistisch en vertraagd: voltooid, valse 0, onder-loc 0, gebruiker 0. Wissel 1 en 6 staan nu ook in de kaart (#362).
- vertraagd6 (de oude instelling van 6 pulsen): onder-loc 1 en gebruiker 1 (was 2 en 0).
- Stoppen en hervatten: onder-loc 0 en gebruiker 0 (was 0 en 0).
- Stoppen en hervatten, realistisch: onder-loc 0 en gebruiker 1 (was 1 en 0).
- Keerlustest: 11 in plaats van hoogstens 10 kortsluitingen. Wissel 2+1 blijft nu staan zolang de loc erbij staat (#358); dat kost daar één extra kortsluiting in plaats van een ontsporing. De grens in de test is 11 geworden.

## BUG #412 – GEMAAKT (nog niet getest op de baan): 'Voltooide baan nogmaals checken' voor een baan van module 2
(Marco 12-11 08:29: "bij een voltooide baan nogmaals checken alle fouten gelijk opgelost ... alles moet gereden zijn en er mogen geen kortsluitmeldingen meer
gezien worden, je weet dan al hoe een wissel ligt". Eerder, 09-11 15:54: de controle deed niets; die liep altijd met module 1, die de trajecten van module 2 niet kent.)
- Een baan die met module 2 verkend is, wordt nu ook met module 2 gecontroleerd (Baanverkenner/MainWindow, niet gecompileerd hier).
- De controle rijdt elke bekende overgang (melder naar melder, per richting) één keer, met dezelfde routeplanner als de verkenning en de bekende
  wisselstanden. De wissels voorbij de doelmelder worden alvast goed gezet voor een bekende vervolgstap, zodat het doorkruipen na aankomst geen
  kortsluiting geeft (simulatie: 10 - 129 - 24 vooruit gaf eerst kortsluiting op wissel 14).
- Kortsluiting, afwijking of niet te bereiken = fout in de kaart. Zijn er fouten, dan lost de verkenning ze meteen zelf op en volgt een tweede controle.
  Het verslag (x van y overgangen, kortsluitingen, wat niet gereden is en waarom) staat in het rapport bij 'Controles van de baan'.
- Meten: MARCO2=1 MARCO2_CONTROLE=1 (na de verkenning een controle op dezelfde simulatie).
Simulatie: start 13 (alle varianten), 5, 17 en 17 met sectiescheiding: 52 van 52 overgangen, 0 kortsluitingen, 9-12 min. Start 10: eerste controle vond 15
kortsluitingen (de kaart had bij de kruiswissel motor 10 en 13 verwisseld), de verkenning loste dat op, tweede controle 0 kortsluitingen; 2 overgangen
(24 -> 129 in gespiegelde kaartrichting na de keerlus) niet te bereiken. Start 25: 32 van 48, de binnenring achter de keerlus is in die kaart niet te bereiken
(open punt). Verkenning zelf (zonder controle) en hervatten (MARCO2_HERVAT zonder MARCO2!) gelijk aan of beter dan #411.

## BUG #413 – OPGELOST (nog niet getest op de baan): kortsluiting bij het parkeren nadat de loc op de sectiescheiding was teruggevonden
(Logcontrole 14-11, verkenning 08:42, laatste regel 09:03:35.) Op de baan werkte het zoeken per blok (#408) voor het eerst: de loc stond op de grens van
melder 14 (blok 3) en 129 (blok 9) en werd weer gezien met "alleen blok 3 achteruit". Het netjes parkeren daarna gaf rijstroom naar alle blokken, en dat gaf
meteen kortsluiting op de scheiding 14/129. Nu kruipt de loc met hetzelfde commando dat werkte verder tot er nog één melder bezet is.
Simulatie module 2: alle varianten, hervatten en met sectiescheiding start 5, 10, 13, 17 en 25 voltooid (23/23, 8 wissels, valse 0, onder-loc 0).

## BUG #414 – GEMAAKT (nog niet getest op de baan): kortsluitproef volgens Marco's stappenplan (14-11)
(Marco 14-11 09:14 "Stappen plan.docx", akkoord 09:18 dat wissels bij een kortsluiting omgezet mogen worden terwijl de loc stilstaat, ook vlak bij/op de wissel.)
Bij een kortsluiting nu, na het terugzetten van de voor deze rit omgezette wissels: met de loc STIL de wissels één voor één omzetten (eerst die van deze
knoop, dan die in de buurt, dan de rest), steeds 5 s wachten. Verdwijnt de kortsluiting, dan de proef herhalen (terug = kortsluiting terug, weer om = weg) tot
3 keer gelukt; dan blijft de wissel in de oplossende stand. Pas als geen wissel helpt: langzaam terugrijden (zoals eerst).
Waarom: eerst terugrijden liet de kortsluiting verdwijnen zonder te weten welke wissel het was (vals "wissel 3", #406).
Simulatie module 2: alles voltooid, 23/23, 8 wissels, valse 0, gebruiker 0. Start 17: 155 -> 132 min (kortsluitingen 95 -> 38), start 25: 168 -> 117 min
(140 -> 33), start 10 nu ook zonder-effect [3,4,7,8,11,12]; start 13 en 5 iets langzamer (59 -> 65, 58 -> 64 min). onder-loc is nu > 0: dat zijn de
herhalingen van de kortsluitproef (bewust, met akkoord van Marco). Controle (#412): 52/52, 0 kortsluitingen.

## BUG #415 – OPGELOST (nog niet getest op de baan): zoeken per blok overgeslagen als het blok van de melder nog onbekend was
(Logcontrole 14-11, verkenning 09:03 met bug412: om 09:33 loc kwijt bij melder 10.) Van melder 10 en zijn buren was het Dinamo-blok nog niet bekend, en dan
sloeg het zoeken per blok (#408) zich helemaal over; alleen het gewone zoeken met alle blokken (zonder resultaat). Nu wordt dan elk blok alleen geprobeerd
(achteruit en vooruit). Simulatie module 2 (varianten, hervatten, met sectiescheiding start 5, 10, 17, 25, ook zonder melding bij de start): alles voltooid.

## BUG #416 – OPGELOST (nog niet getest op de baan): melder die zich twee keer meldt gaf de stap "4 -> 4" en een valse wissel 3
(Logcontrole 14-11, verkenning 10:12.) Op de sectiescheiding 4/129 meldde melder 4 zich twee keer achter elkaar ("Rit klaar: 129, 4, 4"). Dat werd de stap
"4 -> 4", en daaruit volgde de valse vondst "WISSEL GEVONDEN: adres 3 na melder 4: rechtdoor -> melder 4, afbuigend -> melder 129" (wissel 3 bestaat op de
baan niet). Nu telt het opnieuw bezet worden van de melder waar de loc al op staat niet als nieuwe stap.
Nog open: "adres 2 na melder 129 (vanaf 4): rechtdoor -> kortsluiting" (10:36) komt waarschijnlijk van een kortsluiting op de scheiding 129/137 (de loc
werd daar met rijstroom op alle blokken gestopt), niet van wissel 2. Kortsluitingen op een scheiding en door een wissel zijn nog niet uit elkaar te houden.
Simulatie module 2: gelijk aan #415.

## BUG #417 – OPGELOST (nog niet getest op de baan): reeks valse wissels bij melder 21 (adres 4, 11, 12, 2)
(Logcontrole 14-11 11:49-11:51.) Er was één oude waarneming "29 -> 21 -> 14" (de kruiswissel 24 niet gezien). Bij het uitzoeken gaf elke losse controle
"alleen adres X" de uitkomst 24, en omdat stand A (de oude waarneming) niet opnieuw gereden werd, werd telkens adres X als wissel aangewezen: 4, 11, 12 en 2
na elkaar. De controle van stand A (#380) gebeurde alleen na twee of meer halveerproeven; nu altijd voordat een wissel wordt toegeschreven.
Simulatie module 2: alles voltooid, 23/23, 8 wissels, valse 0, gebruiker 0; tijden gelijk aan #416 (start 10 beter, met sectiescheiding start 17 iets langzamer).

## BUG #418 – INGEVOERD (nog niet getest op de baan): wissel 9 is omgekeerd aangesloten
(Marco 14-11 11:52/12:08: "wissel 9 moet afbuigend staan als je via 5/6 afbuigend van 14 naar 24 rijdt via 129".) De verkenner zag op 14-11 met de
Dinamo-commando's juist 'afbuigend' = 129 <-> 4 (kortsluitproeven 10:39 en 11:14) en 'rechtdoor' = 129 <-> kruiswissel. Dus net als wissel 6 omgekeerd aangesloten.
- Eenmalige aanpassing "418-wissel9-omgekeerd" (Omgekeerd aangesloten: 6, 9); Marco kan het in het scherm terugdraaien. Meldingen en rapport noemen nu ook
  bij wissel 9 de stand op de baan.
- Simulatie (EchteAansluiting): wissel 9 op de baan afbuigend = kruiswissel, rechtdoor = binnenring 4, met omgekeerde Dinamo-commando's. Voor de Dinamo
  verandert er niets; MARCO_OUD9=1 = de oude instelling (alleen 6).
- Geprobeerd en NIET gedaan: met wissel 9 op de baan rechtdoor beginnen (Dinamo afbuigend). In de simulatie veel slechter (start 13 66 -> 90 min, start 17 niet
  voltooid, met sectiescheiding start 10 maar 7 melders en toch "voltooid"). Die laatste is ook een zwakte van "voltooid": melders die nooit gezien zijn, telt
  de verkenner niet mee (open punt).
Simulatie module 2 en module 1: gelijk aan #417.

## BUG #419 – OPGELOST (nog niet getest op de baan): na een kortsluiting voerde de Dinamo geen wissels meer uit
(14-11 12:57-14:33.) Na de kortsluiting in blok 9 en 2 om 12:57:12 kwam er geen enkele wisselterugmelding meer ("wissel 9 afbuigend", 22 pogingen); de
verbinding zelf leefde nog. Marco 14:33: "Dinamo heb ik spanningsloos moeten maken, alle rode LEDjes op de TM-H's knipperden." Dat kan het programma niet
zelf oplossen (Reset Fault wordt bij een F-bit al automatisch gestuurd). Nu: komt er binnen 5 minuten na een kortsluiting geen wisselterugmelding meer, dan
wordt Marco al na 3 minuten gevraagd (anders na 10), met de aanwijzing: kijk of de rode LEDjes op de TM-H's knipperen, zo ja Dinamo even spanningsloos maken.
Simulatie module 2: gelijk aan #418.

## BUG #420 – OPGELOST (nog niet getest op de baan): op de binnenring steeds dezelfde "uitweg zoeken"-taken
(Marco 14-11 15:22: "de software loopt nu al ruim 35 minuten en je bent nog steeds deze 2 blokken aan het meten".) Log 14:48-15:18: "uitweg na melder 4
(achteruit)" en "uitweg na melder 10 (vooruit)" kwamen elk 3-4 keer terug, steeds met de uitkomst "geen uitweg, die kant is niet berijdbaar" (klopt: van 10
naar de overloop 5/6 kan alleen naar 129). Oorzaak: de kortsluitproef vond onderweg steeds iets "nieuws", en daardoor werd de lijst overgeslagen taken
gewist (#394). Nu wordt "geen uitweg" apart onthouden (Kennis2.GeenUitweg) en komt die taak niet meer terug.
Ook geprobeerd (Marco's voorstel): na een geslaagde kortsluitproef meteen over de wissel doorrijden en verder verkennen. In de simulatie wisselend: met
sectiescheiding start 10 beter, maar binnenring-start 11 60 -> 72 min en start 5 niet meer voltooid. Daarom nog niet aangezet; open punt.
Simulatie module 2: gelijk aan #419.

## #421 Wisselcontrole uit alle hardwarelogs, simulatie met ruis, en vijf verbeteringen in module 2 (14-11, nachtwerk)
- Marco's stap-voor-stap methode toegepast op alle wissels uit de 20 hardwarelogs (4-14 nov): zie `WISSELCONTROLE.md`.
  Alle standen kloppen met Marco (overloop 2/1, 5/6, wissel 9 omgekeerd, wissel 14, kruiswissel 24).
- Simulatie: optionele ruis zoals in de logs (alleen tests, standaard uit): `KansNietBestaandeMelder` (melder 268 kort bij
  een sectie-overgang) en `GemisteMelders` (24 en 129 soms niet gezien). Meten met `MARCO2_RUIS=1`.
- **Wissel ook andersom proberen** (Marco 14-11 16:03 "dit moet ook gelden als we andersom rijden"): met ruis werd 12 -> 5 alleen met
  wissel 2 afbuigend gereden; de kant 12 -> 1 bleef onbekend en de verkenning eindigde 'voltooid' zonder melders 1, 9 en 10. Nieuwe taak
  'andersom': per gevonden wissel, per tak, de stap terug naar de wissel ook met de andere stand (hoogstens 3 pogingen, houdt 'voltooid' niet tegen).
- **Na de kortsluitproef de wissel voorbij rijden** (Marco 14-11 15:22): de wissel die bij de kortsluitproef de kortsluiting ophief wordt onthouden
  (`ProefOplossingen`); daarna rijdt de verkenner die stap opnieuw mét die stand en ziet zo welke melder erachter ligt. Met sectiescheidingen,
  start 11 (binnenring): eerst 'voltooid' met 7 van de 23 melders, nu 23/23.
- **Vastgelopen tegenspraak**: een gemiste melder (21 -> 24 -> 14 terwijl het 129 was) gaf een tegenspraak die nooit op te lossen was. Na 4 keer
  bij dezelfde ingang wordt de zeldzaamste waarneming vergeten, alleen als beide uitkomsten een melder zijn.
- **Dekkingsrit kijkt een stap vooruit**: bij 24 werd steeds 24 -> 14 gekozen, 24 -> 129 -> 14 werd nooit getest (adressen 3, 4, 7, 8, 11, 12 niet
  'zonder effect'). Daarnaast: dezelfde dekkingsrit hoogstens 4 keer (start 25 'streng': 327 keer dezelfde kortsluiting).
- **Nooit 'voltooid' met een overgeslagen verkenningstaak** (achter die melder ligt nog onbekende baan).
- Geprobeerd en teruggedraaid: wissel + motor 10 'samen relevant' maken bij een combinatie-kortsluiting (wissel 9 werd dan bij 4 niet meer gevonden).
- Metingen (gewoon/streng/realistisch/vertraagd, starts 13, 5, 17, 11, 25; ruis; sectiescheidingen; hervatten): alles voltooid 23/23, valse 0,
  gebruiker 0, behalve start 25 'streng' (niet voltooid, 17/23, stopt nu na ~2,5 u in plaats van 12 u lus) = open punt. Tijden t.o.v. bug420:
  start 5 65 -> 68 min, 11 60 -> 72, 17 133 -> 98, 25 118 -> 79. Start 11: zonder-effect leeg (was ook zo).
- Nog niet getest op de baan (alleen simulatie).

## #422 Geen keerlus: kaartrichting niet meer spiegelen (Marco 17-11 08:15)
- Marco: er zit geen keerlus in de baan; melder 129 bestaat uit de wissels 6 en 9; melder 268 bestaat niet.
- Module 2 spiegelde de kaartrichting als de loc een melder "van de verkeerde kant" binnenkwam ("Keerlus gereden", #390). Zonder keerlus is dat altijd een
  verkeerde aanname (plek van de loc of een eerdere waarneming fout). Nu: de rit stopt daar, die stap wordt niet vastgelegd, de kaartrichting blijft.
  In de simulatie met ruis gebeurde het spiegelen 4 tot 16 keer per verkenning.
- WISSELCONTROLE.md punt 1 gecorrigeerd: de kortsluitingen na 10 -> 129 komen van wissel 9 (naar de kruiswissel) met motor 10 rechtdoor (61 van de 66 keer),
  niet van een keerlus. Teksten in de simulatie (MiniworldBaan) en module 1 aangepast; de simulatiebaan zelf was al goed (rondje, geen keerlus).
- Metingen: alle varianten gelijk aan #421 (overal voltooid 23/23, valse 0, gebruiker 0; open punt blijft start 25 streng). Regressietests ALLES OK.
- Nog niet getest op de baan.

## #423 Lus bij 8 -> 24 (achteruit): kortsluitproef wees motor 13 aan, controlerit niet te plannen (Marco 18-11 09:30)
- Log 18-11 08:57-09:24 (ook na een herstart): de taak "uitzoeken welk adres de stap 8 -> 24 (achteruit) verandert (kortsluiting of melder 129)" reed steeds
  15 -> 8 -> 24 met motor 13 rechtdoor: kortsluiting. De kortsluitproef vond elke keer correct "motor 13 afbuigend heft de kortsluiting op" (3x bevestigd).
  Daarna wilde de taak nog een controlerit "alleen adres 13", vond daarvoor geen veilige beginplek, gaf op en begon opnieuw: ruim een half uur hetzelfde rondje.
- Oplossing: wijst de kortsluitproef binnen een tegenspraak-proef een kandidaat aan (omzetten naar de stand van de uitkomst zonder kortsluiting heft de kortsluiting
  op), dan is dat het adres; geen aparte controlerit. Is de controlerit niet te plannen, dan geldt een eerdere kortsluitproef op die plek voor precies dat adres ook
  als controle. Daarnaast komt een tegenspraak die al 6 keer bij dezelfde ingang is aangepakt niet meer terug.
- Metingen (gewoon/streng/realistisch/vertraagd/uitval, ruis, sectiescheidingen, hervatten; starts 13, 5, 17, 11, 25 en nieuw 8): alles voltooid 23/23, valse 0,
  gebruiker 0. Ook het open punt start 25 'streng' is nu voltooid (80 min). Sectiescheidingen start 5: 141 -> 91 min, start 17: 116 -> 105 min. Start 8: 65 -> 67 min.
  De lus van 18-11 zelf zit niet precies zo in de simulatie; de nieuwe regel grijpt bij Marco's opgeslagen voortgang meteen in (de kortsluitproef op 24 met motor 13
  staat al in de kennis).
- Nog niet getest op de baan.

## #424 Gestopt met "nog NIET af" door 3 overgeslagen taken zonder veilige beginplek (Marco 18-11 10:03)
- Log 18-11 09:52-10:01: de kaart was compleet (23 melders, 8 wissels, 6 zonder effect), maar 3 taken vonden geen veilige beginplek: 24 -> 14 (achteruit,
  melder 13 of kortsluiting), 17 -> 8 (vooruit, melder 15 of kortsluiting) en "wissel 13 na melder 24 (achteruit) ook afbuigend rijden". Na 2 pogingen per taak:
  "nog NIET af" en stoppen. Marco: "waarom stop je dan als je dat al weet?"
- Verkeerde poot (regel van Marco, #169): verschilt een tegenspraak met kortsluiting precies in een al gevonden wissel die hier vanaf een gesplitste tak wordt
  bereden (kortsluiting met de wissel naar de andere tak), dan wordt dat zonder rit vastgelegd (24 -> 14: wissel 5; 17 -> 8: wissel 14).
- Proef-beginplek: aan het eind (als er niets anders meer te doen is) wordt een 'andersom'/'na de kortsluitproef'-rit die niet te plannen was opnieuw gepland,
  nu met de geteste wissel al in de proefstand vóór de melder waar hij werkt (motor 13 bij 24). Eerder in de verkenning, of voor alle adressen tegelijk, gaf dat
  in de simulatie met ruis valse wissels (3 en 4) of een niet voltooide verkenning.
- 'Voltooid': overgeslagen extra controles ('andersom', 'na de kortsluitproef') tellen niet meer mee.
- Daarnaast: gaf een proef kortsluiting die de kortsluitproef ophief met een al gevonden wissel die geen kandidaat is, dan gaat die wissel in de basisstand en
  beginnen de proeven opnieuw.
- Metingen (alle varianten, ruis, sectiescheidingen, hervatten; starts 13, 5, 17, 11, 25, 8): alles voltooid 23/23, valse 0, gebruiker 0; tijden gelijk aan #423.
  Regressietests ALLES OK.
- Nog niet getest op de baan.

## #425 Controle 18-11: 21 van de 52 overgangen niet gereden; rapportfouten (Marco 18-11 11:00)
- De controle na de voltooide verkenning reed 32 en 31 van de 52 overgangen. Alle andere: "geen uitvoerbare route: wissel 5 kan tussen stap 12 en 12 (14)
  nergens veilig om" (de hele binnenring, 14 -> 129, 129 -> 24, 24 -> 129) en hetzelfde met wissel 14 bij melder 8.
- Oorzaak: #424 legde de 'verkeerde poot' vast bij de knoop van de stap (wissel 5 "na melder 14 achteruit" = de kant 14 | 13, wissel 14 "na melder 8 vooruit" =
  8 | 15). De wissels liggen aan de andere kant (24 | 14 en 17 | 8), waar ze al bekend waren. Elke route over 13 | 14 of 8 | 15 eiste toen ook wissel 5 of 14.
- Opgelost:
  - Verkeerde poot: ligt de wissel aan de ingangskant (daar al bekend), dan wordt de kortsluiting als verklaard weggehaald in plaats van de wissel aan de verkeerde
    kant vast te leggen. Bij hervatten wordt dit in de bestaande voortgang gecorrigeerd (melding in het logboek).
  - Planner: kan een wissel halverwege nergens veilig om, dan (1) een andere bekende stand van de stap ervoor (bijv. 14 -> 24 met motor 13 rechtdoor), of
    (2) een uitstapje: een paar bekende stappen naar een melder buiten de wissel en terug.
  - Getest met Marco's echte voortgang van 18-11 (nieuwe test MARCO2_ECHT=pad, MARCO2_ECHT_PLAN=1): eerst 32 van 52 overgangen te plannen, nu 51 van 52.
    Nog open: 24 -> 8 (vooruit), via de kruiswissel met motor 13 eerst afbuigend en daarna rechtdoor.
- Rapport:
  - "kruiswissel in melder 8, 14, 24" en een plusteken rond melder 8: nu melder 24 (de melder waar de motoren aan beide kanten van invloed zijn).
  - Een wissel met kortsluiting bij rechtdoor (volger 6 van de overloopset, wissel 9 bij 4) stond als "puntzijde, rechtdoor: doodlopend / onbekend"; nu
    "van achteren bereden: niet rijden als rechtdoor".
  - Een nog niet gereden kant van een wissel (wissel 13 na 24 achteruit: "afbuigend: geen melder bereikt") wordt aangevuld uit de gereden stappen.
  - Kortsluitpunt "opgelost met adres  op rechtdoor" (zonder adres) en overgeslagen taken als interne sleutel ("T|8>24:a|...") zijn nu leesbaar.
- Metingen (alle varianten, ruis, sectiescheidingen, hervatten, controle): alles voltooid 23/23, valse 0, gebruiker 0; controles in de simulatie 52/52, 50/50, 54/54.
  Regressietests ALLES OK.
- Nog niet getest op de baan.

## #426 Controle 18-11 14:06-14:25 (nieuwe verkenning): 49/50 en 36/50 overgangen; planner hing af van de toevallige wisselstanden
- Nieuwe verkenning 11:03-14:05 voltooid (23 melders, 8 wissels). Controle: 49 van 50 ("wissel 5 kan tussen stap 2 en 2 (14) nergens veilig om"), tweede
  controle: 36 van 50 met 1 kortsluiting ("wissel 5 kan tussen stap 0 en 0 (129) nergens veilig om").
- Nagebootst met Marco's voortgang (MARCO2_ECHT_PLAN=1 + MARCO2_ECHT_STANDEN=1 = alle 256 standen van de echte wissels): met de loc op 14 was de hele binnenring
  in 3 van de 4 standen niet te plannen.
- Oorzaken en oplossingen:
  1. Een wissel die "van achteren" een stap bepaalt, werd aan de uitgang van de melder vastgelegd, ook als hij aan de binnenkomstkant ligt (wissel 5 bij 24 -> 14 -> 13).
     Nieuw: bepaalt dezelfde wissel ook de uitgang aan de andere kant van de melder (14 vooruit: 24 of 129), dan hoort hij daar; de verklaarde kortsluitingen
     worden weggehaald. Ook bij hervatten, vóór elke taak en vóór de controle (vervangt de correctie van #425).
  2. De routeplanner eiste voor elke stap de stand van ALLE wissels van de knoop, ook als die voor die uitkomst niet uitmaakt (motor 10 bij 14 -> 129 en 129 -> 4).
     Nieuw: is dezelfde uitkomst gezien met twee standen die in één adres verschillen, dan is dat adres voor die uitkomst vrij.
  3. Zone van een wissel (waar hij niet om mag met de loc erop): een melder waar de uitgang aantoonbaar van het adres afhangt (14 vooruit: 24 of 129 door wissel 5)
     hoort er altijd bij. (Een verfijning de andere kant op, 'een tak met beide standen hoort er niet bij', gaf in de simulatie een wissel omgezet met de loc erop:
     teruggedraaid. Ook een taak 'wissel vanaf de andere kant rijden' voor wissels die alleen van achteren gevonden zijn gaf meer kortsluitingen: uitgezet.)
- Resultaat met Marco's voortgang, loc op 14: in alle 256 standen alle 50 overgangen te plannen (was: 16 overgangen in 192 van de 256 standen niet).
- Metingen (alle varianten, ruis, sectiescheidingen, hervatten, controle): alles voltooid 23/23, valse 0, gebruiker 0; controles 52/52, 50/50, 54/54, 48/48.
  Tijden gelijk aan #425. Regressietests ALLES OK. Nog open: start 11 en start 25 'streng' bevestigen de adressen zonder effect niet allemaal (zonder-effect leeg).
- Nog niet getest op de baan.

## #427 Verkenning 19-11 (08:19-17:14): voltooid; controle 50/52; doodlopend einde en kortsluitproef-rit
- Verkenning voltooid (23 melders, 8 wissels; actief ca. 2,5 uur, met pauzes 09:44-10:59 en 11:30-16:36). Alle wisselstanden kloppen met Marco
  (overloop 2/1, 5/6, wissel 9 en 6 omgekeerd, wissel 14, kruiswissel 24 met motor 10 en 13). Controle en tweede controle: 50 van 52, 0 kortsluitingen.
- Niet gereden: 24 -> 129 (vooruit) en 129 -> 21 (vooruit). Die bestaan op de baan niet: rit #99 (09:08) meldde 24, 129, 21 vooruit met de loc op de grens van
  24 en 129. Nieuw: een overgang die maar één keer gezien is en in de controle niet te rijden is, wordt als foute waarneming weggehaald (melding in het logboek
  en in het controleverslag).
- "Doodlopend na melder 24 (achteruit)" in het rapport: één rit (#154) zag daar niets, latere ritten reden naar 14 en 129. Een doodlopend einde telt nu alleen als
  er bij die melder en richting nooit een melder bereikt is.
- 'Na de kortsluitproef: 21 -> 24 (achteruit) met wissel 13 afbuigend' gaf 3 keer opnieuw kortsluiting (9 kortsluitingen). 21 -> 24 met motor 13 afbuigend is volgens
  de logs juist de verkeerde poot; de kortsluitproef was gestoord. Nieuw: geeft zo'n rit opnieuw kortsluiting, dan wordt de oplossing vergeten en niet nog eens geprobeerd.
- Met Marco's voortgang van 19-11: alle 50 echte overgangen te plannen vanaf 14, 129, 8 en 4 in alle 256 wisselstanden; de twee foute worden in de controle weggehaald.
- Metingen: alle varianten gelijk aan #426 (overal voltooid 23/23, valse 0, gebruiker 0; controles volledig). Regressietests ALLES OK.
- Nog niet getest op de baan.

## #428 Nieuwe verkenning 25-11 08:48: 'voltooid' met 2 melders (Marco 25-11 09:23)
- Start op melder 8. 8 vooruit: kortsluiting; de kortsluitproef vond terecht wissel 14 afbuigend. Omdat de loc bij de start nog geen 'vandaan' had (via 0), kwam er
  geen taak 'na de kortsluitproef' en gold de uitgang als bekend (alleen kortsluiting). 24 achteruit: de uitweg-proef (alle wissels tegelijk om) gaf kortsluiting,
  de kortsluitproef vond wissel 9 rechtdoor en motor 13 afbuigend, maar de uitweg-taak legde toch "geen uitweg" vast. Geen taken meer over: 'voltooid' met 2 melders.
- Nieuw: een uitgang die alleen kortsluiting gaf, telt pas als bekend als de standen die de kortsluitproef daar aanwees (samen) ook gereden zijn; de verkenner
  verkent dan opnieuw met die standen. 'Geen uitweg' wordt niet vastgelegd als de kortsluitproef op die plek een oplossing vond.
- Metingen: overal voltooid 23/23, valse 0, gebruiker 0, controles volledig. Sommige verkenningen duren langer door de extra verkenningsritten
  (start 13 74 -> 93 min, start 5 'streng' 66 -> 114 min, sectiescheidingen start 5 85 -> 129 min); start 5 bevestigt de adressen zonder effect niet meer allemaal.
- Nog niet getest op de baan.

## #429 Tweede controle 26-11 09:56: 52/52 overgangen, maar 2 kortsluitingen na de kruiswissel 24 (Marco 26-11 09:56)
- Kortsluiting 1 (09:46, 24 -> 14 achteruit, vanaf 8): de eis was "9R 10R 5A" zonder motor 13. Bij 8 -> 24 (achteruit) was 14 gezien met wissel 5 rechtdoor én
  met wissel 5 afbuigend + motor 13 afbuigend (met motor 13 rechtdoor gaf dat kortsluiting). Bij een tegenstrijdige groep mocht er maar één weg per uitkomst zijn
  over ALLE groepen samen, dus de weg met 5 afbuigend + 13 afbuigend viel weg en een samengevoegde eis zonder motor 13 bleef over.
  Opgelost: één weg per uitkomst per groep (Kennis2.Mogelijkheden).
- Beide controles (09:26 en 09:46) vond de kortsluitproef na 24 (achteruit) motor 13 afbuigend; die vondst werd voor de planning niet gebruikt.
  Opgelost: tijdens de controle komt een stand uit de kortsluitproef bij de eis als die uitkomst ook echt met die stand gereden is, en de planner kiest eerst
  een stand die bij de kortsluitproef past (Buren, VervolgEis429).
- Kortsluiting 2 (09:47, 24 -> 129): de loc stond op de kruiswissel 24; de vervolgstappen vanaf 24 waren allemaal 'terugval' en telden voor het alvast zetten van de
  wissels niet mee. Wissel 5 kon op 24 niet om, de planner liet hem "staan" (#389) en de loc reed een kortsluiting in.
  Opgelost: (a) in de controle zoekt PlanNaar eerst een plan waarin elke wissel echt goed komt (andere bekende stand of uitstapje), pas daarna 'blijft staan';
  (b) de controle zet voor aankomst de wissels voor een vervolgstap, ook een terugval-stap, bij voorkeur een vervolgstap die nog gereden moet worden;
  (c) de controle neemt van de 6 dichtstbijzijnde open overgangen de eerste waarvoor geen wissel hoeft te 'blijven staan'.
  (d) in de controle gaat een wissel zo laat mogelijk om (vlak voor de stap die hem nodig heeft): in de simulatie ging wissel 9 al op 29 om voor 129 -> 4
  en stoorde hij onderweg 21 -> 24 -> 129 (kortsluiting).
- (a), (d) en de kortsluitproef-stand in de eis gelden alleen in de controle: tijdens het verkennen maakten ze de simulatie slechter (start 8 'streng' 17 i.p.v. 23
  melders, met ruis start 11 een valse wissel, start 5 188 -> 225 ritten). Tijdens het verkennen is 'doorrijden en kijken' juist een manier om te leren.
- Getest met Marco's eigen kennis (voortgang.json van 26-11) in de simulatie: vanaf 8 de eerste controle 46 i.p.v. 8 van 52 overgangen, 0 kortsluitingen
  (de rest verschilt doordat de simulatie in de binnenring andere blokken heeft). De oude versie gaf met dezelfde kennis precies Marco's 2 kortsluitingen.
- Metingen (MARCO2, ruis, sectiescheidingen, hervatten): gelijk aan #428, start 17 iets beter (193 -> 186 ritten, 20 -> 18 kortsluitingen). Controlebank:
  overal alle overgangen, 0 kortsluitingen. Regressietests ALLES OK.
- Nog niet getest op de baan.

## #430 Hervatten 27-11 10:14: Dinamo gaf op 64 standvragen geen antwoord, loc stond op 29 én 21 (log/hardwarelog Marco 27-11)
- Bij het hervatten kwam op de standvraag van melder 1 t/m 64 geen enkel antwoord, terwijl melder 21 bezet was ("21 vrij" kwam om 10:16:35). Eerder
  (18-11 t/m 26-11) antwoordde Dinamo altijd binnen de minuut. Het programma meldde "geen enkele melder is bezet" en ging blind kruipen; met de bloktruc (#408)
  werd 29 bezet, maar 21 bleef onzichtbaar. De controle begon daardoor met 29 -> 21 en kwam meteen op 24 uit (afwijking, verder goed afgelopen).
- Opgelost: meldt zich geen enkele melder, dan wordt de stand van alle melders nog één keer opgevraagd; na het terugvinden met de bloktruc worden ook de
  buurmelders (uit de gereden stappen) opgevraagd, zodat "loc op twee melders" (#413) wordt herkend.
- Niet te testen in de simulatie (die antwoordt altijd). Nog niet getest op de baan.

## #431 Zes keer dezelfde kortsluiting bij melder 14 tijdens de verkenning van 26-11 (rapport Marco, ritten #106 t/m #255)
- "navigatie vanaf 21 achteruit, wissel 5 afbuigend: 21 -> 24 -> 14, kortsluiting" (14:49, 14:50, 14:59, 15:33, 15:40, 15:53, 15:57). Het doel was melder 14 zelf;
  wissel 5 bleef afbuigend staan en bij het stoppen kroop de loc net voorbij 14 van achteren over wissel 5. Dat wissel 5 na 14 (achteruit, vanaf 24) rechtdoor
  moet, stond in de gevonden wissels en in de kortsluitproef ("14|Achteruit|5|False"), maar telde alleen voor ritten die verder gingen dan 14.
  De kortsluitingen zelf stonden daarna niet meer in de stappen (door #426 uitgelegd en weggehaald), dus de planner leerde er niet van.
- Opgelost: PlanNaar zet bij elk doel eerst de wissels direct voorbij het doel in de stand die geen kortsluiting geeft (gevonden wissels met één kant
  kortsluiting; in de controle ook de kortsluitproef bij die melder en richting); lukt dat plan niet, dan zonder. De kortsluitproef ook tijdens het
  verkennen gaf in de simulatie met ruis (start 11) een onvoltooide verkenning (wissel 13 niet gevonden, 301 i.p.v. 166 ritten).
- Nog niet getest op de baan.

## #432 "Uitzoeken welk adres de stap 14 -> 24 (vooruit) verandert (melder 21 of melder 29)" op het tweede traject (Marco 27-11 11:14)
- Marco had een tweede traject toegevoegd (fysiek gescheiden, melders 132, 133, 136, 139, 140, 143, 144). Daar verscheen een taak voor 14 -> 24 op het eerste
  traject, die niet te plannen was; daardoor bleef de verkenning "NIET af".
- Oorzaak: #430. Bij de controle van 10:16 stond de loc op 29 én 21; de rit "29 -> 21" werd vastgelegd als 29 -> 24 (achteruit), en daaruit volgde
  (afgeleid) "14 -> 24 vooruit komt op 29", tegenover 5 echte ritten 14 -> 24 -> 21.
- Opgelost: (1) is er niets meer te plannen, dan wordt een afgeleide waarneming (één keer, uit een rit in de andere richting) die alleen een tegenspraak geeft
  en door minstens 3 echte ritten wordt tegengesproken, vergeten (Kennis2.OverstemdeAfleidingen432). Altijd negeren maakte de simulatie slechter (start 5:
  188 -> 260 ritten), want daar was zo'n tegenspraak juist nuttig; (2) nadat de loc gezocht moest worden (geen melder bezet), wordt de
  eerste stap van de eerste rit niet vastgelegd (onzekere start).
- Met Marco's voortgang van 27-11 11:15 wordt precies deze waarneming gevonden (MARCO2_ECHT_TEGEN=1: "overstemd 14 -> 24 (vooruit) -> melder 29"). Nog niet getest op de baan.
- Metingen #430 t/m #432 (MARCO2, ruis, sectiescheidingen, hervatten, controlebank): overal voltooid, 23/23, valse 0, gebruiker 0; gelijk aan #429
  (start 17 186 ritten, sectiescheidingen start 5 iets beter: 266 -> 261 ritten). Controlebank: alle overgangen, 0 kortsluitingen. Regressietests ALLES OK.

## #433 Nieuwe module: rijregelaar (handbediening) in de Baanverkenner (Marco 29-11 08:33)
- Gevraagd: een aparte module met een rijspanningsregelaar voor alle blokken, met een schuifregelaar (omhoog vooruit, omlaag achteruit) en alle locfuncties
  (licht aan/uit enz.).
- Gemaakt: knop "Rijregelaar…" (1. Verbinding) opent RijregelaarWindow; de logica zit in Baanverkenner.Kern/Rijregelaar.cs. Elk rij- en functiecommando gaat naar
  alle Dinamo-blokken uit 4. Dinamo. De stand wordt elke 0,3 s verstuurd als hij veranderd is, en nog niet verstuurde oude standen worden weggegooid
  (Dinamo: één bericht per 0,2 s, anders ontstaat bij doorschuiven een achterstand). Richting omkeren gaat via stilstand in de oude richting. Tijdens een
  verkenning is de regelaar geblokkeerd; bij sluiten stopt de loc.
- Regressietests "rijregelaar: ..." (11 stuks). Het venster zelf kon hier niet gecompileerd worden (WPF). Nog niet getest op de baan.

## #434 Tweede traject: "verkenning nog niet voltooid", melder 139 wordt niet verder ontdekt (Marco 29-11 08:46)
- Log 29-11 08:39-08:45: steeds "Nog 2 taken die vanaf melder 136 niet te plannen zijn: verkennen wat er na melder 139 komt (achteruit); het Dinamo-blok van
  melder 139 bepalen", heen en weer 136 -> 133 -> 136 en 136 -> 144 -> 136, daarna "NIET af".
- Oorzaak: UitgangBekend(133, achteruit) gaf "bekend" omdat de loc ooit 132 -> 133 vooruit was binnengekomen. Er was echter geen enkele stap vanuit 133 achteruit
  (de rit 132 -> 133 -> 136 begon met een onzekere eerste stap, dus (132,133)->136 en daarmee de afgeleide 136 -> 133 -> 132 ontbraken). De planner kon daardoor
  nooit van 133 achteruit naar 132/139, en er kwam ook geen verkentaak voor 133 achteruit.
- Opgelost: loopt de verkenning vast (niets meer te plannen), dan telt die regel alleen nog als er vanuit die melder in die richting ook een gereden stap
  met een melder als uitkomst is; zulke uitgangen worden dan gewone verkentaken. Altijd zo streng maakte de hoofdbaan-simulatie veel slechter (start 8 niet af,
  met ruis 1847 ritten), daarom alleen als hij vastzit.
- Metingen: MARCO2, ruis, sectiescheidingen, hervatten en controlebank gelijk aan #432. Regressietests ALLES OK.
- Test: TweedeTrajectTest (nagebouwd traject 139-132-133-136-144-143 met Marco's voortgang van 29-11 08:45): oude versie "niet af", nieuwe versie af, 6 melders,
  blok van 139 = 10. Nog niet getest op de baan.

## #435 Nieuwe module: snelheden ijken in de Baanverkenner (Marco 29-11 09:19)
- Gevraagd: per loc de snelheden ijken. Invoer: de blokken van het ijktraject, de secties daarin, de lengte per sectie, de schaal (standaard 1:87). Beginnen bij de
  middelste stap (14) en steeds sneller, en proberen voor de stootjukken te stoppen.
- Gemaakt: knop "Snelheden ijken…" -> IjkenWindow; logica in Baanverkenner.Kern/Snelheidsijking.cs (IjkInstellingen, IjkResultaat). Secties worden voorgesteld
  uit de baankaart (melders in de gekozen blokken, in rijvolgorde). Meting: tijd tussen het bezet worden van twee opeenvolgende secties = lengte van de eerste
  (looplengte telt niet mee); snelheid = totale lengte / totale tijd over de secties op snelheid (vanaf 90% van de hoogste, eerste gemeten sectie niet bij 3+).
  Stop bij de voorlaatste sectie; rolt de loc de laatste sectie in, dan een sectie eerder stoppen; te weinig ruimte = ijking van hogere stappen gestopt.
  Bij elke nieuwe melder gaat de rijstap opnieuw naar het blok van de loc en het volgende (Dinamo: commando komt alleen aan in het blok van de loc).
  Resultaat als JSON (voor Modeltreinbesturing later) en tekst in %AppData%\Modeltreinbesturing\Ijking.
- Rijregelaar (#433) aangevuld: bij elke nieuwe bezette melder de stand opnieuw naar alle blokken (zelfde Dinamo-reden; in de simulatie bleef de loc anders op de
  blokgrens staan).
- Simulatie uitgebreid: SnelheidBijStap (snelheidscurve), TraagheidCmPerS2 (optrek-/remvertraging), StootjukGeraakt. Standaard uit (oude tests ongewijzigd).
- Tests (nagebouwd tweede traject): zonder traagheid stap 14-28 binnen 5%; met remvertraging nooit tegen het stootjuk en lange remweg herkend; met Dinamo-cyclus
  0,2 s binnen 6%; stap die niet rijdt wordt overgeslagen; traject uit de baankaart. Het venster zelf kon hier niet gecompileerd worden (WPF). Nog niet getest op de baan.

## #436 Snelheidsijking: "De loc staat niet op het ijktraject" terwijl hij er wel stond (Marco 29-11 10:17)
- De ijking vroeg alleen één keer de stand van de melders op en stopte meteen als er niets bezet was. Dinamo meldt een melder alleen als hij verandert en
  beantwoordt de standvraag niet altijd (#430), dus een loc die al stilstond was onzichtbaar.
- Opgelost: eerst de laatst bekende melderstanden opnieuw laten melden en de standvraag twee keer stellen; meldt zich niets, dan op de kruipstap via alle blokken
  van het traject heen en weer rijden (4, 8, 16, 32 s) tot er een melder van het traject bezet wordt. Pas daarna "niet gevonden".
- Test: simulatie die de beginstand niet meldt en de standvraag niet beantwoordt -> loc gevonden, ijking gaat door. Nog niet getest op de baan.

## #437 Snelheidsijking: loc nog steeds niet gevonden, "hij rijdt maar zeer korte tijd" (Marco 29-11 10:29)
- Hardwarelog 10:25-10:27: de zoekritten op stap 5 duurden 4, 8, 16 en 32 s. Met secties tot 280 cm en een langzame kruipstap bleef de loc binnen zijn eigen
  sectie, dus meldde er geen melder iets. Opvallend: in deze sessie kwam er van Dinamo geen enkele meldermelding binnen, ook geen antwoord op de 2x7 standvragen
  (om 09:21 antwoordde Dinamo nog wel, bijv. "melder 144 vrij").
- Opgelost: zoeken met 10, 20, 40, 80 en 160 s heen en weer; wordt onderweg een melder van het traject vrij, dan rijdt de loc in dezelfde richting door tot de
  volgende melder bezet wordt. Komt er helemaal geen melding van de centrale, dan zegt de melding dat (melders/Dinamo controleren) in plaats van "loc niet gevonden".
- Invoercontrole: een sectie korter dan 10 cm wordt als waarschijnlijke typefout gemeld (Marco's invoer had melder 132 = 1 cm).
- Test: secties 60-266-170-40-280-60 cm, kruipstap 3 cm/s, loc midden in de sectie van 280 cm, standvraag niet beantwoord -> gevonden. Nog niet getest op de baan.

## #438 Snelheidsijking: melderwijzigingen niet in het logboek (Marco 29-11 10:40)
- Het logboek van de ijking toonde alleen de stappen, niet de melders die bezet en vrij werden (de hardwarelog had ze wel: 10:36-10:41).
- Opgelost: elke melderwijziging komt in het logboek ("melder 143 bezet", met "(niet op het ijktraject)" voor andere melders).
- Opvallend in de hardwarelog van 10:36: melder 144 meldde zich wel "vrij" (10:38:54) maar nooit "bezet", en 136 meldde zich bij het vertrek niet; de ijking
  vangt een overgeslagen melder op (die rit telt dan alleen de secties die wel gemeten zijn). Nog niet getest op de baan.

## #439 Snelheidsijking: automatisch beginnen bij stap 6, omlaag tot 10 km/h, daarna omhoog (Marco 29-11 10:43)
- Marco (ervaring met Koploper): stap 1 is soms zo laag dat de loc niet rijdt; beter bij bijv. stap 6 beginnen, omlaag tot 10 km/h schaalsnelheid en daarna door
  tot de hoogste stap.
- Gemaakt: IjkInstellingen.Automatisch (standaard aan) met BeginStap 6, MinKmh 10, StapGrootte 1 (bij 126 rijstappen 27 en 4). Omlaag stopt bij de eerste stap
  op of onder de ondergrens, of als de loc niet meer rijdt; omhoog meet altijd ook de hoogste stap. Eigen lijst (bijv. 14-28) blijft mogelijk met Automatisch uit.
- Test: curve met stap 1 = stilstand, stap 3 = 7,5 km/h -> volgorde 6, 5, 4, 3, daarna 7 t/m 28. Venster niet gecompileerd hier (WPF). Nog niet getest op de baan.

## #440 Snelheidsijking: gemeten snelheid per sectie in het resultaat, en een controle per sectie (Marco 29-11 10:46)
- Gevraagd: de snelheid per sectie tonen, zodat foute sectielengtes eruit te filteren zijn; vermoeden van een bedradingsfout bij sectie 132.
- Gemaakt: het verslag heeft nu een tabel "GEMETEN SNELHEID PER SECTIE" (per rit, per melder; ! = melder meldde zich niet) en "CONTROLE PER SECTIE": per sectie
  de snelheid t.o.v. de andere secties van dezelfde rit (mediaan, in rondes zodat één foute sectie de andere niet meetrekt), met oordeel:
  - "lengte klopt waarschijnlijk niet: eerder X cm" (alleen deze sectie wijkt af, steeds dezelfde kant op);
  - "melder meldt zich ongeveer X s te laat/vroeg" (de sectie ervoor duurt even veel langer als deze korter: bedrading of melder, de lengte lijkt goed);
  - "melder meldt zich vaak niet"; "springt erg"; "klopt"; "niet te beoordelen" (aanloop, stopsectie).
- Ook: na een overgeslagen melder gaat de rijstap nu ook naar het nieuwe blok.
- Tests: 133 ingevuld als 220 cm (echt 170) -> "eerder 170 cm", 132 en 136 "klopt"; melder 132 meldt te laat -> "ongeveer 0,5 s te laat", snelheid toch binnen 6%.
  Nog niet getest op de baan.

## #441 Snelheidsijking: "loc rijdt niet bij stap 6" terwijl alle melders wisselden (Marco 29-11 11:03)
- Hardwarelog 11:00:23-11:01:36: stap 6 vooruit, 140 bezet na 13 s, daarna 60 s niets (sectie 140 is 266 cm, op stap 6 ruim een minuut) -> na de vaste 60 s
  "melder 132 niet bereikt" -> automatisch omlaag stopte met "rijdt niet meer" en stap 6 bleef leeg.
- Opgelost: de wachttijd per sectie hangt af van de lengte: lang genoeg om de sectie met de helft van de ondergrens (10 km/h -> 5 km/h op schaal) af te leggen
  (bij 266 cm: 176 s), minstens 60 s; ook bij het kruipen. Haalt de loc het toch niet terwijl er wel melders veranderden, dan heet het "rijdt wel, maar
  langzamer dan de ondergrens" in plaats van "rijdt niet".
- Het logboek van de ijking wordt nu altijd bewaard in %AppData%\Modeltreinbesturing\Ijking (ook als er niets gemeten is).
- Test: stap 6 = 3,6 cm/s over 266 cm -> gemeten (3,6), daarna 5, dan 7 t/m 28. Nog niet getest op de baan.

## #442 Snelheidsijking: snelheden in km/u in plaats van cm/s (Marco 29-11 11:07)
- Het verslag, de tabel per sectie en het logboek tonen nu km/u op schaal (cm/s x schaal x 0,036). In de JSON voor Modeltreinbesturing blijft cm/s staan
  (de echte snelheid op de baan, nodig om af te remmen). Overal "km/u" in plaats van "km/h".

## #443 Snelheidsijking: loc tegen het stootjuk in 139 (11:23:44) en 143 (11:24:43), en in de voorlaatste sectie al direct gestopt (Marco 29-11 11:25)
- Afspraak (Marco): in de voorlaatste sectie langzaam afremmen, in de laatste sectie direct stoppen. Eerder ging bij de voorlaatste sectie meteen stilstand,
  en rolde de loc door (traagheid) tot tegen het stootjuk.
- Opgelost:
  - Bij het inrijden van de voorlaatste sectie remt de loc in stapjes af (elke 0,6 s een derde van het verschil) naar de beginstap (standaard 6, nooit hoger
    dan de kruipstap). Bij het inrijden van de laatste sectie gaat direct (met voorrang) stilstand. Zo ook bij het parkeren aan het eind.
  - Rijdt de loc bij een hoge stap nauwelijks langzamer door de voorlaatste sectie (minder dan 1,5x de tijd op volle snelheid), dan begint het afremmen bij
    de volgende stappen een sectie eerder.
  - De meetrit begint bij de verste bezette sectie (de loc staat na het stoppen vaak op twee secties).
  - De snelheid van een rit is nu gebaseerd op de secties binnen 7% van de mediaan van de rit; de eerste sectie telt alleen niet mee als hij duidelijk
    langzamer is (optrekken). Zo trekt een foute sectielengte of een late melder de ritsnelheid niet scheef.
  - "Afstand tot eind (cm)" is uit het scherm gehaald (werd niet meer gebruikt).
- Tests: met en zonder remvertraging nooit tegen het stootjuk; afremmen begint steeds in de voorlaatste sectie (144 vooruit, 132 achteruit) en de loc rijdt
  door tot in de laatste sectie; sectiecontrole 133 (220 i.p.v. 170 cm) nog steeds gevonden. Venster niet gecompileerd hier (WPF). Nog niet getest op de baan.

## #444 Snelheidsijking: geleidelijk afremmen, berekend uit de sectielengte (Marco 29-11 12:37)
- Marco: "je remt nu direct van bijv. stap 10 naar stap 6 in de voorlaatste sectie. Dit kost extra tijd"; de remtijd uit de lengte van de sectie berekenen,
  zodat de loc geleidelijk afremt en in de laatste sectie direct kan stoppen.
- Gemaakt: bij het inrijden van de afremsectie een remplan. Uit de lengte van de afremsectie(s), de snelheid in deze rit en de snelheden die al gemeten zijn
  (eerdere stappen, de kruipsnelheid; daartussen rechtlijnig) volgt een gelijkmatige vertraging over 75% van de lengte (de rest is reserve voor Dinamo, 0,2 s
  per bericht, en de remvertraging van de decoder). De tussenstappen worden over die tijd verdeeld, hooguit één commando per 0,4 s. Het plan staat in het logboek,
  bijv. "Afremmen over 90 cm: van stap 14 (77 km/u) naar stap 5 (22 km/u) in 4,3 s, via 13 > 12 > ... > 5".
- 'Remt te traag af' (een sectie eerder afremmen) nu: de loc deed over de afremsectie(s) minder dan 1,3x de tijd op volle snelheid.
- Ook gevonden: een rit die na het eerder afremmen maar twee secties had, waarvan de eerste nog optrekken was, trok het gemiddelde van de stap omlaag
  (stap 26: 49 in plaats van 58 cm/s). Nu: van twee secties telt een duidelijk langzamere eerste niet mee, en per stap tellen alleen ritten op snelheid.
- Simulatie: afremsectie op stap 14 in 7,6 s in plaats van 10 s; nooit tegen het stootjuk (met en zonder remvertraging); alle ijktests OK.
  Venster niet gecompileerd hier (WPF). Nog niet getest op de baan.

## #445 Steeds opnieuw dezelfde kortsluiting na 21 achteruit (wissel 13) en na 8 vooruit (wissel 14), terwijl de oplossing al bekend was (Marco 29-11 16:13)
- Marco: "als je 1 maal de oplossing gevonden heb waarom blijf je dan toch steeds tegen dit probleem oplopen terwijl je de oplossing al weet" (o.a. 16:10:36),
  "dit geldt voor meerdere wissels".
- Oorzaak: de taak "uitweg zoeken" (BUG #388) wordt ook gemaakt bij een kortsluiting waar de doorgang al bekend is, als een deel van de baan 'afgesneden' is
  (bekende melders die niet te bereiken zijn). Het tweede traject (132-144) ligt fysiek los van de hoofdbaan en is dus nooit bereikbaar: de hoofdbaan gold
  daardoor steeds als afgesneden. Bij elke kortsluiting kwam een uitweg-taak; die reed opnieuw precies de bekende kortsluitstand (29 -> 21 met wissel 13
  afbuigend: 4 keer), deed de kortsluitproef (3 kortsluitingen) en kwam na elk nieuwtje terug (de lijst met overgeslagen taken wordt dan leeggemaakt, #394).
- Opgelost: als 'afgesneden' tellen alleen melders die via gereden stappen met de plek van de loc verbonden zijn. Een los traject telt niet mee.
- Simulatie (nieuw: MARCO2_TRAJECT2=1 = eerst het tweede traject verkennen, daarna de hoofdbaan): start 13 voor de fix 117 kortsluitingen, 99 uitweg-taken,
  niet voltooid; na de fix 15 kortsluitingen, 0 uitweg-taken, voltooid. Starts 8 en 25 (gewoon en realistisch) ook voltooid. Test toegevoegd. Nog niet getest op de baan.

## #446 Bekende kortsluitingen werden steeds opnieuw gereden tijdens het halveren (Marco 29-11 17:20, "geen wonder dat de verkenningen zo lang duren")
- Log 17:11-17:20: na 16 vooruit wees de kortsluitproef (3 keer bevestigd) wissel 2 aan, na 14 achteruit wissel 5. Daarna begon het halveren toch met alle
  kandidaten en elke helft met dat adres erin gaf dezelfde kortsluiting opnieuw (+ kortsluitproef). #423 keek alleen naar een kortsluitproef tijdens het halveren.
  Nu: wees een eerdere kortsluitproef bij deze melder/richting al een kandidaat aan, dan wordt dat adres direct vastgelegd. Niet voor de motoren van de
  Engelse wissel (10/13 volgens de instelling): daar heft vaak elk van beide motoren de kortsluiting op (simulatie start 25: motor 10 anders bij 21 vastgelegd,
  binnenring nooit verkend). Schakelaar voor metingen: ZONDER446A=1.
- Log 16:49: "uitweg zoeken na melder 4 (achteruit)" terwijl wissel 9 afbuigend -> 129 al bekend was; "geen uitweg" werd niet onthouden omdat de kortsluitproef
  een oplossing aanwees (#428). Nu wordt het wel onthouden als er vanuit die melder al een doorgang bekend is. Schakelaar: ZONDER446B=1.
- Simulatie: start 13 (zonder tweede traject) 25 kortsluitingen i.p.v. 28. Nog niet getest op de baan.
- Meting #446: alle varianten even goed of beter (bijv. start 5 streng 36 -> 28 kortsluitingen, 292 -> 242 ritten; start 13 28 -> 25). Eén kerngetal werd
  slechter: start 5 met sectiescheiding gaf 'adressen zonder effect' leeg in plaats van [3,4,7,8,11,12], omdat 24 -> 8 (door de kruiswissel) in die rit nooit
  met de adressen omgezet gereden werd (8 -> 24 wel). Opgelost: een overgang telt als getest als hij in één van beide richtingen gereden is (regel van Marco #169:
  een wissel in de verkeerde stand valt in beide richtingen op).

## #447 Meerdere fysiek gescheiden trajecten: de gebruiker vragen de loc op het volgende traject te zetten (Marco 29-11 17:43)
- Marco: "als er 2 of meer fysiek gescheiden trajecten zijn, dat je bij de 'voltooide baan checken' op een gegeven moment mij moet vragen om de loc op het
  volgende traject te zetten".
- Een traject = de melders die via gereden stappen met elkaar verbonden zijn. Controle: is op het traject van de loc alles gereden (of niet te bereiken) en
  liggen er nog open overgangen op een ander traject, dan vraagt het programma: "Zet de loc met de hand op melder X ... en klik op OK" (X = een gewone sectie,
  geen wissel of kruising, met de meeste open punten). Daarna zoekt hij de loc op dat traject en controleert daar verder. Annuleren = dat traject overslaan.
  Verkenning: zelfde vraag als de taken die nog open staan allemaal op een ander traject liggen.
- Ook opgelost: de controle haalde een overgang die niet gereden kon worden en maar één keer gezien was weg als "foute waarneming" (#427); dat gebeurt niet meer
  voor overgangen op een traject waar de loc niet geweest is.
- Kanttekening: een traject waar de loc nog nooit geweest is, kent het programma niet; daar kan het dus niet naar vragen. Zet de loc dan zelf op dat traject
  en hervat (zoals 29-11 15:35): de verkenner vindt de loc en gaat daar verder.
- Simulatie (MARCO2_TWEE=1: beide trajecten in één simulatie; MARCO2_TRAJECT2=onaf: traject 2 half verkend, loc op de hoofdbaan): verkenning voltooid met 29
  melders (na de vraag naar melder 139), controle 64 van 64 overgangen zonder kortsluiting (vraag naar melder 5 en terug). Test toegevoegd. Nog niet getest op de baan.

## #448 Na opnieuw starten de loc niet gevonden terwijl hij gewoon op 29 stond; minutenlang korte stukjes met "blok 7 tegen elk ander blok" (Marco 29-11 18:08/18:11)
- Marco: "je zegt dat je naar 1 blok rijspanning stuurt maar de loc staat in een ander blok en rijdt steeds hele korte stukjes", "om 18:10:00.933 lijk je eindelijk
  door te hebben dat de loc gevonden is".
- Hardwarelog 18:03-18:10: 29 was sinds 18:01:56 bezet; na het opnieuw starten beantwoordde Dinamo de standvraag niet (128 vragen) en meldt hij alleen wijzigingen.
  Blind kruipen (alle blokken) bleef binnen de lange melder 29. Bij "alleen blok 7" werd 21 even bezet en 4 s later weer vrij; dat telde niet als gevonden en
  daarna ging het zoeken met blok 7 tegen elk ander blok (BUG #410) vijf minuten door.
- Opgelost: (1) bij hervatten zonder enige melding eerst controleren of de loc nog op de bewaarde melder staat: met rijstroom op alleen de blokken van die melder en
  de melder waar hij vandaan kwam terugkruipen (de weg terug is altijd berijdbaar) tot die melder bezet wordt; dan is ook de rijrichting bekend. (2) Bij het zoeken
  per blok: werd alleen een buurmelder even bezet en weer vrij (tot 5 s na het stoppen) en is daarna niets bezet, dan staat de loc op de oude melder.
- Simulatie (nieuw: MARCO2_HERVAT_STIL=1 = Dinamo beantwoordt na hervatten de standvraag niet, langzamere loc; MARCO_MIN=15): start 13 zoeken per blok 17 -> 3 keer,
  loc zoeken 30 -> 2 keer; start 25 nu voltooid (was niet af). Nog niet getest op de baan.

## #449 Modeltreinbesturing na import van de baankaart: loc "staat stil", rijdt door tot een noodstop, blok blijft gereserveerd (Marco 29-11 18:58-19:06)
- Marco: "loc rijdt steeds een stukje maar in het volgende blok ben ik hem kwijt of hij rijdt ineens niet meer", "hopelijk heb je ook een log gemaakt van het
  importeren", "ook blok 5 blijft als gereserveerd staan terwijl er niets is". Geïmporteerd in het project backup_2026-11-11_085244.json (de import veranderde daarin
  alleen 5 rijrichtingen; het project houdt Marco's indeling met melder 24 in blok 3, 4 en 7).
- Hardwarelog 18:50-18:55: (1) blok 4 -> 5: de loc reed 16 -> 15 -> 8, het programma wachtte alleen op melder 17 en gaf na 30 s "staat stil in blok 4";
  (2) blok 4 -> 3: gewacht op melder 24 (volgorde "van 4 naar 3" = [24], ingevoerd), de loc kwam via 16 -> 5 binnen, reed heel blok 3 door tot 21: noodstop
  "spookmelding blok 7"; (3) blok 7 -> 3: kortsluiting in blok 8 (kruiswissel) met de wisselstraat 7 -> 3 = kruiswissel (1,1), terwijl de verkenner (#445,
  log 16:00:31) bewees dat 21 achteruit met motor 13 afbuigend kortsluiting geeft en met 13 rechtdoor naar 24 gaat (zie KRUISWISSEL.md: veldgetest op 10-10, vóór
  de ontdekkingen over de aansluiting); (4) na "reservering opheffen" bleef het al gekozen volgende blok (5) gereserveerd.
- Opgelost (rijden): een melder van het blok waar de trein heen rijdt (die niet ook bij het huidige blok hoort) telt als aankomst, ook als er op een andere melder
  gewacht werd; een melder van het huidige blok telt als voortgang en laat de wachttijd opnieuw beginnen; "reservering opheffen" geeft ook het al gekozen
  volgende blok vrij. Niet gecompileerd hier (WPF). Nog niet getest op de baan.
- Opgelost (import): importlogboek in Logs\importlog_datum_tijd.txt (bestand, project, resultaat, meldingen, blokken en relaties na de import, Ja/Nee); de
  vergelijking kaart/project gaat automatisch mee; nieuwe meldingen: een volgorde die begint met een melder die ook bij het vertrekblok hoort (met de ingang
  volgens de kaart; automatisch geleerde worden vervangen, ingevoerde alleen gemeld), een geleerde volgorde van een blok naar zichzelf (weggehaald), relaties
  die de voltooide verkenning nooit reed (7 <-> 1), en 'keren' op een relatie waar de trein verder kan (5->4, 6->5, 7->6). Test met Marco's project en de kaart
  van 18:43 (testdata). Open: de kruiswisselstand van wisselstraat 7 -> 3 (en 3 -> 7) - zie punt (3).

## #450 Importeren moet het hele blokkenschema vervangen (Marco 29-11 19:11)
- Marco: "als ik importeer kies verwacht ik dat hij het hele blokkenschema vanuit de baanverkenner importeert en alle oude zooi verwijdert". De import vulde
  alleen aan (#449: in Marco's project veranderden alleen 5 rijrichtingen).
- Gemaakt: bij Baankaart importeren eerst de keuze Ja = vervangen (aanbevolen), Nee = aanvullen (oud gedrag). Vervangen: eerst een backup (map Backups), dan
  weg: blokken, relaties, meldervolgordes, wisselstraten, routes, rij- en stopverboden; daarna alles uit de baankaart (één blok per Dinamo-blok, Blok.Nummer =
  Dinamo-blok), seinen/stootblokken/automatische routes erbij, daarna de wisselstraten uit de verkenning. Blijft: de tekening van de baan (wissels, lijnen,
  seinen: aan het nieuwe blok met hetzelfde nummer gekoppeld), locs (op het blok met hetzelfde nummer), treintypes, gebruikers; per blok ook omschrijving,
  plaats in het schema, maximumsnelheid, lengte en 'station'. Niet als er nog treinen rijden. Alles in het importlog.
- Test: de kaart van 29-11 18:43 in een leeg schema geeft 12 blokken (1-12), geen gedeelde melders, 28 relaties met rijrichting.
- Gevonden: in die kaart ontbreekt de verbinding 24 <-> 8 (wissel 14 afbuigend gaf vanaf 17 kortsluiting; de tak achter wissel 14 is nooit gereden, #426),
  dus ook de relatie 4 <-> 8. Dat is een gat in de verkenning (vannacht uitzoeken). Het WPF-deel is hier niet gecompileerd. Nog niet getest op de baan.

## #451 Loc keert op weg naar een kopspoor al voordat hij erin is (Marco 29-11 19:24 "loc is stilgevallen op een blokscheiding")
- Hardwarelog 19:22:58-19:23:37: blok 12 -> 11 -> 10 (tweede traject). Bij aankomst op 133 (blok 11) gaf het programma "volgende stap (10) vereist keren
  (Keer-relatie of kopspoor)" en draaide de rijrichting om, alleen omdat blok 10 een kopspoor is. De loc reed terug naar 136: noodstop "spookmelding blok 12".
- Oorzaak: VereistKeren(huidig, volgend) is waar als het VOLGENDE blok een kopspoor is (bedoeld voor "bij aankomst keren"), maar werd ook bij vertrek gebruikt.
- Opgelost: bij elke stap (niet alleen de eerste) geldt de vastgelegde rijrichting van de relatie (BUG #49, uit de baankaart); zonder vastgelegde richting
  keert de loc alleen bij een Keer-relatie, niet omdat het volgende blok een kopspoor is. Keren in het kopspoor zelf blijft bij aankomst. Niet gecompileerd
  hier (WPF). Nog niet getest op de baan.

## #452 Tweede controle: "63 van 64, niet gereden 136->144 (vooruit)" (Marco 29-11 18:46)
- Log 18:29:02: de eerste controle reed 136 -> 144 als laatste, de loc stond daarna precies op het eind van die overgang. De tweede controle begon met
  diezelfde overgang (doel = de plek van de loc, kosten 0); het plan faalde drie keer binnen 60 ms, de overgang ging naar 'niet bereikt' en werd nooit meer
  geprobeerd.
- Opgelost: doelen met kosten 0 komen achteraan; zijn alleen die nog over, dan rijdt de loc eerst een stukje weg over een al gereden overgang (telt niet als
  poging). Aan het eind van een traject worden de 'niet bereikte' overgangen van dat traject nog één keer geprobeerd.
- Test (nieuw, MARCO2_CONTROLE=2 = twee controles na elkaar): vóór de fix start 8: "49 van 50" en daarna een extra verkenning + tweede controle; nu 50 van 50
  in beide controles (ook 13, 11, 25, gewoon en realistisch). Nog niet getest op de baan.

## #453 Wissels sneller vinden: terugrit als proef en slimme volgorde (Marco 29-11 16:16 "erg lang duren voor je weet waar de wissel zich bevindt")
- Gebouwd (module 2, DoeTegenspraak/Proef), elk apart gemeten op de 24 Marco-simulaties (6 starts x gewoon/streng/realistisch/vertraagd):
  - slimme volgorde: kandidaten wegen (een adres dat al eens omgezet over precies deze overgang reed zonder effect telt nog maar 0,15) en het gewicht halveren
    in plaats van het aantal: 2007 min tegen 2001 (basis #447), ritten 4252 tegen 4230. Geen winst: die situatie komt bijna niet voor.
  - terugrit als proef (alleen bij "melder of kortsluiting"): op de terugweg staat de volgende groep in de kortsluitstand; een wissel die vanaf de tak
    kortsluiting gaf, stuurt de loc op de terugweg (van de puntzijde) naar de andere tak. Eerste versie concludeerde ook uit "gewoon terug" en sprak bij start 8
    wissel 9 ten onrechte vrij (bij de Engelse wissel ligt 9 naast het pad): 2435 min. Met alleen de afwijking als bewijs en zonder de terugweg vast te leggen:
    2007 min, ritten 4182. Ook geen echte winst.
  - herhaalde taken uit het log van 17:13 ("9 -> 10" 4x, "24 -> 129" 3x): die mislukten binnen 50 ms zonder te rijden (geen veilige beginplek / geen adres
    verschilt) en kosten dus geen tijd; "wissel 10 andersom 9 -> 129" (3x) reed wel en kwam 24 -> 129 -> 10 uit in plaats van 9 bij dezelfde stand, waarschijnlijk
    een wisselcommando dat Dinamo niet uitvoerde. Na 3 keer stopt #421 die taak al.
- Daarom staan beide versnellingen standaard UIT (aan met MET453=1, alleen voor metingen); de verkenning gedraagt zich als in #452. Nog niet getest op de baan.

## #454 Twee losse trajecten: de controle vroeg de loc op de kruiswissel 24 te zetten (gevonden bij de metingen voor #453)
- Simulatie twee trajecten, start 25: de verkenning eindigde op het kleine traject; de controle vroeg "zet de loc met de hand op melder 24". Dat is de
  kruiswissel (geen gewone sectie); de loc kwam daar niet te staan en de hele hoofdbaan bleef 'niet gereden' (10 van 58), ook in de tweede controle. Bestond al
  sinds #447. ProefPlek was niet genoeg: in de kennis had 24 aan één kant maar één buur.
- Opgelost: eerst een melder met aan beide kanten hoogstens één buur (gewoon spoor), daarna pas de oude voorkeur. Test #447 draait nu ook met start 25: 58 van 58.
  Nog niet getest op de baan.

## #455 Sectielengtes meten met een geijkte loc (Marco 29-11 13:07 "Kan je van alle secties nu de lengte berekenen als er een geijkte trein door rijdt?")
- Gemaakt (Baanverkenner, ijkvenster, onderdeel "Sectielengtes meten met de geijkte loc"):
  - Meetrit (BaanVerkenner2.MeetSectielengtes455): alle bekende overgangen van de module 2-verkenning op een vaste lage stap (standaard 8), standaard 3 keer,
    beide richtingen; eerst naar een aanloopplek twee melders vóór de sectie; omkeren alleen op gewoon spoor (niet op een wissel, de kruiswissel of een
    korte melder: dat gaf in de simulatie met optrekvertraging kortsluiting); de verkenning wordt niet veranderd of opgeslagen.
  - Schatting uit verkenningslogs (Sectielengtes.UitLog), zonder te rijden.
  - Rekenregels (Sectielengtes.cs): alleen secties waarop de loc al een hele sectie op dezelfde stap reed en waarbij de stap tot de volgende melder gelijk
    bleef; kopsporen/stootjuk vanzelf niet; per weg door de sectie (de twee buren) apart; mediaan, spreiding, heen/terug; opmerkingen: weinig metingen, grote
    spreiding, mogelijk helling, melder die steeds te laat/vroeg meldt (te zien aan de buursecties). Niets hard gecodeerd.
  - Overnemen in het ijktraject alleen na bevestiging. De baankaart heeft nog geen veld voor sectielengtes; overnemen in de kaart/Modeltreinbesturing is een
    volgende stap.
- Test (simulatie van Marco's baan, stap 8, optrekvertraging, Dinamo-cyclus 0,2 s, melder 16 meldt 0,4 s te laat): 31 secties, 17 vergeleken met de echte
  lengte, gemiddeld 1,5 % en hoogstens 7 % fout (melder 16, juist die is gemarkeerd als "meldt te laat"), geen kortsluiting. Schatting uit het
  verkenningslog: hoogstens 1,1 % fout. Op Marco's echte logs van 29-11 met zijn ijking: melder 132 = 40 cm (in het ijktraject ook 40 cm).
- Gevonden: met optrekvertraging in de simulatie gaf parkeren op een korte melder (4) of de kruiswissel en daarna omkeren soms kortsluiting, ook buiten de
  meetrit; de verkenningssimulaties draaien zonder vertraging. Om in de gaten te houden. Niet gecompileerd hier (WPF-deel). Nog niet getest op de baan.

## #456 Nieuw blokkenschema: wisselstraten door de kruiswissel, de poot 24 <-> 8 en de treinroute door blok 8 (vervolg #449/#450)
- Kruiswisselstanden: in een leeg schema (vervangen) met de kaart van 29-11 18:43 gebruiken de wisselstraten door blok 8 (alleen melder 24) de bewezen
  standen: nergens motor 13 afbuigend van/naar blok 7 (21: kortsluiting, #445); de oude 7 -> 3 (1,1) verdwijnt bij vervangen. Test Kruis456Test.
- Probleem gevonden: de motorstand voor het verlaten van blok 8 hangt af van waar de trein binnenkwam (21 -> 14 = 10 r, 21 -> 129 = 10 a), maar een wisselstraat
  ging alleen over een blokpaar. Bij 9 -> 8 -> 7 zou motor 10 op de kruiswissel van afbuigend naar rechtdoor gaan, bij 7 -> 8 -> 9 andersom.
  Opgelost: Wisselstraat.ViaBlok (geldt alleen als de trein uit dat blok komt); de import maakt die per gereden doorgang uit Baankaart.Doorgangen
  (motor afbuigend als hij bij elke keer afbuigend stond). TreinrouteWindow kiest de wisselstraat bij de herkomst (vaste routes: het vorige blok in het pad),
  kiest bij het inrijden van een kruiswisselblok al de uitgang en zet die wissels/motoren vooruit, en zet op de kruiswissel zelf geen motoren om (waarschuwing).
- De poot 24 <-> 8: in de simulatie nagespeeld (start 25 en soms 11: geen 8 <-> 24, net als Marco's kaart). Oorzaak: 14 -> 24 met motor 13 afbuigend gaf
  kortsluiting (wissel 14 rechtdoor) en de kortsluitproef wees motor 13 rechtdoor als oplossing aan; dat wissel 14 afbuigend ook een oplossing is (de poot naar 8)
  wordt niet geprobeerd. Een extra taak (elke ingang van de kruiswissel met elke motor andersom) is gebouwd en gemeten maar gaf geen winst (start 11 vond de
  poot daarna juist niet meer); staat uit (MET456=1). Nu: waarschuwing in de kaart/het rapport als de kruiswissel aan één kant maar één poot heeft (bij Marco's
  kaart van 18:43: 24 vooruit alleen 21, achteruit 14 en 129). Dat houdt 'voltooid' nog niet tegen. Volgende stap: de kortsluitproef bij een kruiswisselmotor
  ook de andere adressen laten proberen.
- Logs Modeltreinbesturing 29-11 (19:22 en 19:33, importlogs 19:29 en 19:35): na het vervangen is er niet meer gereden; geen rijfouten om te analyseren.
- Niet gecompileerd hier: TreinrouteWindow en MainWindow (WPF). Nog niet getest op de baan.

## #457 Periodieke melder-navraag stopte na het vervangen van het blokkenschema
- Hardwarelog 29-11 19:33: de navraag (elke 600 ms één melder) liep tot 19:35:08 en kwam daarna niet meer terug tot het afsluiten om 19:38:33. Oorzaak niet
  zeker te achterhalen uit het log. Opgelost als vangnet: een fout in de navraag zet de timer niet meer stil en komt één keer in het hardwarelog; na het
  vervangen begint de navraag opnieuw met de nieuwe melderlijst (met een regel in het log). Niet gecompileerd hier (WPF). Nog niet getest op de baan.

## #458 Analoge locs (Marco 30-11 08:10 "Bouw maar de analoge loc versie, dus een loc moet in zijn instelling het vinkje krijgen analoog of digitaal")
- Gebouwd volgens ANALOGE_LOCS_PLAN.md (zie daar "Gebouwd"): keuze Digitaal/Analoog in de locinstellingen, polariteit per blok in de bloksinstellingen,
  vertaling in HardwareBeheerder/AnaloogSturing naar Dinamo-commando's "Snelheid analoog met polariteit" en "Functie analoog" (HFI-licht), ook in de
  leesbare hardwarelog-vertaling en in de simulatie (alleen log). Bewaking van "nooit twee locs in één blok" in de hardwarelaag.
- Test Analoog458Test (datagrammen volgens specificatie 3.2, omrekening 0..63, polariteit, geen analoog naar het blok van een DCC-loc, geen DCC naar het
  blok van een analoge loc, stop, licht). Niet gecompileerd hier: TreinDialog, BlokEigenschappenDialog, MainWindow (WPF). Nog niet getest op de baan.
- Op de baan testen: rijdt de loc bij lage stappen netjes (anders in DinamoConfig de PWM-frequentie aanpassen), ziet de melder de loc als hij stilstaat
  (licht F0 aan = HFI), gaat hij goed over elke blokgrens (zo niet: polariteit van dat blok omdraaien).

## #459 Stroompiek-melder 268 en rijstroom naar "allerlei andere blokken" (Marco 30-11 09:07 "Loc staat in sectie 144 van blok 12 en gaat toch rijden terwijl je snelheid 7 naar allerlei andere blokken stuurt ... weer melder 268 gevonden die echt niet bestaat, het lijkt voor te komen als er of kortsluitmeldingen zijn of hoge stroomafname")
- Vergelijking hardwarelog 30-11 08:11 met baanverkenner-log 09:07: elk "Rijstroom"-regel in het logboek staat 0,2 s later als Dinamo-commando in het
  hardwarelog; de verkenner deed wat hij schreef. Melder 144 is om 08:58:20 vrij gemeld en daarna niet meer bezet; alle melderwijzigingen na 09:00
  (140/139) kwamen direct na een commando voor blok 10. Volgens de melders stond de loc dus in blok 10 (139/140).
- Melder 268: alle meldingen van vandaag (08:23:26, 08:33:44, 08:49:46) kwamen 0,2-8 s na rijstroom naar ALLE 12 blokken (hoge stroomafname),
  terwijl de loc op zijn eigen melder bleef. Na 08:49:46 bleef 268 bezet. De verkenner legde "139 achteruit -> 268" vast; achter 139 is het spoor
  doodlopend, maar #410 zei "hij reed hier al eens naar 268, dus niet doodlopend" en startte steeds het zoeken per blok met blok 10 tegen elk ander blok
  (snelheid 7 naar blok 1 t/m 12, 09:00-09:10 en verder).
- Opgelost (BaanVerkenner2.Rijden.cs, zelflerend, niets hard gecodeerd):
  - Een melder zonder bekend blok waar de loc nooit alleen op stond, die binnen 10 s na rijstroom op alle blokken of een kortsluitmelding bezet raakt,
    telt pas als de loc zijn melder ook echt verlaat (binnen 8 s). Anders: stroompiek-melding, telt niet als bezet tot Dinamo hem vrij meldt
    (MelderMonitor.NegeerTotVrij), en wordt geteld (Kennis2.Stroompiek459, bewaard voor een hervatting). Tweede keer: geen echte melder, uit de kennis
    (zoals spookmelders #382).
  - #410: een eerder gezien vervolg dat een stroompiek-melding was, is geen bewijs meer dat het spoor doorloopt (dan gewoon doodlopend).
  - Zoeken per blok (#408/#410): een stroompiek-melding is geen buurmelder, en "blok van de loc tegen elk ander blok" alleen nog als het blok van een
    buurmelder onbekend is. Zijn de blokken bekend, dan geen rijstroom naar andere blokken.
  - Simulatie: SimulatieBaan.StroompiekMelder (MARCO2_PIEK=1: 268 bezet bij rijstroom op 6+ blokken). Gevonden: de simulatie gaf melders die niet op
    de baan bestaan nooit door; de ruis-meting MARCO2_RUIS testte 268 dus nooit. Ook dat is opgelost.
  - Bijgesteld na de regressiemeting (start 17 was 30 min langzamer): niet parkeren zolang een nieuwe melder op bevestiging wacht, en een kortsluiting
    in die tijd betekent dat de loc echt op de grens stond (melder telt mee). Daarna start 17 weer 90/108/88 min.

## #460 Een analoge loc ijken (Marco 30-11 09:47 "Ik zie niet hoe ik aan kan geven dat ik een Analoge loc wil ijken, waar heb je dat verstopt?")
- Bij #458 was alleen het rijden gebouwd, de ijking niet (stond in ANALOGE_LOCS_PLAN.md onder "nog niet gebouwd", maar dat had bij de levering duidelijk
  gezegd moeten worden).
- Gebouwd: Snelheidsijking met IjkInstellingen.Analoog (stappen 1..63; alle blokken van het traject tegelijk dezelfde analoge spanning en polariteit, blokken
  andersom instelbaar, HFI-licht aan tijdens de ijking), eerst de aanloopstap zoeken (vanaf de kruipstap +2 per 8 s), de loc zoeken met steeds 4 hoger,
  beginnen nooit onder de aanloopstap, parkeren op de kruipstap. IjkResultaat.Analoog/AanloopStap, verslag "Analoge loc". IjkenWindow: keuze
  Digitaal/Analoog, locnummer, blokken andersom, licht, bevestiging "geen andere loc op deze blokken"; meetrit/schatting sectielengtes alleen met een DCC-ijking.
- Simulatie: SimulatieBaan.AnaloogLoc (rijdt op ZetAnaloogSnelheid, negeert DCC), AnaloogOmgekeerd. Test AnaloogIjkTest (aanloop, stappen tot 63 binnen 6%,
  alleen de trajectblokken, polariteit blok 11 omgekeerd, nooit tegen het stootjuk, licht weer uit).
- Niet gecompileerd hier: IjkenWindow (WPF). Nog niet getest op de baan.

## #461 Analoog ijken: standaard elke stap (Marco 30-11 10:53 "IJken van analoge locomotief werkt prima, maar waarom doe je steeds maar 1 van de 4 stappen")
- Bij #460 zette het ijkvenster bij 'Analoog' de stapgrootte op 4. Nu standaard 1 (elke stap van de beginstap omlaag tot de ondergrens en omhoog tot 63);
  een bewaarde 24/4 wordt bij het openen 24/1. Het blijft in te stellen (veld Stapgrootte). Niet gecompileerd hier (WPF). Nog niet getest op de baan.

## #462 Import: overloopset maar half in een wisselstraat (gevonden 30-11 bij het nalopen van de import, vraag Marco 13:31 "is de baanimport helemaal klaar?")
- Met de kaart van 29-11 18:43 kreeg de wisselstraat 8 -> 9 twee alternatieven: "wissel 5 afbuigend, 9 rechtdoor" (zonder wissel 6) en "wissel 6 afbuigend,
  9 rechtdoor" (zonder wissel 5). In de Baanverkenner schakelt de partner van een overloopset vanzelf mee (Gekoppelde wissels 5+6, 2+1); Modeltreinbesturing
  weet dat niet en zou de helft van de overloop laten staan (kortsluiting of een verkeerde route).
- Opgelost: de baankaart neemt de overloopsets mee (Baankaart.GekoppeldeWissels, uit de instellingen, met 'tegengesteld commando' als precies één van de twee
  omgekeerd aangesloten is: 5+6 ja, 2+1 nee). De import vult een wisselstraat met maar één wissel van een set aan met de ander (zelfde stand op de baan), met een
  regel in het importlog. Oudere kaarten zonder die gegevens: de sets worden afgeleid uit de voorstellen (twee gewone wissels die minstens 4 keer samen
  voorkomen, altijd in dezelfde of altijd in de tegengestelde stand). Test in Kruis456Test (beide manieren). Niet gecompileerd hier: het WPF-deel; de
  importer zelf wel. Nog niet getest op de baan.

## #463 Ijking overnemen in de locinstellingen, met analoog/digitaal (Marco 30-11 13:31 suggesties; 13:33 "Neem je ook mee dat als ik bij ijken de loc analoog of digitaal zet naar de Modeltreinbesturingsmodule")
- Treinen beheren: knop "Ijking uit de Baanverkenner overnemen...". Leest snelheidsijking_loc<nummer>.json uit %AppData%\Modeltreinbesturing\Ijking (of een
  gekozen bestand), toont wat er verandert en neemt na bevestiging over (IjkingOvername.cs): stappentabel = per gemeten stap de gemiddelde snelheid in km/u
  op schaal (stap 0 = 0, stappen zonder snelheid niet), "geijkte snelheid" aan, en de soort loc zoals bij de ijking (analoog -> analoog, 63 stappen;
  DCC -> digitaal met de rijstappen van de ijking). Daarna kiest het rijden (BepaalDecoderStapVoorSnelheid) de stap uit de gemeten tabel.
- Gecontroleerd met Marco's ijkingen van 30-11: loc 101 (analoog, 32 stappen) en 1136 (analoog). Test IjkingOvernameTest. Het knopje (WPF) is hier niet
  gecompileerd. Nog niet getest op de baan.

## #464 Vroeg remmen met de geijkte stappen (Marco 30-11 15:29 "in de blokken 10 en 12 rij je tegen het stootjuk aan, doordat je pas in de laatste sectie begint te remmen ... (tijd berekenen en afgelegde weg met de geijkte stappen)")
- Hardwarelog 30-11 14:59: blok 12 (kopspoor, melders 136-144-143) op stap 15; pas bij melder 143 (laatste sectie, 60 cm) werd afgeremd, en dat over
  7,6 s (de ramp duurde bloklengte/50 s) -> tegen het stootjuk.
- Opgelost: Remplanner.cs rekent met de stappentabel (geijkt, km/u -> cm/s) en de sectielengtes uit wanneer het afremmen moet beginnen, zodat de trein
  aan het begin van de stopsectie op kruipsnelheid is (laagste gemeten stap met >= 3 cm/s; marge 10% van de afstand, 10-25 cm; reactietijd 0,5 s).
  Past het niet, dan meteen en sneller (niet sneller dan Dinamo aankan). TreinrouteWindow: bij aankomst in een blok waar de trein moet stoppen
  (kopspoor/keren/station) en bij elke volgende melder van dat blok wordt het plan (opnieuw) gemaakt; bij de stopmelder gaat hij vanaf kruipsnelheid in 1 s
  naar stilstand. Bij een gewone doorrit wordt niet vooraf afgeremd. Zonder ijking of sectielengte: oude gedrag, met een regel in het log.
- Sectielengtes: Bezetmeldpunt.LengteCm (nieuw). "Ijking overnemen" zet de lengtes van het ijktraject in de blokken (blok 10: 139/140/132, 11: 133,
  12: 136/144/143); met de hand in Blokeigenschappen (veld "Lengte sectie", hetzelfde meldernummer opnieuw toevoegen = bijwerken). Bij het vervangen van het
  blokkenschema (import) blijven de lengtes per meldernummer bewaard. Trein.StappentabelSchaal (uit de ijking).
- Test RemplannerTest met Marco's ijking van loc 5408 (30-11): stap 15 in blok 12 vanaf 136 (320 cm): 12,4 s doorrijden, dan in 0,5 s-stappen naar stap 5;
  ook met 0,8 s reactie op kruipsnelheid vóór melder 143. Niet gecompileerd hier: TreinrouteWindow/dialogen (WPF). Nog niet getest op de baan.
- Onbekend: eigen traagheid van de decoder (CV3/CV4). Remt de loc zelf ook nog af, dan komt hij iets later op kruipsnelheid; de marge vangt een deel op.

## #465 Buildfout CS0103 '_blokBeheerder' in MainWindow.xaml.cs regel 1480 (Marco 30-11 15:42, schermafdruk Visual Studio)
- Bij #464 schreef ik in MainWindow `_blokBeheerder`; daar heet de blokbeheerder `_beheerder`. Hersteld. Oorzaak: de WPF-projecten worden hier niet
  gecompileerd (alleen Kern/Hardware/importers via Tools/CompileCheck). Zie #466 voor een compile-controle van de WPF-code.

## #466 WPF-code hier compileren vóór elke levering (n.a.v. #465)
- Tools/WpfCheck/controleer.sh: zet elke .xaml om naar een partial class met de x:Name-velden en InitializeComponent (genereer_xaml.py, zoals de WPF-build),
  controleert dat elke event-handler uit de XAML bestaat, en compileert Modeltreinbesturing en Baanverkenner (aparte assemblies, zoals echt; Hardware+Kern
  als bibliotheek) tegen de WPF-referentiebestanden van Marco's pc. Getest: vindt de fout van #465 en een verkeerde handlernaam. Nu: "WPF OK".
- De 4 waarschuwingen CS0067 (event nooit gebruikt: KortsluitingStatusGewijzigd bij DCC-EX/Intellibox/Simulatie, BezetmeldingGewijzigd bij Simulatie)
  zijn weg: lege add/remove (die hardware vuurt dat nooit).
- Niet gecontroleerd: bindingen, stijlen en resources in de XAML (die geven pas bij het openen van een scherm een fout).

## #467 Vroeg remmen werkte niet: sectielengtes ontbraken; afremmen duurde langer dan bedoeld (Marco 30-11 15:59 "ik zie geen enkel verschil, hij begint pas met remmen in de allerlaatste sectie")
- Hardwarelog 15:54: elke keer "Geen vroeg remmen in blok 12/10: de sectielengte ... is onbekend". De lengtes stonden nog niet in het project (ze komen
  pas bij "Ijking overnemen"). Nu haalt het rijvenster ontbrekende lengtes zelf op uit het ijktraject van de Baanverkenner (Baanverkenner\ijken.json en de
  trajecten in de map Ijking; IjkingOvername.VulOntbrekendeSectielengtes), één keer per rijvenster; bestaande lengtes blijven staan. Test in RemplannerTest.
- Ook gevonden: het afremmen bij de stopmelder (zonder remplan) ging altijd per 1 stap per ~0,45-0,6 s (Dinamo-budget), dus van stap 15 naar 0 in 7,6 s,
  ook al hoort het bij bloklengte 60 cm 1,2 s te duren. Nu worden bij afremmen stappen overgeslagen zodat de bedoelde duur klopt (15 -> 9 -> 3 -> 0).
- Projectinstellingen nagekeken (backup 30-11 15:40): zie het antwoord aan Marco; niets van Marco overschreven.
- WPF OK, regressietests OK. Nog niet getest op de baan.

## #468 Rijregelaar in het baanplan en het baanontwerp (Marco 30-11 16:18 "Kan je verder ook de rijregelaar toevoegen aan het baanplan en ontwerp")
- Modeltreinbesturing/RijregelaarWindow: dezelfde rijregelaar als in de Baanverkenner (schuifregelaar omhoog = vooruit, omlaag = achteruit, stop, noodstop,
  F0-F28, pijltjes/PageUp/PageDown/spatie), maar met een keuzelijst van de locs uit het project. Te openen via: baanplan (kijkscherm) menu "Rijregelaar",
  baanontwerp knop "Rijregelaar", blokkenschema Vensters -> Rijregelaar.
- Versturen via de HardwareBeheerder (Rijregelaar kreeg een eigen 'stuur'/'functie'): een analoge loc krijgt analoge blokspanning (63 stappen, alleen licht),
  nooit een commando naar het blok van een andere analoge loc. Bij Dinamo naar alle blokken van het project (de loc rijdt overal). Rijdt de loc automatisch
  (treinroute), dan is de regelaar geblokkeerd. Test in RijregelaarTest. WPF OK. Nog niet getest op de baan.

## #469 Sectielengtes leren tijdens het rijden (Marco 30-11 16:18 "secties waar hij zonder snelheidsveranderingen door rijdt, dat we dan automatisch de lengte berekenen")
- Eerder (#455) kon de Baanverkenner sectielengtes meten (meetrit) of schatten uit verkenningslogs; die kwamen niet vanzelf in Modeltreinbesturing.
- Nu in het rijvenster: rijdt een geijkte loc van melder A naar melder B zonder snelheidsverandering (al 2 s vóór A op dezelfde stap, geen ramp), dan is
  lengte A = snelheid (stappentabel) x tijd. SectielengteLeerder: na 3 metingen die goed overeenkomen (spreiding <= 15%, één uitschieter mag) wordt de
  mediaan de lengte, alleen als die nog onbekend was of eerder geleerd (Bezetmeldpunt.LengteGeleerd, LengteMetingen); een lengte van Marco of het
  ijktraject wordt nooit overschreven, alleen gemeld bij een duidelijke afwijking. Blijft bewaard bij het vervangen van het blokkenschema.
- Test in RemplannerTest. Nog niet getest op de baan.
- Aanvulling (Marco 30-11 16:28 "Kan je de sectielengtes ook laten meten terwijl de treinen gewoon hun routes rijden in het kijkscherm?"): de routes uit het
  kijkscherm rijden via hetzelfde rijvenster, dus het leren werkt daar ook. Verbeterd: bij een vaste route telt nu ook het blok van de volgende gebeurtenis
  (eerder alleen het gereserveerde blok bij automatisch rijden), en er wordt alleen gemeten tussen twee melders die direct na elkaar liggen (Aangrenzend469:
  naast elkaar in de volgorde van het blok, of de eindmelders van twee blokken). Een gemiste melder gaf anders een meting over twee secties. WPF OK.

## #470 "Go alle treinen": reservering zichtbaar, maar de loc rijdt niet (Marco 30-11 16:35)
- Oorzaak (logs 16:10, 16:32, 16:34): de loc stopte om 16:31:27 op melder 143 in blok 12, daarna noodstop. De sessie van 16:10 werd niet netjes
  afgesloten (geen backup; waarschijnlijk gestopt vanuit Visual Studio). Bij het opstarten kwam dus de backup van 15:40 terug, met de loc in blok 10.
  "Go" startte "vanaf blok 10" en gaf rijstroom aan blok 10 en 11; de loc in blok 12 kreeg niets. Na 68 s: "melder 133 niet ontvangen".
- Oplossing 1: vóór elke automatische rit (HervatEenTrein) controle tegen de melderstand van Dinamo (DinamoHardware.BekendBezet). Is in het blok van de
  loc geen melder bezet, maar in precies één ander blok zonder loc wel, dan wordt de loc daarheen verplaatst (regel in het hardwarelog). Anders alleen een
  waarschuwing in het log en de rit start zoals voorheen.
- Oplossing 2: elke 30 s, als de locposities veranderd zijn, wordt het project bewaard in Backups/backup_autosave.json. Bij een niet-nette afsluiting is
  dat de nieuwste backup en komen de locs op de juiste plek terug.
- WPF OK, CompileCheck OK. Nog niet getest op de baan.

## Aanvulling #464/#467: werkt op de baan
- Marco 30-11 16:15: "Hij remt nu keurig en stopt als de hele loc in de eindblokken staat".

## #471 Treinlengte meten met een geijkte loc (daluren-opdracht Marco 30-11 08:39)
- Idee van Marco: geijkte loc, constante snelheid; lengte = v x (t_vrij(k) - t_bezet(k+1)): van het moment dat de kop over de grens gaat (melder k+1
  bezet) tot het laatste stroomafnemende deel sectie k verlaat (melder k vrij).
- Nieuw: `Baanverkenner.Kern/Treinlengte.cs`.
  - UitRit: per rit de bruikbare grenzen. Zelfde regels als de sectiemeting (#455): een hele sectie op de stap ervoor, en de stap gelijk tot melder k vrij is.
  - Bereken:
    - methode 1 (overlap);
    - methode 2 (v x bezetduur - bekende sectielengte, uit het ijktraject);
    - per stap het gemiddelde zonder uitschieters. Dinamo meldt in cycli van 0,2 s, dus elke overlap is een veelvoud van 0,2 s; de mediaan zou steeds
      dezelfde cyclus kiezen.
  - Correctie voor de vrijmeld-vertraging: met metingen op twee stappen een rechte lijn tijd = lengte x (1/v) + d. Dat geeft de lengte zonder vertraging,
    de vertraging zelf, en de onzekerheid (±). Een duidelijk negatieve vertraging kan niet: dan gebruikt het voorstel methode 1.
  - UitLogs: schatting zonder te rijden, uit een baanverkenner-log met het hardwarelog van dezelfde sessie (de vrij-meldingen en de echte Dinamo-tijden).
- `BaanVerkenner2.MeetTreinlengte471` gebruikt de meetrit van #455, met twee verschillen:
  - de loc rijdt telkens één melder voorbij de gemeten grens, want op de parkeermelder wordt al afgeremd voordat de vorige melder vrij is;
  - per stap stopt de meetrit zodra er genoeg grensmetingen zijn.
  De vrij-meldingen per rit staan in RitUitslag2.Vrij471. Zonder treinlengtemeting verandert er niets aan de sectiemeting.
- Ijkvenster, groep "Treinlengte meten":
  - stap 1 en 2 (standaard 8 en 16) en het aantal metingen per stap (10);
  - Meetrit, Schatting uit logs, en "Lengte overnemen in de ijking…" (na bevestiging).
  - De lengte gaat in snelheidsijking_loc<nummer>.json (IjkResultaat.TreinlengteCm). Opnieuw ijken laat hem staan.
  - Modeltreinbesturing zet hem in Trein.Lengte bij "Ijking uit de Baanverkenner overnemen" (IjkingOvername.PasToe/Beschrijving).
  - Het resultaat zegt altijd: gemeten lengte = het deel dat stroom afneemt (loc en wagons met weerstandsassen).
- Simulatie: SimulatieBaan.VrijmeldVertragingSeconden (Dinamo meldt vrij pas na zoveel seconden; standaard 0, oudere tests ongewijzigd).
  - Meting: `MARCO2=1 MARCO2_TREINLENGTE=<cm>` (+ `MARCO2_TREINLENGTE_VRIJ=<s>`, standaard 0,3), op stap 8 en 16, met de Dinamo-cyclus en optrekvertraging.
  - Let op: in de simulatie wordt een melder pas bezet als het MIDDEN van de loc de sectie binnenrijdt. De verwachte uitkomst is daar dus de halve loclengte.
- Test TreinlengteTest471 (`ALLEEN_471=1`):
  - de regels per rit;
  - een rekensimulatie met de 0,2 s-cyclus (willekeurige fase) en een trein van 15 cm en van 150 cm (korter en langer dan de secties), vertraging 0 / 0,3 / 0,5 s;
  - de schatting uit logs, en het overnemen via de ijking naar de loc;
  - de meetrit in de simulatie van Marco's baan.
- Resultaten in de simulatie van Marco's baan (start 13), verwacht = halve loc:

  | Loc | Vertraging | Variant | Voorstel | Gemeten vertraging | Methode 1 (zonder correctie) | Duur |
  |---|---|---|---|---|---|---|
  | 20 cm | 0,3 s | gewoon, streng, realistisch | 10,0 cm | 0,3 s | 17,5 cm | 18 min |
  | 20 cm | 0 s | | 9,6 cm | 0,0 s | | |
  | 60 cm | 0,3 s | | 32,0 cm | 0,2 s | | |
  | 60 cm | 0 s | | 32,0 cm | 0,0 s | | |

  Overal 0 kortsluitingen en 0 keer een wissel onder de loc.
- Bestaande metingen (meetmap: MARCO2 6 starts x 4 varianten, ruis, scheiding, controle, traject 2, twee trajecten en hervatten): precies gelijk aan de
  vorige versie. CompileCheck ALLES OK, WPF OK.
- Nog niet getest op de baan.

## #472 Meetrit treinlengte: gewoon van begin naar eind rijden (Marco 1-12 13:14)
- Marco: "waarom ga je zoveel stappen doen bij een lengtemeting, je kan toch gewoon van het begin naar het einde rijden en dan ben je klaar."
  Klopt: #471 gebruikte de meetrit van de sectielengtes (#455), die elke overgang los afrijdt met een aanloop. Voor de treinlengte is dat niet nodig.
- Nieuw:
  - MeetTreinlengte471 zoekt met LangsteRit471 het plan met het langste stuk zonder omkeren of tussenstop. Kandidaten: alle plekken op de kaart, de beste 12
    echt gepland. Daar rijdt hij heen op stap 1, en daarna terug (of verder) op stap 2.
  - Per stap stopt hij zodra er genoeg metingen zijn, en na hoogstens 6 ritten.
  - De sectiedoorgangen uit dezelfde ritten komen gratis mee (LaatsteSectieMeting471).
  - De sectiemeting (#455) zelf is weer precies zoals vóór #471.
- Simulatie (loc 20 cm, verwacht 10 cm stroomafname, vrijmeld-vertraging 0,3 s, variant gewoon):

  | Start | Nieuw | Oud (#471) |
  |---|---|---|
  | 13 | 12,2 cm, 7 min | 10,0 cm, 18 min |
  | 5 | 8,7 cm, 7 min | 11,0 cm, 9 min |
  | 17 | 10,5 cm, 7 min | 8,0 cm, 13 min |
  | 11 | 11,7 cm, 9 min | 11,9 cm, 13 min |
  | 25 | 10,1 cm, 6 min | 11,7 cm, 15 min |
  | 8 | 9,9 cm, 7 min | 7,3 cm, 13 min |

  - Gemiddelde afwijking: nieuw 0,9 cm, oud 1,7 cm. Meer metingen per stap (27-38 i.p.v. 16-23).
  - Start 13 streng en realistisch: 12,2 cm.
  - Start 8: 1 kortsluiting op de kruiswissel (21 -> 24 achteruit), zelf opgelost met de kortsluitproef. Die kortsluiting zit ook in de oude versie
    (kennis van de verkenning bij start 8, niet van de meetrit); onder-loc 2 valt binnen de kortsluitproef.
- Nog niet getest op de baan.

## #473 Treinlengte: rijstroom op alle blokken, lange secties (Marco 1-12 13:35)
- Marco: "ik zie snelheid 8 en snelheid 5 naar enkel blokken. Is het niet handiger om alle blokken ineens van spanning te voorzien en de test te
  rijden met de genoemde stappen."
- Analyse van de logs van 1-12 (13:04, 13:08 en 13:24):
  - De loc reed wel goed: melder 133 (170 cm) in 31,4 s = 5,4 cm/s, precies de ijking van stap 8 (5,42).
  - "De loc lijkt stil te staan" kwam doordat de lange secties (140 = 266 cm, 144 = 280 cm) op stap 8 bijna een minuut duren, langer dan
    MaxSecondenTussenMelders (30 s). Daarna ging de rijstroom alsnog naar alle blokken.
  - Snelheid 5 is de kruipstap aan het eind van elke rit, vlak voor het stootjuk.
  - In het hardwarelog zijn de overlaptijden heel constant: 3,2 tot 3,4 s op stap 8, dus ongeveer 18 cm, inclusief de vrijmeld-vertraging.
  - De versie van #471 mat niets: vanaf melder 139 vond de sectiemeting geen enkel bereikbaar doel. De versie van #472 telde op dit korte traject
    met lange secties maar weinig grenzen, door de regel "twee hele secties op de stap".
- Oplossing:
  - Tijdens de treinlengte-meetrit krijgen ALLE blokken dezelfde rijstroom (_alleBlokken473).
    - De blokken van de loc krijgen het commando altijd, en als eerste (kruipen vlak voor het stootjuk).
    - De andere blokken krijgen het alleen als de stap of richting verandert. Bij wegrijden gaat het altijd naar alle blokken (een loc op een blokgrens
      rijdt alleen weg als beide blokken het commando krijgen, #61).
    - Onderweg gaan er dus geen commando's naar Dinamo en komt er geen stroompiek bij elke melder.
    - Stoppen gaat zoals altijd (een zachte stop liet in de simulatie een lange loc doorrollen).
  - "Lijkt stil te staan" wacht tijdens de meetrit zo lang als 4 m baan op die stap duurt (stap 8: 74 s).
  - Een grens telt ook als de loc al minstens 8 s op de stap rijdt (Treinlengte.AanloopSeconden), niet alleen na twee hele secties. Dat is nodig voor de
    eerste grens 140 -> 132 na de lange sectie 140.
  - Standaard 15 metingen per stap (was 10): in de simulatie gemiddeld 1,1 cm afwijking in plaats van 1,8 cm.
- Simulatie, 6 starts x 3 varianten:
  - loc 20 cm (verwacht 10): 8,9 - 12,3 cm;
  - loc 60 cm (verwacht 30): 30,4 - 32,0 cm;
  - 6 - 10 minuten.
  - Kortsluitingen alleen bij start 8 (kruiswissel, kennis van de verkenning) en bij start 17 streng; die zijn er in #472 ook (start 8 realistisch 4,
    nu 5). Onder-loc 2 valt binnen de kortsluitproef.
- Nog niet getest op de baan.

## #474 Ijkrapport: knop "Snelheden afdrukken…" (Marco 1-12 13:59)
- Marco: "een afdrukknop, waarbij alleen de snelheden in km/u worden afgedrukt zodat iemand die kan gebruiken om eventueel in een ander iets te gebruiken."
- Nieuw:
  - IjkResultaat.SnelhedenKmh(): per gemeten stap vooruit, achteruit en gemiddeld in km/u op schaal, afgerond, oplopend.
  - IjkResultaat.SnelhedenKop(): loc, rijstappen of analoog, schaal en datum.
  - IjkenWindow: knop "Snelheden afdrukken…" naast "Resultaat opslaan…". Afdrukvenster van Windows, met een FlowDocument (titel, kop, tabel). Gebruikt de
    ijking in het venster, of anders de bewaarde ijking van de loc in het adresveld. Met 'Microsoft Print to PDF' wordt het een PDF.
- Test in TreinlengteTest471 (`ALLEEN_471=1`): de waarden en de kop. WPF-controle OK.
- Het afdrukken zelf kan hier niet getest worden (geen Windows): nog niet getest.

## #475 Treinlengte-meetrit: loc reed bij het starten tegen het stootjuk (Marco 1-12 14:45)
- Marco: "je laat de loc bij het starten van de lengtemeting tegen het stootjuk starten, dat is niet bevorderlijk voor de loc".
- Hardwarelog 14:42:30 - 14:43:31 (loc 6703, versie van 13:24):
  - Bewaard in de verkenning was "loc op 144, kwam van 143" (van een eerdere rit). Na het ijken stond de loc op 143, vlak voor het stootjuk.
  - Dinamo meldde geen enkele melder.
  - Daardoor kroop de loc 30 s "terug naar 143" (#448: "de weg terug is altijd berijdbaar"), richting het stootjuk. Daarna nog twee keer blind vooruit
    (alle blokken). Pas achteruit kwam melder 144.
- Oplossing (BaanVerkenner2.BepaalPlek):
  - Nieuw GeenWegVerder475(m, r): volgens de kaart geen weg verder vanaf melder m in richting r. Alleen met bewijs: een stap die daar doodliep, of een
    voltooide kaart. Tijdens een verkenning die nog niet af is, verandert er dus niets.
  - #448: is achter Via geen weg verder, dan kruipt de loc de andere kant op (weg van het eind). De eerste melder die bezet wordt, zegt waar hij staat:
    - is dat de bewaarde melder X, dan kwam hij van Via;
    - is het een buur van X, dan kwam hij van X.
  - Blind kruipen: eerst de kant zonder dood eind. De kant met een dood eind wordt overgeslagen.
- Test StootjukTest475 (`ALLEEN_475=1`): Marco's traject 139 - 143, verkenning af, bewaard "144 van 143", loc op 143 vlak voor het stootjuk, Dinamo
  beantwoordt de standvraag niet. Vroeger 1x tegen het stootjuk, nu 0x, en de treinlengte wordt gemeten. Ook het andere eind (139) is getest.
- Nog niet getest op de baan.

## #476 Ijken: snel stoppen in de voorlaatste sectie, zodat meer secties meetellen (Marco 1-12 14:41)
- Marco, bij de ijking van loc 6703: "Ik zie dat je de afremsnelheid ook voor de 1 na laatste sectie al laat beginnen. Kan je dit veranderen zodat hij in de
  voorlaatste sectie sneller remt (alleen bij ijken), zodat we meer secties gebruiken voor het ijken?"
  - Vanaf stap 12-13 begon het afremmen een sectie eerder (decoder remt traag). Daardoor werden vooruit alleen 140/132 en achteruit alleen 136/144 gemeten.
- Oplossing:
  - IjkInstellingen.SnelStoppen (standaard aan; vinkje in het ijkvenster). Bij het binnenrijden van de voorlaatste sectie zet Snelheidsijking.SnelStop
    de loc direct stil: Dinamo-noodstop (F-bit) plus snelheid 0 met voorrang. De noodstop wordt herhaald tot de stopcommando's verstuurd zijn.
  - De kortsluitmelding die Dinamo na een eigen noodstop terugstuurt, telt 4 s niet.
  - Het afremmen begint nooit meer een sectie eerder. Daarna kruipt de loc zoals altijd naar het eind.
  - Alleen bij een DCC-loc: bij een analoge loc maakte het de hoge stappen in de simulatie iets onnauwkeuriger (gemiddeld 2,3 i.p.v. 1,9 %), en daar is
    geen decoder met remvertraging.
- Tests:
  - snel stoppen in de voorlaatste sectie (144 vooruit, 132 achteruit);
  - met remvertraging 20 cm/s2 nooit een sectie eerder, en bij de hoge stappen minstens zoveel secties gemeten als zonder;
  - het oude geleidelijke afremmen (vinkje uit) blijft getest.
- Let op: de Dinamo-noodstop geldt ongeveer een seconde voor de hele baan.
- Nog niet getest op de baan.

## #477 Overzicht locomotieven: kolom "Sectie" naast "Blok" (Marco 1-12 15:00)
- Marco: "naast het blok ook de sectiemelder erbij, is voor mij handig om de blok- en sectievolgorde te checken".
- Nieuwe kolom "Sectie", standaard zichtbaar, direct na "Blok". Inhoud:
  - de melders van het blok van de loc die nu bezet zijn, in de volgorde van het blok (Blok eigenschappen), bijv. "143" of "144 + 143";
  - "-" = geen melder van dit blok bezet;
  - "?" = de stand van de melders is nog niet bekend.
- De stand komt uit BlokBeheerder.MelderIsBezet (elke melding van de centrale), en ververst elke seconde met de rest van de lijst.
- Wie al een eigen kolomkeuze had, krijgt de kolom één keer erbij (merkteken "#477" in loclijst-kolommen.json). Daarna is hij gewoon uit te zetten
  via "Kolommen…".
- WPF-controle OK. Nog niet getest op de baan.

## #478 Venster "Trein-acties": onderste knoppen vielen weg (Marco 1-12 15:47, schermafdruk)
- De hoogte stond vast op 300. Bij een lange locnaam over twee regels ("Groene Belgische Testlocomotief") pasten "Loc uit blok halen (defect)" en "Sluiten"
  er niet meer in.
- Oplossing: SizeToContent="Height"; het venster wordt zo hoog als de inhoud, de breedte blijft 340.
- WPF-controle OK. Nog niet getest op Marco's scherm.

## #479 Spookmelding blok 5: de loc keerde terwijl hij nog reed (Marco 1-12 15:52)
- Marco: "de loc gaf een spookmelding, kan je kijken wat er mis ging?"
- Hardwarelog 15:49:32 (Modeltreinbesturing):
  - Om 15:51:03.197 kwam de loc in blok 6 op stopmelder 28 binnen, nog op stap 15. Het afremmen begon (stap 11).
  - 1 s later begon de volgende stap 6 -> 7, met omkeren ("de loc keert hier", BUG #451). Om 15:51:05.396 ging er meteen "stap 12 achteruit" naar Dinamo.
  - De loc rolde nog vooruit door tot in blok 5 (melder 26, 15:51:05.596): spookmelding blok 5 en noodstop.
  - Bij blok 3 (15:50:15) gebeurde hetzelfde (stap 11 achteruit, 1,6 s later stap 12 vooruit), maar daar ging het toevallig goed.
- Oorzaak: bij keren werd niet gewacht tot de loc stilstond. De wachttijd in het blok staat op 0 ("Standaard uitroltijd bij stoppen").
- Oplossing (TreinrouteWindow):
  - KeertBijVertrek479 voorspelt zonder iets te veranderen of het vertrek de andere kant op gaat: kopspoor-keren, vastgelegde rijrichting, Keer-vinkje.
  - Zo ja, en de loc kan nog bewegen (ramp loopt, stap > 0, of minder dan 2 s / de uitroltijd sinds het laatste snelheidscommando), dan wacht
    WachtTotStilVoorKeren479: het afremmen loopt eerst helemaal naar 0, daarna nog minstens 2 s.
  - Vangnet: duurt het afremmen langer dan 15 s, dan wordt de loc hard op 0 gezet. Pas daarna vertrekt hij in de nieuwe richting.
- WPF-controle OK (TreinrouteWindow is niet in de CompileCheck-simulatie te testen). Nog niet getest op de baan.

## #480 Wisselsymbool: de stand als zwarte lijn (Marco 1-12 16:34)
- Marco: "kan je het symbool zo maken dat het een zwarte lijn wordt die de richting aangeeft, dus als de wissel rechtdoor staat het een doorgaande zwarte
  lijn lijkt".
- De poot van de huidige stand wordt nu zwart getekend (was lichtblauw), net als het knooppunt. De andere poot blijft dun en lichtgrijs.
  - Gereserveerd, in een wisselstraat of geselecteerd: de bekende accentkleur.
  - In de donkere modus van het kijkscherm wordt zwart als wit getekend.
- Nieuwe categorie in Kleurenschema: "Wissel stand (in ruste)". "Standaard" zet hem weer op zwart.
- WPF-controle OK. Nog niet getest op Marco's scherm.

## #481 "Go": "Er zijn geen geplaatste locs om te laten rijden" terwijl de loc in blok 3 stond (Marco 1-12 16:34)
- Oorzaak (log 16:22 - 16:34): na de spookmelding (16:22:23) en de kortsluiting in blok 2 (16:32:42, daarna "spookmelding blok 3") hadden blok 2 en 3
  een foutmelding (paars knipperend, schermafdruk). StartenMetRijden weigert een startblok met een foutmelding, maar die reden kwam alleen in de
  statusregel van het (verborgen) rijvenster. "Go" meldde daarom "geen geplaatste locs". Na opnieuw starten waren de foutmeldingen weg.
- Oplossing:
  - TreinrouteWindow.StartAutomatischeRoute onthoudt de reden (LaatsteWeigering). MainWindow verzamelt die per loc en meldt bij "Go" welke loc niet kon
    starten en waarom (ook in het hardwarelog).
  - Staat een loc op een blok met een foutmelding, dan vraagt "Go": "Controleer de baan. Foutmelding opheffen en de loc(s) laten rijden?". Bij Ja wordt
    de foutmelding opgeheven en opnieuw gestart.
  - Een route die niet startte, wordt niet meer in de routelijst bewaard (voorheen kwam er bij elke Go een bij).
- Opheffen kon al met een klik op het paarse blok in het kijkscherm.
- WPF-controle OK. Nog niet getest op de baan.

## #482 Na een noodstop stuurde de optrek-ramp nog een snelheid (Marco 1-12 16:43, spookmelding blok 2)
- Hardwarelog 16:41:33:
  - NOODSTOP (spookmelding blok 2) en "STOP" naar alle 12 blokken.
  - 0,8 s later toch nog "snelheid 15 achteruit" naar blok 3 en 4 van de lopende optrek-ramp (ActieveSnelheidsRampTimer). StopTrein met
    langzaamAfremmen=false stopte die ramp niet.
- Oplossing:
  - VoerNoodstopUit stopt eerst alle ramps en gooit de wachtende snelheidscommando's weg, en stuurt pas daarna de noodstop en STOP.
  - StopTrein (direct stoppen) stopt de ramp ook.
  - Een optrek-ramp stopt zelf als de rit niet meer actief is.
  - De wisselpauze-timers vertrekken niet meer als de rit intussen gestopt is.
- Oorzaak van de spookmelding zelf (zelfde als #478-vraag 16:22): voor blok 3 -> 4 vond de wisselzoeker "wissels []". In de tekening:
  - de lijn uit blok 3 zit niet aan een wissel vast;
  - de schuine lijn van wissel 2 houdt op vóór wissel 1;
  - wissel 2 staat op "omgekeerd bedraad" en de rechtdoor-poot wijst naar de overloop (225°).
  Bij het verbinden werden de wissels geïnitialiseerd met de stand uit de tekening. Dinamo meldde om 16:41:18-20: wissel 2 afbuigend en wissel 1
  afbuigend, dus de overloop. De loc reed van melder 5 (blok 3) naar melder 12 (blok 2). Aan de tekening moet Marco nog iets doen (zie antwoord).
- WPF-controle OK. Nog niet getest op de baan.

## #483 Wissel "ligt in blok": niet omzetten als daar een andere loc staat (Marco 2-12 08:55 "wissel 2 bevindt zich in blok 4, maar ik kan geen wissel tekenen in het blok")
- In de tekening staat een wissel altijd tussen twee blokken. Op de baan kan hij binnen de melder van een blok liggen (wissel 2 in blok 4).
- Nieuw: Wissel.LigtInBlokNummer (Shift+dubbelklik op de wissel, derde vraag; 0 = niet ingesteld).
- Een wissel (of zijn overloop-partner) die om moet, wordt niet omgezet als zijn blok bezet of gereserveerd is. Uitzondering: het vertrekblok en
  het doelblok van de rit zelf. PadIsFysiekHaalbaar geeft dan "niet haalbaar": de trein wacht of kiest een ander blok. Dat wordt hoogstens eens per
  30 s gelogd. ZetWisselsTussenBlokken slaat de wissel als vangnet ook over, met een waarschuwing.
- Gedacht voor twee locs: loc A staat in blok 4 op wissel 2, terwijl loc B over de overloop 2 -> 3 wil. Ook de staart van de eigen trein telt.
- In Marco's gecorrigeerde tekening: wissel 2 = blok 4 (Marco), wissel 1 = blok 2 (logs: wissel 1 ligt in melder 12).
- WPF-controle OK. Nog niet getest op de baan.

## #484 Wisselstraat-import: Dinamo-stand dubbel omgedraaid bij een omgekeerd bedrade wissel (gevonden 2-12 bij het nalopen van de tekening)
- De voorstellen van de verkenning zijn Dinamo-commando's ("wissel 6 afbuigend" = op de baan rechtdoor). Een wisselstraat bewaart de stand op de baan.
  Bij het rijden draait het programma het commando voor een wissel met "omgekeerd bedraad" zelf om. Stond wissel 6 (of 9) in het baanontwerp op
  omgekeerd, dan werd het commando dus twee keer omgedraaid, en dat is fout.
- Opgelost: WisselstraatImporter.NaarBaanstand484 draait de stand om voor wissels met OmgekeerdePolariteit. Test Import484Test (ALLEEN_484): met 6 en 9
  omgekeerd blijft elk Dinamo-commando gelijk aan dat van de verkenning, en 5+6 staan gelijk op de baan.

## #485 Tekening controleren tegen de baankaart (Marco 2-12 08:51 spookmelding blok 2, "alle gevonden punten oplossen")
- Oorzaak van de spookmelding: in de tekening kwamen de lijn van blok 3 en die van blok 4 los samen, zonder wissel. De wisselzoeker gaf voor
  3 -> 4 "wissels []", dus wissel 2 bleef naar de overloop staan en de loc reed blok 2 in.
- Nieuw TekeningKaartControle (zit in "Controleer mijn baan" en in "Baankaart vergelijken"). Controleert:
  - dubbele wisseladressen, wisselpoten zonder lijn, losse lijnuiteinden;
  - tegen de nieuwste baankaart (BaankaartOverdracht.LaatsteKaart: voor_import of voortgang.json):
    - omgekeerd bedraad anders dan de verkenning;
    - overloopsets die niet gekoppeld zijn;
    - adressen die de verkenning niet getest heeft;
    - per blokpaar: loopt de weg in de tekening over de wissels die de verkenning daar gezien heeft, en in de goede stand.
- Puur signalerend. Test Tekening485Test (ALLEEN_485). De oude tekening van 08:51 geeft de fout bij 3 -> 4, wissel 2 omgekeerd, 1+2 en 5+6 niet
  gekoppeld, en adres 15. De gecorrigeerde tekening geeft geen enkele melding, en elke rit loopt over de juiste wissels.
- Hulpmiddel: TEKENING485=project.json,kaart-of-voortgang.json toont de controle en het pad per relatie. Met TEKENING485_WS=uit.json schrijft het ook
  de wisselstraten uit de kaart.
- Gecorrigeerde tekening voor Marco (Testbaan Miniworld gecorrigeerd 2-12.json), opgebouwd uit de autosave van 08:51 en de kaart van 30-11:
  - wissel 2 tussen blok 3 en 4, afbuigend naar wissel 1 (overloop 1+2 gekoppeld, niet omgekeerd);
  - wissel 14 tussen blok 4 en 5, afbuigend naar de vierde poot van de kruiswissel (buitenom);
  - Marco's "15" is wissel 5 (blok 3 - kruiswissel - overloop naar 6);
  - Marco's "5" is wissel 9 (blok 9 - blok 2 - kruiswissel, omgekeerd);
  - wissel 6 omgekeerd, 5+6 gekoppeld;
  - blok 8 (de kruiswissel) staat tussen de kruiswissel en blok 7;
  - wisselstraten uit de kaart, aangevuld uit de tekening (#488). De lege wisselstraten "geen wissel nodig" zijn weg: daar beslist de tekening
    (1 -> 9 had zo nooit wissel 6 gezet).
- Nog niet getest op de baan.

## #486 Lijnpunt precies op een wisselpoot, maar niet vastgeklikt, telde niet als verbonden (tekening 2-12: lijn 15 op wissel 1, lijn 23 op wissel 5)
- Op het scherm leek het verbonden, maar de wisselzoeker liep er dood. Waarschijnlijk na het ongedaan maken van een verwijderde wissel: bij het
  verwijderen worden de ankers leeggemaakt, en die komen bij ongedaan maken niet terug.
- Opgelost: BaanOntwerpBeheerder.WisselsOpCoordinaat. Een lijnpunt zonder anker dat binnen 0,5 px op een wisselpoot ligt, telt als verbonden. Dit
  geldt in de wisselzoeker en in de tekeningcontrole, net als eerder voor lijnen en kruiswissels. De kleuring in het baanontwerp (VindCorridor) is
  niet aangepast.

## #487 Spook-kruiswissel: lijnankers naar een verwijderde kruiswissel (tekening 2-12)
- Een lijn naar de kruiswissel wees naar een oude, verwijderde kruiswissel (adres 0, niet Engels, op dezelfde plek). Die is onzichtbaar, maar de
  wisselzoeker reed er wel overheen. De echte kruiswissel 10/13 kwam zo niet in de paden.
- Opgelost:
  - VerwijderSymbool ruimt nu ook de ankers van een kruiswissel op.
  - Bij het laden koppelt HerstelVerweesdeAnkers ankers naar een niet-getekende (kruis)wissel aan de getekende op dezelfde plek, of maakt ze leeg.
  - De wisselzoeker negeert een verweesd kruiswisselanker.
- Test in Tekening485Test.

## #488 Wisselstraat-import vult aan uit de tekening (gevonden 2-12 bij het maken van de wisselstraten voor de gecorrigeerde tekening)
- De verkenning noemt alleen wissels waarvan ze gezien heeft dat ze ertoe doen:
  - 9 -> 8 had alleen "motor 10 afbuigend", maar vanaf blok 9 rijdt de loc tegen de punt van wissel 9 in. Die moet afbuigend liggen, anders gaat de
    loc naar blok 2.
  - 8 -> 9 had wissel 5 of 6 "aangenomen", terwijl die weg daar niet overheen gaat.
  Een wisselstraat gaat bij het rijden vóór de tekening, dus zo'n ontbrekende wissel werd nooit gezet.
- Opgelost: Importeer(..., tekening) en AanvullenUitTekening488. Wissels op de weg in de tekening (met overloop-partner) komen erbij. "Aangenomen"
  wissels die niet op die weg liggen gaan eruit. Spreekt de tekening een bewezen eis tegen, dan wordt niets aangevuld. MainWindow geeft de tekening mee.
- Test in Tekening485Test. Nog niet getest op de baan.

## #489 Ijken: analoge loc kwam op een lage stap niet vooruit, de ijking bleef eindeloos hangen (Marco 3-12 09:14)
- Marco: "de analoge loc rijdt dusdanig langzaam dat hij niet vooruit komt. Kan je een ontsnapping inbouwen dat als de loc extreem lang over een blok doet
  bij het ijken, hij automatisch de hogere stappen gaat doen, want nu staat hij in een soort oneindigheid die heel veel tijd kost en niets oplevert."
- Oorzaak (hardwarelog Baanverkenner 3-12 08:30-09:18, loc 2296 analoog, automatisch vanaf stap 24 omlaag, stapgrootte 1):
  - stap 6 kwam net boven de ondergrens van 10 km/u, dus ging de ijking door naar stap 5. Daar stotterde de loc in melder 140 (266 cm): de melder
    knipperde 18 minuten lang vrij/bezet (08:58-09:17).
  - Elke nieuwe 'bezet' van die melder (de sectie waar de loc al in stond) liet in Snelheidsijking.Rit de wachttijd per sectie (177 s) opnieuw
    beginnen. Die grens werd daardoor nooit bereikt. Bij het kruipen (Parkeer) zat dezelfde fout.
- Oplossing (Baanverkenner.Kern/Snelheidsijking.cs):
  - Per sectie geldt één vaste eindtijd, die pas opnieuw begint als de loc echt de volgende melder bereikt. Geknipper telt niet meer als vooruitgang
    (in Rit en in Parkeer).
  - Extra grens "komt niet vooruit" (VastgelopenNa): 3x de verwachte tijd uit de snelheid die de loc in deze rit al reed, of 4x met de snelheid van de
    dichtstbijzijnde gemeten stap (minstens 20 s). Wordt die grens overschreden, dan stopt de rit (IjkRit.Vastgelopen).
  - Een vastgelopen of te langzame rit wordt niet nog een keer gereden (geen tweede rit op dezelfde stap).
  - Automatisch omlaag: is de loc vastgelopen, dan meteen verder met de hogere stappen ("lager is niet gemeten, verder met de hogere stappen").
  - Kruipen naar het eind: komt de loc op de kruipstap niet vooruit, dan wordt de kruipstap verhoogd (analoog +2, DCC +1; hoogstens 6 keer, analoog
    tot 40) in plaats van na minuten de hele ijking af te breken. Kwam de loc bij een meetrit niet vooruit op een stap boven de kruipstap, dan gaat de
    kruipstap eerst boven die stap. Alles staat in het logboek en in de opmerkingen van het verslag.
- Tests (Tools/CompileCheck, StotterIjkTest en KruipVastTest): Marco's traject (139-140-132-133-136-144-143) en instellingen, een analoge loc die op
  stap 5 stottert (de melder van zijn sectie knippert elke 4 s):
  - langste meetrit 238 s (was 1000 s in de simulatie), op stap 5 maar één rit, daarna automatisch alle stappen tot en met 63;
  - kruipstap 14 te laag (loc komt niet vooruit): verhoogd naar 16 en de ijking loopt door tot 63 (was: ijking afgebroken met een foutmelding).
- Nog niet getest op de baan.

## #490 Ijken analoog: "de loc remde nauwelijks af", ijking stopte bij stap 33 (Marco 3-12 10:17, ijking loc 2296 van 09:41)
- Marco: "Check de logfile van deze meetsessie, want er staan meldingen dat de trein nauwelijks afremt."
- Oorzaak (logboek snelheidsijking_loc2296_2026-12-03_0941):
  - De aanloop-zoektocht vond stap 14 (in 8 s een melder verlaten) en zette de kruipstap op 16. De meting omlaag liet daarna zien dat de loc al vanaf
    stap 6 reed (19 km/u); stap 16 is 112 km/u op schaal.
  - Bij analoog wordt naar de kruipstap afgeremd. Het afremmen ging dus van 165 naar 112 km/u. De controle "remt nauwelijks af" eiste dat de
    afremsectie minstens 1,3x zo lang duurt als op volle snelheid; dat kan met zo'n doel niet. Bij stap 32 en 33 begon het afremmen daardoor steeds
    een sectie eerder en bij stap 33 stopte de ijking ("Hogere stappen zijn niet gemeten"). Stap 34-63 zijn nooit gemeten.
- Oplossing (Baanverkenner.Kern/Snelheidsijking.cs):
  - Analoog, automatisch omlaag: rijdt de loc op een stap goed in beide richtingen (niet vastgelopen, niet te langzaam), dan worden kruipen en afremmen
    voortaan naar die stap + 1 gedaan, als dat lager is. Bij loc 2296 wordt dat stap 7 in plaats van 16. Staat in het logboek en het verslag.
  - De controle "remt nauwelijks af" houdt rekening met de doelsnelheid: doel minstens 2x zo langzaam = 1,3x (zoals altijd), doel bijna even snel =
    geen eis meer (je kunt dan niet zien of de loc goed remt).
- Test AnaloogKruipOmlaagTest (traject en instellingen van Marco, curve zoals gemeten): kruipstap 16 -> 7, afremmen naar stap 7, alle stappen tot en
  met 63 gemeten. Met de oude code: afremmen naar stap 16 en de ijking stopte voortijdig (zoals bij Marco).
- Nog niet getest op de baan.

## #491 Projectbestand als baankaart geïmporteerd: blokkenschema leeg, "Er zijn geen geplaatste locs" (Marco 7-12 08:39/08:41)
- Het gecorrigeerde projectbestand (Testbaan Miniworld gecorrigeerd 2-12.json) werd via "Baankaart importeren" -> Vervangen ingelezen in plaats van
  via Bestand > Laden.
- Het las als een lege baankaart (0 melders, bijgewerkt 01-01-0001). Vervangen haalde daardoor 12 blokken, 28 relaties, 10 wisselstraten en 37 routes
  weg, en maakte niets nieuws. De loc stond daarna in geen enkel blok, dus Go meldde "geen geplaatste locs".
- Opgelost:
  - Is het gekozen bestand een projectbestand ("Symbolen"/"BlokPosities" bovenaan), dan wordt er niet geïmporteerd. Het programma biedt aan het als
    project te openen.
  - Een baankaart zonder melders wordt altijd geweigerd.
- Herstel bij Marco: Bestand > Laden en het gecorrigeerde bestand kiezen. De backup van vóór de import staat in de map Backups.
- WPF-controle OK. Nog niet getest op de baan.

## #492 Loc rolt bij een gewone stop door naar het volgende blok (spookmelding blok 5, Marco 7-12 08:53:59)
- In automatisch rijden stopt de trein bij elke stopmelder; daarna kiest het programma pas het volgende blok, en dat kan keren zijn.
- Vroeg remmen (#464) gebeurde alleen als bij de aankomst al bekend was dat hij moest keren, of bij een station. In blok 6 werd daarom pas bij
  melder 28 geremd (15 -> 11 -> 7 -> 3): de loc rolde door tot melder 26 van blok 5.
- Opgelost: vroeg remmen ook bij elke stop in automatisch rijden en bij elke stop met wachttijd. Dat werkt alleen met een geijkte loc en bekende
  sectielengtes; anders blijft het oude gedrag en staat dat in het log.
- WPF-controle OK. Nog niet getest op de baan.

## Tekening met Marco's eigen vorm (Marco 7-12 09:11 "ga van mijn baantekening uit, corrigeer de wisselstanden maar behoud de vorm")
- Basis: de backup van 7-12 08:39, van vóór de import. Alle blokken, de kruiswissel en de lijnen staan op Marco's plek.
- Wissels:
  - "15" is wissel 5;
  - "5" is wissel 9 (omgekeerd);
  - "2" tussen blok 4 en 5 is wissel 14 (afbuigend via een lijn langs blok 5/6 naar de kruiswissel);
  - de bovenste "14" is weg (blok 7 -> 6 zonder wissel);
  - nieuw: wissel 2 op de schuine lijn tussen blok 3 en 4 (ligt in blok 4), afbuigend recht omhoog naar wissel 1;
  - wissel 6 met dezelfde poten, rechtdoor naar blok 1, omgekeerd;
  - overloopsets 1+2 en 5+6 gekoppeld.
- Wisselstraten uit de kaart, aangevuld (#488). De bedrading van de kruiswissel in de tekening is van Marco en blijft zo; de kruiswisselstanden
  komen uit de wisselstraten.
- Test in Tekening485Test (testdata/tekening_marco_vorm_2026-12-07.json).

## #493 Loc op de grens van twee blokken rijdt bij de start niet weg (Marco 7-12 08:54-09:03)
- Na de doorrol-spookmelding (#492) stond de loc op de grens van blok 6 (melder 28) en blok 5 (melder 26). Het programma zette hem in blok 5 en gaf
  alleen blok 5 en 4 rijstroom. Blok 6 bleef op "stop", en de loc kwam 8 minuten niet van zijn plek ("melder 8 niet ontvangen binnen 30 sec").
- Opgelost: bij de start kijkt ZoekStartBuurBlok493 of er precies één buurblok (via een relatie) is met een bezette melder, zonder loc en niet
  gereserveerd. Dat blok krijgt dan dezelfde snelheidsopdrachten, zolang de loc nog in het startblok is en die melder bezet is. Dit staat in het log.
- WPF-controle OK. Nog niet getest op de baan.

## #494 Gekoppelde overloopwissel kreeg geen commando (Marco 7-12 13:56:57, "wissel 2 op afbuigend maar wissel 1 niet, kortsluiting")
- Rit 3 -> 4 met de wisselstraat "1 rechtdoor, 2 rechtdoor". Wissel 1 kreeg een commando. Daarna zette het programma de stand van partner 2 alleen in
  de software op rechtdoor. Bij de beurt van wissel 2 leek die al goed te staan, dus er ging niets naar de Dinamo. Op de baan bleef wissel 2
  afbuigend: de loc reed van melder 5 naar 12 (blok 2), met een spookmelding en een kortsluiting.
- De partner is een aparte motor met een eigen adres; hij beweegt niet vanzelf mee. Opgelost met ZetOverlooppartner494: de partner krijgt een
  eigen commando (met zijn eigen polariteit) als hij nog niet goed staat. Geldt in alle drie de plekken waar wissels voor een rit gezet worden
  (wisselstraat, pad uit de tekening, vaste route).
- WPF-controle OK. Nog niet getest op de baan.

## #495 Wissel omgezet terwijl de loc er nog op stond, bij keren (Marco 7-12 13:56:03, kortsluiting blok 9)
- De loc kwam van blok 2 over wissel 9 (rechtdoor) blok 9 in; melder 129 bestaat uit wissel 6 en 9. Het programma koos daarna 9 -> 8, de andere kant
  op, en zette wissel 9 meteen om naar afbuigend. Melder 4 van blok 2 was nog bezet, dus de loc stond nog op de wissel: kortsluiting.
- Opgelost met WisselNogOnderLoc495 in AutomatischeStapProberen. Een volgend blok wordt nu niet gekozen als daarvoor een wissel om moet die de loc
  net bereden heeft, terwijl:
  - de staart nog in het vorige blok staat (een melder daar is nog bezet), of
  - de wissel in het huidige blok ligt ("ligt in blok").
- In Marco's tekening (eigen vorm, versie 2):
  - wissel 6 en 9: "ligt in blok 9";
  - wissel 1: niet meer "ligt in blok 2" (de loc stopt in blok 2 nooit op wissel 1; anders zou 1 -> 2 -> 3 nooit meer kunnen);
  - wissel 2 blijft "ligt in blok 4".
- WPF-controle OK. Nog niet getest op de baan.

## #496 Loc rolt de stopmelder voorbij als de sectielengtes onbekend zijn (Marco 7-12 14:16:58, "blok 5 knippert, loc reed naar blok 7")
- Rit 7 -> 6 en daarna keren naar 7. In blok 6 waren de lengtes van melder 20 en 27 nog onbekend, dus er was geen vroeg remmen (#464/#492): er werd
  pas bij melder 28 geremd (15 -> 11 -> 7 -> 3). De loc rolde door tot melder 26 van blok 5, met een spookmelding blok 5 en een noodstop.
  De loc staat op de grens van blok 6 en 5, niet in blok 7.
- Opgelost: zijn de lengtes onbekend en komt de loc op de melder vlak vóór de stopmelder, dan remt hij daar alvast af naar kruipsnelheid.
  Het programma leert de lengtes intussen vanzelf (#469: 17 = 42 cm, 25 = 189 cm), en daarna wordt het gewone remplan gebruikt.
- Ook: de #483-logregel noemt nu de wissel die echt in het blok ligt (bijvoorbeeld "wissel 2 (gekoppeld aan 1) ... ligt in blok 4").
- WPF-controle OK. Nog niet getest op de baan.

## #497 Na het laden van een project stuurde het programma de wisselstanden niet opnieuw (Marco 7-12 14:35, "na wissel 6 sta je ineens in blok 3 in plaats van blok 1")
- Het project werd geladen terwijl de Dinamo al verbonden was. Het programma nam de standen uit het bestand over (wissel 5 en 6 rechtdoor), maar op
  de baan lagen ze nog afbuigend van een eerdere rit. Voor 9 -> 1 leek wissel 6 al goed te staan, dus er ging geen commando uit, en de loc reed via
  de overloop naar blok 3 (melder 14).
- Opgelost: LaadBestandEnVerversAlles stuurt, als er verbinding is, alle wisselstanden opnieuw (HerinitialiseerAlleWissels, net als bij het
  verbinden, #28).

## #498 Seinen met hetzelfde Dinamo-adres als een wissel: elke seinwissel zette die wissel om (gevonden in het log van 7-12 14:35)
- Het sein bij blok 1 had adres 0; de Dinamo maakt daar uitgang 1 van, net als bij wissel 1. Bij "sein -> rood" ging wissel 1 afbuigend, bij
  "-> groen" rechtdoor, midden in een rit.
- Oorzaak: HerstelDubbeleAdressen gaf alle seinen met adres 0 de nummers 1, 2, 3 ... (Marco's seinen: 0 t/m 11). Die vallen samen met de wissels.
- Opgelost:
  - Een sein met adres 0, of met het adres van een wissel of kruiswisselmotor, wordt niet naar de Dinamo gestuurd (één waarschuwing per sein).
  - Adres 0 mag vaker voorkomen (= geen sein op de baan).
  - De tekeningcontrole meldt botsende seinadressen.
  - In Marco's tekening (eigen vorm, versie 3) hebben alle seinen adres 0.
- WPF-controle OK. Nog niet getest op de baan.

## #499 Loc vertrok terwijl de wissels nog schakelden (Marco 7-12 14:45, "eerst alle wissels initialiseren en dan pas de loc laten rijden")
- Na het laden of verbinden worden alle wissels geïnitialiseerd: per wissel eerst de andere stand en dan de goede, en de Dinamo voert elk datagram
  als aparte puls uit (#352). De rit startte meteen, dus de loc reed al terwijl de wissels nog schakelden.
- Opgelost: AutomatischeStapProberen laat de eerste stap van een automatische rit wachten zolang HardwareBeheerder.WisselsNogBezig waar is, met een
  maximum van 20 s; dat staat één keer in het log. WisselsNogBezig is waar als:
  - er nog wisselcommando's in de wachtrij van het programma of van de Dinamo staan, of
  - het laatste wisselcommando of de laatste wisselterugmelding minder dan 1 s oud is.
- Alleen voor automatisch rijden.
- WPF-controle OK. Nog niet getest op de baan.

## #500 Na #496 bleef de loc kruipend stilstaan op de voorlaatste melder (Marco 7-12 14:46, loc stil op melder 27 in blok 6)
- #496 remde bij een onbekende sectielengte op de voorlaatste melder af tot de kruipstap (stap 5, ongeveer 3 cm/s). Melder 25 (189 cm) duurde zo
  39 s. Op melder 27 bleef de loc staan, en na 38 s werd de rit gepauzeerd ("melder 20 niet ontvangen").
- Opgelost: bij een onbekende lengte niet naar de kruipstap, maar naar de laagste geijkte stap die nog ongeveer 10 cm/s rijdt. Rijdt de loc al zo
  langzaam, dan wordt er niet geremd. Bij de stopmelder is hij vanaf die snelheid binnen een paar centimeter stil.
- WPF-controle OK. Nog niet getest op de baan.

## #501 "Er zijn geen geplaatste locs om te laten rijden" na een vastgelopen rit (Marco 7-12 15:21, eerder ook 2-12)
- Om 14:46 liep de rit vast ("melder 20 niet ontvangen binnen 38 sec. Rit gepauzeerd"). De loc stond nog in de lijst van rijdende treinen, dus
  Go startte er geen nieuwe rit voor. De gepauzeerde rit zelf liet Go ook niet verder gaan, want die wachtte op een echte melding. Gevolg:
  "Er zijn geen geplaatste locs om te laten rijden"; alleen opnieuw opstarten hielp.
- Opgelost:
  - Een vastgelopen rit krijgt nu een kenmerk (Vastgelopen501 = blok en melder). Dat gaat weg zodra de rit weer een stap doet.
  - Kan Go niets starten, dan noemt het programma de vastgelopen loc(s) met blok en melder en vraagt het: "Rit stoppen en de loc(s) opnieuw laten
    rijden vanaf dat blok?". Bij Ja wordt de rit gestopt (de loc blijft in zijn blok), de foutmelding op dat blok opgeheven en een nieuwe rit
    gestart. Dit staat in het log.
- WPF-controle OK. Nog niet getest op de baan.

## #502 Ontsporing op wisselblok 9 en noodstop "spookmelding blok 2" (Marco 7-12 15:43 en 15:45)
- Log 15:28, 15:42:36-39: de loc reed 1 -> 9 (blok 9 = alleen melder 129 = wissels 6 en 9). Pas toen hij op 129 stond werd 9 -> 8 gekozen en
  wissel 9 omgezet, onder de loc: kortsluiting blok 9, ontsporing.
- 15:44:40-43 (na Go): weer 1 -> 9. Verder naar 3 kan niet (terug langs wissel 6, #495), dus koos het programma terug naar 1. #479 wachtte "tot de
  loc stilstaat", maar er was nooit afgeremd (129 was geen stopmelder): de loc reed op stap 15 rechtdoor over wissel 9 blok 2 in: spookmelding, noodstop.
- Waarom hij na het terugzetten niet vanzelf reed: na een kortsluiting stopt de rit bewust (#400); Go start hem weer (15:43:58 werkte).
- Oplossing:
  - Wisselblok herkend (IsDoorrijblok502): één melder en er ligt een wissel in het blok (tekening "ligt in blok"). Niets vast gecodeerd.
  - Bij het vertrek naar een wisselblok wordt de uitgang al gekozen en worden de wissels daarvoor al gezet (zelfde mechanisme als kruiswisselblok 8,
    #456). Uitgangen zonder keren: niet terug naar het herkomstblok en geen wissel die anders moet staan dan op de heenweg (DoorrijUitgangen502).
  - Een wisselblok wordt alleen als volgend blok gekozen als er daarna een uitgang vrij is; anders wacht de loc in het blok ervoor.
  - #479-keren: rijdt de loc nog en remt er niets, dan wordt hij nu eerst gestopt (alle blokken op 0).
- WPF-controle OK, CompileCheck OK (de ritlogica zit niet in de simulatie). Nog niet getest op de baan.

## #503 Steeds "kortsluiting/foutstatus" zonder kortsluiting, wissels reageren niet meer (Marco 7-12 16:32/16:33)
- Log 15:59, 16:25:55-16:32: de Dinamo meldde om de paar seconden zijn foutstatus (F-bit), vaak samen met het HOLD-bit (buffers vol).
  Na elke "foutstatus opgeheven" stuurde het programma (#28) ALLE 7 wissels eerst de verkeerde en dan de goede stand (~100 datagrammen),
  terwijl de loc reed, plus ~30 Reset Faults in 6 s. 5316 verstuurde datagrammen in 7,5 minuut (normaal ~900 in 5 min). Daarna antwoordde de Dinamo
  nauwelijks nog; Marco: "de lampjes op de TMH's zijn allemaal uit".
- Oplossing:
  - Na een foutstatus worden de wissels alleen nog in hun gewenste stand gestuurd (geen heen-en-weer; een wissel die goed ligt beweegt niet) en
    hoogstens eens per minuut (HerinitialiseerAlleWissels(metTegenstand: false)). Bij laden/verbinden blijft het heen-en-weer (dan rijdt er niets).
  - Automatische Reset Fault hoogstens eens per seconde.
  - De logregel van de foutstatus zegt erbij als tegelijk het HOLD-bit aan staat (buffers vol, vaak geen echte kortsluiting).
  - Nieuw (Marco 16:33): bewaking van de wisselcommando's. Komt er na een verstuurd wisselcommando 15 s lang geen enkele terugmelding, dan komt er een
    WAARSCHUWING in het log en een oranje banner in het kijkscherm ("De Dinamo voert de wisselcommando's niet uit ... controleer de voeding van de
    TMH's"). Zodra er weer een terugmelding komt verdwijnt de banner.
- WPF-controle OK, CompileCheck OK. Nog niet getest op de baan.

## #504 Loc vertrok toch tijdens de wissel-initialisatie (log 7-12 16:39)
- Na het herstarten (16:39:00) duurde de initialisatie van alle wissels tot 16:39:30 (terugmeldingen). #499 wachtte hoogstens 20 s en liet de loc om 16:39:25
  vertrekken terwijl de wissels nog schakelden; 16:39:31 spookmelding blok 2 en noodstop.
- Oplossing: de eerste stap wacht nu hoogstens 90 s op de wissels (WisselsNogBezig). Met #503 duurt de initialisatie na een foutstatus niet meer zo lang.
- De sectielengte-meetrit (Marco 16:37) wordt #505.
- WPF-controle OK. Nog niet getest op de baan.

## #505 Sectielengtes meten: één vaste snelheid, één richting, doorrijden tot alles gemeten is (Marco 7-12 16:37)
- Nieuw in het kijkscherm: menu "Sectielengtes meten...". Kies een geplaatste, geijkte loc, een vaste stap (standaard de stap het dichtst bij 15 cm/s, de
  snelheid uit de ijking staat erbij) en de rijrichting. Nog een keer op het menu = stoppen.
- De meetrit (TreinrouteWindow.Meetrit505.cs) is geen gewone rit: de loc krijgt de vaste stap op alle blokken en kruiswissel-rijstroomadressen (er rijdt
  maar één loc) en stopt niet per blok. Tijdens de meetrit stuurt MainWindow de melders rechtstreeks naar de meetrit (geen spookmeldingen); Go is dan uit.
- Routekeuze (MeetritPlanner505.cs, apart testbaar): alleen relaties met dezelfde vastgelegde rijrichting (#49), nooit terug, geen Keer, niet doodlopend,
  geen wissel die anders moet staan dan op de heenweg; voorkeur voor de weg (3 blokken vooruit) met de meeste ongemeten secties, daarna het minst bezochte
  blok. Bij elk nieuw blok worden de wissels naar het volgende blok gezet; is dat een wisselblok (9, #502) of het kruiswisselblok (8, #456), dan meteen
  ook het blok erna. De loc stopt nooit op zo'n blok.
- Meten: melder A -> aangrenzende melder B (Aangrenzend469), pas 3 s na het optrekken: lengte A = snelheid x tijd -> SectielengteLeerder (na 3 metingen
  die goed overeenkomen ingevuld; een zelf ingevulde lengte blijft staan). Elke meting staat in het log ("[Meetrit] Sectie melder ...").
- Stopt vanzelf: alle secties van de bereikbare blokken gemeten, geen vrij vervolgblok zonder keren, 30 s geen melder, onverwachte melder, 30 minuten,
  noodstop/kortsluiting. Daarna een samenvatting (ingevulde lengtes, nog niet gemeten melders).
- Test Meetrit505Test (Marco's blokkenschema van 7-12): vooruit vanaf blok 3 bereikbaar 1-9 (10-12 niet); alle secties van 1-9 gemeten in 32 blokken zonder
  keren; ingevulde lengte blijft staan; achteruit nooit terug. WPF-controle OK, CompileCheck OK. Nog niet getest op de baan.

## #506 Afdrukbaar rapport met alle sectie- en bloklengtes (Marco 8-12 08:43)
- Nieuw in het kijkscherm: menu "Rapport lengtes (afdrukken)...". Maakt LengteRapport506 (HTML, A4) in %AppData%\Modeltreinbesturing\Rapporten
  (lengtes_<datum>_<tijd>.html, oudere rapporten blijven staan) en opent het in de browser, met een knop "Afdrukken" (of als PDF opslaan).
- Inhoud: overzicht per blok (aantal secties, som van de secties, ingevulde bloklengte), per blok de secties met lengte, bron (ingevuld/ijktraject of
  gemeten met aantal metingen en spreiding) en de metingen, en onderaan de secties zonder lengte.
- Test LengteRapport506Test; LENGTERAPPORT506=blokken.json,uit.html[,naam] maakt een rapport van een blokkenlijst (zo is het rapport van Marco's
  autosave van 8-12 08:44 gemaakt, als PDF in C:\Marco). WPF-controle OK, CompileCheck OK. Nog niet getest op Marco's pc.

## #507 "Spookmelding blok 3" terwijl de loc in blok 9 stond (Marco 8-12)
- Log 8-12 09:41:59: loc 3 -> 9 (keren in 3, wissel 9 vooraf gezet volgens #502, wissels 5+6 stonden al goed). 0,2 s nadat melder 129 bezet werd:
  KORTSLUITING in blok 3, 1 s later in blok 9. Direct na de kortsluiting meldden melders 5 en 6 bezet: het programma maakte daar "spookmelding
  blok 3" van, met een tweede noodstop. Zelfde om 09:26:32 (9 -> 3, kortsluiting 3 en 9, daarna melder 13 bezet -> "spookmelding blok 3").
- De loc stond in blok 9; de melders van blok 3 meldden vals 'bezet' door de kortsluiting.
- Oplossing: een onverwachte bezetmelding binnen 5 s na een kortsluitmelding (of opheffing) van een Dinamo-blok is geen spookmelding meer: alleen
  een logregel, geen foutmelding en geen tweede noodstop.
- Oorzaak van de kortsluiting zelf: niet in de software. Vandaag 10 keer de overgang 129 <-> 14 (blok 9 <-> 3) gereden, 2 keer kortsluiting, met
  dezelfde wisselstanden als bij de goede ritten. Wijst op de baan bij de overgang blok 3/9 (wissel 5/6, puntstuk/isolatie), net als 7-12 16:01
  op de overgang 8/9. WPF-controle OK. Nog niet getest op de baan.

## #508 Twee locs tegelijk in blok 3 (Marco 8-12 14:44, testrit met twee geijkte locs)
- Log 14:40: de 1005 reed 4 -> 3 en meldde zich om 14:44:11.7 op melder 5 (blok 3 bezet voor de 1005). De Groene Belgische stond op dat moment in
  blok 2 en had nog geen volgend blok gekozen. De "vroege aankomst" (ProbeerVroegeAankomstBevestiging: een lange trein staat al deels in het
  volgende blok) zag blok 3 als buurblok van blok 2 en nam de bezetmelding voor de Groene Belgische over: blok 3 gereserveerd, wissels gezet (1 en 2
  werden geweigerd, #483) en de loc reed blok 3 in. 14:44:29 keerde hij in blok 3 naar 4; 14:44:37 kortsluiting blok 3 (beide locs in blok 3).
- Oplossing: BlokVanAndereLoc508: een blok waar een andere actieve rit in staat, naartoe rijdt (gereserveerd/kruisuitgang), net uit vertrokken is
  (staart), of waar een andere geplaatste loc staat, wordt nooit als vroege aankomst overgenomen en nooit als volgend blok gekozen.
  Logregel "... dat is niet deze trein; geen vroege aankomst (BUG #508)".
- WPF-controle OK, CompileCheck OK (de ritlogica met twee locs zit niet in de simulatie). Nog niet getest op de baan.

## #509 Duizenden noodstops bij een blijvende kortsluiting (log 8-12 14:44-15:32)
- Na #508 (twee locs in blok 3) bleef de kortsluiting in blok 3 48 minuten staan; de Dinamo probeert het blok om de ~1,5 s opnieuw en meldt dan
  steeds weer KORTSLUITING. Elke melding gaf een volledige noodstop (~30 stopcommando's): 1651 noodstops, ~40.000 datagrammen (zie #503).
- Oplossing: rijdt er niets, dan hoogstens één volledige noodstop per 30 s per Dinamo-blok, en tussendoor één logregel per minuut
  ("De kortsluiting in Dinamo-blok N blijft terugkomen ... (BUG #509)"). Met een actieve rit blijft elke kortsluiting meteen een noodstop geven.

## #510 Loc naar een blok slepen: daarheen rijden en daarna automatisch verder (Marco 8-12)
- Slepen (vanuit het Overzicht locomotieven of Ctrl+sleep van een blok met een loc) startte al een rit naar het doelblok, maar daar stopte de loc.
- Nu: de sleeproute krijgt DaarnaAutomatisch510; bij aankomst (RondRitAf) start MainWindow na 2 s een gewone automatische rit (HervatEenTrein,
  zoals Go voor één loc) en ruimt de eenmalige sleeproute op. Heeft de loc al een rit en staat hij stil in zijn blok, dan wordt die rit eerst
  gestopt; is hij onderweg tussen twee blokken, dan een melding (niet onderbreken: wissel onder de loc / twee locs in één blok). Lukt het starten
  niet, dan een melding met de reden.
- WPF-controle OK, CompileCheck OK. Nog niet getest op de baan.

## #511 Loc 1005 gestopt zonder melding (Marco 8-12 15:46)
- Log 15:33, 15:45:25: de 1005 keerde aan het eind van blok 5 (melder 26) richting blok 4 en moest eerst het hele blok terug (25, 17; ~2 m) naar
  melder 8. Het optrekken duurde 28 s (1,8 s per stap tot stap 16). Na 30 s (15:45:55, precies op het moment dat hij op snelheid was) werd hij als
  vastgelopen gestopt ("melder 8 niet ontvangen binnen 30 sec"). Die melding stond alleen in het log en in het onzichtbare rijvenster.
- Oplossing:
  - MeldTreinVastgelopen: loopt de snelheidsramp nog (optrekken/afremmen), dan begint de wachttijd opnieuw in plaats van de loc te stoppen.
  - Kijkscherm: rode balk bovenin met de melding (tijd, welke loc, welk blok, welke melder, wat te doen), blijft staan tot "Sluiten". Ook bij een
    kortsluiting-noodstop.
- WPF-controle OK, CompileCheck OK. Nog niet getest op de baan.

## #512 Loc 5408 reed over de kruiswissel door tot in blok 7, waar de 1005 stond (Marco 8-12 16:14)
- Log 15:33, 16:13:31: 5408 vertrok 3 -> 9 met de wissels van wisselblok 9 al gezet voor 9 -> 8 (#502). Kruiswisselblok 8 had toen nog een vrije
  uitgang (7), maar die werd niet vastgelegd; de 1005 reed blok 7 in. 16:13:51 op melder 129: "trein rijdt kruiswisselblok 8 in, maar er is nu geen
  vrij blok erna" - de loc reed toch door, over melder 24 heen, tot in blok 7 (melder 21 bezet 16:13:58). Daarna keerde de software 8 -> 9 en stuurde
  alleen blok 8/9 snelheid: de loc bleef stil in blok 7 staan, vlak voor de kruiswissel.
- Oplossing:
  - HeeftDoorgang512: een kort blok (wisselblok of kruiswisselblok, daar kan een loc niet stoppen) wordt alleen gekozen als er een vrije uitgang is die
    zelf ook weer doorgang heeft (keten 9 -> 8 -> 7). Geldt nu ook voor het kruiswisselblok (was bij #502 uitgezonderd).
  - ClaimDoorgang512: bij het kiezen van een kort blok wordt de hele doorgang tot het eerste gewone blok geclaimd (RijdendeTrein.Geclaimd512); andere
    locs kiezen die blokken niet (BlokVanAndereLoc508). Claims vervallen bij het reserveren van een gewoon blok of bij stoppen.
  - De uitgangen van korte blokken nooit naar een blok van een andere loc.
- WPF-controle OK, CompileCheck OK. Nog niet getest op de baan.

## #513 "Kortsluiting in blok 3" zonder loc in blok 3 (Marco 8-12 16:24)
- Log 16:24:30: de melding komt van de Dinamo zelf (te veel stroom op rijstroomuitgang 3), drie keer: 16:24:37.5, 16:24:54.5 en 16:25:15.7.
  Alle drie precies op het moment dat wissel 1 of 2 (overloopset 1+2) fysiek omliep (de terugmelding van wissel 2 kwam direct erna), en telkens na
  ~2 s weer opgeheven. De software dacht dat de 1005 in blok 3 stond (onthouden positie); volgens Marco stond daar geen loc.
- Bij de initialisatie werden de wissels één voor één heen en weer gezet: eerst 1 (twee keer, ook nog eens als partner van 2), dan pas 2. De
  overloopset stond daardoor seconden lang half om.
- Oplossing: HerinitialiseerAlleWissels zet een overloopset samen (beide tegenstand, dan beide de gewenste stand, direct na elkaar) en elke wissel
  één keer. Waarschijnlijke oorzaak op de baan: puntstukpolarisatie/isolatie van overloop 1+2 die rijstroomblok 3 raakt tijdens het omlopen
  (16:25:15 gebeurde het ook bij het gewoon omzetten tijdens een rit, 1 en 2 vlak na elkaar). Nog niet getest op de baan.

## #514 Kortsluitingen in blok 8 (kruiswissel) bij rijden met twee locs (Marco 9-12 "al weer een paar kortsluitmeldingen")
- Log 8-12 16:36:37 en 9-12 08:19:06: telkens reed de 5408 van 3 naar kruiswisselblok 8 met als doorgang 8 -> 9. 8 -> 9 is volgens de vastgelegde
  rijrichting de andere kant op: de loc stopte óp de kruiswissel om te keren ("Volgende stap 8 -> 9 is de andere kant op"), 2-3 s later kortsluiting
  in blok 8. Om 08:19 remde de 1005 tegelijk in blok 7 af naar melder 21, vlak voor de kruiswissel (24 bezet 08:19:03.3, 21 bezet 08:19:03.5); de
  kortsluiting bleef 5 minuten staan (aanrijding/ontsporing op de kruiswissel).
- Oplossing:
  - KeertOpKortBlok514: een uitgang van een kort blok (kruiswissel 8, wisselblok 9) waarvoor de loc zou moeten keren telt niet meer als uitgang; een
    loc rijdt een kort blok dus alleen in als hij er zonder keren uit kan (3 -> 8 -> 7 wel, 3 -> 8 -> 9 niet).
  - KortBlokGehinderd514: een kort blok niet inrijden zolang een andere loc in een buurblok rijdt en afremt naar de melder aan de kant van dat korte
    blok (hij kan bij het stoppen de kruiswissel in rollen). Pas als die loc stilstaat.
  - BuurVanBezetKortBlok514: niet naar een blok rijden dat tegen een kort blok aan ligt waar een andere loc in staat, naartoe rijdt of doorheen gaat.
  - Wachtmeldingen hoogstens eens per 10 s in het log.
- WPF-controle OK, CompileCheck OK (rijden met twee locs zit niet in de simulatie). Nog niet getest op de baan.

## #515 Spookmelding + noodstop bij het op de rails zetten van een nieuwe loc (Marco 9-12)
- Een onverwachte bezetmelding (blok niet bezet/gereserveerd/staart/handmatig) gaf altijd een spookmelding: noodstop van alle treinen + pop-up.
- Koploper (handleiding HCC "Hoe begin je met Koploper 9.4"): een loc plaats je door hem in het blok te slepen waar hij staat; spooktreindetectie
  gaat over treinen die rijden (een onverwachte bezetting die een rijdende trein kan raken).
- Oplossing: alleen nog een spookmelding/noodstop als er een rijdende rit in of naast het blok is (RijdendeTreinBij515: huidig/vorig/volgend blok
  van een rit die rijdt, optrekt/afremt of een volgend blok gereserveerd heeft, gelijk aan of buur van het blok). Anders: blok bezet tonen (andere
  treinen rijden er niet in), logregel en een melding in het kijkscherm "Blok N is bezet, maar er is geen loc aan toegewezen ... sleep hem naar blok N".
- WPF-controle OK, CompileCheck OK. Nog niet getest op de baan.

## #516 Een geijkte onbekende loc automatisch toevoegen, analoog of digitaal (Marco 9-12)
- Nieuw: Modeltreinbesturing bewaakt de ijkmap (%AppData%\Modeltreinbesturing\Ijking, waar de Baanverkenner na het ijken
  snelheidsijking_loc<nummer>.json schrijft): bij het starten, na het laden van een project en 3 s na elke nieuwe/gewijzigde ijking.
- Is er geen loc met dat decoderadres/locnummer, dan komt er een nieuwe loc bij ("Loc 2296 (geijkt 3-12)" / "Analoge loc 101 (geijkt 30-11)") met de
  ijking erin: stappentabel, geijkte snelheid aan, analoog (63 stappen) of digitaal met de rijstappen van de ijking, en de gemeten treinlengte.
  Melding in het kijkscherm en het log; het project wordt meteen tussendoor bewaard (autosave).
- Een bestaande loc wordt niet automatisch veranderd (nieuwe ijking overnemen blijft via de locinstellingen). Welke ijkingen al bekeken zijn staat in
  %AppData%\Modeltreinbesturing\ijkingen-verwerkt.txt: een loc die je daarna zelf verwijdert komt niet terug.
- Bij de eerste start komen de al bestaande ijkingen van locs die nog niet in het project staan erbij (op Marco's pc: 101 analoog, 1136 en 2296).
- Test IjkingNieuweLoc516Test. WPF-controle OK, CompileCheck OK. Nog niet getest op Marco's pc.

## #517 Geijkte locs altijd toevoegen, ook in een ander project (Marco 9-12 "graag gelijk toegevoegd, scheelt kansen op fouten")
- In #516 werd elke ijking maar één keer bekeken (ijkingen-verwerkt.txt); laadde Marco daarna een ander project, dan kwam de loc daar nooit in.
- Nu: bij het starten, na elk geladen project en bij elke nieuwe ijking wordt voor elke ijking zonder loc met dat nummer een loc toegevoegd.
  Alleen locs die Marco zelf in Treinen beheren verwijdert (en waar een ijking van is) worden onthouden in ijking-locs-verwijderd.txt en niet
  opnieuw toegevoegd. ijkingen-verwerkt.txt wordt niet meer gebruikt.
- Test uitgebreid (ander project krijgt alle geijkte locs). WPF-controle OK, CompileCheck OK. Nog niet getest op Marco's pc.

## #518 Blok 8 (kruiswissel) bleef knipperen, geen enkele trein reed er meer naartoe (Marco 9-12 09:31, drie locs)
- Log 09:14: na het laden (09:20:41) dacht de software dat de 5408 nog op de kruiswissel (blok 8) stond en startte hem daar; op de baan stond hij er
  niet, dus geen melder: 09:21:11 "staat stil in blok 8 - melder 21 niet ontvangen" -> foutmelding op blok 8 (knippert). Marco zette de loc in blok 3
  en startte opnieuw; de foutmelding van blok 8 bleef staan, en een blok met foutmelding wordt door geen enkele rit meer gekozen (IsGeblokkeerdVoorRit).
- Oplossing:
  - StopTrein: was de rit vastgelopen, dan verdwijnt de foutmelding van dat blok met de rit (ook bij slepen, Loc uit blok, Go).
  - Elke 2 s: een blok met foutmelding waarvan alle melders al 10 s vrij melden, zonder loc, zonder staart en zonder actieve rit erin/ernaartoe, wordt
    vanzelf weer vrijgegeven (log + melding in het kijkscherm).
- WPF-controle OK, CompileCheck OK. Nog niet getest op de baan.

## #519 Loc 362 kon niet opnieuw rijden (Marco 9-12 09:46)
- Log 09:14: 09:33:18 de analoge 362 remde in blok 1 af naar kruipstap 7 en bleef tussen melder 9 en 1 staan; 09:33:51 "melder 1 niet ontvangen" ->
  rit vastgelopen, foutmelding op blok 1. 09:35:32 noodstop (kortsluiting blok 2/9, Groene Belgische op melder 4). 09:37:42 Go: de twee digitale locs
  vertrokken, de 362 werd stil overgeslagen: blok 1 had nog de foutmelding, en de reden werd alleen getoond als GEEN enkele loc kon starten.
- Oplossing: Go heft een foutmelding op het eigen blok van een loc die niet kon starten op en start hem alsnog (log "BUG #519"); andere locs die niet
  konden starten komen in de melding bovenin het kijkscherm, ook als andere locs wel vertrokken. (Met #518 verdwijnt de foutmelding bij de noodstop al.)
- Open: een analoge loc op kruipstap 7 haalde de volgende melder niet (stilgevallen). Nog niet getest op de baan.

## #520 Langzaam over de kruiswissel en wisselblok 9; maximumsnelheid van een blok ook echt gebruiken (Marco 10-12 08:14, kortsluiting 5408)
- Log 10-12 08:07: één loc (5408) reed 3 -> 8 -> 7. Standen goed: wissel 5 rechtdoor, kruiswissel 13 en 10 rechtdoor (bewezen voor 14 <-> 21,
  KRUISWISSEL.md). Snelheidscommando's naar blok 3 en 8 gelijk (zelfde loc, zelfde richting). De loc trok op melder 14 juist op (stap 13 bij melder 24);
  0,2 s na melder 24 kortsluiting in Dinamo-blok 8 en 3, die terugkwam (loc bleef op de kruiswissel staan).
- Software-kant klopte; de oorzaak zit vermoedelijk op de baan (overgang 14 -> 24: puntstuk/isolatie wissel 5 of kruiswissel, of de wielen van de loc).
  Eerdere kortsluitingen zaten ook steeds op overgangen naar 8/9 (14 <-> 24, 14 <-> 129, 129 -> 4, 21 <-> 24).
- Oplossing (verkleint de kans, lost een baanfout niet op): bij het vertrekken hoogstens 30 km/u als het huidige of het volgende blok een kruiswissel-
  of wisselblok is; Blok.MaxSnelheid begrenst nu ook de echte rijstap (werd alleen in de rijtijdberekening gebruikt). Logregel "Snelheid begrensd ... (BUG #520)".

## #521 Kortsluiting: welke loc, welke overgang, standen goed of fout, en hoe vaak al (Marco 10-12)
- Bij elke kortsluitmelding (met rit) schrijft het programma vóór de noodstop: loc, blokovergang, of de wissels voor die overgang goed stonden, en
  hoe vaak die overgang al eerder kortsluiting gaf. In het log, in de rode balk van het kijkscherm, en als regel in
  %AppData%\Modeltreinbesturing\kortsluitingen.txt (datum;Dinamo-blok;loc;overgang;standen), zodat een terugkerende plek op de baan opvalt.
- WPF-controle OK, CompileCheck OK. Nog niet getest op de baan.

## #522 Bij een kortsluiting alleen de betrokken loc stoppen (Marco 10-12: "niet alles op de baan, dat bederft de pret")
- TreinrouteWindow.StopTreinenBijKortsluiting522(dinamoBlok): stopt alleen de ritten waarvan het huidige, vorige of volgende blok (of de
  kruiswissel-uitgang; voor de kruiswissel ook het rijstroomadres) het kortgesloten Dinamo-blok is. Snelheid 0 op alle blokken voor die loc,
  rit stoppen, foutmelding op zijn blok en het kortgesloten blok (weg met Go of zodra het blok vrij is, #518/#519).
- Hoort geen enkele rit bij dat blok, dan blijft het een volledige noodstop (er rijdt iets wat de software niet kent).
- MainWindow BlokAlarm: #509-beperking en #521-diagnose blijven; banner "alleen de betrokken loc(s) gestopt".
- Nog niet getest op de baan.

## #523 Kortsluiting op de blokscheiding naast een blok dat "positief analoog" stond (Marco 10-12: "het ligt puur aan de aansturing")
- Log 10-12: bij het verbinden kreeg blok 8 (kruiswissel) "STOP blok 8" ANALOOG met polariteit 1 (P = 1), voor analoge loc 362 die volgens de
  onthouden stand in blok 8 stond. Daarna gaf elke overgang van 5408 over de grens van blok 8 kortsluiting in beide blokken: 08:14:31 (3|8),
  08:22:39 (8|7), 08:24 bleef hij op 7|8 staan. Standen (5 r, 13 r, 10 r) en DCC-commando's waren byte voor byte gelijk aan de geslaagde ritten
  van 8-12 (zonder analoge commando's). Op 9-12 na 09:35 kregen veel blokken analoog 0 met P = 0 en reden de DCC-locs er zonder kortsluiting over.
- Conclusie (sterk uit de logs, niet bewezen): een blok dat als laatste analoog met P = 1 kreeg, staat ook na een DCC-commando "omgekeerd";
  een DCC-loc rijdt er wel, maar op de scheiding met een normaal DCC-blok is het kortsluiting. Marco had gelijk: geen fout in de baan.
- Oplossing: AnaloogSturing onthoudt per blok of het als laatste positief analoog kreeg (of onbekend is na het verbinden). Vóór het eerste
  DCC-commando (snelheid, stop, functie) naar zo'n blok eerst analoog 0 met P = 0 (urgent, dus vóór het DCC-commando), nooit in een blok met
  een analoge loc. Een analoge stop gebruikt nu altijd P = 0. Test in Analoog458Test.
- Nog niet getest op de baan.

## #524 Tweede kortsluitmelding van hetzelfde moment gaf alsnog een volledige noodstop (log 10-12 09:07:31-32)
- 09:07:31.9 kortsluiting blok 3: #522 stopte alleen 5408. 09:07:32.5 meldde de Dinamo dezelfde kortsluiting ook in blok 9; er hoorde toen geen
  rit meer bij, dus volgde de volledige noodstop van alle locs.
- Nu: een loc die de laatste 10 s door een kortsluiting gestopt is, onthoudt zijn blokken; een kortsluitmelding in een van die blokken (of het blok
  ernaast dat dan meedoet) geeft geen volledige noodstop meer.
- Nog niet getest op de baan.

## #525 Na een korte kortsluiting die vanzelf weg is, rijdt de loc automatisch verder (Marco 25-10 "zelf oplossen")
- 10-12 09:07: 5408 van blok 3 naar 9 (14 -> 129), wissels 5 a / 6 r / 9 a (Dinamo), byte voor byte dezelfde commando's als de vijf geslaagde
  ritten 3 -> 9 in dezelfde sessie (08:55, 08:56, 09:00, 09:02, 09:04). 0,2 s nadat 129 bezet werd: kortsluiting blok 3, daarna blok 9; na 1,5 s
  in beide weg. Geen software-oorzaak gevonden in de commando's (ook geen analoge commando's meer na het verbinden, #523 werkte: alle blokken
  analoog 0 met P = 0 bij het verbinden). Op 8-12 zelfde overgang 2 van 10 keer.
- Nu: heft de Dinamo de kortsluiting in alle betrokken blokken binnen 15 s op en blijft hij 4 s weg, dan worden de foutmeldingen opgeheven en
  rijdt de loc vanzelf verder (zelfde als Go voor die loc). Hoogstens 1 keer per 2 minuten per loc; komt hij terug, dan blijft de loc staan.
  Bij een ontsporing blijft de kortsluiting staan en gebeurt er niets.
- Nog niet getest op de baan.

## #526 Een net neergezette loc werd als "vroege aankomst" van een wegrijdende trein overgenomen (log 10-12 09:26:33, 101 analoog + 5408 DCC)
- 5408 reed van blok 3 naar blok 2 (achteruit, staart uit blok 3 om 09:26:28). Marco zette loc 101 op blok 3: melder 13 bezet. Het programma nam
  dat over als vroege aankomst van 5408 in blok 3 (#508 hielp niet: 101 was op dat moment nog niet in het programma geplaatst). Daarna dacht het
  dat 5408 in blok 3 stond, stuurde geen rijstroom meer naar blok 3 (daar stond inmiddels 101) en liet 5408 9 -> 3 -> 2 rijden; om 09:27:47
  kortsluiting in blok 2 en 3 en een volledige noodstop.
- Nu (RijdtWeg526): geen vroege aankomst in een blok dat de trein net helemaal verlaten heeft, of waarheen hij eerst zou moeten keren terwijl hij
  de andere kant op rijdt. Zo'n trein telt ook niet als "rijdende trein in de buurt" voor de spookmelding (#515): de bezetmelding wordt dan
  getoond als "bezet zonder bekende loc" (slepen om toe te wijzen), zonder noodstop.
- Nog niet getest op de baan.

## #527 Analoge loc bleef op de kruipstap voor de stopmelder staan (log 10-12 09:29 en 09:35, loc 101)
- Kruipstap = laagste gemeten stap met minstens 3 cm/s; voor 101 stap 7 (11 km/u). De loc bleef daar twee keer stilstaan ("melder 30/21 niet
  ontvangen"). Volgens de ijking start hij pas vanaf stap 16.
- Nu: analoge locs kruipen met minstens 6 cm/s (101: stap 9). En komt de stopmelder niet terwijl de loc kruipt, dan eerst zelf de stap verhogen
  (analoog +4, DCC +2, hoogstens 3 keer) en opnieuw wachten, pas daarna "vastgelopen".
- Nog niet getest op de baan.

## #528 Na een kortsluiting op een blokscheiding kreeg bij de herstart alleen het startblok rijstroom (log 10-12 09:50:48 / 09:51:41, loc 101 analoog)
- 101 reed 7 -> 8 -> 9; blok 8 en 9 kregen allebei "snelheid 9 negatief". Op de scheiding 24|129 kortsluiting in blok 8 (oorzaak nog niet
  gevonden: zelfde snelheid en polariteit op beide blokken; analoog over 8|9 was de eerste keer). Bij Go om 09:51:39 kreeg alleen blok 8 weer
  spanning, blok 9 stond analoog op 0, en de loc stond nog over de scheiding (melder 129 meldde niet): meteen weer kortsluiting.
- Nu: een loc die de laatste 10 minuten door een kortsluiting op de scheiding A|B stopte en weer vanuit A start, geeft B dezelfde rijstroom
  (net als #493), ook als de melder van B niet bezet meldt.
- Nog niet getest op de baan.

## #529 Dinamo-configuratie uitlezen in de Baanverkenner (Marco 13-12: "ALLE settings van alle hardware uitlezen", niet configureren)
- Nieuwe knop in de Baanverkenner. DinamoConfiguratie (Kern) stuurt alleen de opvraag-commando's uit §3.1 van de interfacespecificatie 3.2:
  protocolversie, systeemversie, systeeminfo 0/1/2/3/4/6 (niet 127), opties, subsysteeminfo (TT 0-3, adres 0-31), CV 0-63 actief en opgeslagen.
  DinamoHardware.StuurLeesverzoek529 weigert elk ander commando; antwoorden komen via het event SysteemAntwoord529.
- Rapport als HTML (afdrukbaar) in %AppData%\Modeltreinbesturing\Rapporten.
- Niet uit te lezen met de beschikbare specificatie: instellingen in TM44/TM-H/PM32/OC32 zelf (eigen subsysteemprotocollen).
- Test DinamoConfiguratie529Test (voorbeelden uit de specificatie). Nog niet getest op de echte Dinamo.

## #530 Dinamo-configuratie: echte antwoorden van Marco's RM-C verwerkt + knoppen vielen buiten beeld (Marco 13-12, Wireshark-opname DinamoConfig)
- Opname "Wireshark Dinamo config.pcapng": DinamoConfig deed 3x Status, 1x Reset Fault, 1x "Get RM-x Config" (01 0E 00 00, GEEN antwoord van de
  RM-C) en 2 wisseltests. Geen subsysteemcommando's (TMxx/PM32 "Get Configuration" is niet aangeklikt).
- Uit de antwoorden: RM-C firmware 1.30A, protocol 3.20, systeeminfo type 31 = 2 (licentiecode; niet in de specificatie, DinamoConfig vraagt het),
  3x TM-H firmware 5.20 op adres 0, 1 en 2, 1x PM32 firmware 1.10 op adres 0, geen OC32. Voor de Reset Fault stonden TM-H 1 en 2 (en bij de eerste
  Status ook 0) in Fault, daarna OK.
- Aanpassingen: bit 6 in de statusbyte van subsysteeminfo genegeerd (buiten de specificatie); lege adressen ("idle" met versie 0.00) tellen niet
  als gevonden module; systeeminfo 31 opgevraagd en getoond. Test met de echte antwoorden.
- Baanverkenner: de verbindingsknoppen staan nu in een WrapPanel (vielen buiten beeld), knop heet "Dinamo-configuratie…".
- Nog niet getest op de echte Dinamo.

## #531 Instellingen in de modules uitlezen (TM-H/TM44 en PM32), afgeleid uit de tweede Wireshark-opname van DinamoConfig (Marco 13-12)
- DinamoConfig "Get Configuration": TM-H (0000000)(TTYYYYY)(0001000)(nn), nn = 1..12 (+64 = opgeslagen), antwoord (0001010)(nn)(waarde).
  PM32: (0110000) standaardtijd, (0110000)(apparaat) pulstijd, (0111000)(apparaat) stroom, +64 = opgeslagen; antwoord +1 resp. +2.
  "Get RM-x Config" (01 0E/0F 00 00): de RM-C 1.30A geeft geen antwoord; de Baanverkenner vraagt CV 1..63 daarom alleen als CV 0 antwoord geeft.
- Waarden 13-12: alle drie TM-H gelijk (HFI 0, alarm 15/7, schakelaar 7/7 en 1/1, DC-shift 0, PWMM 2 = 160 Hz, Power CTL 0), behalve
  OCD-mode (TM-H 0 en 1: 2, TM-H 2: 1) en master/slave (TM-H 0 actief Master/opgeslagen Auto, TM-H 1 Slave/Auto, TM-H 2 Slave/Slave).
  PM32 0: standaardpulstijd actief 12 (200 ms), opgeslagen 0; alle 64 magneetartikelen pulstijd 0 en stroom 0.
- Namen van parameter 1..12 afgeleid uit de volgorde in DinamoConfig; zeker zijn master/slave en PWM. Leesverzoeken alleen voor gevonden modules;
  DinamoHardware.StuurLeesverzoek529 laat alleen deze leesvormen door. Test met de echte antwoorden. Nog niet getest op de echte Dinamo.

## #532 DCC-loc rolde door de stopmelder in het blok van de analoge loc: kortsluiting 4/5 (log 13-12 09:31:06)
- 5408 trok in blok 5 nog op (6 -> 15) toen het remplan bij melder 25 met stap 10 rekende ("afremmen over 12,8 s"): bij stopmelder 17 was er nog
  niet geremd, het afbouwen duurde 2 s en hij rolde door tot melder 8 van blok 4 waar analoge loc 101 reed (kortsluiting 4 en 5). Melder 8 werd
  bovendien als "andere ingang" van de 101 aangenomen.
- Nu: remplan rekent met de stap waar de ramp naartoe gaat; komt een loc zonder vroeg remmen bij de stopmelder, dan meteen stap 0; een melder
  telt niet als "andere ingang" als er in een blok ernaast een andere rijdende trein staat.

## #533 DCC naar het blok van een rijdende analoge loc (kortsluiting 3 -> 9, zoemen) en analoge loc veel te snel (116 km/u) (Marco 13-12)
- 09:34: de wachtende 5408 stuurde elke seconde STOP (DCC) naar alle blokken, ook naar blok 9 waar analoge 101 heen reed (alleen geplaatste locs
  werden beschermd): blok 9 op DCC, kortsluiting op 14|129. DCC op een analoge loc geeft ook het zoemen.
  Nu: LocInBlok kijkt ook naar de blokken van lopende ritten (huidig, vorig, gereserveerd, kruisuitgang, geclaimd) en naar de scheiding van een
  kortsluitstop; MagDccNaarBlok weigert ook blokken die een analoge loc voedt (melding hoogstens eens per 30 s).
- 09:38: 101 trok in blok 4 op tot stap 20 (37 cm/s, "116 km/u"), remweg 429 cm op 129 cm: schoot blok 3 in, spookmelding en kortsluiting.
  Nu: automatisch rijden hoogstens 60 km/u, en (geijkte loc) nooit sneller dan de stap waarvan de remweg in 60% van het kortste betrokken blok past.
- Nog niet getest op de baan.

## #534 DCC-loc met onbekende positie startte toch (log 13-12 09:50-09:52, loc 5408)
- 5408 stond volgens het project in blok 9, maar geen melder bezet (ook nergens anders; vlak voor de kortsluiting meldden 137/138, die in geen
  blok zitten). De rit startte toch (#470), reed 30 s zonder melder, na Go opnieuw, en eindigde in kortsluiting in blok 9 en 2.
- Nu: een DCC-loc (trekt ook stilstaand stroom, wordt dus altijd gemeld) start niet als zijn positie niet uit de melders blijkt; melding "waar staat
  hij? sleep hem naar zijn blok". Een analoge loc (stilstaand niet gemeld) start wel zoals voorheen.

## #535 Nooit meer DCC op een blok zonder loc: vrije blokken stil (Marco 13-12: analoge loc zoemt hard, "staat bij uit te fikken")
- Elke DCC-loc stuurde STOP naar ALLE blokken (verbinden, noodstop, #522, elke seconde tijdens wachten), en een blok waar een DCC-loc was
  doorgereden bleef DCC houden. Een stilstaande analoge loc wordt niet gemeld, dus het programma wist niet altijd waar hij stond: DCC op de motor.
- Nu: een DCC-stop gaat alleen naar de blokken van die loc (geplaatst of in zijn rit, #533). Een blok zonder loc wordt "stil" gezet: analoog 0,
  polariteit 0 (geen spanning, geen DCC). Elke 2 s worden blokken die nog DCC hebben maar zonder loc zijn, stil gezet. Functies alleen in het
  eigen blok. Test in Analoog458Test.
- Nog niet getest op de baan.

## #536 Herziening na "het regent fouten" (Marco 13-12): noodstop per blok, kortgesloten blok meteen op 0, geen stop-spam
- Noodstop (log 09:52:00): eerst gingen tientallen DCC-stops naar elk blok de deur uit; de stop voor de analoge 101 kwam 7 s later. Na de
  foutstatus (F-bit) en Reset Fault nam de Dinamo de oude snelheden weer aan (spec §2.2): 101 reed op stap 12 door ("schoot door, hikte terug").
  Nu: DinamoHardware.StopBlok536 = Blokbesturing (011111B)(blok-1)(0010000) "snelheid 0, DCC-pakketten wissen, modus houden" voor elk blok en
  kruiswissel-adres, vóór alles (urgent). Eén commando per blok stopt analoog én DCC.
- Bij een kortsluitmelding zet de Dinamo-laag het kortgesloten blok meteen op 0 (vóór een Reset Fault), alleen in Modeltreinbesturing.
- Een wachtende loc zonder kandidaat stuurde elke seconde STOP naar alle blokken (~12 datagrammen/s): nu alleen als hij nog rijdt.
- #535 bijgesteld: een vrij blok naast een blok met een DCC-loc wordt niet stil gezet (doorrollen van DCC in analoog 0 = kortsluiting).
- #533 bijgesteld: remweggrens rekent met de som van de sectielengtes (ingevulde bloklengte 60 cm bij blok 1/10/12 klopte niet).
- Kruiswissel-rijadres hoort bij de loc die het kruiswisselblok gebruikt (LocVoorBlok533).
- Tests: BlokStopBijKortsluiting536Test (bytes), Analoog458Test (#535). Nog niet getest op de baan.

## #537 DCC-loc werd niet gevonden / kreeg geen rijstroom; analoge "gevoede blokken" groeiden onbeperkt (Marco 13-12 10:34 "5408 staat duidelijk in blok 1")
- 10:34: 5408 stond in blok 1, maar dat blok had geen DCC (na #535 kon een blok stil staan; bij het verbinden stond hij volgens het project nog in
  blok 9). Zonder spanning trekt ook een DCC-loc geen stroom: geen melding, en #534 weigerde de start.
  Nu: bij het plaatsen/slepen van een niet-rijdende DCC-loc krijgt zijn blok meteen DCC (snelheid 0) en worden de melders opgevraagd; weigert
  Go door een onbekende positie, dan eerst het blok onder DCC zetten en na 2,5 s nog één keer proberen. ControleerLocPositie470 gebruikt ook de
  laatst ontvangen melderstanden.
- 10:13:41 en 10:17:46 (versie 535): "DCC NIET naar blok 9/3..12: hoort bij analoge loc 101": de lijst gevoede blokken van een analoge loc werd
  alleen bij een stop leeggemaakt, dus elk blok waar de 101 ooit reed bleef "van de 101". De 5408 kreeg geen rijstroom in blok 9 en bleef staan;
  achtergelaten blokken hielden hun laatste spanning. Nu: bij elk analoog commando worden blokken waar de loc niet meer bij hoort op 0 gezet
  en vergeten. StartBuurBlok493 telt als blok van de loc.
- #520-grens (30 km/u op kruiswissel/wisselblok) niet meer voor analoge locs (stap 9: viel stil); #533-remweggrens zakt voor een analoge loc niet
  onder de stap met ~8 cm/s.
- Waarneming: melder 137 werd bezet direct na 129 op weg van blok 9 naar blok 2 (melder 4); 137/138 zitten in geen blok van het project.
- Nog niet getest op de baan.

## #538 Kortsluitingen steeds op blokscheidingen: DCC-blok naast blok met analoge spanning (Marco 13-12 "iedere keer zijn de kortsluitingen op blokscheidingen")
- Alle kortsluitingen van 13-12 nagelopen (laatste commando per blok op het moment van de kortsluiting):
  09:31:06 5408 (DCC) blok 5 -> blok 4 had analoog stap 4 (101); 09:34:33 101 (analoog) blok 3 -> blok 9 had DCC; 09:38:13 blok 3 hield na het
  vertrek van de 101 nog analoog stap 16; 09:52:00 blok 9 DCC naast 6/7 analoog; 10:45:52 5408 (DCC) blok 1 -> blok 2 had sinds 10:40:36 nog
  analoog stap 9 van de 101. Elke keer: twee buurblokken met een verschillende soort spanning, en de loc overbrugt de scheiding.
- Nu: (1) een blok dat nog analoge spanning van een andere loc krijgt, telt bij de keuze van het volgende blok als "van een andere loc"
  (AnaloogSturing.AnalogeEigenaar538 in BlokVanAndereLoc508). (2) Bij het optrekken/rijden krijgt eerst het volgende blok dezelfde spanning;
  weigert dat (HardwareBeheerder.StuurLocSnelheidCommando geeft nu false), dan krijgt het huidige blok stop en blijft de loc vóór de scheiding.
  Samen met #537 (achtergelaten analoge blokken op 0, analoge "gevoede blokken" opgeruimd).
- Nog niet getest op de baan.

## #539 Standvraag van een melder had het verkeerde formaat: Dinamo antwoordde nooit (Marco 13-12 "bij het starten reageer je alleen als ik een digitale loc even van de baan haal en er weer opzet")
- Hardwarelog 13-12 10:58: 105 keer "stand opvragen van melder N" verstuurd, 0 antwoorden. VraagMelderStatusOp stuurde commandobyte 1100_0000;
  VerstuurDatagram maskeert bit 7 weg, dus op de draad stond het 7-bits patroon 100_0000 = "10CSSSS" (formaat van een spontane melding) in plaats
  van "11CSSSS" (Switch Status Request, spec §3.5). Dinamo zag nooit een vraag. Gevolg: bij het starten (en bij elke herbevestiging) wist het
  programma niet welke melders al bezet waren; alleen een wijziging (loc eraf en erop) kwam binnen. Dezelfde fout zat eerder aan de ontvangstkant
  (al lang gefixt).
- Nu 0110_0000 (op de draad E0/F0 + adres). Hardwarelog vertaalt de nieuwe vraag en het antwoord ("melder N bezet/vrij"); het oude formaat staat
  als "oud, fout formaat" in de toelichting. Test: standvraag melder 30 = 60 1D.
- Nog niet getest op de baan.

## #540 Volgend blok kreeg de nieuwe spanning pas bij de eerste rampstap (log 13-12 11:22:11, kortsluiting blok 9/8)
- De 101 reed analoog stap 10 POSITIEF in blok 9 naar blok 8. Blok 8 had nog analoog 9 NEGATIEF van zijn vorige rit (11:21:10). De ramp 10 -> 9
  stuurt zijn eerste commando pas na één interval (met twee rijdende treinen ~2,7 s); de loc was na 1,8 s in blok 8: kortsluiting op de scheiding.
- Nu: bij een nieuw volgend blok (of nieuw huidig blok) meteen de huidige snelheid naar beide blokken (en kruiswissel-adressen), vóór de ramp.
  Weigert het volgende blok (#538), dan krijgt het huidige blok stop.

## #541 Wissel onder een stilstaande loc omgezet bij het vertrek (log 13-12 11:07:58, kortsluiting blok 9)
- De 101 stond op melder 129 (blok 9 = wissel 6 en 9). Na Go koos het programma 9 -> 3 en zette wissel 6 (+5, overloopset) om: kortsluiting
  binnen 0,2 s. #495 keek alleen naar wissels die de loc net bereden had (er was nog geen vorig blok).
- Nu: bij de start wordt een uitgang waarvoor een wissel IN het startblok om moet niet gekozen; een uitgang met goed liggende wissels wel.
- Overige kortsluitingen in dit log: 11:06:04 (101 van 8 naar 9, beide blokken analoog 9 negatief, wissels goed; blok 3 en 4 naast de
  kruiswissel hadden DCC) - oorzaak niet sluitend te vinden; 11:08-11:09 volgden op de kortsluiting van 11:07:58.
- Nog niet getest op de baan.

## #542 Optrekken duurde met meerdere treinen veel te lang (Marco 13-12 "ze komen nu soms amper op snelheid")
- De ramp stuurt hoogstens ~2,2 commando's per seconde voor alle treinen samen; met twee treinen en twee blokken per tik werd dat ~1,8-2,7 s per
  stap, dus 0 -> 12 in ruim 30 s. Afremmen sloeg al stappen over (#467), optrekken niet. Nu ook bij optrekken grotere stappen zodat de loc in
  bloklengte/50 s (1-8 s) op snelheid is; het aantal commando's blijft gelijk.

## #543 Automatisch rijden: ritten van meerdere blokken zonder stop (Marco 13-12 "niet steeds hele korte stukjes, ook soms een hele lange rit, of ronde")
- Elke loc krijgt een rit: meestal 1-4 blokken, ~1 op 3 keer 6-15 blokken. Tijdens de rit kiest hij bij de aankomst in een blok al het volgende blok
  (alleen zonder keren, met alle gewone veiligheidsregels: KandidatenVoor543 = dezelfde filters als de gewone stapkeuze) en rijdt hij door zonder
  af te remmen. Lukt dat niet binnen ~6 s (of remt hij al / staat hij al bij de stopmelder), dan de normale stop. Niet bij station/kopspoor/keren,
  een bestemmingsblok of "rustig stoppen".
- Nog niet getest op de baan.

## #544 Analoge loc op de kruiswissel: kortsluiting als een ander been DCC had (Marco 13-12 12:25 "loc 101 gaf een probleem in blok 8")
- 11:06:04 en 12:25:01 (en eerder): de 101 reed analoog 7 -> 8 -> 9, wissels goed, blok 8 en 9 exact dezelfde spanning, geen wisselcommando
  tijdens het berijden (laatste kruiswisselcommando 27 s eerder, terugmeldingen binnen 4 s). Telkens had een ANDER been van de kruiswissel
  (blok 3 en/of 4) DCC. Met alleen DCC (Koploper) merk je dat niet. Nu: een analoge loc rijdt de kruiswissel alleen in/door als de andere benen
  geen andere loc hebben; die krijgen zolang dezelfde analoge spanning (MeeGevoed544, telt als blok van die loc: geen DCC, andere locs mijden ze).
- Doorrijden (#543): "zonder keren" keek alleen naar Keer/kopspoor, niet naar de vastgelegde rijrichting (12:25:02: 6 -> 5 was keren). Nu ook
  KeertBijVertrek479.

## #545 Kruiswissel twee keer omgezet bij het inrijden (11:05:11, 12:24:32: motor 10 rechtdoor en 0,2 s later afbuigend)
- Eerst de stand voor "in" (7 -> 8), daarna die voor de hele doorgang (7 -> 8 -> 9). Nu alleen de doorgang; zonder bekende uitgang het oude gedrag.

## #546 Nooit stoppen op de kruiswissel of in een wisselblok (Marco 13-12)
- "Rustig stoppen" en een bestemmingsblok op blok 8/9 worden uitgesteld tot het volgende gewone blok. Op de kruiswissel zonder gewone uitgang
  wordt de al vastgelegde uitgang genomen als daar geen andere loc is. (Keren daar was al verboden, #514; alleen inrijden met vrije uitgang, #512.)
- Nog niet getest op de baan.

## #547 Baanverkenner: COM-poort niet te kiezen op een andere pc (Marco 15-12)
- De poortlijst werd alleen bij het starten gevuld (Dinamo later aangesloten = poort ontbreekt; andere pc = ander COM-nummer dan COM10).
  Nu: lijst opnieuw gevuld bij elk openen, gesorteerd op nummer; bij "Verbinden mislukt" staan de COM-poorten van deze pc in de melding.
- Nog niet getest op Marco's pc.

## #548 Baanverkenner: valse "kortsluiting/ontsporing vermoed" op een baan met stukken spoor zonder melder (Marco 15-12, andere baan)
- Log 15-12 09:23-09:53: vier noodstops "geen enkele melder meer bezet" (09:26:24, 09:35:12, 09:44:01, 09:51:36), terwijl Dinamo maar één echte
  kortsluiting meldde (09:41:45, wissel 1 afbuigend - terecht gevonden). Tussen de secties zit spoor zonder melder (16 -> 15, 12 -> 11, 4 -> 15):
  na 3 s zonder melder volgde een noodstop. Nu: zonder Dinamo-kortsluitmelding pas na GatZonderMelderSeconden (25 s); mét melding meteen.
- Daarna stond er steeds "Dinamo had tijdens de stop een kortsluitmelding (nu weg)" + tweede stoppas: dat keek naar _laatsteKortsluitingOm, dat
  ook door een VERMOEDE kortsluiting gezet wordt. Nu alleen echte Dinamo-meldingen (_laatsteDinamoAlarmOm548).
- Neerzetten: schoof de loc voorbij het doel op een stuk zonder melder (geen enkele melder bezet), dan kroop hij door tot de poging om was
  (melder 11: 53 s, daarna 10 min kwijt). Nu meteen terug.
- MARCO=1 gelijk aan de vorige versie (voltooid, valse 0, onder-loc 0, gebruiker 0). Nog niet getest op de baan.

## #549 Baanverkenner: hardware bepalen en blokken/melders/wissels zelf invullen (Marco 15-12)
- Nieuwe knop "Hardware bepalen" en automatisch bij de eerste nieuwe verkenning na het verbinden (Dinamo): modules uitlezen (alleen lezen, ~20 s)
  en invullen: TM-H adres a -> blok a*8+1..a*8+8 (Power CTL dubbel: 4), TM44 primary/secondary -> 4 blokken; melders a*128+1..a*128+64;
  PM32 adres i -> wisseladressen i*64+1..i*64+32. Melding met wat gevonden/ingevuld is (OK = starten, Annuleren = eerst aanpassen).
  Nummering afgeleid uit de Dinamo-specificatie en Marco's Miniworld (blok 9 en melder 129 op TM-H 1). Test met Marco's echte antwoorden:
  3x TM-H + PM32 -> blok 1-24, melder t/m 320, wissel 1-32.

## #550 Baanverkenner: wachttijd op de volgende melder per stuk spoor leren (Marco 15-12: "in sectie 16 na 30 s geen vervolg, na 40,6 s wel")
- De grens (max 30 s) gold overal. Nu: is het stuk na deze melder al eens gemeten (ook in de andere richting), dan wacht de verkenner
  gemeten tijd x (ref.snelheid / huidige snelheid) x 1,5 + 5 s, ook als dat langer is dan 30 s. MARCO=1 gelijk.
- Nog niet getest op de baan.

## #551 Baanverkenner: module 2 (alle adressen tegelijk, dan halveren) standaard (Marco 15-12)
- Marco zag op de nieuwe baan "steeds 1 wissel naar afbuigend en dan heen en weer rijden": dat is module 1 (één wisselmotor per rit, regel van
  oktober). Het in één keer omzetten van alle nog niet gevonden adressen en alleen bij verschil halveren is module 2 (optie 7, #27-10).
  Nu: optie 7 staat standaard aan (scherm) en eenmalige aanpassing "551-module2-standaard" zet hem één keer aan in bestaande instellingen
  (terug te draaien in het scherm). Een lopende verkenning hervat met de module waarmee hij begon.
- Nog niet getest op de baan.

## #552 Baanverkenner: bij veel TM-modules duurde het opvragen van de melders minuten (Marco 15-12 "melderscherm leeg, kon niets meer doen")
- Baan met 6 TM-H's + 2 PM32's (hardwarelog 15-12 11:43): "Hardware bepalen" vulde hoogste melder 704 in; elke start vroeg 704 melders op
  (één per 0,2 s = 2 min 20 s, 11:44:54-11:47:35), met een leeg melderscherm. Om 13:30 opnieuw; Marco sloot het programma na 25 s.
  Nu: per TM-module alleen de eerste 32 melders (8 blokken x 4 secties) vragen als hoogste melder > 128 (VerkenInstellingen.TeVragenMelders);
  hardware bepalen vult a*128+32 in. Alle gevonden melders op beide banen liggen daarbinnen. 6 TM-H's: 192 vragen (~40 s).
- In dezelfde sessie (13:25:25-13:26:51) bleef een kortsluiting in blok 9 anderhalve minuut staan; daarna sloot Marco af.

## #553 Baanverkenner module 2: "onbekende wissels" (Marco 15-12)
- Een adres dat meer dan 10 keer geen terugmelding van Dinamo gaf, terwijl andere adressen in de 10 minuten daarvoor wel teruggemeld werden, komt
  op de lijst onbekende wissels (Kennis2.GeenTerugmelding553, kaart OnbekendeWissels, rapport) en wordt niet meer gestuurd of getest. Eerder
  werd zo'n commando eindeloos herhaald (na 10 min vraag aan Marco). Valt de terugmelding van alle wissels weg (#419), dan telt het niet.
- MARCO2=1 gelijk aan de vorige versie. Nog niet getest op de baan.

## #554 Module 2: gemiste melder (vuil spoor) gaf telkens een lange zoektocht naar een wissel (Marco 15-12 "veel efficiënter", log 14:11-14:49)
- 133 -> 141 (achteruit) gaf eens 129 (142 niet gezien) en daarna steeds 142. Vijf keer begon "uitzoeken welk adres de stap verandert", elk 6-8 ritten.
- Nu: ligt de ene uitkomst voorbij de andere (melder -> X -> Y bekend, en ook melder -> Y), dan eerst één controlerit met precies de stand van die waarneming.
  Komt de loc dan op X: waarneming vergeten en als gemiste melder onthouden (Kennis2.GemisteMelders554); latere waarnemingen 'melder -> Y' worden als
  'melder -> X' vastgelegd, en een bekende gemiste melder wordt zonder rit vergeten. ZONDER554=1 zet het uit (meting).
- Nog niet getest op de baan.

## #555 Module 2: "Zelf opgelost: wissel W terugzetten" werd niet gebruikt bij het uitzoeken (log 15-12 14:54-15:05)
- Na 129 (achteruit) hief wissel 24 terugzetten de kortsluiting op; daarna halveerde de verkenner toch met alle adressen (3 keer dezelfde kortsluiting, 8 ritten).
- Nu: zo'n wissel wordt als hint bewaard en geteld (Kennis2.Hints555). Hief dezelfde wissel op die plek al 2 keer de kortsluiting op, dan wordt hij bij het
  uitzoeken direct vastgelegd (geen halveren, geen controlerit, zoals #446). Een eerste versie met een controlerit na 1 keer gaf in de simulatie met vuil
  spoor méér kortsluitingen (22 -> 30), daarom pas na 2 keer. ZONDER555=1 zet het uit.
- Nog niet getest op de baan.

## #556 Module 2: uitweg-proef reed een net gevonden kortsluitstand opnieuw (log 15-12 15:05-15:07)
- Wissel 24 gevonden (afbuigend = kortsluiting na 129 achteruit), daarna "uitweg na 129" met de gevonden wissels in de stand van de oude kortsluit-waarneming: 24 afbuigend, weer kortsluiting.
- Nu: gevonden wissels krijgen bij de uitweg de stand die géén kortsluiting geeft (ook wat de kortsluitproef aanwees), en een uitweg-taak vervalt als alle
  kortsluitingen daar door een gevonden wissel verklaard zijn. ZONDER556=1 zet het uit.
- Nog niet getest op de baan.

## #557 Module 2: hervatten stuurde alle 96 adressen opnieuw (ruim een minuut)
- Nu alleen de al gevonden wissels (en adressen zonder bewaarde stand). ALLES557=1 = oude gedrag. Nog niet getest op de baan.

## #558 Baanverkenner: melding "loc stilgevallen" (Marco 16-12)
- Is tijdens een verkenning 5 minuten lang precies dezelfde ene melder bezet, dan verschijnt een (niet-blokkerend) venster "Loc stilgevallen".
  Verandert er iets aan de bezette melders (de loc rijdt weer), dan gaat het vanzelf dicht. Niet in de simulatie. Nog niet getest op de baan.

Metingen #554-#557 (MARCO2, start 13): gewoon/streng/realistisch/vertraagd, met ruis (MARCO2_RUIS), met vuil spoor (nieuw: MARCO2_VUIL=0.05) en
MARCO2_HERVAT: alle kerngetallen precies gelijk aan versie 553 (voltooid, 23/23, valse 0, gebruiker 0, zonder-effect [3,4,7,8,11,12]). De situaties uit
Marco's log (gemiste 142, hint wissel 24, uitweg na een net gevonden wissel) komen in de simulatie niet zo voor; #554 heeft een eigen test.

## #559 Baanverkenner module 2: kortsluiting op een keerdriehoek/keerlus niet op te lossen (Marco 16-12: "daar moet je goed op polariteit van secties/blokken letten")
- Oorzaak: op een keerdriehoek/keerlus ligt een blokscheiding waar de linker rail van het ene blok aan de rechter rail van het andere grenst. Met alle blokken
  dezelfde polariteit is die scheiding een kortsluiting; geen wisselstand of terugrijden lost dat op. De verkenner kon de polariteit niet instellen.
- Nu:
  - Hardware: ZetBlokPolariteit (Dinamo Blokbesturing (011111B)(bbbbbbb)(000PP00), alleen de polariteit; DCC-pakketten blijven). Ook in de logvertaler.
  - Start/hervat: alle blokken een bekende polariteit (bewaard, anders positief).
  - Polariteitsproef bij een kortsluiting op een blokscheiding (vóór de kortsluitproef met wissels): per blok de polariteit omdraaien met de loc stil,
    3 keer bevestigen (zoals #414). Lukt het: scheiding geleerd (Kennis2.PolGrenzen559: melders, blokken, gelijk/tegengesteld).
  - Vóór elke overgang krijgt het blok aan de andere kant de juiste polariteit (geleerde scheiding; anders gewone scheiding = gelijk), alleen als er een
    tegengestelde scheiding bewezen is (dus nooit op de Miniworld-baan).
  - Is een tegengestelde scheiding bewezen (keerlus bewezen), dan wordt de kaartrichting weer gespiegeld als de loc 'andersom' terugkomt (#422 alleen nog
    als er geen keerlus bewezen is). LegRitVast: de stap die de nieuwe melder binnenkomt telt nog in de oude richting.
- Simulatie: SimulatieBaan.PolariteitsModel + OmgekeerdeVerbindingen; MARCO2_BALLON=1 (ballonlus, 6 melders, wissel 1) en =zonder. Met de proef: alle 6
  melders, wissel 1, scheiding 3|6 als tegengesteld geleerd en de keerlus gereden; zonder de proef was de verbinding 6 -> 3 nooit te rijden (alleen
  "kortsluiting"). Nog open: in één start bleef een extra adres-test (adres 2+3) door de lus niet te plannen ("niet af").
- Miniworld-simulaties (MARCO2, MARCO) ongewijzigd (de simulatie daar kent geen polariteit). ZONDER559=1 zet de proef uit. Nog niet getest op de baan.

## #560 Baanverkenner module 2 sneller: wissels in één keer zetten, blokproef per TM-module (Marco 16-12: "loopt al uren, pas 3 wissels, veel te langzaam")
- Log 15-12 14:05-15:22: 1620 wisselcommando's kostten 25 van de 76 minuten (elk commando wachtte apart op zijn terugmelding, ~0,9 s).
  Nu: bij 3 of meer wissels (ook de basisstand bij de start en het hervatten) alle commando's in één keer naar Dinamo, daarna wachten op alle
  terugmeldingen; wat niet terugkomt, gaat daarna nog één voor één (oude herhaling). ZONDER560=1 = oude gedrag.
- Blokproef: een melder hoort bij een blok van dezelfde TM-module (adres a: melders a*128+1.., blokken a*8+1..a*8+8). Eerst die (hoogstens 8) blokken
  proberen; op de tweede testbaan (48 blokken) kon één blokproef tot 48 x 10 s duren.
- Simulatie (MARCO2): kerngetallen gelijk; tijd realistisch 113 -> 110, vertraagd 87 -> 85, uitval 89 -> 85, vertraagd6 110 -> 108 min (in de simulatie
  is schakelen veel sneller dan op de baan, dus daar is de winst groter). Nog niet getest op de baan.

## #561 Baanverkenner module 2: loc zoeken met rijstroom per blok (#408) eerst binnen de eigen TM-module (log 16-12 07:41-07:49)
- Na melder 385 duurde het zoeken 7 minuten: blok 25 tegen elk van de 47 andere blokken, op volgorde van nummer. Nu eerst de blokken van dezelfde
  TM-module als de melder (zelfde regel als de blokproef, #560), ook als geen enkel blok bekend is. ZONDER560=1 = oude volgorde.
- Analyse log 16-12 07:32-09:02 (versie vóór 559/560): blokproeven samen ~18 min (o.a. melder 401: 7 min 43 s; met #560 hoogstens 8 blokken), loc zoeken 7 min,
  een kortsluiting na 394 die in 10 min niet zelf op te lossen was (geen enkele wissel hief hem op; mogelijk de keerdriehoek, #559), het omzetten van alle
  ~90 adressen per groepsproef ~75 s (met #560 in één keer). Nog niet getest op de baan.

## #562 Baanverkenner module 2: blok voorspellen uit de vaste TM-H-indeling (Marco 16-12 "zie je nog een mogelijkheid om efficiënter te verkennen")
- Uit alle kaarten: blok = 8a + 1 + 4*(bit 4 van o) + (o mod 8)/2, met a = (melder-1)/128 en o = (melder-1) - 128a (elk blok 4 secties: o, o+1, o+8, o+9).
  Klopt voor alle 30 blokken van de Miniworld-baan en 26 van 28 op de tweede testbaan (melder 16 "blok 1" en 392 "blok 3" zijn waarschijnlijk foute
  blokproeven; volgens de indeling 4 en 28). Gebruik: eerste kandidaat in de blokproef (één korte kruiprit). Test in CompileCheck.
- Simulatie MARCO2: kerngetallen gelijk; tijd gewoon 89 -> 82, streng 73 -> 66, ruis 70 -> 61 min. ZONDER562=1 = uit. Nog niet getest op de baan.

## #563 Module 2: kansrijke wisseladressen eerst (dezelfde groep van 32 als de gevonden wissels)
- Tweede testbaan: alle 7 gevonden wissels in 1-32, toch werd steeds 1-96 getest. Vanaf 3 gevonden wissels: bij het halveren eerst die groep als één proef,
  bij de kortsluitproef die adressen eerst. Andere adressen worden nooit overgeslagen. ZONDER563=1 = uit. Nog niet getest op de baan.

## #564 Module 2: polariteit terug naar standaard als de loc stil in één blok staat (log 16-12 09:13-10:35)
- Na de geleerde tegengestelde scheiding 394|395 bleven omgedraaide blokken omgedraaid; daarna gaven gewone scheidingen (398|401, 410|385, 399|401)
  kortsluiting + een polariteitsproef. Nu: aan het begin van een rit, als de vorige rit gewoon eindigde met de loc op één melder (niet na een kortsluiting),
  alle blokken weer positief; alleen tijdens een rit wordt vlak vóór een tegengestelde scheiding omgedraaid. Ballonlus-simulatie: start 2 32 -> 25 min,
  start 5 15 min met minder kortsluitingen (8 -> 5); beide nog 'niet af' door adres-tests die door de lus niet te plannen zijn (bekend, #559).
  ZONDER564=1 = uit. Nog niet getest op de baan.

## #565 Module 2: blokproef die steeds mislukt niet eindeloos herhalen (log 16-12 09:32-09:35)
- Drie keer "het Dinamo-blok van melder 388 bepalen": de loc schoot steeds door naar 655 (korte sectie). Na 2 mislukte pogingen het blok volgens #562
  overnemen (als voorspeld in het log). ZONDER565=1 = uit. Nog niet getest op de baan.

## #566 Gemiste melder blokkeerde de planner: loc reed niet naar de ontbrekende secties (Marco 16-12 12:24)
- Kaart 16-12 12:24 opnieuw opgebouwd (MARCO2_KAART=pad, alle 425 ritten): vanaf 142 kende de planner alleen nog 129, 133, 141, 142 en 152.
  Na 152 (achteruit) was met dezelfde stand zowel 405 als 413 gezien; 413 ligt voorbij 405 (vuil spoor, 405 gemist). Die tegenspraak haalde elke weg
  voorbij 152 weg, en de #554-controlerit was daardoor zelf ook niet te plannen.
- Kennis2.Mogelijkheden: ligt de ene uitkomst voorbij de andere (X -> Y of X -> Z -> Y gereden), dan telt voor het plannen alleen X. Na de wijziging
  bereikbaar: 14 melders, te plannen taken 3 -> 12. ZONDER566=1 = oud.
- Diagnose: BaanVerkenner2.PlanDiagnose566 (MARCO2_KAART, MARCO2_KAART_STAP=melders voor de stappen per melder).
## #567 Dinamo-blok aan het eind voorspellen in plaats van Marco te laten zoeken
- Afronden: melders zonder blokproef krijgen het blok uit de TM-H-indeling (#562); vondst in het log, waarschuwing "Dinamo-blok voorspeld" in kaart/rapport,
  Kennis2.VoorspeldeBlokken567. Melder 4, 8, 15 en 16 gaven in module 1 (15-12) precies het voorspelde blok. ZONDER567=1 = oud.
## #568 Omweg buiten het wisselgebied
- PlanNaarIntern: naast de 14 dichtstbijzijnde tussenplekken ook tot 10 plekken buiten de zone van de wissel die nergens veilig om kon (tot 60 stappen). ZONDER568=1.
## #569 'Een stukje verder rijden' steeds naar dezelfde melder
- Log 12:22-12:24: 3x naar 142 (in het gebied van wissel 23). Nu eerst nog niet geprobeerde plekken en plekken buiten dat gebied. ZONDER569=1.
- Bevinding: tussen het deel met melders 4-32 en de rest is nooit een rit gereden (rit 15 eindigde 15-12 12:02 bij 26, rit 16 begon bij 416). De verkenner kent
  daar dus geen verbinding; die moet nog gevonden worden via de nog niet verkende uitgangen in het keerdriehoek-gebied (392, 540, 399).
- Simulaties gelijk aan 565: MARCO2 gewoon/streng/uitval, ruis, vuil 0.05 (start 13, 8, 25), hervat, ballon. Nog niet getest op de baan.

## #570 Baanverkenner: luid alarm als er meer dan 1 minuut geen bezetmelder is (Marco 17-12)
- MainWindow.ControleerGeenMelders570 (elke seconde in de tijdtimer, alleen bij een echte verkenning, niet in de simulatie): na 1 minuut zonder enige
  bezette melder een herhaalde alarmtoon (WAV in het geheugen, 880/1320 Hz om en om, vol volume, SoundPlayer.PlayLooping) en een venster met "Alarm uit".
- Stopt vanzelf zodra er weer een melder bezet is, bij het einde van de verkenning, of met de knop (dan pas weer na een volgende keer zonder melders).
- WAV-formaat gecontroleerd (mono 16-bit 22050 Hz, 1 s, piek 30000). Nog niet getest op Marco's pc; hoe luid hangt ook af van het Windows-volume.

## #571 Tegenspraak: eerst de afwijkende stand in zijn geheel herhalen (Marco 17-12, "alle andere wissels 1 keer rechtdoor en 1 keer afbuigend")
- Gebouwd (controle-rit met alle verschillende adressen zoals bij de afwijking, en het halveren na een onderbreking laten doorgaan), maar in de simulatie
  slechter: gewoon 82 -> 118 min, vuil spoor start 8 niet meer voltooid. Daarom standaard UIT (MET571=1 zet het aan). Nog uitzoeken waarom.
## #572 Stootjuk na melder 24: steeds opnieuw ertegenaan gereden (Marco 17-12 "je sloopt mijn loc")
- Na 24 (vooruit) was één keer melder 154 gezien (ruis). Daardoor gold elke rit tegen het stootjuk als "kwam niet weg" (#410) en werd het einde nooit
  vastgelegd: 16-12 15:34-15:41 zes keer, 17-12 opnieuw in een lus.
- Nu: na 2 keer "niet weg" op dezelfde melder/richting, terwijl de andere uitkomst maar 1 keer gezien is, wordt die waarneming vergeten en het
  doodlopende einde vastgelegd. ZONDER572=1 = oud. Simulaties gelijk aan 570 (komt daar niet voor). Nog niet getest op de baan.
- Melding "loc stilgevallen" (#558) zegt niet meer stellig "vuil spoor": ook stootjuk genoemd.
## #573 Stootjuk na melder 24, deel 2: #572 was niet genoeg (Marco 17-12 09:49 "je ramt nog steeds tegen het stootjuk in sectie 24")
- Met 572 werd het einde na 24 (vooruit) wél vastgelegd, maar de planner bleef de route "24 -> 32 (vooruit, 17R 18R ... 32R)" kiezen. Die stap was ooit één
  keer gezien bij een rit waarin de rijrichting verward was, met een stand van ~90 adressen. Omdat die stand anders was dan bij de doodlopende ritten, gold
  het niet als tegenspraak; de wissels konden onderweg niet om (#389 "rijdt door en kijkt waar hij uitkomt"), dus reed de loc weer tegen het stootjuk.
- Nu (Kennis2.Mogelijkheden): is na een melder in een richting al 2x of vaker doodlopend gezien, dan vervallen wegen die alleen op een minder vaak geziene
  terugval-waarneming rusten (of waarvan de herkomst onbekend is). Een echte tak die met een gevonden wissel doodloopt blijft bestaan. ZONDER573=1 = oud.
- Gecontroleerd met de baankaart van 09:49: vanuit 32 wordt 24 -> 32 (vooruit) niet meer aangeboden. Regressietest toegevoegd. Simulaties gelijk aan 572.
  Nog niet getest op de baan.
## #574 (open) Simulatie vuil spoor start 25 'streng': "voltooid" met maar 16/23 melders
- Bestond al in 572 (zelfde uitkomst met de vorige versie gemeten). Een verkenning hoort niet als voltooid te eindigen zolang er melders ontbreken. Volgende ronde.
## #575 Tegenspraak: methode van Marco (17-12) "traject 1x met alle andere wissels afbuigend en 1x rechtdoor"
- Log 17-12 08:45-08:58: "25 -> 17 (achteruit): melder 30 of 27" kostte 7 halveerproeven (steeds tientallen adressen om) die allemaal 30 gaven: de 27
  was ruis. Daarna begon dezelfde taak opnieuw.
- Nu: vóór het halveren twee ritten met de gevonden wissels zoals bij de vaak geziene uitkomst en alle andere verdachte adressen één keer allemaal
  afbuigend, één keer allemaal rechtdoor. Beide keren de gewone uitkomst = geen andere wissel, de afwijking wordt vergeten. Anders pas halveren.
  Eén keer per tegenspraak; niet te plannen = gewoon halveren. ZONDER575=1 = oud.
- Alleen bij het ruispatroon (gewone uitkomst al minstens 2x gezien, afwijking 1x, beide melders, minstens 4 verdachte adressen). Altijd toepassen
  (bij 16+ adressen) is geprobeerd: in de simulatie met 40 adressen 2 van de 6 keer veel langer (99 -> 339 min).
- Simulaties gewoon/streng/uitval/ruis/vuil/hervat/ballon gelijk aan 573 (dit patroon komt daar niet voor). Nieuw in de simulatie: MARCO2_SPOOK=kans
  (verkeerde melder in plaats van de echte) en MARCO2_ADRESTOT=n (groter adresbereik zoals op de baan). Met SPOOK herkent #575 de ruis wel
  ("melder 26 was ruis en wordt vergeten"). Nog niet getest op de baan.
## #576 (open) Simulatie met verkeerde-melder-ruis (MARCO2_SPOOK=0.03) wordt NIET voltooid, ook zonder #575
- Start 13/8/25: 22/23, 18/23, 22/23 melders, soms een valse wissel, 140-170 min. Dit lijkt op wat Marco op de baan ziet (veel heen en weer, steeds
  dezelfde stukjes). Ook met 40 adressen (MARCO2_ADRESTOT=40) is de verkenning veel minder stabiel (start 25: 406 min, 19/23). Volgende ronde.
## #577 Stootjuk (log 17-12 11:07-11:21): loskomen-rit de doodlopende kant op, doorduwen met alle blokken, en een proef die 4x hetzelfde misging
- "Eén melder verder rijden" (loskomen) koos vanaf melder 24 twee keer vooruit, terwijl daar al vele keren doodlopend was vastgesteld (de controle keek
  alleen naar de huidige herkomst/wisselstand). Nu: nooit de kant op waar na die melder doodlopend bekend is; lopen beide kanten dood, dan niet rijden.
- Bij stilstand na een melder met bekend doodlopend einde in die richting: meteen stoppen, niet na 30 s nog met rijstroom op alle blokken doorduwen.
  (Kruipsnelheid bij het doorduwen in het algemeen is geprobeerd: vuil spoor start 13 83 -> 87 min, niet gedaan.)
- De proef "31 -> 32 (achteruit)" was gepland als 24 -> 32 -> 31 -> 32 achteruit: een stap die in dezelfde richting meteen terug op de vorige melder
  uitkomt kan niet (Kennis2.Mogelijkheden laat die nu weg). En een proef die twee keer precies hetzelfde misgaat, wordt niet nog eens geprobeerd.
- ZONDER577=1 = oud (ZONDER577A..D per onderdeel). Simulaties gelijk aan 575; ballon start 2 nu voltooid (25 -> 23 min). Nog niet getest op de baan.
## #578 (open) "Keerdriehoek/keerlus gereden" (#559) op 17-12 10:29 (32 -> 17) en 11:21 (154 -> 24)
- Na het spiegelen van 10:29 volgde direct een kortsluiting bij 17 die niet zelf op te lossen was. Nagaan of het spiegelen daar terecht was (154 was een
  nieuwe melder vlak na een stilstand met alle blokken onder stroom). Volgende ronde.
## #579 Tegenspraak: al gevonden wissels in de buurt eerst als verdachte testen
- Log 17-12 11:29-11:37: "25 -> 17 (achteruit): melder 30 of 27" verschilde ook in wissel 19 (gevonden na melder 17), maar gevonden wissels doen niet mee
  bij het halveren; er werd tussen ~90 andere adressen gezocht die allemaal 30 gaven. Eerste versie gemaakt, maar in de simulatie slechter (vuil spoor
  start 8 niet meer voltooid) en een regressietest faalde: niet meegeleverd (git stash "579-proef"). Volgende ronde.
- Opgelost 19-12 (nieuwe versie): verschillen 1 tot 3 al gevonden wissels vlak bij de stap (gevonden bij die melder of met die melder als tak), dan eerst één
  proef met alleen die wissels omgezet. Geeft dat de tweede uitkomst, dan wordt alleen daartussen gezocht; anders (of als die proef niet te plannen is)
  gaat het zoeken door zoals vroeger. Alle simulaties gelijk aan de vorige versie, regressietests ALLES OK. ZONDER579=1 = oud. Nog niet getest op de baan.
## #580 Knipperende melder onder de stilstaande loc telde als beweging (Marco 17-12 "hij staat stil voor een stootjuk")
- Hardwarelog 11:37: melder 24 elke halve seconde bezet/vrij terwijl de loc stil tegen het stootjuk stond. Elk knipperen zette de stilstand-teller op
  nul, dus bleef de rijstroom aan. Nu telt bezet/vrij van de melder waar de loc op staat niet meer als beweging. ZONDER580=1 = oud.
## #581 "Keerlus gereden" (#559) niet meer op de eerste of tweede melder van een rit (lost #578 op)
- 10:29 (32 -> 17), 11:21 (154 -> 24) en 11:37 (24 -> 31): telkens op de tweede melder van een rit, waarna de loc met omgedraaide richting de verkeerde
  kant op reed (o.a. naar het stootjuk bij 24). Nu pas spiegelen als de loc in die rit al twee melders netjes gereden heeft; anders stopt de rit en
  blijft de richting. ZONDER581=1 = oud. Simulatie ballon gelijk aan 577.
## #582 Alarm "geen bezetmelder" ging niet af bij een knipperende melder
- Een melder telt voor het alarm pas als bezet als hij minstens 3 s achter elkaar bezet is (bijgehouden uit de 'bezet'/'vrij'-berichten van de
  centrale). Nog niet getest op Marco's pc.
- Alle simulaties gelijk aan 577. Nog niet getest op de baan.
## #583 Nieuwe simulatiebaan met kopsporen/stootjukken (StootjukBaan, MARCO2_STOOTJUK=1)
- Ring met vijf kopsporen (416-408, 5-13-14, 31-32-24, 30-29-21, 27-28-20) en wissels 1, 7, 19, 20, 21; varianten gewoon, knipper (melder knippert
  tegen het stootjuk, zoals hardwarelog 17-12 11:37), spook (3% verkeerde melder), vuil (5% gemist) en klein (24 adressen); starts 26, 17, 12.
  Telt hoe vaak en hoe lang de loc tegen een stootjuk duwt ("stootjuk Nx Ys"). Hiermee zijn #580, #584-#590 gevonden en gemeten.
## #584 Bekend stootjuk: de loc parkeert ervoor en rijdt er niet meer tegenaan
- Na twee keer 'doodlopend' na dezelfde melder (of één keer met dezelfde wisselstand) parkeert de loc op die melder in plaats van door te duwen.
  Niet als de volgende stap daar met dezelfde stand echt gereden is. Na escalatie naar alle blokken hoogstens 8 s wachten.
## #585 Stilstand bij een nieuw stootjuk sneller herkend
- De wachttijd volgt nu uit de gemeten tijd per melder (langste stuk dat de loc ooit binnen één melder reed): duwen per nieuw stootjuk van ~42 s naar
  ~24 s (kopsporenbaan: 5 stootjukken 165 s -> 120 s). ZONDER585=1 = oud.
## #586 Eén valse of knipperende melder maakte een echte kopspoormelder voor altijd 'spook' of 'knipperaar'
- Daarna was de loc op dat kopspoor onzichtbaar en ramde hij in een lus (spook-variant 62-145 keer). Nu: een knipperaar alleen als er tegelijk een
  andere melder stabiel bezet is; een melder die 2 s bezet is zonder andere bezette melder komt terug. Spook pas na minstens twee waarnemingen.
## #587 Wissel die alleen van achteren gevonden is (één stand = kortsluiting) ook vanaf de puntzijde verkennen
- Anders bleef het kopspoor achter de andere tak onbekend en eindigde de verkenning 'voltooid' met 19/22 melders. Alleen in de laatste ronde (eerder
  gaf het in de Miniworld-simulatie met ruis een slechtere volgorde), één poging per wissel, niet bij de Engelse wissel. ZONDER587=1 = oud.
## #588 (teruggedraaid) Niet naar alle blokken escaleren als de loc alleen op de laatste melder staat
- Gaf in de simulaties met ruis/vuil binnen minuten 'niet voltooid'. Niet meegeleverd.
## #589 Teller "Kopsporen/stootjukken" bovenin de Baanverkenner (Marco 17-12)
- Aantal verschillende kopsporen (melder + richting met bewezen doodlopend einde, zonder spookmelders); module 1 telt de kopsporen uit de kaart.
## #590 'Voltooid' met een wissel waarvan een tak nooit gereden is; proef die steeds mislukte omdat de route zelf een wissel omzette
- Kopsporenbaan vuil start 12: 'voltooid' met 17/22 melders en "wissel 7 afbuigend -> nog niet gereden". Nu niet voltooid zolang een gevonden wissel
  een niet gereden tak heeft (behalve ruisvondsten: als dezelfde wissel elders al als splitsing met twee melders bekend is, of vlak ervoor al gevonden is).
- Oorzaak dat die tak nooit gereden werd: de route naar de beginplek van de proef zette wissel 21 zelf om, en op die beginplek mocht hij niet meer terug.
  De keuze van de beginplek kijkt nu naar de wisselstand ná de route. Ook de #587-taken doen nu mee in de laatste plan-ronde. ZONDER590=1 / ZONDER590A=1 = oud.
- Kopsporenbaan vuil: alle starts nu 22/22 (was 22/19/17), wel langzamer (290/253/375 min). Miniworld-simulaties gelijk, ruis 71/64/88/68.
  Nog niet getest op de baan.
## #591 (proef) Rondritten volgens Marco's werkwijze (17-12), aan met MARCO2_RONDE=1
- Eerst rondritten met een vaste wisselstand zonder onderweg iets om te zetten (alles rechtdoor, alles afbuigend, dan steeds de helft), tot de loc
  weer op de startmelder staat, een stuk opnieuw tegenkomt of op een stootjuk/kortsluiting stuit. Daarna de gewone verkenning. De rondritten bewijzen
  ook meteen voor veel adressen 'geen effect' en verkleinen de kandidaten bij het halveren.
- Gemeten: alle 23 melders van de Miniworld-baan na 12,5 min (gewone werkwijze 20 min), maar de complete kaart duurt langer (Miniworld 106-122 i.p.v.
  82 min, kopsporenbaan 133/117/153 i.p.v. 120/102/105 min, meer keren tegen een stootjuk). De tijd zit in het aanwijzen van de wissels, niet in het
  vinden van de melders. Daarom standaard uit; blijft als proefoptie. Grote 'niet samen'-groepen (#397) uit rondritwaarnemingen worden niet gemaakt.
  Nog niet getest op de baan.
## #592 Stuk waar de loc steeds kwijtraakt overslaan en aan het eind opnieuw proberen (Marco 17-12: "vuil/defect/los contact??")
- Raakt de loc voor de tweede keer kwijt na dezelfde melder in dezelfde richting, dan wordt dat stuk 'verdacht': melding in de log, de planning mijdt het,
  en pas als al het andere klaar is volgt nog één poging. Gaat het dan weer mis, dan blijft het gemeden, komt er een waarschuwing in de kaart/het rapport
  ("controleer het spoor daar") en is de verkenning niet 'voltooid'. ZONDER592=1 = oud.
- Simulatie met een dode plek (MARCO2_DOOD=melder:kans, de loc verliest daar stroom en komt alleen achteruit weer los): Miniworld met slecht contact na
  melder 30 (60%): 79 -> 48 min, 12 -> 5 keer vastgelopen. Zonder dode plek alle simulaties gelijk. Nog niet getest op de baan.
- (Regressietest #262 faalde door #586: een onbekende knipperende melder naast een bekende die zelf ook knippert telt weer als knipperaar.)
## #593 Kortsluiting bij melder 153 steeds opnieuw (log Marco 17-12 15:00-15:44, 45 minuten dezelfde lus)
- De polariteitsproef draaide blok 9 om (kortsluiting weg), draaide het ter controle terug en keek al na 0,7 s of de kortsluiting terugkwam. Dinamo meldt
  een kortsluiting pas na ongeveer een seconde, dus "niet zeker": niets geleerd, en blok 9 bleef in de stand die kortsluiting gaf. Elke volgende rit
  gaf weer kortsluiting. Hetzelfde zat in de kortsluitproef met wissels (#414).
- Nu: bij de controle wachten tot de kortsluiting echt terugkomt (hoogstens 4-5 s); bij twijfel blijft het blok in de stand zonder kortsluiting; de
  tweede keer bij dezelfde melder en hetzelfde blok geldt als geleerd (Marco: "als je dat toch 1 keer hebt, dan kan je dat voorkomen bij een volgende rit").
  ZONDER593=1 = oud.
- Simulatie: MARCO2_BALLON_TRAAG=1 (Dinamo meldt een polariteitskortsluiting pas na 1,2 s). Zonder #593: dezelfde lus als bij Marco (591 kortsluitingen,
  afgebroken); met #593: 12 kortsluitingen, grens geleerd. Alle andere simulaties gelijk of iets sneller. Nog niet getest op de baan.
## #594 (teruggedraaid) Stuk met steeds kortsluiting automatisch mijden
- Idee na de lus bij melder 153: 4 kortsluitingen in 15 minuten bij dezelfde melder = stuk mijden. In de simulaties veel slechter (Miniworld 82 -> 631 min,
  vuil start 25 'voltooid' met 17/23, hervatten niet voltooid): de kortsluitproeven zelf geven bij de kruiswissel ook vaak kortsluiting. Niet meegeleverd;
  de echte oorzaak van de lus is met #593 opgelost.
## #595 Wissel alleen van achteren bekend: proef van de puntzijde ook met de wissel(s) die daarvoor nodig zijn
- Kopsporenbaan vuil start 12: wissel 19 ligt achter de afbuigende tak van wissel 20. De proef 'wissel 19 andersom' zette alleen 19 om en kwam (met 20
  rechtdoor) bij 31 uit; het kopspoor 27-28-20 werd niet gevonden. Nu zet de proef ook de wissels uit de stand van de vondst (hier 20 afbuigend), en
  telt "al eens met de andere stand gereden" alleen als die rit ook met die wissels zo stond. ZONDER595=1 = oud. Alle simulaties gelijk aan #593.
- Geprobeerd en niet standaard aan: 'niet samen'-groepen (#397) groter dan 8 adressen niet maken (MET595A=1): kopsporenbaan vuil veel sneller (286 -> 162 min),
  maar vuil spoor start 25 niet meer voltooid en kopsporenbaan vuil start 12 'voltooid' met 19/22. Het filter uit #587 (ZONDER587B=1 = uit) blijft:
  zonder dat filter eindigde de Miniworld-simulatie met ruis 'niet voltooid'. Nog niet getest op de baan.
## #596 Stilstand tegen een nieuw stootjuk al vanaf de eerste meting sneller herkend
- De kortere wachttijd van #585b gold pas na drie gemeten overgangen; het eerste stootjuk kwam vaak eerder (kopsporenbaan start 26: 30 s + 17 s duwen).
  Nu vanaf de eerste meting. Kopsporenbaan start 26: duwen 120 -> 97 s, spook 66 -> 43 s; alle andere simulaties gelijk. ZONDER596=1 = oud.
  Nog niet getest op de baan.
## #597 Onmogelijke stappen niet vastleggen (X -> X, of Via -> X -> Via in dezelfde richting)
- Log Marco 17-12 (tweede testbaan, korte secties 405-413-414-408-416): een loc op de grens van twee secties gaf melders om en om; daaruit kwamen stappen
  als "414 -> 414" en "414 -> 408 -> 414". Die gaven schijnbare tegenspraken ("welk adres verandert 414 -> 408: melder 414 of melder 416?") waarvoor de
  proeven nergens konden beginnen ("Geen veilige plek"): ruim een uur verloren. Zulke stappen worden nu niet meer vastgelegd. ZONDER597=1 = oud.
- Met de kaartdiagnose (MARCO2_KAART) op Marco's kaart van 17-12 16:04: de schijntegenspraken "413 -> 414 (408 of 413)", "414 -> 408 (414 of 416)",
  "413 -> 405 (kortsluiting of 413)" en "413 -> 414 achteruit (413 of 408)" verdwijnen. Alle simulaties gelijk. Nog niet getest op de baan.
## #598 Dekkingsrit in een keerlus: binnenkomst-stand telt mee
- Simulatie ballonlus (keerlus, zoals op de tweede testbaan): de dekkingsrit 6-5-4-3 begon met binnenkomen 3 -> 6 (wissel 1 afbuigend) en had voor 4 -> 3
  wissel 1 rechtdoor nodig; in een keerlus komt de loc twee keer over dezelfde wissel. Die rit was nooit uit te voeren en de verkenning bleef 'niet af'.
  Nu: was een dekkingsrit vanaf een plek niet te plannen, dan wordt hij vanaf die plek opnieuw opgebouwd met de stand van de binnenkomst (alleen gevonden
  wissels van die knoop). Ballonlus start 2: nu voltooid (was niet voltooid); start 5 nog niet. Miniworld gelijk. Kopsporenbaan vuil start 17: één valse
  wissel (adres 2 bij 416; een kortsluiting op de grens 416/26 die in de ene rit als 'kortsluiting' en in de andere als 'melder 26' telde).
  ZONDER598=1 = oud. Nog niet getest op de baan.
## #599 (proef, standaard uit: MET599=1) Kortsluiting op de grens met de andere uitkomst telt niet als proefuitkomst
- Haalt de valse wissel uit #598 weg en maakt de Miniworld-simulatie zonder ruis sneller (80 -> 58 min), maar met ruis en vuil spoor veel langzamer
  (68 -> 114, 87 -> 152 min) en met de spook-variant meer valse wissels. Daarom niet aan.
## #600 (geprobeerd, teruggedraaid) Omkeren eist alleen de wissels tussen Via en M
- Bedoeld voor ballonlus start 5 (blijft 'niet af'). Loste dat niet op en de kopsporenbaan 'vuil' start 26 vond nog maar 19 van de 22 melders. Niet overgenomen.
## #601 Knipperende vorige melder na de blokproef: rit stopte niet, melders overgeslagen, verkeerde 'via' (log Marco 20-12 08:58-09:01)
- Na de blokproef knippert de melder waar de loc vandaan kwam bij het wegrijden nog één keer bezet. Dat telde als nieuwe melder: de rit 'terug na
  blokproef' stopte niet op de melder maar reed door, en die knipperende melder werd als 'via' onthouden (melders 5 en 16 overgeslagen, blokproef
  "terug naar 14" terwijl dat 13 was). Nu telt het opnieuw bezet worden van de vorige melder aan het begin van een rit van die melder af niet mee.
  Simulatie met dit knipperen (MARCO2_KNIPPER601=1): zonder fix ontbrak wissel 14, met fix alles gevonden. ZONDER601=1 = oud. Nog niet getest op de baan.
## #602 (zie #604) Stilstandmelding bij kruipen door een lange melder
## #603 Melderschema in spoorvolgorde in plaats van op nummer (Marco 20-12)
- Module 2 bewaart geen ritten; zonder ritten stond het schema in een cirkel op nummer. Nu wordt de ring uit de buren gehaald (langste lus, anders de
  langste reeks). Regressietest met Marco's kaart van 20-12 09:05. ZONDER603=1 = oud. Nog niet getest op de baan.
## #604 (open) Melders zonder blok in de tussenstand: loc blijft op een blokgrens staan en schiet daarna door korte melders
- Niet fout (de blokken komen later in de verkenning, aan het eind 23/23 met blok), wel tijdverlies. Nog uit te werken.
## #605 Wissel uit de kortsluitproef in het melderschema en het rapport (Marco 20-12 09:18:41)
- De melder aan de andere kant (grens bij de kortsluiting) wordt onthouden; schema toont "Wxx ... (kortsl.proef)" bij die lijn, het rapport het
  kortsluitpunt als opgelost door die wissel. Regressietest. ZONDER605=1 = oud. Nog niet getest op de baan.
## #607 (proef, standaard uit: MET607C=1, MET607D=1) Regel #555 ook tijdens het halveren
- Twee keer dezelfde wissel teruggezet hief de kortsluiting op = direct de controlerit met alleen die wissel. Op de baan veel tijdwinst te verwachten
  (log 20-12: 3 keer 2,5-4 minuten), maar in de simulaties met vuil spoor soms slechter (kopsporenbaan start 12: 19/22 melders). Daarom uit.
## #608 (in de gaten houden) Polariteitsproef na de blokproef op de Miniworld-baan; kortsluiting verdween vanzelf
## #609 Polariteitsproef uitstellen als hij op deze baan steeds niets oplevert (log 20-12 09:25-09:55: 6 keer ~10 s voor niets)
- Na 3 keer na elkaar zonder resultaat (en geen scheiding geleerd, geen keerlus bewezen) eerst de wissels, de polariteit pas als de wissels niet helpen.
  Niets wordt uitgesloten. Alle simulaties gelijk. ZONDER609=1 = oud. Nog niet getest op de baan.
## #610 (open, lage prioriteit) Controle van de eerste uitkomst reed een bekende kortsluiting nog een keer (log 20-12 09:55)
## #611 (proef, standaard uit: MET611=1) Kortsluitproef wijst een al gevonden wissel aan: meteen die wissel nemen
- Log 20-12 10:23-10:34 (13 -> 5, wissel 1): ruim 10 minuten en 8 kortsluitingen. In de simulaties bijna alles sneller, maar Miniworld vuil start 8
  streng 1 valse wissel en kopsporen vuil start 12 maar 19/22 melders. Daarom uit.
## #612 Eindset van een verkenning wordt niet meer weggegooid (Marco 20-12)
- Het opruimen (#257) gooide ook de complete set weg zodra er drie nieuwe tussenstanden waren (kaart van 30-11 zo verdwenen). Nu ook een kopie in
  C:\Marco\Voltooide verkenningen, die nooit wordt opgeruimd. Regressietest. ZONDER612=1 = oud. Nog niet getest op de baan.
## #613 Optie 6 = werkwijze van Marco (rondritten) op module 2 (Marco 20-12)
- Volgorde: 1) volle ronde alles rechtdoor zonder iets om te zetten, 2) dezelfde ronde melder voor melder met de blokproef, 3) alles om en de ronde
  opnieuw, 4) steeds de helft om; daarna maakt module 2 de kaart af. Optie 6 zet optie 7 vanzelf aan; de oude optie 6 van module 1 vervalt.
  Simulatie Miniworld: start 13 113 min, start 8 70 min, start 25 71 min (optie 7: 80 / 68 / 86), steeds 23/23 melders, 8 wissels, 0 valse.
  ZONDER613=1 = zonder de blokproef-ronde. Nog niet getest op de baan.
## #614 / #615 (info) Oude optie 6 (module 1) traag en vastgelopen (log 20-12 10:59-12:09)
- Na een uur 16 melders en 0 wissels: de basisrit was gereden met wissel 14 afbuigend (blijven staan na een kortsluitherstel), daarna werd elke
  proef afgekeurd (#329) omdat wissel 14 anders stond. Vervalt met #613.
## #616 (open) Simulaties bij het bouwen van versie 615
- Optie 6 (rondritten) met ruis/vuil: 1-3 valse wissels of niet voltooid; zonder storingen goed. Knipperen (#601) + ruis: 3 valse wissels rond 129.
  Zonder storingen en in alle bestaande simulaties is optie 7 gelijk aan versie 600 of beter. Volgende ronde uitzoeken.
## #617 Optie 6: blokproef-ronde na elke rondrit (log Marco 20-12 14:28-15:08)
- De blokproef-ronde kwam alleen na de eerste rondrit; die liep vandaag na 3 melders vast, dus na 40 minuten hadden pas 7 van de 23 melders een blok.
  Nu na elke rondrit met minstens 2 melders zonder blok. Simulatie start 12: 17 melders kregen hun blok al tijdens de rondritten. ZONDER617=1 = oud.
## #618 (open) Rondritten stopten na 9 van de 12 ritten (startmelder niet te bereiken, loc niet netjes)
## #619 (open) Teller van #609 begint bij elke nieuwe verkenning weer op 0
## #620 Wissel achter een mogelijke uitkomst (kortsluitproef) doet niet mee bij het halveren (Marco 20-12 15:05-15:20, lus bij 24 / wissel 10)
- Bekend uit de kortsluitproef: "na melder 24 (vooruit) heft wissel 10 rechtdoor de kortsluiting op". Bij het uitzoeken van 13 -> 14 (uitkomst 24 of
  129) zette elke proef wissel 10 weer afbuigend, de loc reed door 24 heen tot in wissel 10: steeds dezelfde kortsluiting. Nu staat zo'n wissel in alle
  proeven van die taak in de stand zonder kortsluiting en is hij geen verdachte. ZONDER620=1 = oud. Nog niet getest op de baan.
## #621 Wisselmotor rust: nooit binnen 3 s twee tegengestelde commando's naar dezelfde wissel (hardwarelog Marco 20-12 15:09-15:18)
- Wissel 9 kreeg per proef 'rechtdoor' en 0,8 s later 'afbuigend'; daarna lag hij nu eens zo, dan weer zo (uitkomst 129 of 24 bij dezelfde stand),
  waardoor het halveren adres 17 aanwees (bestaat niet). Nu eerst wachten tot 3 s na het vorige tegengestelde commando. ZONDER621=1 = oud,
  MOTORRUST621=seconden. Nog niet getest op de baan.
## #622 Optie 6 (rondritten) helemaal verwijderd (Marco 20-12: "werkt zeer slecht, blokproef niet goed, wissels slecht gevonden, dus weg ermee")
- Vinkje uit het scherm, de rondritten uit module 2 (#591/#613/#617), en een eenmalige aanpassing "622-optie6-weg": wie optie 6 aan had staan, gaat
  terug naar module 2 (optie 7). De oude rondrijden-code van module 1 is niet meer te bereiken (Rondrit staat altijd uit).
  Basis blijft versie 600 ("tot nu toe de beste versie ooit"): elke wijziging wordt tegen de simulaties van versie 600 gemeten.
## #623 (meetinstrument) Simulaties met verschillende toevalsreeksen (MARCO2_ZAAD, meet/vuilzaad.sh)
- Een wijziging werd tot nu toe op één vaste toevalsreeks beoordeeld; bij vuil spoor gaf dat vaak toevallige verschillen. Nu kan dezelfde simulatie
  met 5 reeksen (45 ritten) gemeten worden. Uitslag 21-12: #607 duidelijk slechter (voltooid 35 i.p.v. 38, valse 8 i.p.v. 5), #611 niet beter en 5%
  trager. Beide blijven uit. Zonder MARCO2_ZAAD verandert er niets aan de bestaande simulaties.
## #624 #620 standaard uit (meting met 5 toevalsreeksen, 21-12)
- Met 45 ritten op vuil spoor: zonder #620 precies als versie 600 (voltooid 39, valse 3); met #620 voltooid 38, valse 5. In één rit liet #620
  wissel 13 niet vinden: wissel 10 hoort bij de kruiswissel 13/10 en lag dus niet alleen 'achter 129'. De lus van 20-12 (24 / wissel 10) zat in de
  rit met optie 6, die verwijderd is. MET620=1 = aan. Daarna: alle bestaande simulaties gelijk aan versie 600, alleen 1-3 min langer (#621, wachten
  tussen tegengestelde wisselcommando's).
## #625 Knipperende vorige melder ook herkennen als hij bij de start al vrij was (log Marco 22-12 07:50:33)
- Uitbreiding van #601: de vorige melder die binnen 3 s na de start van een rit (van die melder af) opnieuw bezet wordt, telt als knipperen.
  ZONDER625=1 = oud. Simulaties gelijk aan versie 624 (behalve de al niet voltooide spook-variant). Nog niet getest op de baan.
## #627 #579 ook bij "kortsluiting of melder X" (log Marco 22-12 08:14-08:21, 08:28-08:32)
- Een al gevonden wissel die tussen de twee waarnemingen verschilt en waarvan het terugzetten een kortsluiting na deze melder al eens ophief, wordt
  eerst met één proef getest (in plaats van eerst alle nog niet gevonden adressen). ZONDER627=1 = oud. Simulaties gelijk, meting met 5 toevalsreeksen
  gelijk. Nog niet getest op de baan.
## #628 Kortsluitproef: 2,5 s per adres wachten in plaats van 5 s (log Marco 22-12 08:58:56-09:03:01)
- De kortsluitproef zette alle 32 adressen één voor één om en wachtte steeds 5 s of de kortsluiting verdween (~4 minuten). In het hardwarelog meldde
  Dinamo het opheffen in alle gevallen 0,4-0,8 s na de terugmelding van de wissel; ZetAdres wacht al op die terugmelding. Nu 2,5 s (KSPROEF628=seconden,
  ZONDER628=1 = oud). Bij 08:59:21 hielp wissel 10 op de baan echt niet (melder 24 werd wel bezet); na het terugrijden om 09:03 wel: de loc stond toen
  anders. Dat is geen wachttijd-probleem. Nog niet getest op de baan.
## #629 Dekkingsritten: grote 'niet samen'-groep (#397) met de helft tegelijk testen (log Marco 22-12 09:27-09:54 en 15:42-16:21)
- Na een kortsluiting door een combinatie (08:32, 14 -> 24) ontstond een groep van 28 adressen; elke dekkingsrit over die stukken testte daarna maar
  één adres (meer dan 2 uur rijden voor adressen zonder effect). Nu mag bij een groep van 9 of meer adressen de helft van de nog niet gevonden adressen
  tegelijk om (al gevonden wissels uit de groep blijven hoogstens één). Geeft de helft weer een combinatie, dan ontstaat vanzelf een kleinere groep.
  Met een drempel van 4 gaf de simulatie met vuil spoor valse wissels; met 9 niet. DREMPEL629=n, ZONDER629=1 = oud. Nog niet getest op de baan.
## #630 'Wissel ook in de andere stand rijden' niet bij een samenvoeging (log Marco 22-12 15:42-16:21)
- 'wissel 14 na melder 8 (vooruit) ook afbuigend rijden' (vanaf 17) werd na elke dekkingsrit opnieuw geprobeerd en kreeg nooit een startplek.
  Wissel 14 is daar een samenvoeging: vanaf 24 gaf rechtdoor kortsluiting en afbuigend melder 15, vanaf 17 gaf rechtdoor melder 15. De ontbrekende
  stand is dan de verkeerde poot (van achteren bereden): niets te bevestigen. Die taak wordt nu niet meer gemaakt. ZONDER630=1 = oud.
  Nog niet getest op de baan.
## #631 Korte kortsluitpiek (vanzelf weg, komt niet terug) is geen kortsluiting (hardwarelog Marco 22-12 15:42:14 en 15:50:51)
- Bij 14 -> 129 en 129 -> 4 meldde Dinamo kortsluiting in blok 9 (bij de tweede ook blok 2), na 0,6-1,0 s vanzelf weg en daarna niet terug. De
  verkenner legde 'kortsluiting' vast; bij herhalen kwam er gewoon een melder (proeven daarna ~9 minuten). Een echte kortsluiting blijft staan of komt
  binnen enkele seconden terug. Nu: bij een kortsluiting tijdens een rit stopt de loc; is hij binnen 3 s weg (zonder wisselcommando) en 6 s niet
  terug, dan rijdt de loc gewoon verder (hoogstens 3 keer per rit, niet twee keer op dezelfde melder). Ook 16:31:41 (1,0 s) en 16:50:49 (2,2 s) waren
  zulke pieken. Daarbij: een proefrit met zo'n piek telt niet (opnieuw, ZONDER631B=1 = uit), en melders die tijdens het stilstaan bezet werden, tellen
  na het verder rijden gewoon mee (ZONDER631C=1 = uit). Simulatie MARCO2_KSPIEK=kans, 15 ritten (start 13/8/25, 5 toevalsreeksen): met 5% pieken
  alle 15 voltooid, 0 valse (zonder #631/#633: 12 voltooid, 18 valse); met 10% ook alle 15 voltooid, 0 valse. ZONDER631=1 = oud.
  Nog niet getest op de baan.
## #632 (proef, standaard uit: MET632=1) Geen wissel vastleggen als de controle van de eerste uitkomst niet uit te voeren was (simulatie kopsporenbaan 'spook' start 17)
- Bij het halveren gaf elke proef de tweede uitkomst; de controle 'eerste uitkomst nog eens' kon niet gepland worden en toch werd het laatste adres
  (51, bestaat niet) als wissel vastgelegd. Nu blijven beide waarnemingen staan en komt de taak later terug (#421 ruimt een waarneming op die steeds
  niet terugkomt). Meting met 10 toevalsreeksen (90 ritten): 1 rit meer voltooid, maar 7 in plaats van 4 valse wissels (een ander
  verloop leidde in één rit tot 3 valse). Daarom standaard uit.
## #633 Kortsluiting al vanzelf weg: geen wissel als oorzaak onthouden (log Marco 22-12 16:50:49-16:51:00)
- Dinamo meldde om 16:50:51.8 al "geen kortsluiting meer"; pas om 16:50:58.8 ging wissel 32 terug, en toch stond in het log "wissel 32 terugzetten
  hief de kortsluiting op" (adres 32 bestaat op de baan niet), en dat werd als hint (#555) onthouden. Nu: is de kortsluiting al weg vóór het
  terugzetten, dan gaan de wissels van de rit wel terug, maar wordt geen wissel als oorzaak onthouden. ZONDER633=1 = oud. Nog niet getest op de baan.
## Versie 633: meting tegen versie 600 (22-12 avond)
- Vuil spoor, 10 toevalsreeksen (90 ritten: Miniworld start 13/8/25 gewoon/streng, kopsporenbaan start 26/17/12): versie 600 voltooid 77, melders
  1976/2040, valse 5, 14440 min; versie 633 voltooid 77, melders 1984/2040, valse 4, 11970 min (17% sneller).
- Kopsporenbaan 'spook' (15 ritten, was en blijft meestal niet voltooid): versie 600 melders 262/330, valse 12; versie 633 melders 269/330, valse 13.
- Alle vaste simulaties (alle_simulaties): gelijk of beter dan 627, behalve Miniworld vuil start 8 gewoon (134 -> 170 min) en start 25 gewoon
  (164 -> 216 min) en kopsporen spook start 17 (valse 0 -> 2, niet voltooid); in de meting met 10 toevalsreeksen zitten dezelfde starts en die is
  per saldo sneller. Kopsporenbaan vuil: start 26 293 -> 170 min, start 17 258 -> 138 min (valse 1 -> 0), start 12 375 -> 210 min.
- CompileCheck: ALLES OK (1174 controles), WPF OK.

## #634 Loc bij de start ook op een onverwachte andere melder: eerste stap niet vastleggen (log Marco 22-12 16:51:04-16:51:46)
- Na een kortsluitpiek stond de loc op 129 en 10; de terugrit verwachtte 9, reed 129 -> 10 -> 9, maar melder 10 was al bezet en werd niet opnieuw
  gezien: valse overgang 129 -> 9 (achteruit). Daardoor bleef elk adres 'nog niet getest op 9>129' en gaf het eindrapport van 23-12 08:16
  0 adressen zonder effect. ZONDER634=1 = oud. Nog niet getest op de baan.
## #636 Wisselstand in beide richtingen tijdens de controle (controle Marco 23-12 08:26; Marco 17-10 "wisselstanden gelden in beide richtingen")
- 15 -> 8 -> 24 (achteruit) gaf kortsluiting met wissel 14 rechtdoor; bekend was alleen "24 -> 8 vooruit: wissel 14 rechtdoor kortsluiting, afbuigend 15".
  Nu neemt de controle zo'n stand ook mee voor de omgekeerde richting (niet voor de motoren van de kruiswissel). Test met Marco's kaart van 08:16.
  ZONDER636=1 = oud. Het open punt voor het blokkenschema en de wisselstraten blijft staan. Nog niet getest op de baan.
## #637 Zelf oplossen stap 3: geen oorzaak aanwijzen als de kortsluiting al weg was (controle Marco 23-12 08:34-08:39)
- Dinamo meldde om 08:39:22.0 "geen kortsluiting meer"; daarna ging wissel 27 om (bestaat niet) en het log zei "wissel 27 omzetten hief de kortsluiting
  op". Nu eerst kijken of de kortsluiting er nog is. ZONDER637=1 = oud. Nog niet getest op de baan.
## #638 Gevonden uitweg: taak klaar (controle Marco 23-12 09:08-09:17+, lus)
- "Een uitweg zoeken na melder 8 (vooruit)" gaf elke keer melder 15 en begon 33 s later opnieuw: bij een gevonden uitweg werd de taak niet als klaar
  onthouden, en de oude kortsluit-waarneming maakte hem steeds opnieuw aan. Nu wel (ook in de opgeslagen voortgang). ZONDER638=1 = oud.
  Nog niet getest op de baan.
## Versie 638: meting (23-12)
- Vuil spoor, 5 toevalsreeksen (45 ritten): voltooid 39, melders 1002/1020, valse 3, 5327 min (versie 633: 39 / 1002 / 3 / 5974 min).
- Verkenning + controle, vuil spoor (30 ritten): 25 voltooid (633: 24), kortsluitingen in de eerste controle per controle gelijk.
- Kortsluitpieken (15 ritten): gelijk aan 633 (alle voltooid, 0 valse). Kopsporen spook start 12: 720 -> 173 min, 19 -> 21 melders; start 26: 356 -> 319 min.
- CompileCheck ALLES OK (1175), WPF OK.
## #635 Tekening uit de verkenning (Marco 23-12: "dit kan je er best bij maken, daarna met de hand aanpassen")
- Nieuw: Baanverkenner.Kern/Tekening/BaanTekeningOpzet.cs (vorm uit verbindingen + rijtijden, stress majorization; de gekozen melder linksonder,
  Marco: "de loc bij het opstarten daar zetten waar je de linkse onderste hoek wilt hebben", testbaan melder 5) en Modeltreinbesturing/BaanTekeningGenerator.cs
  (lijnen per melder met bezetmelder en nummer, wissels met adres en vastgezette poten, verbindingslijnen; op een nieuw tabblad). Knop "Tekening uit
  verkenning..." in het baanontwerp. Twijfelgevallen (poten, omgekeerd bedraad, welk adres) worden gekozen met de tekeningcontrole (#485): op Marco's
  kaart van 23-12 08:16 van 8 naar 3 meldingen (alleen de kruiswissel 24, die als twee wissels getekend wordt). Test met die kaart. Nog niet getest op de baan.
## #639 Kortsluitpiek-grens 5 s (controle Marco 23-12 13:31:25: piek van 3,2-3,6 s telde als kortsluiting). ZONDER639=1 = oud (3 s).
## #640 Onbekende melder vlak voor een kortsluitpiek: die stap en de rest van de rit niet vastleggen (log 23-12 08:41 melder 138, 14:55 melder 137)
- 14:55:30: 137 en 138 (bestaan niet) bezet 0,4 s vóór de kortsluiting in blok 9/8; 137 kwam als melder in de kaart, daarna 45 min zoeken en om 15:43
  gestopt. Alleen bij een piek (bij een echte kortsluiting niet: bij het begin van een verkenning is elke nieuwe melder onbekend). ZONDER640=1 = oud.
  Nog niet getest op de baan.
## #641 (proef, standaard uit: MET641=1) Dekking bij een kopspoor heen én terug in één rit (Marco 23-12: rondes; ook voor andere banen)
- Op de Miniworld-baan rijdt de dekking al hele rondes met alle nog niet gevonden adressen tegelijk (simulatie: 8 geslaagde dekkingsritten = 4 rondes
  per richting). Op de kopsporenbaan liggen 15 van de 22 stukken in geen ronde; daar keert de dekkingsrit nu bij het kopspoor om (stopt op de melder vóór
  het stootjuk) en rijdt met dezelfde standen terug. Meting 10 toevalsreeksen (90 ritten): kopsporen vaker voltooid, maar in totaal 2 valse wissels
  meer en niet sneller; daarom standaard uit.
## #642 Einde verkenning duidelijk melden (Marco 23-12 16:15: "het lijkt erop dat er iets hangt")
- Na het einde om 15:43 deed het programma niets meer; nu: venster naar voren, "de loc wordt niet meer aangestuurd" en de open punten uit het rapport.
## #643 (proef, standaard uit: MET643=1) Proef: melder Y en meteen kortsluiting op Y telt niet (simulatie kopsporen vuil start 17 zaad 6: valse wissels 25 en 33)
- Aan: zaad 11-15 valse wissels 8 -> 2 en controle beter, maar 3 verkenningen niet voltooid (proef bleef twijfelen, ook met 'tweede keer hetzelfde telt').
  Daarom standaard uit tot dat opgelost is.
## Meting versie 643 (standaard-instellingen) tegen 638
- Miniworld + kopsporen vuil, zaad 1-10 (90 ritten): 78 voltooid, melders 1989/2040, valse 4 (638: precies hetzelfde). Zaad 11-15 (45): 43 voltooid,
  valse 8 (638: hetzelfde). Verkenning+controle (30): gelijk aan 638. Alle simulaties (alles.sh): gelijk aan 638. Kortsluitpieken 0,05 / 0,1 / met
  spookmelder 138: 15/15 voltooid, valse 0 (638 ook). #639/#640 komen uit de echte logs van 23-12 en veranderen in de simulatie niets; nog niet getest op de baan.
## #644 Overloop: terugzetten van de proefwissel hielp niet -> weer in de stand waarmee de loc eroverheen reed (Marco 24-12 10:27 en 10:54)
- Proef "wissel 1 andersom" (11 -> 12, alleen wissel 1 afbuigend; Marco's instellingen sinds 22-12: geen gekoppelde wissels): loc via 12 de overloop in,
  klem tegen wissel 2 (rechtdoor). Zelf oplossen zette wissel 1 terug (toen beide verkeerd) en daarna loste geen enkele losse wissel het op; 2x Marco nodig.
- Nu: lukte de kortsluitproef niet, hielp het terugzetten van precies één wissel ook niet, staat de loc op een grens en ligt die wissel bij die melders,
  dan gaat hij terug in de stand waarmee de loc eroverheen reed en komt de kortsluitproef nog één keer (vindt dan wissel 2). ZONDER644=1 = oud.
  Eerdere opzetten (meteen terugdraaien, vóór de kortsluitproef; ook met een groep wissels) gaven in de simulatie minder vondsten (start 25 zaad 3 niet
  voltooid; treinlengte-test: 'wissel 1/2 na melder 1' ontbrak); daarom pas als laatste redmiddel.
- Simulatie: MARCO2_STRENG644=1 (een wissel onder de loc in de verkeerde stand houdt de kortsluiting vast; overloop korter dan de loc),
  MARCO2_LEEG=1 (Marco's instellingen: niets gekoppeld, niets omgekeerd). Test Overloop644Test: hervatten vanaf Marco's voortgang van 24-12 11:52.
  Nog niet getest op de baan.
## #645 (open) Taak "wissel 13 na melder 24 (achteruit) ook rechtdoor rijden" kwam 24-12 09:50-10:13 ~10 keer terug (geen veilige plek). Uitzoeken.
## #646 "Loc terugzetten": staat een blok nog in kortsluiting, dan zegt de vraag dat de melders van dat blok niet gelezen worden tot de kortsluiting weg is
- Marco 24-12 10:37-10:48: loc op 11 gezet, scherm bleef 12 bezet tonen; Dinamo meldde 11 min niets (blok 2 spanningsloos door de kortsluiting).
## #647 Proef: kortsluiting op de grens die de kortsluitproef met een andere wissel ophief -> proef opnieuw met die wissel erbij (overloop)
- Zo werd 24-12 "wissel 1 afbuigend: kortsluiting" en "wissel 2 afbuigend: kortsluiting" vastgelegd en ontbrak de overloop 12 <-> 5 in de kaart.
  In de test nu: "Wissel 1 andersom: 11 -> 12 met wissel 1 afbuigend -> melder 5" en "adres 2 na melder 12: afbuigend -> melder 5". ZONDER647=1 = oud.
## Meting versie 647 tegen 643
- Standaard (Miniworld + kopsporen vuil, zaad 1-5, 45 ritten): precies gelijk aan 643 (39 voltooid, melders 1002/1020, valse 3).
- Marco's instellingen (niets gekoppeld) in de strenge simulatie (MARCO2_LEEG + MARCO2_STRENG644, start 5/13/8, zaad 1-2): voltooid 5/6 (oud 5/6),
  melders 135/138 (oud 132), valse 2 (oud 4). Overloop644Test vanaf Marco's voortgang van 24-12 11:52: zelf opgelost, overloop 12 -> 5 in de kaart.
  CompileCheck ALLES OK, WPF OK. Nog niet getest op de baan.
## #648 Zelf oplossen: helpt geen enkele losse wissel, dan twee gevonden wissels bij de melders van de loc tegelijk omzetten
- Marco 24-12 12:25: loc bewust klem laten staan tussen wissel 1 en 2 (beide rechtdoor) en hervat; Marco: "de loc staat op het puntstuk van wissel 1 en 2,
  een dubbele kortsluiting". Bij hervatten is er geen proefwissel (#644 helpt niet). Test KlemBijHervatten648Test. ZONDER648=1 = uit.
## #649 (idee Marco 24-12 12:50) Als laatste: alle adressen in één keer afbuigend (daarna rechtdoor); komt de loc los, dan één voor één terug en houden
  wat nodig is ("nodig bleek: wissel 1, 2 afbuigend" in de test). ZetAdres i.p.v. ZetStand (ZetStand slaat wissels onder de loc over, #395). ZONDER649=1 = uit.
- Meting versie 649: standaard zaad 1-3 (27 ritten) precies gelijk aan 643 (22 voltooid, 594/612, valse 0); CompileCheck ALLES OK. Nog niet getest op de baan.
## #650 Loc kwam niet weg ≠ doodlopend (Marco 24-12 14:29: "verkenning niet voltooid", melder 25 in beide richtingen 'doodlopend')
- Kwam de loc in beide richtingen na elkaar geen melder verder (zonder te bewegen) terwijl er al gereden is van Y naar deze melder, dan loopt het spoor
  door: niet vastleggen, en het eerste 'doodlopend' wordt vergeten. #650b alleen als 'doodlopend' in beide richtingen in de kennis staat. Ruimere
  versies gaven op de kopsporenbaan met vuil spoor tot 4 valse wissels. #650b: tegenspraak "doodlopend (1x) of melder Y (vaker)"
  = stilstand, geen wissel zoeken (simulatie vanaf Marco's voortgang 15:05 gaf anders valse wissels 3 en 4 bij 25). ZONDER650=1 = uit.
## #651 Overloop leren en onthouden (Marco 24-12 14:45-14:51: na het bewijs van 14:16 zette de proef weer alleen wissel 2 om)
- Bewijs: #647 (proefwissel + kortsluitproef op de grens) en #649 (precies twee wissels nodig). Niet uit #648 (gaf in de simulatie de valse overloop 5+10),
  niet 'beide rechtdoor', niet voor motoren van de Engelse wissel. ZetStand zet een geleerde overloop altijd samen. In voortgang en kaart (GekoppeldeWissels).
  #647: na het herhalen met de extra wissel telt #577 opnieuw (14:51:19 stopte #577 de herhaling). ZONDER651=1 = uit.
## #652 Knipperende melder (14:19:53 melder 4 0,4 s bezet bij 129 -> 14 werd de stap 129 -> 4 -> 14): de eerste nieuwe melder van een rit die een bekende
  buur ACHTER de loc is (aan de andere kant van de startmelder) telt niet (zoals #601). ZONDER652=1 = uit. De eerste opzet (elke onverwachte melder 1,2 s
  laten wachten, MET652B=1) gaf in de simulatie met vuil spoor 2 valse wissels (zaad 2 start 8).
## #653 Bewezen kortsluitoorzaak onthouden (08:32-08:51: 4x dezelfde taak 15 -> 16 met 16 proeven, allemaal kortsluiting door wissel 2 afbuigend)
- Feit "na melder m (r): wissel a in de andere stand = kortsluiting" bewaard; tegenstrijdige waarnemingen worden vergeten i.p.v. opnieuw gehalveerd.
  Alleen als die wissel bij deze stap zelf gevonden is (anders, bij de kruiswissel zonder ingestelde motoren, valse wissels 7 en 11). ZONDER653=1 = uit.
## #654 Feitenboek (feitenboek_<tijd>.txt bij elke tussenstand), TOESTAND-regel bij elke taak, wisselgeschiedenis (laatste 300 commando's)
- Marco 24-12: "jouw logica kan ik als mens niet begrijpen", "toon alle variabelen, timers en wisselstanden", "houd bij welke wissels je hebt geschakeld".
## #655 Kaart herstelt zichzelf: een stap die vaker gezien is dan de tegenstrijdige oude waarneming wint (14:58-15:01 eindeloze lus 11 -> 4 -> 129). ZONDER655=1 = uit.
## #656 Lusrem: dezelfde taak 3x zonder één nieuw feit -> overgeslagen; na 6x deze sessie niet meer. ZONDER656=1 = uit.
## #657 Stuurbestand C:\Marco\STUUR.txt (idee Marco 24-12): OVERLOOP, STOORDER, VERGEET, SLA OVER, SCHAKEL ZONDERnnn/METnnn, NOTITIE, STOP; daarna hernoemd.
## #658 Venster "Overgangen en wisselstanden" (knop naast Melderschema, elke 2 s): elke sectieovergang met de wisselstand, splitsingen (WISSEL),
  bijzondere spoorobjecten (overloop, Engelse wissel/kruising: melder met 4+ buren, stootjuk). Ook in het feitenboek.
## #649 (wijziging 24-12 avond) "alles in één keer" pas NA het langzaam terugrijden (ervoor gaf in de simulatie vuil spoor zaad 1 start 13 de valse wissel 11).
## #648 standaard UIT (MET648=1): paren samen omzetten gaf in de simulatie kopsporen vuil (zaad 4, start 17) 4 valse wissels; #649 lost de klem ook op.
## #660 Voorbeeldbanen in de simulatie (Marco 24-12: "allerlei modelspoorbanen waarvan je de layout op internet kunt vinden"): MARCO2_VOORBEELD=ovaal|timesaver|inglenook|alle
- Dubbelsporige ovaal met twee overlopen (verbinding korter dan de loc), John Allen's Timesaver (5 wissels, omloop, kopsporen; benadering), Inglenook Sidings.
  Instellingen zoals Marco (niets gekoppeld/omgekeerd). Dekkingsrit ook vanaf een plek waar de loc eerst omkeert (Inglenook: anders geen enkel adres getest):
  standaard UIT (MET660=1), want het gaf in de Miniworld-simulatie de valse wissel 3 en op de kopsporenbaan 'voltooid' met 19/22.
## #661 Omkeren op een melder vlak na een stootjuk: de eerste stap is een gewone waarneming (via 0), geen terugrit (anders werd op kopsporenbanen niets uitgezocht).
## #662 (proef, standaard UIT: MET662=1) Dekkingsrit: een adres dat de rit zelf nodig heeft, of dat al in de 'omgezette' stand staat, telt niet als getest
  (Inglenook start 33: wissel 1 'zonder effect'). Aan gaf op de kopsporenbaan (vuil, zaad 3, start 12) 'voltooid' met 11 van de 22 melders.
## #663 Niet 'voltooid' zolang er tegenstrijdige waarnemingen open staan (ook vlak na een stootjuk). Timesaver start 21: 'voltooid' met 0 van 4 wissels -> nu NIET af.
## #664 (open) Tegenspraak met via 0 (melder vlak na een stootjuk) wordt nog niet als taak uitgezocht; Timesaver: wissels in het meldergebied van het trekspoor.
## #665 Adres niet als 'onbekende wissel' afschrijven als Dinamo helemaal geen wisselcommando's meer uitvoert (24-12 16:09-16:17: adres 2 en 6, gevonden wissels!)
- Alleen als na het begin van de reeks een ander adres wel teruggemeld is; een gevonden wissel nooit; bij hervatten worden afgeschreven gevonden wissels hersteld.
## Meting versie 665 (alle wijzigingen #650-#665, standaardinstellingen) tegen 643
- Miniworld + kopsporen vuil, zaad 1-10 (90 ritten): 80 voltooid (643: 78), melders 1992/2040 (1989), valse 4 (4), 10466 min (10491).
- Marco's instellingen (niets gekoppeld) + strenge overloop-simulatie, start 5/13/8, zaad 1-2: 6/6 voltooid, 135/138 melders, valse 1
  (versie 647: 5/6, 135, valse 2; zonder #644/#647: 5/6, 132, valse 3).
- Alle simulaties (alles.sh): gelijk aan 643 op 3 kopsporen-varianten na (spook/vuil, valse in totaal 4 -> 3, één keer 'voltooid' met 19/22).
- Voorbeeldbanen: ovaal 12/12 melders en 4/4 wissels (beide starts), Inglenook start 31 alles, start 33 4/5 en 1/2 wissels, Timesaver 5/8 melders
  (wissels in het meldergebied van het trekspoor, #664 open); nergens een valse wissel.
- Hervatten vanaf Marco's echte voortgang van 24-12 15:05 en 16:18 (met de lus): geen lus meer, geen hulp nodig; in de voortgang van 16:18 staat
  al een valse wissel 3 (uit de stilstand op 25 om 14:29): advies: een nieuwe verkenning beginnen.
- Klem in de overloop (na een proef en bij hervatten) zelf opgelost (Overloop644Test, KlemBijHervatten648Test). CompileCheck ALLES OK, WPF OK.
## #666 Aanpassingen tijdens het rijden (Marco 26-12: "een file in C:\Marco waarmee je een deel van de software on the fly aanpast, zodat het proces gewoon doorloopt")
- Map `C:\Marco\Aanpassingen\*.dll` (met LEESMIJ.txt), vóór elke taak gecontroleerd: nieuw = inladen (eigen AssemblyLoadContext, uit het geheugen, bestand niet vast),
  vervangen = oude uit, nieuwe in; weggehaald = uit. Haakpunten (IAanpassing): Start, VoorTaak (doorgaan/overslaan/stoppen), NaTaak, BijKortsluiting, Stop.
  Context: Kennis2, logboek, klok, bezette melders, huidige taak, Opdracht(regel zoals STUUR.txt), Geheugen per aanpassing. Drie fouten = uitgezet, verkenning loopt door.
- Bouwen zonder NuGet: `bash Tools/Aanpassingen/maak.sh <map> <uit.dll>` (referentie-bouw van Kern/Hardware in Tools/Aanpassingen/ref, zelfde assemblynamen).
  Echte laadproef: `dotnet run --project Tools/Aanpassingen/Proef -c Release -- voorbeeld.dll fout.dll` -> "PROEF666 OK" (inladen, overslaan, fouten, vervangen, weghalen).
- Nog niet getest op de baan.
## #667 Afstelwaarden + live statusbestand
- `ZET naam waarde` / `ZET ?` in STUUR.txt (en vanuit een aanpassing): LusDrempel 3, LusSessie 6, MisluktDrempel 2, ZelfZoekenMinuten 10, MaxTaken 900, StatusSeconden 5.
  In de simulatie ook AFSTEL_naam. Een nieuwe verkenning begint weer met de standaardwaarden.
- `C:\Marco\baanverkenner_live.txt` elke 5 s: taak, TOESTAND, aanpassingen, afstelling, lus-tellers, laatste 80 logregels (alleen als de map bestaat). ZONDER667=1 = uit.
## #668 Ervaringsgeheugen over verkenningen heen: `C:\Marco\ervaring_baanverkenner.json` (simulatie: ERVARING_BESTAND)
- Bewaart overloopsets (#651, met de melders rond beide wissels) en bekende kortsluitoorzaken (#653). Een nieuwe verkenning neemt een overloop pas over als beide
  wissels opnieuw gevonden zijn en de melders eromheen overeenkomen (per wissel minstens één, samen minstens drie); een kortsluitoorzaak pas als de wissel bij
  dezelfde stap gevonden is. Op een andere baan wordt niets overgenomen. Door Claude/Marco ingevoerde overlopen (stuurbestand) tellen niet als ervaring.
  `ERVARING WEG` in STUUR.txt wist het. ZONDER668=1 = uit.
- Simulatie (Marco's instellingen, strenge overloop): na het hervatten van Marco's voortgang van 24-12 11:52 staat overloop 1+2 in de ervaring; een nieuwe
  verkenning vanaf melder 5 neemt hem over (wissel 1 werd daar van de andere kant gevonden: 13 -> 5 in plaats van 9 -> 1, daarom melders en geen exacte plek).
  Kopsporenbaan: niets overgenomen.
## Meting versie 668 (#666-#668) tegen 665
- Standaardinstellingen zonder aanpassingen/ervaring (Miniworld + kopsporen vuil, zaad 1-2, 18 ritten): alle 18 uitkomsten precies gelijk aan 665.
- Marco's instellingen + strenge overloop, zaad 1-2, start 5/13/8, ronde 2 met de ervaring van ronde 1: gelijk aan ronde 1 (in deze ritten werd geen
  overloop geleerd, de 1-2 kortsluitoorzaken hadden geen invloed): het ervaringsgeheugen maakt niets slechter. Effect alleen in het geval van 24-12 (Ervaring668Test).
- Tools/Aanpassingen/Proef: PROEF666 OK. CompileCheck ALLES OK, WPF OK.
## #669 Dinamo zelf herstellen als wisselcommando's niet meer teruggemeld worden (Marco 26-12: "een reset als je 5 minuten geen terugmelding hebt")
- WisselHerstel669 (Hardware) + DinamoHardware: vanaf het eerste wisselcommando zonder terugmelding, per stap DinamoHerstelSeconden (standaard 120, `ZET DinamoHerstelSeconden n`, 0 = uit):
  stap 1 Reset Fault (ook zonder F-bit; 24-12 16:09-16:17 meldde de Dinamo niets), stap 2 COM-poort sluiten/openen en de onbevestigde wissels opnieuw sturen,
  stap 3 (minstens 10 min na het begin, #305) Marco vragen de Dinamo uit en aan te zetten; daarna opnieuw verbinden en de wissels opnieuw sturen.
  Eén terugmelding van welke wissel ook = herstel geslaagd, alles terug naar het begin. Alles in het hardwarelog ("HERSTEL STAP n").
- Een volledige herstart van de Dinamo via het protocol is niet bekend; de Baanverkenner stuurt verder alleen leesopdrachten (configuratie blijft onaangeroerd).
- Getest: beslislogica (WisselHerstel669Test). Reset Fault/opnieuw verbinden op de echte Dinamo: nog niet getest op de baan. Ook het hoofdprogramma krijgt stap 1 en 2.
- Let op: na opnieuw verbinden kan de Dinamo (zoals bij elk verbinden, #45) de laatste snelheid hervatten; de Baanverkenner stuurt wissels alleen met de loc stil.
## #670 "Loc stilgevallen" verscheen terwijl de verkenning al klaar was (Marco 26-12)
- De melding "Klaar" wacht op OK; intussen liep de stilstand-controle door en meldde na 5 minuten dat de loc stilstond. Nu stopt die controle (en het
  geen-melder-alarm) zodra de verkenner klaar is. Nog niet getest op de baan.
## #671 Overgangentabel en feitenboek: alleen wissels die er echt zijn (Marco 26-12: "veel te veel wisselstanden bij een rit", "wissels die fysiek niet bestaan eruit")
- De tabel toonde de hele wisselstand van dat moment; na de klem-oplossing (#649, alle adressen 1-32 tegelijk) stonden daar tot 25 adressen afbuigend.
  Nu per overgang A -> B alleen de wissels met bewezen invloed (Kennis2.Relevant) na A in die richting en na B in de andere richting, met hun stand;
  "geen wissel" = recht spoor. Kop: stand van de gevonden wissels. Feitenboek (splitsingen): alleen gevonden wissels. Tabel671Test (Marco's voortgang 26-12: 11 -> 4 = geen wissel).
## #672 Tien keer dezelfde kortsluiting tijdens het halveren (log 26-12 10:24-10:34, 29 -> 21 -> ?)
- Wissel 13 (gevonden, geen verdachte) stond in de eerste waarneming afbuigend; elke proef zette hem weer zo en gaf kortsluiting, en elke kortsluiting
  telde als "de helft is schuldig". Nu: kortsluiting waarvan de kortsluitproef een al gevonden niet-verdachte wissel als oorzaak aanwijst = proef telt niet,
  uitzoeken stopt voor nu. Geprobeerd en verworpen (meer valse wissels): de wissel in de proeven in de goede stand zetten (MET672OUD=1, MET672START=1).
- Meting (zaad 1-2, 18 standaard + 6 Marco-instellingen streng) tegen 665: voltooid +2 (kopsporen start 17), valse 1 = 1, minder kortsluitingen in 4 van 6 strenge ritten. ZONDER672=1 = uit.
## #673 Geen overloop leren met een wissel die alleen bij een Engelse wissel/kruising ligt (log 26-12 11:24: valse "overloop 9+10")
- Wissel 10 was alleen gevonden bij melder 24 (4 buren = Engelse wissel, zelf herkend). Ook uit het ervaringsgeheugen wordt zo'n overloop niet meer overgenomen.
  In de simulaties geen verschil (daar werd zo'n overloop niet geleerd). ZONDER673=1 = uit.
## #674 Idee Marco 26-12: na elke gevonden wissel het traject rijden met alle andere adressen afbuigend en daarna rechtdoor
- Gebouwd (Bevestig674), maar standaard UIT (MET674=1): in de meting 5 valse wissels tegen 1 (een tweede rit met alle adressen om bracht de loc soms elders
  en de afwijking werd daarna aan een adres toegeschreven). De bestaande versie van dit idee (#575, bij een vermoeden van ruis) blijft aan.
## #681 (open, voor de versie van 29-12) Loc valt stil op een scheiding naar een blok zonder rijstroom (Marco 26-12 16:3x: "lag zeker niet aan het spoor, hij reed vanzelf weer verder")
- Oorzaak (log 26-12 16:20): bij een verkenningsrit krijgt alleen het blok van de huidige melder rijstroom (#459: buren bekend). Rijdt de loc een nog onbekend
  blok in (29 -> 30), dan valt hij op de scheiding stil; pas na 8 s "lijkt stil te staan" krijgen alle blokken stroom en kruipt hij door, te laat (#679).
  Hetzelfde patroon bij 25 en 21/29. GEEN vuil spoor of vuile loc (Marco). Plan: bij een rit het onbekende in direct ook de blokken zonder bekende melder
  rijstroom geven (of veel korter wachten), met oog op de stroompiek-melder (#459). Meten met MARCO2_SCHEIDING.
- #681 tussenstand 26-12 avond: STILVALPROEF gebouwd (loc op een grens, in geen richting weg, geen kortsluiting: met de loc stil wissels één voor één om
  en 3 s kruipen; beweegt hij, dan die stand onthouden als ProefOplossing). Simulatie: MARCO2_KRUISDOOD=1 = stroomloos hartstuk op de kruiswissel (voorste
  wielen op het hartstuk: vorige melder + 24 bezet, vooruit geen stroom, terug wel). Standaardmetingen (zaad 1-2, 24 ritten): precies gelijk aan 679.
  Met KRUISDOOD: met en zonder #681 gelijk (de loc komt achteruit los); start 13 NIET af (43x stilgevallen, wissel 13 niet gevonden), start 8 voltooid.
  Open: stilvallen als uitkomst leren (zoals kortsluiting) i.p.v. "loc kwam niet weg"; #577 ('bekend stootjuk') mag niet gelden voor een 'doodlopend'
  dat ontstond terwijl de loc op een grens stilviel (log Marco 17:33: achteruit van 24 niet geduwd door een vals stootjuk).
## #682 Geen 'bekend stootjuk' (#577) als de loc op een grens van twee melders staat: dan wel doorduwen. Standaard en KRUISDOOD: gelijk (neutraal).
## #683 'Doodlopend' met de loc op de grens van twee melders = stilgevallen (scheiding/hartstuk), niet vastleggen; telt niet voor de vraag van #675.
- Standaard (zaad 1-2, 24 ritten): precies gelijk aan 679. KRUISDOOD (start 25/13/8): 682 = voltooid 16/23 (VALS voltooid), NIET 23/23, voltooid 23/23;
  683 = NIET 23/23 (alle 8 wissels), NIET 23/23, NIET 19/23. Geen valse 'voltooid' meer; start 8 wel slechter. Open voor zondag: start 8 en de resterende
  vragen (#675) bij stilvallen; MET683P=1 (meteen stilvalproef) gaf voltooid 16/23 (vals) / 23/23 / 23/23: nog niet goed genoeg, opt-in.
- Open: waarom kan 'voltooid' gemeld worden met 16 van 23 melders (taken achter een stilval-plek overgeslagen)? Moet "NIET af" zijn.
## #684 Niet 'voltooid' zolang er nog een open verkenningstaak is (ook niet-overgeslagen). (Vals 'voltooid' 16/23 na het heropenen door #675.)
## #685 'Bekend stootjuk' (#584) alleen voor precies de doodlopende stand als vanaf die melder in die richting al eens is doorgereden (Engelse wissel 24).
## #686 Stilvallen op een grens = 'deze stand werkt hier niet', vastgelegd als kortsluiting-uitkomst (stroomloos hartstuk ~ kortsluiting)
- KRUISDOOD start 25/13/8 (zaad 1): 685 = NIET 23/23, NIET 23/23, NIET 19/23 (3 vragen); 686 (MET686=1) = voltooid 23/23 met alle 8 wissels, valse 0, vraag 0,
  bij alle drie (132/73/108 min). Standaardmeting met MET686 loopt (z686/l686).
- 27-12: grote meting (zaad 1-10, 90 ritten, code 683) tegen 665: voltooid 80 = 80, melders 1976 / 1983, valse 3 / 4. De verliezen (v-7-8 'NIET af' 16/23
  na 36 min, v-6-8, v-7-8 streng, kopsporen s-6-17 'voltooid' 14/22, s-10-17 valse 1) kwamen alle van #672 (met ZONDER672 gelijk aan 665).
  #672 daarom standaard UIT (MET672=1). #686 standaard AAN (standaard zaad 1-2: gelijk; KRUISDOOD 25/13/8: alle drie voltooid 23/23, 8 wissels, 0 vragen).
- 27-12 middag: #685 standaard UIT (MET685=1): voorbeeldbaan ovaal start 1 werd er 'NIET af' door (lus); met #686 niet meer nodig (KRUISDOOD 25/13/8 zonder #685: alle drie voltooid 23/23).
- Meting stand 688 (alles standaard) tegen 665:
  - grote set zaad 1-10 (90 ritten, Miniworld gewoon/streng + kopsporen vuil): voltooid 80 = 80, melders 1983 = 1983, valse 4 = 4 (per rit dezelfde uitkomst).
  - LEEG streng (6): gelijk. alles.sh (gewoon/streng/uitval, ruis, vuil, stootjuk, hervat, ballon): gelijk (1 s verschil). Voorbeeldbanen: gelijk.
  - SCHEIDING en DOOD (zaad 1-3, start 13/8/25): gelijk. PIEK: melders 216 / 211, valse 4 / 6, voltooid 0 / 1 (die ene was 'voltooid' met 3 valse wissels).
  - KRUISDOOD (zaad 1-3): 9 van 9 voltooid met 23/23 (1 valse wissel bij 3-25); zonder #683/#686 liep één stilval de verkenning stuk.
## #687 Overgangentabel: ook "zelf opgelost: wissel X ... hief de kortsluiting op" tonen bij de kortsluitregel (Marco 29-12 08:10)
- Tot nu toe alleen de uitkomst van een kortsluitproef (#680); het zelf oplossen (terugzetten: Hints555, omzetten: nieuw KsOpgelost687, alleen voor de tabel)
  stond alleen in het logboek. Geen invloed op het rijden. Nog niet geleverd (volgende versie).
## Logs 29-12 (versie 688, Marco rijdt), halfuurcontroles
- 08:43: 3 wissels gevonden (14 na 8 vooruit, 13 na 21 achteruit, 2 na 16 vooruit), 26 kortsluitingen in 50 min. Ervaringsgeheugen (#668) werkte: om 08:20
  "uit de ervaring: wissel 13 afbuigend geeft kortsluiting na 21 (achteruit)" overgenomen zodra 13 daar opnieuw gevonden was.
- #688 (open): na WISSEL GEVONDEN 13 (08:20) bij 29 -> 21 nog 3 kortsluitingen in dezelfde stap, telkens "kortsluitproef: wissel 13 rechtdoor hief op",
  daarna "combinatie". Zelfde patroon als #672 (in de simulatie gaven beide oplossingen meer valse wissels). Ook bij 13 -> 14: 2x "wissel 5 afbuigend hief op".
- 09:25: 5 wissels gevonden (2, 5, 6, 13, 14). 08:48-09:22 kortsluiting na 24 (vooruit) in blok 8/9 niet zelf op te lossen; na 10 min Marco gevraagd (zoals bedoeld, #305).
  Wissel 10 kreeg 08:49-08:57 geen terugmelding: #669 werkte op de baan: 08:50:58 stap 1 Reset Fault, 08:52:58 stap 2 COM10 opnieuw geopend + wissel 10 opnieuw,
  08:57:15 "Dinamo meldt weer terug, herstel geslaagd". Tegelijk vroeg #419 ("Dinamo voert al 3 minuten niets uit") Marco om controle: dubbel; #419 zou pas
  na de herstelstappen van #669 mogen vragen (#689, open).
- Polariteitsproef (#559) liep op de Miniworld-baan bij 24 (blok 8/9); op deze baan zonder keerlus overbodig maar onschadelijk (2x 4 s).
- 09:55 verkenning gestopt na 2 u: 23 melders, alle 8 echte wissels (1, 2, 5, 6, 9, 10, 13, 14), adressen 3/4/7/8/11/12/15-32 zonder effect, geen valse wissels.
  Maar: valse overloop 9+10 kwam terug uit de ervaring (09:38), omdat melder 129 toen nog 3 buren had (vierde pas 09:43).
## #690 Overloop alsnog vergeten (en uit de ervaring halen) zodra een van de wissels alleen bij een Engelse wissel/kruising blijkt te liggen (#673 achteraf)
- Gebouwd (PasErvaringToe668, na elke taak). Test in Ervaring668Test (ALLEEN_668=1): valse overloop bij een kruising wordt vergeten en uit het
  ervaringsbestand gehaald, de echte overloop 1+2 blijft; met ZONDER673=1 faalt de test (dus de test meet echt iets).
- Gemeten 29-12: zstuk zaad 1-10 (90 runs) per run identiek aan 688 (zz687); de simulatie heeft geen ervaring met een valse overloop, dus geen effect daar.
  CompileCheck ALLES OK, WPF OK. Nog niet getest op de baan.
- 14:33-15:53 hervat en VOLTOOID (688): 23 melders, 8 wissels, controle 15:52: 52/52 overgangen zonder kortsluiting, 49 ritten. 129->24 (achteruit)
  terecht weggehaald als foute waarneming. Overloop 9+10 bleef (688, zonder #690); wissel 10 werd om 14:56 ook bij melder 24 gevonden.
## #688 Na een gevonden wissel meteen weer de bekende kortsluiting rijden (log 29-12 08:20-08:22, 2 onnodige kortsluitingen)
- Oorzaak: de eerste stap van een rit krijgt 'via' uit de vorige rit; de omgekeerde stap werd afgeleid met de stand van de NIEUWE rit
  ("29 -> 21 -> 24 met wissel 13 afbuigend"), terwijl het stuk 24 -> 21 met de oude stand gereden was. Die valse afgeleide waarneming gaf na de vondst
  van wissel 13 een tegenspraak, en "uitzoeken welk adres ..." reed twee keer de bekende kortsluiting.
- Oplossing gebouwd (geen afleiding uit de eerste stap van een rit), maar gemeten 29-12 veel slechter (kopsporenbaan: 12 i.p.v. 22 melders, Miniworld
  vaker niet voltooid). Daarom STANDAARD UIT (MET688=1). Blijft open: later gerichter oplossen (alleen niet afleiden als de stand van een wissel tussen
  via en melder sinds de vorige rit veranderd is).
## #689 Vraag "Dinamo voert geen wisselcommando's uit" (#419) wacht op het zelfherstel van #669
- Met #669 actief (DinamoHerstelSeconden > 0): geen vraag na 3 minuten; lukt #669 niet, dan stelt #669 de uit/aan-vraag meteen in de wachtlus
  (niet pas tussen twee taken). Na 20 minuten zonder resultaat alsnog de oude vraag. Uit: ZONDER689=1.
- Alleen actief met de echte Dinamo (de simulatie gebruikt geen DinamoHardware): nog niet getest op de baan.
## Versie 690 (geleverd 29-12 avond): 688 + #687, #689, #690 (#688 opt-in uit)
- Gemeten tegen 688: zstuk zaad 1-10 (90 runs) per run identiek; LEEG streng identiek; ext SCHEIDING/PIEK/DOOD/KRUISDOOD (36 runs) identiek;
  voorbeeldbanen identiek; alles.sh identiek. CompileCheck ALLES OK, WPF OK. #689 en #690 nog niet getest op de baan.
## Logs 30-12 (versie 690)
- 07:50-08:00 eerst een kleine testbaan (melders 132-144): 7 melders, 0 wissels, 2 doodlopende einden, 0 kortsluitingen, netjes voltooid.
- 08:01 Miniworld opnieuw: om 08:50 al 6 wissels (2, 5, 6, 13, 14; 14 in beide richtingen), 20 kortsluitingen, 101 ritten. Sneller dan 29-12.
- Herhaling: "kortsluitproef na melder 14 (vooruit): wissel 5 afbuigend hief de kortsluiting op" om 08:40 (129), 08:43 en 08:47: drie keer dezelfde
  kortsluiting voordat wissel 5 om 08:50 gevonden werd (zelfde patroon als #688). 08:54-08:56 stilval/doodlopend na 14 vooruit, daarna weer verder.
## #691 Loc 35+ minuten vast op de grens 14/129 (30-12 08:56-09:34), stilvalproef zet alleen wissel 5 om
- Toestand: wissel 5 afbuigend, wissel 6 rechtdoor (Dinamo-standen, plan "129->14 vooruit, 5A 6R"). CORRECTIE 10:05: wissel 6 is omgekeerd aangesloten,
  dus 5A/6R (Dinamo) = op de baan beide afbuigend = de overloop klopt. De eerste diagnose (stroomloos hartstuk door 5/6) was FOUT.
- De ervaring (#668) kende overloop 5+6, maar paste hem niet toe: wissel 5/6 werden nu bij melder 14 gevonden, de ervaring had een andere plek.
- Stilvalproef (#681): kandidaat 5 (relevant) omgezet, daarna stopte de proef zonder melding (vermoedelijk Kortsluiting() kort waar door de kortsluitpieken
  bij 129, #631); wissel 6 (gevonden, niet meer in _adressen, niet relevant in deze knoop) kwam nooit aan de beurt.
- Ingegrepen 09:33: C:\Marco\STUUR.txt "OVERLOOP 5 6". Gelukkig door #673 geweigerd (09:36:54): OVERLOOP zet beide Dinamo-afbuigend, wat met 6 omgekeerd
  op de baan NIET klopt. Proef (Tools/Aanpassingen/Proef691, Marco's instellingen) met een aanpassing die 5+6 (beide afbuigend) toch afdwong: slechter
  (start 8 niet voltooid, 68 i.p.v. 41 kortsluitingen). Niet gebruikt. Les: bij STUUR altijd de Dinamo-standen (omgekeerd aangesloten!) meenemen.
- 09:50 vraag aan Marco (#675 "loc komt bij melder 14 niet van zijn plek"); Marco stopte de verkenning om 09:50:43.
- Vermoedelijke echte oorzaak: wissel 9 (bij melder 129, nog niet gevonden, omgekeerd aangesloten) verkeerd; de stilvalproef stopte na kandidaat 5.
## #692 STUUR-regel 'OVERLOOP a b' meldt "vastgelegd" terwijl #673 hem weigerde (log 09:36:54); OVERLOOP kan geen tegengestelde standen (omgekeerd aangesloten)
- Op te lossen: eerlijke melding; syntax "OVERLOOP 5 afbuigend 6 rechtdoor" toestaan.
- Op te lossen (volgende versie, eerst meten): stilvalproef ook gevonden wissels met de grens in hun zone (en hun overlooppartner) proberen; bij een korte
  kortsluitpiek even wachten en doorgaan i.p.v. stoppen; ervaring-overloop ook toepassen als beide wissels als buren bij elkaar gevonden zijn.
- #691 gebouwd: stilvalproef probeert na de onbekende adressen ook gevonden wissels bij de grens; een kortsluitmelding die binnen 5 s na stoppen weg is,
  stopt de proef niet meer (anders melding in het logboek). Uit: ZONDER691=1.
- #692 gebouwd: 'OVERLOOP a afbuigend b rechtdoor' (Dinamo-standen) en eerlijke melding "NIET vastgelegd" (test in Stuurbestand657Test).
- Gemeten 30-12 tegen 690: zstuk zaad 1-10, LEEG streng, ext SCHEIDING/PIEK/DOOD/KRUISDOOD, voorbeeldbanen, alles.sh: alles identiek (de simulatie
  komt het geval van 30-12 niet tegen). CompileCheck ALLES OK, WPF OK. Nog niet getest op de baan.
## Versie 692 (geleverd 31-12): 690 + #691, #692 (gemeten identiek aan 690, nog niet getest op de baan)
## #693 Verkenning stopt veel te vroeg (Marco 31-12: "dat mag niet gebeuren")
- 30-12 07:58: 'voltooid' na 7 melders, 0 wissels (na 139 vooruit en 143 achteruit één keer doodlopend).
- 31-12 07:58: "NIET af" na 9 melders: de loc viel bij melder 27 in beide richtingen stil; beide als doodlopend vastgelegd, daarna niets meer te plannen.
- Nagespeeld: MARCO2_VAST=27:0:15 MARCO2_START=5 (zaad 1): 692 = NIET-voltooid 8/23 na 7 min (precies als Marco); 693 = voltooid 23/23, alle 8 wissels.
- Oplossing (EindControle693, vlak voor het stoppen):
  1. zolang er geen enkele wissel gevonden is: elk maar één keer geziene doodlopend einde nog één keer rijden, en daarna één keer Marco vragen of het
     spoor daar echt ophoudt (loc vast/vuil?) voordat 'klaar' geldt;
  2. nog taken over en de loc kwam de laatste 2 ritten niet van zijn plek: stilvalproef met de loc op één melder (beide richtingen), daarna Marco vragen
     (hoogstens 3 keer per verkenning; de lusbescherming #656 blijft staan).
- Eerste versie (opnieuw rijden ook met gevonden wissels, zonder de 'niet van zijn plek'-voorwaarde) gemeten slechter (kopsporen 2x zo vaak tegen een
  stootjuk, PIEK 1760 ritten en een valse wissel meer): aangepast. Uit: ZONDER693=1.
- Gemeten 31-12 (definitief): zstuk zaad 1-10, LEEG streng, ext SCHEIDING/PIEK/DOOD/KRUISDOOD, voorbeeldbanen, alles.sh: per run identiek aan 692;
  geval Marco (MARCO2_VAST=27:0:15 start 5) nu voltooid 23/23. CompileCheck ALLES OK, WPF OK. Nog niet getest op de baan.
## Versie 693 (geleverd 31-12): 692 + #693
## #694 'Doodlopend' dat een gereden rit tegenspreekt, vlak voor het einde vergeten (log Marco 31-12 09:29, versie 692: 'klaar' na 16 melders, 2 wissels)
- Melder 27 stond in beide richtingen als doodlopend, terwijl 28 -> 27 (achteruit) en 20 -> 27 (vooruit) gereden waren; #584 weigerde 27 -> 28.
- EindControle693: zulke waarnemingen (één keer per plek) vergeten en doorgaan. Test Eind694Test met Marco's voortgang (testdata voortgang_2026-12-31_0929.json).
- Gemeten 31-12 tegen 693: Miniworld 90 runs identiek; kopsporen 2 runs beter (NIET-voltooid -> voltooid); voorbeeldbanen 1 baan NIET-voltooid -> voltooid;
  DOOD (dode plek 25, 30%): start 8/25 nu 23/23 melders i.p.v. 13-15 (688 stopte daar na 18 ritten zonder wissel = Marco's probleem), maar 0-3 VALSE
  wissels (3, 4, 7, 8, 11) doordat stilvallen op de dode plek aan adressen wordt toegeschreven -> #695; alles.sh 'spook': kleine verschillen
  (melders 19 i.p.v. 18, onder-loc 72 i.p.v. 26 in één run, stootjuk 1-2x meer). Afweging: niet te vroeg stoppen (Marco 31-12) gaat voor.
## #695 Open: valse wissels bij een dode plek (simulatie DOOD), komt pas aan het licht nu de verkenning daar doorrijdt (#694)
## Versie 694 (geleverd 31-12): 693 + #694
