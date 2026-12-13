namespace Modeltreinbesturing.Hardware;

// =====================================================================================================================
//  ANALOGE LOCS (BUG #458, Marco 30-11 08:10: "Bouw maar de analoge loc versie, dus een loc moet in zijn instelling het vinkje krijgen
//  analoog of digitaal.")
//
//  WAT: een analoge loc heeft geen decoder. Hij rijdt op de spanning van het blok waar hij staat: Dinamo zet een blok daarvoor in analoge modus
//  (snelheid 0..63 als pulsbreedte, de polariteit bepaalt de rijrichting). Het programma behandelt een analoge loc verder precies als een DCC-loc:
//  dezelfde treinroutes, hetzelfde optrekken/afremmen, dezelfde blokken die stroom krijgen (het blok van de loc en het blok waar hij in gaat).
//  Alleen op het allerlaatste moment, vlak voor de hardware, wordt "snelheid voor decoder X in blok B" vertaald naar "blok B analoog op snelheid S".
//  WAAROM zo: dan hoeft de rijlogica (TreinrouteWindow) niet te veranderen, en blijft de regel "nooit twee locs in één blok" (Marco 29-11 18:32)
//  vanzelf gelden: de blokken die een loc stroom geven zijn altijd zijn eigen blok en het blok dat voor hem gereserveerd is.
//  De loc-id van een analoge loc is het "decoderadres" uit de locinstellingen; dat is alleen een uniek nummer (er gaat niets naar een decoder).
// =====================================================================================================================

/// <summary>De Dinamo-datagrammen voor analoge blokken (specificatie 3.2). Apart, zodat ze in Tools/CompileCheck getest worden.</summary>
public static class AnaloogDatagrammen
{
    /// <summary>Dinamo-blokadres: het eerste blok is adres 0 (zie DinamoHardware.SplitsBlokAdres).</summary>
    private static (byte Msb, byte Lsb) Blok(int blokNummer)
    {
        int b = Math.Clamp(blokNummer - 1, 0, 255);
        return ((byte)((b >> 7) & 0x01), (byte)(b & 0x7F));
    }

    /// <summary>"Snelheid analoog met polariteit": (010001B)(bbbbbbb)(PSSSSSS). P = 1 positief.</summary>
    public static byte[] Snelheid(int blokNummer, int snelheid, bool polariteitPositief)
    {
        var (msb, lsb) = Blok(blokNummer);
        return new[] { (byte)(0b0100010 | msb), lsb, (byte)(((polariteitPositief ? 1 : 0) << 6) | Math.Clamp(snelheid, 0, 63)) };
    }

    /// <summary>"Functie analoog": (010000B)(bbbbbbb)(00L0000). L = 1 licht (HFI) aan.</summary>
    public static byte[] Licht(int blokNummer, bool aan)
    {
        var (msb, lsb) = Blok(blokNummer);
        return new[] { (byte)(0b0100000 | msb), lsb, (byte)((aan ? 1 : 0) << 4) };
    }
}

/// <summary>
/// WAT: vertaalt de gewone loc-commando's (snelheid, stop, licht) voor een analoge loc naar analoge blokcommando's, en onthoudt welke blokken een
/// analoge loc stroom gegeven heeft (zodat een stop precies die blokken op 0 zet en geen blokken met een DCC-loc analoog maakt).
/// </summary>
public sealed class AnaloogSturing
{
    /// <summary>Is deze loc-id een analoge loc? (Ingevuld door het hoofdprogramma: Trein.IsAnaloog.)</summary>
    public Func<int, bool> IsAnaloog { get; set; } = _ => false;
    /// <summary>Is dit blok andersom aangesloten (dezelfde rijrichting = de andere polariteit)? (Blok.AnaloogPolariteitOmgekeerd.)</summary>
    public Func<int, bool> PolariteitOmgekeerd { get; set; } = _ => false;
    /// <summary>Staat er in dit blok een ANDERE loc (dan deze loc-id)? (BlokBeheerder.LocOpBlok.) Regel van Marco 29-11 18:32: nooit twee locs in één
    /// blok, dus ook nooit analoge spanning naar een blok met een DCC-loc of een DCC-commando naar een blok met een analoge loc.</summary>
    public Func<int, int, bool> AndereLocInBlok { get; set; } = (_, _) => false;   // (blokNummer, locId)
    /// <summary>De loc-id van de loc die in dit blok staat, of null. (Voor de controle van DCC-commando's.)</summary>
    public Func<int, int?> LocInBlok { get; set; } = _ => null;
    /// <summary>Meldingen voor het hardwarelog.</summary>
    public Action<string>? Melding { get; set; }

