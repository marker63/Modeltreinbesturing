# Afspraken voor Claude in dit project (Modeltreinbesturing, Marco - Miniworld Rotterdam)

Lees bij elke nieuwe sessie eerst: `Modeltreinbesturing/BUGS.md` (genummerd, geen bug twee keer
oplossen), `Modeltreinbesturing/KRUISWISSEL.md` (wat vaststaat over de kruiswissel 13/10 en wat
niet) en `Modeltreinbesturing/BLOKKENSCHEMA.md`.

## Vaste afspraken van Marco
- Altijd Nederlands, consistent (geen Spaanse/andere woorden ertussen).
- Alle bugs en dingen die problemen kunnen geven direct oplossen, niet laten liggen. Genummerd in BUGS.md.
- De bedrading van de baan hoeft niet gecontroleerd te worden (rijdt al jaren perfect met Koploper).
- Eerst zelf zo veel mogelijk testen/simuleren voordat Marco er tijd aan besteedt. Wat niet getest
  kon worden altijd expliciet "nog niet getest op de baan" noemen.
- Nieuw blok op de baan toevoegen = in dezelfde ronde ook seinen en dienst bijwerken.
- Wisselstanden/kruiswissel-standen en rijrichtingen die Marco heeft vastgesteld nooit overschrijven
  of "spiegelen"; bij twijfel vragen. Eerder vastgestelde gegevens altijd opzoeken en meenemen.