    private readonly Dictionary<int, HashSet<int>> _blokkenPerLoc = new();
    private readonly object _slot = new();

    /// <summary>WAT (BUG #523): de blokken die als laatste een analoog commando met polariteit POSITIEF (P = 1) kregen, of waarvan de stand na het
    /// verbinden onbekend is. WAAROM: zo'n blok blijft volgens de hardwarelogs ook na een DCC-commando "omgekeerd" staan: een DCC-loc rijdt er wel,
    /// maar zodra hij de scheiding met een normaal DCC-blok overbrugt volgt een kortsluiting in beide blokken (10-12 08:14 en 08:22: blok 8 kreeg bij
    /// het verbinden "STOP blok 8" analoog met P = 1 voor loc 362; daarna gaf elke overgang 3|8 en 8|7 kortsluiting, met precies dezelfde standen en
    /// commando's als de geslaagde ritten van 8-12. Op 9-12 na 09:35 kregen veel blokken analoog 0 met P = 0 en reden de DCC-locs er zonder
    /// kortsluiting over). Vóór het eerste DCC-commando naar zo'n blok wordt het daarom eerst op analoog 0 met P = 0 gezet.</summary>
    private readonly HashSet<int> _blokkenHerstellen523 = new();
    private readonly Dictionary<(int, int), DateTime> _laatsteMelding533 = new();

    /// <summary>WAT: een rijstap (0..stappen) omrekenen naar de analoge snelheid 0..63. Bij een analoge loc zijn de stappen normaal 63 (dan gelijk).</summary>
    public static int NaarAnaloog(int stap, int stappen) =>
        stappen <= 0 ? 0 : stappen == 63 ? Math.Clamp(stap, 0, 63) : Math.Clamp((int)Math.Round(stap * 63.0 / stappen), 0, 63);

    /// <summary>WAT: de polariteit voor deze rijrichting in dit blok. 'vooruit' is al de richting naar de hardware (met Trein.OmgekeerdeRijrichting).</summary>
    public bool Polariteit(bool vooruit, int blokNummer) => vooruit ^ PolariteitOmgekeerd(blokNummer);

    /// <summary>WAT: snelheidscommando voor een analoge loc. Geeft false als de loc niet analoog is (dan stuurt de aanroeper het gewone DCC-commando).</summary>
    public bool Snelheid(IHardwareInterface hw, int locId, int stap, bool vooruit, int blokNummer, int stappen, bool urgent = false)
    {
        if (!IsAnaloog(locId)) return false;
        if (!hw.OndersteuntAnaloog) { Melding?.Invoke($"Analoge loc {locId}: deze hardware kan geen analoge blokken voeden (alleen Dinamo); commando niet verstuurd."); return true; }
        if (blokNummer <= 0) { Melding?.Invoke($"Analoge loc {locId}: onbekend blok, geen analoog commando verstuurd (niet geplaatst?)."); return true; }
        if (AndereLocInBlok(blokNummer, locId))
        {
            Melding?.Invoke($"Analoge loc {locId}: blok {blokNummer} NIET analoog gevoed, daar staat een andere loc (nooit twee locs in één blok).");
            return true;
        }
        int s = NaarAnaloog(stap, stappen);
        lock (_slot)
        {
            if (!_blokkenPerLoc.TryGetValue(locId, out var set)) _blokkenPerLoc[locId] = set = new HashSet<int>();
            set.Add(blokNummer);
        }
        bool p523 = Polariteit(vooruit, blokNummer);
        lock (_slot) { if (p523) _blokkenHerstellen523.Add(blokNummer); else _blokkenHerstellen523.Remove(blokNummer); _stilBlokken535.Remove(blokNummer); _dccBlokken535.Remove(blokNummer); }   // BUG #523/#535
        hw.ZetAnaloogSnelheid(blokNummer, s, p523, urgent);
        // WAT (BUG #537): blokken die deze loc eerder spanning gaf maar waar hij niet meer bij hoort (achter hem gelaten), op 0 zetten en vergeten.
        // WAAROM (log 13-12 10:13:41): de lijst "gevoede blokken" groeide de hele rit door (alleen bij een stop leeggemaakt). Elk blok waar de
        // 101 ooit reed bleef zo "van de 101": de 5408 kreeg geen DCC meer in blok 9 en bleef staan. En een achtergelaten blok hield zijn laatste
        // spanning (13-12 09:38: blok 5 bleef op stap 20).
        List<int> oud;
        lock (_slot) oud = _blokkenPerLoc.TryGetValue(locId, out var set2) ? set2.Where(b => b != blokNummer).ToList() : new List<int>();
        foreach (int b in oud)
        {
            if (LocInBlok(b) == locId) continue;
            lock (_slot) _blokkenPerLoc[locId].Remove(b);
            if (LocInBlok(b) is null) hw.ZetAnaloogSnelheid(b, 0, false, urgent);   // alleen als er geen andere loc hoort
        }
        return true;
    }

    /// <summary>WAT: stop voor een analoge loc: snelheid 0 naar de blokken die deze loc stroom gaf (en alleen die uit <paramref name="blokken"/> die hij
    /// gevoed heeft; is er niets bekend, dan naar alle opgegeven blokken). WAAROM: een stop "naar alle blokken" (noodstop, verbinden) mag blokken met een
    /// DCC-loc niet analoog maken. False = geen analoge loc.</summary>
    public bool Stop(IHardwareInterface hw, int locId, bool vooruit, IEnumerable<int> blokken)
    {
        if (!IsAnaloog(locId)) return false;
        if (!hw.OndersteuntAnaloog) return true;
        HashSet<int>? gevoed;
        lock (_slot) { _blokkenPerLoc.TryGetValue(locId, out gevoed); gevoed = gevoed is null ? null : new HashSet<int>(gevoed); }
        var lijst = blokken.Where(b => b > 0).Distinct().ToList();
        // nog niets gevoed (bijv. bij het verbinden): het blok waar de loc staat. WAAROM: na het aanzetten staat elk blok op DCC; een analoge motor op het
        // DCC-signaal bromt en wordt warm. Met snelheid 0 analoog staat hij echt stil.
        var eigen = lijst.Where(b => LocInBlok(b) == locId).ToList();
        var doel = (gevoed is { Count: > 0 } ? gevoed.Union(eigen).ToList() : eigen.Count > 0 ? eigen : (lijst.Count <= 2 ? lijst : new List<int>()))
            .Where(b => !AndereLocInBlok(b, locId)).ToList();   // een blok waar intussen een andere loc staat niet meer aanraken
        // BUG #523: stilstaan gaat met polariteit 0 (bij snelheid 0 maakt de richting voor de analoge loc niets uit), zodat het blok daarna
        // weer "normaal" staat voor een DCC-loc die er later in rijdt.
        foreach (int b in doel) hw.ZetAnaloogSnelheid(b, 0, false, urgent: true);
        lock (_slot) foreach (int b in doel) _blokkenHerstellen523.Remove(b);
        lock (_slot) _blokkenPerLoc.Remove(locId);
        if (doel.Count == 0) Melding?.Invoke($"Analoge loc {locId}: stop, maar er was nog geen blok analoog gevoed.");
        return true;
    }

    /// <summary>WAT (BUG #523): na het (opnieuw) verbinden weten we niet hoe Dinamo de blokken heeft staan (een vorige sessie kan een blok analoog
    /// met polariteit 1 hebben achtergelaten). Daarom krijgt elk blok vóór zijn eerste DCC-commando eenmalig analoog 0 met P = 0.</summary>
    public void MarkeerOnbekendNaVerbinden523(IEnumerable<int> blokken)
    {
        lock (_slot) foreach (int b in blokken) if (b > 0) _blokkenHerstellen523.Add(b);
    }