- Wissel van de samengevoegde kant (puntzijde) bereden: omzetten lost een kortsluiting NIET op. Wissel vanaf een gesplitste tak richting de samenvoeging bereden: omzetten kan de kortsluiting juist opheffen. Bij een kortsluiting daarom eerst die wissels omzetten (BUG #169).
- Rijrichting (vooruit/achteruit) per overgang A -> B staat in `BlokRelatie.RijrichtingVooruit` (BUG #49).
- Hardware: Dinamo op COM10, 19200, odd parity. Sessielogs staan automatisch in
  `%AppData%\Modeltreinbesturing\Logs`.
- Levering: commit + push, sync project2, zip (bin/obj/.git uitgesloten) naar Marco sturen.
  De zip ALTIJD ook zelf in `C:\Marco` op Marco's pc zetten (device_commit_files, map via device_request_folder_access), naam
  `Modeltreinbesturing_<bugnummer>.zip` (Marco 3-12 09:38: "voortaan weer automatisch in de bekende directory").
- Commitberichten eindigen met de Co-Authored-By/Claude-Session regels.
- Compile-controle zonder NuGet: `dotnet run --project Tools/CompileCheck` (dotnet-sdk-8.0 via apt) draait de
  regressietests op Kern/Hardware/importers met stubs.
- WPF-compilecontrole (BUG #466, Marco 30-11 15:42 na buildfout CS0103): vóór ELKE levering `bash Tools/WpfCheck/controleer.sh` (moet "WPF OK" geven).
  Compileert Modeltreinbesturing en Baanverkenner (alle .xaml.cs, x:Name-velden, event-handlers uit de XAML) tegen de WPF-referentiebestanden in
  /home/claude/wpfref. Ontbreken die (nieuwe container): opnieuw ophalen van Marco's pc uit
  `C:\Program Files\dotnet\packs\Microsoft.WindowsDesktop.App.Ref\8.0.34\ref\net8.0\*.dll` (toegang is al gegeven). Bindingen/stijlen in XAML
  worden niet gecontroleerd.
- Wisselstanden gelden in beide richtingen (Marco 17-10): staat 5→12 vast met wissel 2 (en 1) afbuigend, dan moet 12→5 dezelfde stand krijgen, ook in blokkenschema en wisselstraten. Staat als open punt in BUGS.md; in de volgende versie meenemen.
- Fysiek ontdekt/niet ontdekt (Marco 18-10): wissels 3, 4, 7, 8, 11 en 12 bestaan op de baan niet (niet ontdekt). Dit is ALLEEN kennis om logs en rapporten beter te analyseren: nooit hard coderen of uit de kaart/instellingen verwijderen, het programma moet zelflerend blijven. Een vondst voor zo'n adres is dus een aanwijzing voor een valse vondst (zoals #210), geen reden om het adres uit te sluiten.
- Instellingen die uit de logs/waarnemingen volgen (Marco 18-10 15:01): niet aan Marco vragen om ze in te vullen, maar zelf als eenmalige aanpassing toevoegen in `Baanverkenner.Kern/EenmaligeAanpassingen.cs` (vaste sleutel, één keer per instellingenbestand, Marco kan het daarna in het scherm terugdraaien). Blijkt er later een fout, dan op dezelfde manier een nieuwe eenmalige aanpassing. Bekend: wissel 6 is omgekeerd aangesloten (Dinamo 'afbuigend' = baan rechtdoor).
- Overloopset (Marco 20-10 18:32): wissel 5 en 6 staan op de baan altijd dezelfde stand (eenmalige aanpassing "259-overloop-5-6", instelling Gekoppelde wissels 5+6). Wissel 6 is omgekeerd aangesloten: zelfde stand op de baan = tegenovergesteld Dinamo-commando. Altijd fysiek (baan) en softwarematig (Dinamo) uit elkaar houden.
- Testloc (Marco 21-10 17:17): de loc is NIET langer dan een melder. Twee melders bezet = loc staat op de grens van twee secties (vaak met een draaistel bij een wissel).
- Zelflerend, eerst zelf oplossen (Marco 25-10 10:05): het programma zoekt zelf uit hoe wissels moeten staan en hoe kortsluitingen (niet door ontsporing) op te lossen. Geen vragen om de loc terug te zetten of om toestemming; pas als het na 10 minuten zelf zoeken niet gelukt is een actie van Marco vragen (BUG #305). Ook Claude stelt Marco geen vragen over wisselstanden.
- Simulatie met Marco's echte aansluiting (nachtwerk 25/26-10): `MiniworldBaan.EchteAansluiting` (overloopsets 5+6 en 2+1, wissel 6 en 9 omgekeerd, rondje 1-9-10; geen keerlus, Marco 17-11) met Marco's instellingen. Elke fix eerst meten met `MARCO=1 dotnet run --project Tools/CompileCheck` (varianten gewoon, streng, uitval, realistisch = Dinamo voert tijdens een kortsluiting de helft van de wisselcommando's niet uit, vertraagd/vertraagd6 = Dinamo voert elk datagram als aparte puls uit, #352) en `MARCO_HERVAT=1` (stoppen en hervatten). Kerngetallen: voltooid, valse wissels 0, onder-loc (wissel omgezet met de loc erop) 0, gebruiker 0. Niet meer alleen op de oude simulaties vertrouwen: die hadden een aansluiting die niet klopte met de baan.

- Commentaar (Marco 26-10 09:10): bij elke volgende release netjes Nederlands commentaar in de code zetten, zodat Marco zelf kan zien waar elk stukje voor dient. Per methode/blok eerst kort WAT het doet en WAAROM (in gewone woorden), daarna pas de bug-geschiedenis. Bestaande code die in een release wordt aangeraakt ook zo aanvullen.
- Dinamo-wachtrij (26-10, BUG #352): een terugmelding = de puls is gegeven (specificatie). Elk verstuurd wisseldatagram is een aparte puls; meer datagrammen = achterstand van minuten. Bij rare toeschrijvingen of kortsluitingen altijd eerst in het hardwarelog de tijd tussen commando en terugmelding bekijken.
- Baanverkenner module 2 (Marco 27-10, optie 7 in het scherm): `Baanverkenner.Kern/Module2/` (BaanVerkenner2 + Kennis2). Eén bron van waarheid (gereden stappen), de baankaart wordt daaruit opgebouwd; zelfde kaartformaat als module 1. Een hervatting gebruikt altijd de module waarmee de verkenning begon (VerkenStatus.Module). Meten: `MARCO2=1` (MARCO2_VARIANT gewoon,streng,realistisch,vertraagd,uitval) en `MARCO2_HERVAT=1` (+`MARCO2_HERVAT_REALISTISCH=1`). Kerngetallen: voltooid, melders 23/23, valse 0, onder-loc 0, gebruiker 0, zonder-effect [3,4,7,8,11,12]. Extra (#421): `MARCO2_RUIS=1` = ruis zoals in de hardwarelogs (melder 268, soms gemiste 24/129), `MARCO2_SCHEIDING=1` = sectiescheidingen. `MARCO2_PIEK=1` (#459) = stroompiek-melder 268 bij rijstroom op alle blokken (zoals hardwarelog 30-11); `MARCO2_ZONDER459=1` zet de herkenning uit ter vergelijking. MARCO2_HERVAT alleen zonder MARCO2. Bij elke wijziging aan module 1 blijven ook de module 1-metingen gelden (niet slechter dan de vorige versie: vergelijk met `git archive HEAD` in een aparte map).
- Kortsluitproef (Marco 14-11 09:18, BUG #414): bij een kortsluiting mogen wissels omgezet worden terwijl de loc stilstaat, ook vlak bij/op de wissel (3x herhalen ter bevestiging). Het kerngetal onder-loc telt die herhalingen mee; let bij metingen op onder-loc buiten de kortsluitproef.
- Baan (Marco 17-11 08:15): er zit GEEN keerlus in de baan (de loc draait nooit om, ook #390). Melder 129 bestaat uit de twee wissels 6 en 9. Vanuit 14 bereik je de kruiswissel (24) direct op de ene poot met wissel 5 rechtdoor, en de andere poot via 129 met wissel 5 (+6) afbuigend en wissel 9 op de baan afbuigend (Dinamo rechtdoor, omgekeerd). Melder 268 bestaat niet (meermaals bevestigd, niet opnieuw vragen); alleen kennis voor de analyse, niet hard coderen.
- Blokken (Marco 29-11 18:32): in één blok mogen NOOIT meerdere locs tegelijk staan; er kan dus nooit een analoge en een digitale (DCC) loc samen in één blok zijn. Elk ontwerp (analoog rijden, ijken, dienst) gaat daarvan uit.
- Kopsporen/stootjukken (Marco 17-12, BUG #583): `MARCO2_STOOTJUK=1` (MARCO2_STOOTJUK_VARIANT gewoon,knipper,spook,vuil,klein; MARCO2_STOOTJUK_START 26,17,12).
  Kerngetallen: voltooid, melders 22/22, valse 0, "stootjuk Nx Ys" (aantal keer en seconden tegen een stootjuk) zo laag mogelijk.
  Dode plek (BUG #592): `MARCO2_DOOD=melder:kans` (slecht contact, werkt in MARCO2 en MARCO2_STOOTJUK). Rondritten-proef (BUG #591): `MARCO2_RONDE=1` (standaard uit).
  Meetscript met alle simulaties: Tools/alle_simulaties.sh <map> (kopie in /home/claude/meet/alles.sh) (EXTRA="..." voor extra variabelen).
- Keerdriehoek/keerlus (Marco 16-12, tweede testbaan): daar telt de polariteit per blok. Baanverkenner module 2 leert polariteits-scheidingen zelf (BUG #559,
  polariteitsproef, Kennis2.PolGrenzen559) en zet vóór een overgang het blok aan de andere kant goed. Meten: `MARCO2_BALLON=1` (ballonlus in de simulatie).
  De Miniworld-baan heeft GEEN keerlus: daar blijft #422 gelden zolang er geen tegengestelde scheiding bewezen is.
- Aanpassingen tijdens het rijden (Marco 26-12, BUG #666-#668): bij een lus of kleine fout tijdens Marco's rit NIET wachten op een nieuwe versie, maar
  (1) meelezen in `C:\Marco\baanverkenner_live.txt` (device_stage_files), (2) eerst STUUR.txt (OVERLOOP/STOORDER/VERGEET/SLA OVER/SCHAKEL/ZET/ERVARING WEG),
  (3) is echte code nodig: aanpassing maken naar `Tools/Aanpassingen/Voorbeeld`, bouwen met `bash Tools/Aanpassingen/maak.sh <map> <naam>.dll`, eerst testen
  in de simulatie (Proef-project of een eigen proef met AANPASSINGEN_MAP), dan met device_commit_files naar `C:\Marco\Aanpassingen\<naam>.dll`.
  Elke aanpassing ook in BUGS.md (nummer) en later in de gewone code opnemen. Ervaringsgeheugen: `C:\Marco\ervaring_baanverkenner.json`.