    /// <summary>WAT (BUG #523): aanroepen vlak vóór een DCC-commando naar een blok. Staat dat blok nog "positief analoog" of onbekend, en staat er
    /// geen analoge loc, dan eerst analoog 0 met P = 0 sturen (urgent, dus vóór het DCC-commando de deur uit). Het DCC-commando zet het blok
    /// daarna weer op DCC. Geeft true als er hersteld is.</summary>
    public bool HerstelBlokVoorDcc523(IHardwareInterface hw, int blokNummer)
    {
        if (blokNummer <= 0 || !hw.OndersteuntAnaloog) return false;
        lock (_slot) if (!_blokkenHerstellen523.Contains(blokNummer)) return false;
        if (LocInBlok(blokNummer) is int ander && IsAnaloog(ander)) return false;   // daar rijdt een analoge loc: niet aanraken
        lock (_slot) _blokkenHerstellen523.Remove(blokNummer);
        hw.ZetAnaloogSnelheid(blokNummer, 0, false, urgent: true);
        Melding?.Invoke($"Blok {blokNummer}: eerst analoog 0 met polariteit 0 gestuurd vóór het DCC-commando, zodat het blok niet 'omgekeerd' staat en een DCC-loc op de blokscheiding geen kortsluiting geeft (BUG #523, nog niet getest op de baan).");
        return true;
    }

    /// <summary>BUG #535: grenst dit blok aan een blok met een DCC-loc? (MainWindow vult dit in vanuit de blokrelaties.) Dan niet stil zetten.</summary>
    public Func<int, bool> GrenstAanDccLoc535 { get; set; } = _ => false;

    /// <summary>BUG #535: blokken die nu DCC-pakketten krijgen (de laatste opdracht was een DCC-commando).</summary>
    private readonly HashSet<int> _dccBlokken535 = new();
    /// <summary>BUG #535: blokken die "stil" gezet zijn (analoog 0, polariteit 0: geen spanning, geen DCC).</summary>
    private readonly HashSet<int> _stilBlokken535 = new();

    /// <summary>BUG #535: aanroepen als er een DCC-commando naar dit blok gaat (het blok staat daarna op DCC).</summary>
    public void NoteerDcc535(int blokNummer)
    {
        if (blokNummer <= 0) return;
        lock (_slot) { _dccBlokken535.Add(blokNummer); _stilBlokken535.Remove(blokNummer); }
    }

    /// <summary>
    /// WAT (BUG #535): zet een blok "stil": analoog snelheid 0 met polariteit 0. Er staat dan geen DCC-signaal en geen spanning op de rails.
    /// Alleen als er in dat blok geen loc hoort (geplaatst of van een lopende rit). Eén keer per keer dat het blok op DCC stond.
    /// WAAROM (Marco 13-12 09:5x: "hij staat bij uit te fikken doordat je wisselspanning op de gelijkspanningsmotor zet, hij maakt een enorm zoemend
    /// geluid"): een stilstaande analoge loc trekt geen stroom en wordt dus niet gemeld; het programma weet dan niet altijd waar hij staat. Elke
    /// DCC-loc stuurde "stop" naar ALLE blokken (bij verbinden, noodstop en elke seconde tijdens wachten), en een blok waar een DCC-loc was
    /// doorgereden bleef DCC houden. Zo kwam er DCC (een blokvormige wisselspanning) op de analoge loc. Nu krijgt een blok zonder eigen loc nooit
    /// DCC, maar analoog 0.
    /// </summary>
    public bool MaakStil535(IHardwareInterface hw, int blokNummer)
    {
        if (blokNummer <= 0 || !hw.OndersteuntAnaloog || LocInBlok(blokNummer) is not null || GrenstAanDccLoc535(blokNummer)) return false;
        lock (_slot)
        {
            if (_stilBlokken535.Contains(blokNummer)) return false;
            _stilBlokken535.Add(blokNummer);
            _dccBlokken535.Remove(blokNummer);
            _blokkenHerstellen523.Remove(blokNummer);
        }
        hw.ZetAnaloogSnelheid(blokNummer, 0, false, urgent: true);
        return true;
    }

    /// <summary>BUG #535: de blokken die nu op DCC staan maar waar geen loc bij hoort (voor de periodieke controle in MainWindow).</summary>
    public IReadOnlyList<int> DccBlokkenZonderLoc535()
    {
        List<int> lijst;
        lock (_slot) lijst = _dccBlokken535.ToList();
        return lijst.Where(b => LocInBlok(b) is null).ToList();
    }

    /// <summary>BUG #535: hoort dit blok bij deze DCC-loc (geplaatst of in zijn rit)?</summary>
    public bool IsBlokVanLoc535(int locId, int blokNummer) => LocInBlok(blokNummer) == locId;

    /// <summary>Voor tests: moet dit blok nog hersteld worden vóór DCC?</summary>
    public bool MoetHerstellen523(int blokNummer) { lock (_slot) return _blokkenHerstellen523.Contains(blokNummer); }

    /// <summary>WAT: licht (F0) van een analoge loc = HFI-licht van het blok. Andere functies bestaan niet zonder decoder. False = geen analoge loc.</summary>
    public bool Functie(IHardwareInterface hw, int locId, int functieNummer, bool aan, int blokNummer)
    {
        if (!IsAnaloog(locId)) return false;
        if (functieNummer == 0 && blokNummer > 0 && hw.OndersteuntAnaloog) hw.ZetAnaloogLicht(blokNummer, aan);
        return true;
    }

    /// <summary>WAT: mag een DCC-commando van deze loc naar dit blok? Niet als daar een analoge loc staat: het commando zou het blok op DCC zetten en de
    /// analoge loc meteen stilzetten.</summary>
    public bool MagDccNaarBlok(int locId, int blokNummer)
    {
        if (blokNummer <= 0) return true;
        int? analoog = LocInBlok(blokNummer) is int ander && ander != locId && IsAnaloog(ander) ? ander : null;
        // BUG #533: ook niet naar een blok dat een analoge loc op dit moment spanning geeft (bv. het blok vóór hem, of waar hij half in staat).
        if (analoog is null)
            lock (_slot)
                foreach (var (l, blokken) in _blokkenPerLoc)
                    if (l != locId && blokken.Contains(blokNummer)) { analoog = l; break; }
        if (analoog is int a)
        {
            // de melding hoogstens eens per 30 s per loc/blok (een wachtende loc stuurt elke seconde "stop" naar alle blokken)
            var sleutel = (locId, blokNummer);
            if (!_laatsteMelding533.TryGetValue(sleutel, out var t) || (DateTime.Now - t).TotalSeconds > 30)
            {
                _laatsteMelding533[sleutel] = DateTime.Now;
                Melding?.Invoke($"DCC-commando van loc {locId} NIET naar blok {blokNummer} gestuurd: dat blok hoort bij analoge loc {a} (nooit DCC op een analoge loc, BUG #458/#533).");
            }
            return false;
        }
        return true;
    }

    /// <summary>
    /// WAT (BUG #538): welke ANDERE analoge loc dit blok nu "heeft" (hij staat er, of het blok krijgt nog zijn analoge spanning); null = geen.
    /// Zonder melding in het log (bedoeld voor de keuze van het volgende blok).
    /// WAAROM (Marco 13-12: "iedere keer zijn de kortsluitingen op blokscheidingen"): alle kortsluitingen van 13-12 zaten op een scheiding tussen
    /// een blok met DCC en een blok met analoge spanning (of andersom). Zo'n blok mag een andere loc dus nooit als volgend blok kiezen.
    /// </summary>
    public int? AnalogeEigenaar538(int blokNummer, int locId)
    {
        if (blokNummer <= 0) return null;
        if (LocInBlok(blokNummer) is int ander && ander != locId && IsAnaloog(ander)) return ander;
        lock (_slot)
            foreach (var (l, blokken) in _blokkenPerLoc)
                if (l != locId && blokken.Contains(blokNummer)) return l;
        return null;
    }

    /// <summary>Voor tests en het log: de blokken die deze analoge loc nu stroom geeft.</summary>
    public IReadOnlyCollection<int> GevoedeBlokken(int locId)
    {
        lock (_slot) return _blokkenPerLoc.TryGetValue(locId, out var s) ? s.ToList() : new List<int>();
    }
}
