namespace Baanverkenner.Kern;

// =====================================================================================================================
//  MODULE 2 - routes plannen, proeven en het testen van nog niet gevonden adressen
//
//  De planner werkt alleen met wat al eens gereden is (Kennis2.Mogelijkheden): elke stap van een route heeft een "eis" (de stand
//  van de wissels in die knoop zoals het toen goed ging). Een route wordt opgedeeld in stukken (benen): tussen twee benen staat de loc
//  stil op een melder waar het veilig is om de wissels voor het volgende been om te zetten (niet in het wisselgebied van die wissels).
// =====================================================================================================================

public partial class BaanVerkenner2
{
    /// <summary>Waar de loc is: melder M, binnengekomen vanaf Via (0 = onbekend), rijrichting H (kaartrichting).</summary>
    internal readonly record struct Toestand(int M, int Via, Richting H);

    /// <summary>Eén stap van een route. <see cref="Omkeer"/> = de loc keert om en rijdt terug naar waar hij vandaan kwam.</summary>
    internal sealed class PlanStap
    {
        public int Van, Naar;
        public Richting H;
        public Dictionary<int, bool> Eis = new();
        public bool Omkeer;
        /// <summary>De eis komt niet van een rit vanaf deze ingang zelf, maar van een andere ingang aan dezelfde kant (terugval): niet zeker nodig.</summary>
        public bool Zacht;
        /// <summary>BUG #398: adressen in de eis die niet zeker nodig zijn (nog niet gevonden adressen bij omkeren): lukt het zetten niet, dan vervalt die eis.</summary>
        public HashSet<int> ZachtAdressen = new();
        public override string ToString() => $"{Van}->{Naar} ({H.Tekst()}{(Omkeer ? ", omkeren" : "")}{(Eis.Count > 0 ? ", " + string.Join(" ", Eis.Select(e => $"{e.Key}{(e.Value ? "A" : "R")}")) : "")})";
    }

    /// <summary>Een stuk route in één richting, met de wissels die vóór het vertrek omgezet worden.</summary>
    internal sealed class Been
    {
        public Richting H;
        public List<int> Melders = new();
        public Dictionary<int, bool> Zetten = new();
        public bool Omkeer;
    }

    internal sealed class Plan
    {
        public Toestand Start;
        public Toestand Doel;
        public List<PlanStap> Stappen = new();
        public List<Been> Benen = new();
        public int Kosten;
        public string? Zacht;
        public override string ToString() => Stappen.Count == 0 ? "de loc staat al goed" : string.Join(", ", Stappen);
    }

    private sealed class DijkstraKaart
    {
        public Toestand Start;
        public Dictionary<Toestand, int> Kosten = new();
        public Dictionary<Toestand, (Toestand Vorige, PlanStap Stap)> Vorige = new();
    }

    private Toestand Hier => new(_k.LocMelder, _k.LocVia, _k.LocRichting);

    /// <summary>WAT: hoeveel standen uit de kortsluitproef (<paramref name="opl"/>) een eis niet vastlegt of tegenspreekt. 0 = de eis past bij de proef.</summary>
    private static int NietPassend429(Dictionary<int, bool> eis, Dictionary<int, bool> opl) =>
        opl.Count(o => !eis.TryGetValue(o.Key, out var w) || w != o.Value);

    /// <summary>WAT: de stap(pen) die vanuit toestand t mogelijk zijn: verder rijden (alle bekende uitkomsten met hun eis) of omkeren.</summary>
    private IEnumerable<(Toestand Naar, PlanStap Stap, int Kosten)> Buren(Toestand t)
    {
        // Per uitkomst één stand: die het minst afwijkt van wat er nu op de baan staat (meestal de basisstand). Zo kiezen twee stappen door dezelfde
        // knoop (bijv. 4 -> 129 -> 14) geen tegenstrijdige standen voor dezelfde wissel.
        // BUG #429: eerst de stand die past bij wat de kortsluitproef hier vond (na 24 achteruit: motor 13 afbuigend), pas daarna de kleinste afwijking.
        var opl429 = _k.ProefOplossingenBij(t.M, t.H);
        foreach (var g in _k.Mogelijkheden(t.Via, t.M, t.H).Where(x => x.Uitkomst > 0).GroupBy(x => x.Uitkomst))
        {
            var (uit, eis, terugval, _) = g.OrderBy(x => NietPassend429(x.Eis, opl429)).ThenBy(x => x.Eis.Count(e => Fysiek(e.Key) != e.Value)).ThenByDescending(x => x.Aantal).First();
            yield return (new Toestand(uit, t.M, t.H), new PlanStap { Van = t.M, Naar = uit, H = t.H, Eis = eis, Zacht = terugval }, terugval ? 3 : 1);
        }
        if (t.Via > 0)
        {
            // omkeren: terug naar Via, door dezelfde knoop; eis = de stand waarmee eerder van Via naar M gereden is
            var eis = EisVoorOvergang(t.Via, t.M, t.H) ?? new();
            // BUG #398 (simulatie met start op 17, en met de loc op 25 zonder melding bij de start): de terugweg 129 -> 24 klopt alleen met de stand waarmee de loc
            // kwam, ook voor nog niet gevonden adressen (wissel 10 en 11). Anders zette de planning die al op 129 terug en sloot de loc zich op in de binnenring.
            // Die extra eis is zacht: lukt het zetten niet, dan vervalt hij.
            var zacht = new HashSet<int>();
            var kom = _k.Stappen.Where(x => x.Melder == t.Via && x.Richting == t.H && x.Uitkomst == t.M).OrderByDescending(x => x.Aantal).FirstOrDefault();
            if (kom is not null)
                foreach (var a in _adressen.Where(a => !_k.IsGevonden(a) && !eis.ContainsKey(a) && kom.Stand.Contains(a))) { eis[a] = true; zacht.Add(a); }
            yield return (new Toestand(t.Via, t.M, t.H.Om()), new PlanStap { Van = t.M, Naar = t.Via, H = t.H.Om(), Eis = eis, Omkeer = true, ZachtAdressen = zacht }, 4);
        }
    }

    /// <summary>WAT: de stand van de wissels in de knoop tussen <paramref name="van"/> en <paramref name="naar"/> waarmee de loc eerder in richting
    /// <paramref name="h"/> van van naar naar reed (de stand die het minst van de huidige afwijkt). Null als die overgang nooit gereden is.</summary>
    private Dictionary<int, bool>? EisVoorOvergang(int van, int naar, Richting h)
    {
        var rel = _k.RelevantInKnoop(van, h);
        var kand = _k.Stappen.Where(s => s.Melder == van && s.Richting == h && s.Uitkomst == naar).ToList();
        if (kand.Count == 0) return null;
        var beste = kand.OrderBy(s => rel.Count(a => s.Stand.Contains(a) != Fysiek(a))).First();
        return rel.ToDictionary(a => a, a => beste.Stand.Contains(a));
    }

    /// <summary>WAT: kortste routes (in stappen, omkeren telt zwaarder) vanaf de huidige plek (of <paramref name="vanaf"/>) naar alle bereikbare toestanden.</summary>
    private DijkstraKaart Dijkstra(Toestand? vanaf = null, HashSet<(Toestand, int, Richting)>? verboden = null)
    {
        var kaart = new DijkstraKaart { Start = vanaf ?? Hier };
        var rij = new PriorityQueue<Toestand, int>();
        kaart.Kosten[kaart.Start] = 0;
        rij.Enqueue(kaart.Start, 0);
        while (rij.TryDequeue(out var t, out var k))
        {
            if (k > kaart.Kosten[t]) continue;
            if (k > 400) break;
            foreach (var (n, stap, c) in Buren(t))
            {
                if (verboden is not null && verboden.Contains((t, stap.Naar, stap.H))) continue;
                if (Gemeden592(t.M, stap.H)) continue;   // BUG #592: hier raakt de loc steeds kwijt
                int nk = k + c;
                if (kaart.Kosten.TryGetValue(n, out var oud) && oud <= nk) continue;
                kaart.Kosten[n] = nk;
                kaart.Vorige[n] = (t, stap);
                rij.Enqueue(n, nk);
            }
        }
        return kaart;
    }

    private static List<PlanStap> Pad(DijkstraKaart kaart, Toestand doel)
    {
        var res = new List<PlanStap>();
        var t = doel;
        while (!t.Equals(kaart.Start) && kaart.Vorige.TryGetValue(t, out var v)) { res.Add(v.Stap); t = v.Vorige; }
        res.Reverse();
        return res;
    }

    /// <summary>WAT: verdeelt een route in benen en bepaalt waar welke wissel omgezet wordt. Elke wissel gaat om op de eerste veilige parkeerplek nadat zijn oude
    /// stand voor het laatst nodig was. Onderweg niet gebruikte, gevonden wissels gaan aan het begin terug naar de basisstand (als dat veilig kan), en nog niet
    /// gevonden adressen altijd. Null = niet uit te voeren (geen veilige plek om een wissel om te zetten).</summary>
    private Plan? MaakPlan(Toestand start, List<PlanStap> stappen, Toestand doel, int kosten, IReadOnlyDictionary<int, bool>? extraAanEind = null)
    {
        var plan = new Plan { Start = start, Doel = doel, Stappen = stappen, Kosten = kosten };
        var cur = _adressen.ToDictionary(a => a, a => Fysiek(a));
        var laatst = new Dictionary<int, int>();
        var zetten = new Dictionary<int, Dictionary<int, bool>>();
        var zachtGeschrapt = new List<int>();
        int Plek(int p) => p == 0 ? start.M : stappen[p - 1].Naar;
        bool VeiligOp(int p, int a)
        {
            var zone = _k.Zone(a);
            foreach (var (v, _) in Volgers(a, false)) zone.UnionWith(_k.Zone(v));
            if (zone.Count == 0) return ProefPlek(Plek(p));   // nog niet gevonden: alleen op een geschikte plek (netjes op één melder, geen kruising)
            if (zone.Contains(Plek(p)) || (p == 0 && _monitor.Bezet.Any(zone.Contains))) return false;
            return true;
        }
        bool Plaats(int a, bool v, int lo, int hi)
        {
            var breekpunten = new HashSet<int>(zetten.Keys) { 0 };
            for (int i = 0; i < stappen.Count; i++) if (stappen[i].Omkeer) breekpunten.Add(i);
            int? keuze = null;
            // WAT (BUG #429): in de controle een wissel zo LAAT mogelijk omzetten (vlak voor de stap die hem nodig heeft), tijdens het verkennen zo vroeg mogelijk.
            // WAAROM (simulatie, controle vanaf 8): wissel 9 ging al op 29 om voor 129 -> 4, terwijl de loc eerst nog 21 -> 24 -> 129 reed; die stap noemde
            // wissel 9 niet in zijn eis, maar hij deed er wel toe: kortsluiting. Hoe korter een wissel 'vooruit' gezet staat, hoe minder stappen hij kan storen.
            var volgorde = _fase == "Controle" ? Enumerable.Range(lo, hi - lo + 1).Reverse().ToList() : Enumerable.Range(lo, hi - lo + 1).ToList();
            foreach (var p in volgorde) if (breekpunten.Contains(p) && VeiligOp(p, a)) { keuze = p; break; }
            if (keuze is null) foreach (var p in volgorde) if (VeiligOp(p, a)) { keuze = p; break; }
            if (keuze is not int q) { _planFoutStap = hi; _planFoutAdres = a; _planFoutWaarde = v; _planFoutVorige = lo - 1; _planFout = $"wissel {a} kan tussen stap {lo} en {hi} ({string.Join(",", Enumerable.Range(lo, hi - lo + 1).Select(Plek))}) nergens veilig om (route vanaf {start.M}: {string.Join(", ", stappen)})"; return false; }
            if (!zetten.TryGetValue(q, out var z)) zetten[q] = z = new Dictionary<int, bool>();
            z[a] = v; cur[a] = v;
            return true;
        }
        for (int i = 0; i < stappen.Count; i++)
            foreach (var (a, v) in stappen[i].Eis)
            {
                if (!cur.ContainsKey(a)) continue;
                if (cur[a] != v && !Plaats(a, v, laatst.TryGetValue(a, out var l) ? l + 1 : 0, i))
                {
                    // BUG #389 (Marco 09-11 12:39: "ik moet nog steeds iedere keer de loc verplaatsen terwijl hij er naar toe kan rijden"): de stap is vanaf deze
                    // ingang nooit gereden (de eis is geleend van een andere ingang). Kan de wissel nergens veilig om, dan rijdt de loc met de huidige stand door
                    // en kijkt waar hij uitkomt; komt hij ergens anders uit, dan wordt dat vastgelegd en opnieuw gepland (kortsluiting wordt gewoon hersteld).
                    // BUG #429: in de eerste ronde van PlanNaar mag dit niet (_zachtUit429); dan eerst een stand-wissel of uitstapje zoeken.
                    if (_zachtUit429 || (!stappen[i].Zacht && !stappen[i].ZachtAdressen.Contains(a))) return null;
                    zachtGeschrapt.Add(a);
                    continue;
                }
                laatst[a] = i;
            }
        if (extraAanEind is not null)
            foreach (var (a, v) in extraAanEind)
            {
                if (!cur.ContainsKey(a) || cur[a] == v) continue;
                if (!Plaats(a, v, laatst.TryGetValue(a, out var l) ? l + 1 : 0, stappen.Count)) return null;
            }
        // opruimen aan het begin: gevonden wissels die de route niet nodig heeft terug naar de basisstand, niet gevonden adressen altijd
        var gebruikt = stappen.SelectMany(s => s.Eis.Keys).Concat(extraAanEind?.Keys ?? Enumerable.Empty<int>()).ToHashSet();
        foreach (var a in _adressen)
        {
            if (gebruikt.Contains(a) || Fysiek(a) == BasisStand(a)) continue;
            if (!VeiligOp(0, a)) continue;
            if (!zetten.TryGetValue(0, out var z0)) zetten[0] = z0 = new Dictionary<int, bool>();
            z0.TryAdd(a, BasisStand(a));
        }
        if (zachtGeschrapt.Count > 0) plan.Zacht = $"wissel {string.Join(", ", zachtGeschrapt.Distinct())} blijft staan (kan onderweg nergens veilig om; die stap is vanaf deze kant nog nooit gereden)";
        // benen maken
        var grenzen = new SortedSet<int>(zetten.Keys) { 0 };
        for (int i = 0; i < stappen.Count; i++) if (stappen[i].Omkeer) grenzen.Add(i);
        var lijst = grenzen.ToList();
        for (int g = 0; g < lijst.Count; g++)
        {
            int van = lijst[g], tot = g + 1 < lijst.Count ? lijst[g + 1] : stappen.Count;
            var been = new Been { Zetten = zetten.TryGetValue(van, out var z) ? z : new Dictionary<int, bool>() };
            if (van < stappen.Count) { been.H = stappen[van].H; been.Omkeer = stappen[van].Omkeer; }
            for (int i = van; i < tot; i++) been.Melders.Add(stappen[i].Naar);
            plan.Benen.Add(been);
        }
        if (zetten.TryGetValue(stappen.Count, out var zEind)) plan.Benen.Add(new Been { Zetten = zEind, H = stappen.Count > 0 ? stappen[^1].H : start.H });
        return plan;
    }

    private string _planFout = "";
    private int _planFoutStap = -1;
    private int _planFoutAdres;   // BUG #425: de wissel die nergens veilig om kon
    private bool _planFoutWaarde;   // BUG #425: de stand die hij moest krijgen
    private int _planFoutVorige = -1;   // BUG #425: de stap die de oude stand nodig had
    private readonly Dictionary<Toestand, DijkstraKaart> _omwegCache = new();
    private int _omwegCacheVoor = -1;

    /// <summary>BUG #425: route <paramref name="pad"/> met vóór stap <paramref name="i"/> een uitstapje van hoogstens 4 bekende stappen dat begint en eindigt in de
    /// toestand vóór stap i en onderweg een melder buiten de zone van wissel <paramref name="adres"/> bezoekt. Null als er zo'n uitstapje niet is.</summary>
    private List<PlanStap>? MetUitstapje425(Toestand start, List<PlanStap> pad, int i, int adres)
    {
        var t0 = i == 0 ? start : new Toestand(pad[i - 1].Naar, pad[i - 1].Van, pad[i - 1].H);
        var zone = _k.Zone(adres);
        foreach (var (v, _) in Volgers(adres, false)) zone.UnionWith(_k.Zone(v));
        if (zone.Count == 0) return null;
        // het uitstapje moet eindigen op dezelfde melder, zodat stap i daarna gewoon kan (eventueel met omkeren)
        List<PlanStap>? beste = null;
        var rij = new List<PlanStap>();
        void Zoek(Toestand t, int diepte, bool buiten)
        {
            if (beste is not null && rij.Count >= beste.Count) return;
            if (diepte > 0 && buiten && t.M == t0.M && SluitAan(t, pad[i])) { beste = rij.ToList(); return; }
            if (diepte >= 4) return;
            foreach (var (n, stap, _) in Buren(t))
            {
                rij.Add(stap);
                Zoek(n, diepte + 1, buiten || !zone.Contains(n.M));
                rij.RemoveAt(rij.Count - 1);
            }
        }
        Zoek(t0, 0, false);
        if (beste is null) return null;
        // stap i opnieuw bepalen vanuit de toestand na het uitstapje (rijrichting en omkeren kunnen anders zijn)
        var na = new Toestand(beste[^1].Naar, beste[^1].Van, beste[^1].H);
        var vervolg = Buren(na).Where(b => b.Stap.Naar == pad[i].Naar && b.Stap.H == pad[i].H).Select(b => b.Stap).FirstOrDefault();
        if (vervolg is null) return null;
        return pad.Take(i).Concat(beste).Append(vervolg).Concat(pad.Skip(i + 1)).ToList();
    }

    private bool SluitAan(Toestand t, PlanStap volgende) => Buren(t).Any(b => b.Stap.Naar == volgende.Naar && b.Stap.H == volgende.H);

    /// <summary>WAT: een uitvoerbaar plan naar toestand <paramref name="doel"/>. Lukt de kortste route niet (een wissel die om moet kan nergens veilig om,
    /// bijv. wissel 9 terwijl de loc op melder 4 staat), dan een omweg via een plek in de buurt waar het wel kan (eerst een stukje weg, omzetten, terug).</summary>
    private Plan? PlanNaar(DijkstraKaart kaart, Toestand doel, IReadOnlyDictionary<int, bool>? extraAanEind = null)
    {
        // WAT: eerst een plan zoeken waarin elke wissel ook echt in de gevraagde stand komt (eventueel met een andere bekende stand of een uitstapje);
        // pas als dat niet lukt een plan waarin een wissel 'blijft staan' (BUG #389).
        // WAAROM (BUG #429, controle Marco 26-11 09:56, kortsluiting 2): de loc stond op de kruiswissel 24 en moest naar 14 met wissel 5 rechtdoor. Wissel 5 kon
        // op 24 niet veilig om, dus liet de planner hem afbuigend staan ("blijft staan") en de loc reed een kortsluiting in, terwijl een uitstapje
        // (eerst een stukje weg, wissel 5 omzetten, terug) wel kon. 'Blijven staan' is bedoeld als laatste redmiddel, niet als eerste keus.
        // Alleen in de controle: tijdens het verkennen is 'blijven staan' juist een manier om te leren (in de simulatie gaf 'eerst streng' daar slechtere
        // verkenningen: start 8 'streng' vond 17 i.p.v. 23 melders).
        // BUG #431: eerst met de wissels voorbij het doel in een veilige stand; lukt dat niet, dan zonder.
        var veilig = VeiligNaAankomst431(doel, extraAanEind);
        Plan? Probeer() => (veilig is not null ? PlanNaarIntern(kaart, doel, veilig) : null) ?? PlanNaarIntern(kaart, doel, extraAanEind);
        if (_fase == "Controle")
        {
            _zachtUit429 = true;
            Plan? streng;
            try { streng = Probeer(); }
            finally { _zachtUit429 = false; }
            if (streng is not null) return streng;
        }
        return Probeer();
    }

    /// <summary>WAT: de gevraagde eindstand plus, voor de wissels direct voorbij het doel, de stand die GEEN kortsluiting geeft (uit de gevonden wissels en de
    /// kortsluitproef bij die melder en richting, die laatste alleen in de controle). Null als er niets bij komt.
    /// WAAROM (BUG #431, rapport Marco 26-11 14:49 t/m 15:57): zes keer "navigatie vanaf 21 achteruit, wissel 5 afbuigend: 21 -> 24 -> 14, kortsluiting". De loc
    /// moest alleen naar 14, dus wissel 5 bleef afbuigend staan; bij het stoppen kroop de loc net voorbij 14 over wissel 5 (van achteren) en gaf kortsluiting.
    /// Dat wissel 5 na 14 (achteruit, vanaf 24) rechtdoor moet, was al gevonden.</summary>
    private Dictionary<int, bool>? VeiligNaAankomst431(Toestand doel, IReadOnlyDictionary<int, bool>? extra)
    {
        var res = extra is null ? new Dictionary<int, bool>() : new Dictionary<int, bool>(extra);
        bool erbij = false;
        void Zet(int a, bool v) { if (!res.ContainsKey(a)) { res[a] = v; erbij = true; } }
        foreach (var v in _k.Vondsten.Where(v => v.Melder == doel.M && v.Richting == doel.H && (v.Via == doel.Via || v.Via == 0)))
        {
            if (v.Afbuigend == StapUitkomst.Kortsluiting && v.Rechtdoor is > 0) Zet(v.Adres, false);
            else if (v.Rechtdoor == StapUitkomst.Kortsluiting && v.Afbuigend is > 0) Zet(v.Adres, true);
        }
        // De kortsluitproef alleen in de controle: tijdens het verkennen gaf dat in de simulatie met ruis (start 11) een onvoltooide verkenning
        // (wissel 13 niet gevonden, 301 i.p.v. 166 ritten); een proefuitkomst kan daar nog door ruis vertekend zijn.
        if (_fase == "Controle") foreach (var (a, v) in _k.ProefOplossingenBij(doel.M, doel.H)) Zet(a, v);
        return erbij ? res : null;
    }

    private bool _zachtUit429;

    private Plan? PlanNaarIntern(DijkstraKaart kaart, Toestand doel, IReadOnlyDictionary<int, bool>? extraAanEind)
    {
        if (!kaart.Kosten.TryGetValue(doel, out var kost)) return null;
        _planFoutStap = -1;
        var pad = Pad(kaart, doel);
        var p = MaakPlan(kaart.Start, pad, doel, kost, extraAanEind);
        if (p is not null) return p;
        // BUG #389: de kortste route vraagt soms een wisselomzetting die nergens veilig kan (wissel 10 moet tussen 129->24 (10A) en 24->14 (10R)
        // om terwijl de loc in de zone van de kruiswissel staat). Dijkstra kijkt niet naar standen, dus dan de stap die de onmogelijke omzetting
        // vraagt verbieden en opnieuw zoeken (hoogstens 6 keer). Zo rijdt de loc zelf een andere weg in plaats van Marco te vragen hem te verplaatsen.
        // WAT: kan een wissel halverwege de route nergens veilig om (de loc staat dan juist op de melder van die wissel, bijv. wissel 5 op melder 14), maak dan
        // daar een uitstapje: een paar bekende stappen naar een melder buiten de zone van de wissel en weer terug, zodat de wissel daar om kan.
        // WAAROM (BUG #425, Marco 18-11 11:00, controle 10:26 en 10:32): 21 van de 52 overgangen (de hele binnenring 129-4-11-12-1-9-10, en 14->129, 24->129, 8->24)
        // werden niet gecontroleerd: "wissel 5 kan tussen stap 12 en 12 (14) nergens veilig om". De route kwam via 24 -> 14 aan (wissel 5 rechtdoor) en moest
        // daarna 14 -> 129 (wissel 5 afbuigend); de loc kan dan eerst naar 13 rijden, wissel 5 omzetten en terugkomen.
        // WAT: eerst kijken of de stap die de oude stand nodig had, ook met de nieuwe stand bekend is (een andere eerdere rit met dezelfde uitkomst). Dan hoeft de
        // wissel onderweg niet om. WAAROM (BUG #425, controle 18-11): 14 -> 24 -> 8 vroeg motor 13 eerst afbuigend (eis van een rit 14 -> 24 -> 21) en daarna
        // rechtdoor, terwijl 14 -> 24 ook met motor 13 rechtdoor bekend is. De planner koos per stap maar één stand.
        var padW = pad;
        for (int poging = 0; poging < 4 && _planFoutStap >= 0 && _planFoutVorige >= 0 && _planFoutVorige < padW.Count; poging++)
        {
            var j = _planFoutVorige;
            var sj = padW[j];
            if (sj.Omkeer) break;
            int viaJ = j == 0 ? kaart.Start.Via : padW[j - 1].Van;
            var alt = _k.Mogelijkheden(viaJ, sj.Van, sj.H).Where(x => x.Uitkomst == sj.Naar && x.Eis.TryGetValue(_planFoutAdres, out var w) && w == _planFoutWaarde)
                       .OrderByDescending(x => x.Aantal).Select(x => x.Eis).FirstOrDefault();
            if (alt is null) break;
            padW = padW.ToList();
            padW[j] = new PlanStap { Van = sj.Van, Naar = sj.Naar, H = sj.H, Eis = alt, Zacht = sj.Zacht, ZachtAdressen = sj.ZachtAdressen };
            _planFoutStap = -1; _planFoutVorige = -1;
            p = MaakPlan(kaart.Start, padW, doel, kost, extraAanEind);
            if (p is not null) return p;
        }
        _planFoutStap = -1;
        MaakPlan(kaart.Start, pad, doel, kost, extraAanEind);   // foutplek van de oorspronkelijke route terugzetten
        for (int poging = 0; poging < 4 && _planFoutStap >= 0 && _planFoutStap < pad.Count; poging++)
        {
            var metUitstap = MetUitstapje425(kaart.Start, pad, _planFoutStap, _planFoutAdres);
            if (metUitstap is null) break;
            _planFoutStap = -1;
            pad = metUitstap;
            p = MaakPlan(kaart.Start, pad, doel, kost + 4 * (poging + 1), extraAanEind);
            if (p is not null) return p;
        }
        pad = Pad(kaart, doel);
        _planFoutStap = -1;
        MaakPlan(kaart.Start, pad, doel, kost, extraAanEind);   // foutplek van de oorspronkelijke route terugzetten voor de verboden-stappen hieronder
        var verboden = new HashSet<(Toestand, int, Richting)>();
        for (int poging = 0; poging < 6 && _planFoutStap >= 0 && _planFoutStap < pad.Count; poging++)
        {
            int i = _planFoutStap;
            var voor = i == 0 ? kaart.Start : new Toestand(pad[i - 1].Naar, pad[i - 1].Van, pad[i - 1].H);
            if (!verboden.Add((voor, pad[i].Naar, pad[i].H))) break;
            var k3 = Dijkstra(kaart.Start, verboden);
            if (!k3.Kosten.TryGetValue(doel, out var kost3)) break;
            _planFoutStap = -1;
            pad = Pad(k3, doel);
            p = MaakPlan(kaart.Start, pad, doel, kost3, extraAanEind);
            if (p is not null) return p;
        }
        if (_omwegCacheVoor != _k.Stappen.Count + _k.Relevant.Count * 1000) { _omwegCache.Clear(); _omwegCacheVoor = _k.Stappen.Count + _k.Relevant.Count * 1000; }
        // WAT (BUG #568): naast de 14 dichtstbijzijnde plekken ook de dichtstbijzijnde plekken BUITEN het wisselgebied van de wissel die nergens veilig om kon
        // (tot 60 stappen ver): daarheen rijden, de wissel daar omzetten en dan de route rijden.
        // WAAROM (Marco 16-12 12:24, "je weet waar ze liggen en kan ook een route berekenen"): wissel 23 hoort bij 129, 133, 141, 142, 152 en 413. Alle plekken
        // binnen 16 stappen lagen in dat gebied, dus vond de planner nooit een plek om wissel 23 om te zetten, terwijl 411 of 405 een paar melders verder lag.
        int foutAdres568 = _planFoutAdres;
        var zone568 = new HashSet<int>();
        if (Environment.GetEnvironmentVariable("ZONDER568") != "1" && foutAdres568 > 0)
        {
            zone568 = _k.Zone(foutAdres568);
            foreach (var (vo, _) in Volgers(foutAdres568, false)) zone568.UnionWith(_k.Zone(vo));
        }
        var tussen568 = kaart.Kosten.Where(kv => kv.Value is >= 1 and <= 16).OrderBy(kv => kv.Value).Take(14).ToList();
        if (zone568.Count > 0)
            tussen568.AddRange(kaart.Kosten.Where(kv => kv.Value is >= 1 and <= 60 && !zone568.Contains(kv.Key.M) && ProefPlek(kv.Key.M) && !tussen568.Any(x => x.Key.Equals(kv.Key)))
                .OrderBy(kv => kv.Value).Take(10));
        foreach (var (s, ks) in tussen568)
        {
            if (!_omwegCache.TryGetValue(s, out var k2)) _omwegCache[s] = k2 = Dijkstra(s);
            if (!k2.Kosten.TryGetValue(doel, out var kd)) continue;
            var stappen = Pad(kaart, s).Concat(Pad(k2, doel)).ToList();
            p = MaakPlan(kaart.Start, stappen, doel, ks + kd + 2, extraAanEind);
            if (p is not null) return p;
        }
        return null;
    }

    /// <summary>WAT: het beste plan voor een taak, met de kosten. Null = (nu) niet bereikbaar.</summary>
    private (Plan? Plan, int Kosten) PlanVoor(Taak t, DijkstraKaart kaart)
    {
        IEnumerable<Toestand> doelen;
        switch (t.Soort)
        {
            case Soort.Verken:
                doelen = kaart.Kosten.Keys.Where(x => x.M == t.Melder && x.H == t.Richting);
                break;
            case Soort.Blok:
                doelen = kaart.Kosten.Keys.Where(x => x.M == t.Melder && x.Via > 0);
                break;
            case Soort.Dekking:
                doelen = new[] { t.Dekking!.PlanStart660 ?? t.Dekking!.Start };   // BUG #660
                break;
            default:
                // proeven: de kosten om bij de ingang te komen (de proef plant zichzelf bij het uitvoeren opnieuw)
                // BUG #421: bij een 'andersom'-proef meteen met de echte proefstand kijken of er een veilige beginplek is (anders steeds opnieuw 'geen veilige plek')
                var proefStand424 = t.Soort is Soort.Andersom or Soort.NaProef ? AndersomStand(t) : new Dictionary<int, bool>();
                var keuze = KiesProefStart(kaart, t.Via, t.Melder, t.Richting, proefStand424);   // BUG #424: _vrijNaM424 wordt door KiesTaak gezet
                if (keuze is null) return (null, 0);
                return (keuze.Value.Plan, keuze.Value.Plan.Kosten + 2 * keuze.Value.Keten.Count);
        }
        foreach (var d in doelen.OrderBy(d => kaart.Kosten[d]).Take(6))
        {
            var p = PlanNaar(kaart, d, t.Soort == Soort.Dekking ? t.Dekking!.Eis : null);
            if (p is not null) return (p, p.Kosten);
        }
        if (t.Soort == Soort.Dekking && t.Dekking!.PlanStart660 is null) _binnen598.Add(t.Dekking!.Start);   // BUG #598: volgende keer de rit vanaf deze plek met de binnenkomst-stand opbouwen
        // WAT (BUG #598): lukt een dekkingsrit niet omdat de kortste weg naar het begin een wissel in de andere stand nodig heeft, en die wissel op de
        // beginplek niet veilig om kan, dan opnieuw zoeken over alleen stappen die met de stand van de dekkingsrit kunnen (een langere weg).
        // WAAROM (simulatie ballonlus): de rit 6-5-4-3-2-1 (achteruit) moest via 3 -> 6 (wissel 1 afbuigend) beginnen en op 6 had wissel 1 rechtdoor gemoeten;
        // de weg 3-4-5-6 en daar omkeren kan met wissel 1 rechtdoor. De verkenning bleef 'niet af' omdat deze ene rit nooit te plannen was.
        if (t.Soort == Soort.Dekking && Environment.GetEnvironmentVariable("ZONDER598") != "1" && Environment.GetEnvironmentVariable("ZONDER598A") != "1")
        {
            var eis598 = t.Dekking!.Eis;
            var verboden598 = new HashSet<(Toestand, int, Richting)>();
            foreach (var (tt, _) in kaart.Kosten)
                foreach (var (_, stap, _) in Buren(tt))
                    if (stap.Eis.Any(kv => eis598.TryGetValue(kv.Key, out var w) && w != kv.Value)) verboden598.Add((tt, stap.Naar, stap.H));
            if (verboden598.Count > 0)
            {
                var kaart598 = Dijkstra(null, verboden598);
                foreach (var d in doelen.Where(kaart598.Kosten.ContainsKey).OrderBy(d => kaart598.Kosten[d]).Take(3))
                {
                    var p = PlanNaar(kaart598, d, eis598);
                    if (p is not null) return (p, p.Kosten);
                }
            }
        }
        return (null, 0);
    }

    /// <summary>WAT: voert een plan uit: per been de wissels zetten en rijden. False als de loc ergens anders uitkwam dan gepland (dat is dan wel
    /// vastgelegd; de volgende taak plant opnieuw).</summary>
    private async Task<bool> VoerPlanUit(Plan plan)
    {
        if (!Hier.Equals(plan.Start)) { _log.Info("De loc staat niet meer waar het plan begon; opnieuw plannen."); return false; }
        if (plan.Stappen.Count > 0) _log.Stap($"Route: {plan}.");
        if (plan.Zacht is not null) _log.Info($"Op deze route: {plan.Zacht}. De loc rijdt door en kijkt waar hij uitkomt (BUG #389, nog niet getest op de baan).");
        foreach (var been in plan.Benen)
        {
            if (been.Zetten.Count > 0 && !await ZetStand(been.Zetten, "route")) return false;
            if (been.Melders.Count == 0) continue;
            var uit = await Rijd(new RitOpdracht2 { Richting = been.H, Verwacht = been.Melders, StopBijAfwijking = true, Reden = "naar " + been.Melders[^1] });
            if (uit.Einde != RitEinde2.Geparkeerd || uit.Reeks[^1] != been.Melders[^1]) return false;
        }
        return true;
    }

    // ================================================================ proeven

    /// <summary>WAT: kies waar de loc een proef op ingang (via, m, r) begint: een parkeerplek Q van waaruit een bekende keten van hoogstens 3 stappen
    /// (eerste stap mag omkeren) via 'via' naar m leidt, en waar het veilig is om de wissels van de proef om te zetten.</summary>
    private (Plan Plan, List<PlanStap> Keten)? KiesProefStart(DijkstraKaart kaart, int via, int m, Richting r, IReadOnlyDictionary<int, bool> stand, IReadOnlySet<int>? zacht = null)
    {
        (Plan, List<PlanStap>)? beste = null; int besteKosten = int.MaxValue;
        foreach (var (q, kost) in kaart.Kosten.OrderBy(kv => kv.Value).Take(80))
        {
            if (kost >= besteKosten) break;
            var keten = ZoekKeten(q, via, m, r, 3);
            if (keten is null) { Dbg598("geen keten"); continue; }
            // eisen van de keten mogen niet botsen met de proefstand
            var zet = new Dictionary<int, bool>();
            bool botst = false;
            // BUG #424 (log 18-11 09:57 "wissel 13 na melder 24 (achteruit) ook afbuigend rijden": steeds "geen veilige plek"): bij de laatste stap (via -> m) mag de
            // proefstand afwijken voor de wissel die getest wordt als die pas ná melder m werkt (een wissel van knoop m). Alleen voor de wissel van een
            // 'andersom'- of 'na de kortsluitproef'-rit (_vrijNaM424): voor alle adressen tegelijk gaf dat in de simulatie met ruis valse wissels (3 en 4).
            var naM424 = _k.RelevantInKnoop(m, r);
            for (int si = 0; si < keten.Count; si++)
                foreach (var (a, v) in keten[si].Eis)
                {
                    bool laatsteNaM = si == keten.Count - 1 && naM424.Contains(a) && _vrijNaM424.Contains(a);
                    if (stand.TryGetValue(a, out var w) && w != v && zacht?.Contains(a) != true && !laatsteNaM) botst = true;
                    zet[a] = v;
                }
            if (botst) { Dbg598("botst"); continue; }
            foreach (var (a, v) in stand) if (!(zacht?.Contains(a) == true && zet.ContainsKey(a))) zet[a] = v;
            // nog niet gevonden adressen gaan op Q om: Q moet een geschikte plek zijn
            if (zet.Any(kv => !_k.IsGevonden(kv.Key) && Fysiek(kv.Key) != kv.Value) && !ProefPlek(q.M)) { Dbg598($"geen proefplek {q.M}"); continue; }
            // veilig op Q?
            // WAT (BUG #590): de route naar Q kan zelf wissels omzetten; kijk daarom naar de stand zoals die ná de route is, niet naar de stand van nu.
            // WAAROM (simulatie kopsporen, vuil spoor, start 12): de route naar 17 zette wissel 21 rechtdoor, de proef had hem afbuigend nodig, en op 17
            // (het wisselgebied van 21) mocht hij niet meer om: de taak mislukte elke keer en kopspoor 416-408 werd nooit gevonden.
            var naRoute590 = new Dictionary<int, bool>();
            Plan? plan590 = null;
            if (Environment.GetEnvironmentVariable("ZONDER590") != "1")
            {
                plan590 = PlanNaar(kaart, q);
                if (plan590 is null) { Dbg598("geen plan"); continue; }
                foreach (var been in plan590.Benen) foreach (var (za, zv) in been.Zetten) naRoute590[za] = zv;
            }
            bool veilig = true;
            foreach (var (a, v) in zet)
            {
                if ((naRoute590.TryGetValue(a, out var nr590) ? nr590 : Fysiek(a)) == v) continue;
                var zone = _k.Zone(a);
                foreach (var (vv, _) in Volgers(a, false)) zone.UnionWith(_k.Zone(vv));
                if (zone.Contains(q.M)) { veilig = false; break; }
            }
            if (!veilig) { Dbg598($"niet veilig op {q.M}"); continue; }
            var plan = plan590 ?? PlanNaar(kaart, q);
            if (plan is null) continue;
            int totaal = plan.Kosten + 2 * keten.Count;
            if (totaal < besteKosten) { besteKosten = totaal; beste = (plan, keten); }
        }
        return beste;
    }

    /// <summary>Een keten van bekende stappen vanuit toestand q (eerste stap eventueel omkeren) die eindigt met de stap via -> m in richting r.</summary>
    private List<PlanStap>? ZoekKeten(Toestand q, int via, int m, Richting r, int max)
    {
        var res = new List<PlanStap>();
        bool Zoek(Toestand t, int diepte)
        {
            if (t.M == via && t.H == r)
            {
                var mog = _k.Mogelijkheden(t.Via, via, r).Where(x => x.Uitkomst == m).ToList();
                if (mog.Count > 0) { res.Add(new PlanStap { Van = via, Naar = m, H = r, Eis = mog[0].Eis }); return true; }
                // het eerste stuk van de proef mag ook de ingang zelf zijn zonder bekende stap (bijv. alleen kortsluiting bekend): via -> m moet dan
                // eerder gereden zijn als stap die m binnenkwam
                if (_k.Stappen.Any(s => s.Melder == via && s.Richting == r && s.Uitkomst == m)) { res.Add(new PlanStap { Van = via, Naar = m, H = r, Eis = EisVoorOvergang(via, m, r) ?? new() }); return true; }
            }
            if (t.M == via && t.H == r.Om() && t.Via == m && diepte == 0)
            {
                res.Add(new PlanStap { Van = via, Naar = m, H = r, Eis = EisVoorOvergang(m, via, r.Om()) ?? new(), Omkeer = true });
                return true;
            }
            if (diepte >= max - 1) return false;
            foreach (var (n, stap, _) in Buren(t))
            {
                if (stap.Omkeer && diepte > 0) continue;
                if (stap.H != r) continue;
                res.Add(stap);
                if (Zoek(n, diepte + 1)) return true;
                res.RemoveAt(res.Count - 1);
            }
            return false;
        }
        return Zoek(q, 0) ? res.ToList() : null;
    }

    /// <summary>
    /// WAT: één proef: rijd naar een veilige plek vóór de ingang (via -> m, richting r), zet de wissels in <paramref name="stand"/> (de rest van de nog niet gevonden
    /// adressen in de basisstand), rijd via 'via' door m en kijk waar de loc uitkomt. Daarna langs DEZELFDE weg terug naar 'via' (met dezelfde wisselstanden),
    /// pas daar gaan de proefstanden terug. Geeft de uitkomst (melder, 0 = doodlopend, -1 = kortsluiting) of null als de proef niet uit te voeren was.
    /// WAAROM: Marco 26-10 08:40 ("wissel 2 rechtdoor, naar 13 doorrijden, dan wissel 2 afbuigend en weer naar 5 en kijken wat er volgt"): heen en terug langs
    /// dezelfde weg is altijd veilig, en de wissel gaat pas om als de loc er een hele melder vandaan staat.
    /// </summary>
    private async Task<int?> Proef(int via, int m, Richting r, Dictionary<int, bool> stand, bool uitweg = false, Dictionary<int, bool>? herstel = null, IReadOnlySet<int>? zacht = null,
        Func<int, Dictionary<int, bool>?>? terugProef = null)
    {
        _terugUitslag453 = null;
        string? vorigeAfwijking577 = null;
        int twijfel643 = 0;
        for (int poging = 0; poging < 3; poging++)
        {
            var keuze = KiesProefStart(Dijkstra(), via, m, r, stand, zacht);
            if (keuze is null) { _log.Waarschuwing($"Geen veilige plek gevonden om de proef op {via} -> {m} ({r.Tekst()}) te beginnen."); return null; }
            var (plan, keten) = keuze.Value;
            if (!await VoerPlanUit(plan)) continue;
            var zet = new Dictionary<int, bool>();
            foreach (var s in keten) foreach (var (a, v) in s.Eis) zet[a] = v;
            foreach (var a in _adressen.Where(a => !_k.IsGevonden(a))) zet[a] = BasisStand(a);
            foreach (var (a, v) in stand) if (!(zacht?.Contains(a) == true && keten.Any(s => s.Eis.ContainsKey(a)))) zet[a] = v;
            if (!await ZetStand(zet, "proef")) return null;
            _k.Experimenten++;
            var melders = keten.Select(s => s.Naar).ToList();
            var richting = r;
            // bij kortsluiting: de proefwissels terug naar de stand waarmee deze stap eerder goed ging (als die er is), anders langzaam terug
            var herstelStand = herstel ?? HerstelStand(via, m, r, stand);
            _grensMelder599 = 0;
            int pieken631 = _k.Pieken631;
            _ksOpl644 = null;
            var uit = await Rijd(new RitOpdracht2 { Richting = richting, Verwacht = melders, ExtraStappen = 1, StopBijAfwijking = true, Reden = "proef", Herstel = herstelStand });
            var reeks = uit.Reeks;
            int idxM = reeks.IndexOf(m);
            // kwam de loc niet (zoals verwacht) tot m, dan is het geen geldige proef: opnieuw plannen
            bool tot = idxM >= 1 && reeks.Take(idxM + 1).SequenceEqual(new[] { reeks[0] }.Concat(melders));
            int? uitkomst = null;
            if (tot)
            {
                if (reeks.Count > idxM + 1) uitkomst = reeks[idxM + 1];
                else if (uit.Einde == RitEinde2.Kortsluiting) uitkomst = StapUitkomst.Kortsluiting;
                else if (uit.Einde == RitEinde2.Doodlopend && _grens686) uitkomst = StapUitkomst.Kortsluiting;   // BUG #686 (proef): stilval op een grens = verkeerde stand
                else if (uit.Einde == RitEinde2.Doodlopend) uitkomst = StapUitkomst.Doodlopend;
            }
            // WAT (BUG #643): kwam de loc op de volgende melder Y en gaf het daar meteen kortsluiting (de rit eindigt met kortsluiting op Y), dan is niet zeker
            // of de uitkomst 'melder Y' of 'kortsluiting na m' is: de wielen kunnen nog op de wissel van m staan. Deze proef telt dan niet (opnieuw).
            // WAAROM (simulatie kopsporenbaan vuil, start 17, zaad 6): twee proeven gaven 'kortsluiting', de controle "16, 8, 26 (kortsluiting)" telde als
            // 'melder 26', en zo werd adres 25 als wissel vastgelegd (bestaat niet); idem adres 33 bij 4 -> 12 -> 25.
            // Standaard UIT (MET643=1 = aan): in de meting met zaad 11-15 werden 3 verkenningen niet voltooid omdat de proef bleef twijfelen.
            // Tweede keer precies hetzelfde (melder Y en meteen kortsluiting): dan is 'melder Y' herhaalbaar en telt hij wel (anders blijft de proef eeuwig
            // twijfelen: simulatie Miniworld zaad 15 start 8, proef 15 -> 8 kwam steeds op 24 met kortsluiting en de verkenning werd niet voltooid).
            if (uitkomst is int y643 && y643 > 0 && uit.Einde == RitEinde2.Kortsluiting && reeks.Count == idxM + 2 && twijfel643 == y643)
                _log.Info($"Proef {via} -> {m} ({r.Tekst()}): voor de tweede keer melder {y643} met meteen kortsluiting; dat is herhaalbaar, melder {y643} telt (BUG #643).");
            else if (uitkomst is > 0 && uit.Einde == RitEinde2.Kortsluiting && reeks.Count == idxM + 2 && Environment.GetEnvironmentVariable("MET643") == "1")
            {
                twijfel643 = uitkomst.Value;
                _log.Info($"Proef {via} -> {m} ({r.Tekst()}): de loc kwam op melder {uitkomst} en gaf daar meteen kortsluiting; niet zeker of het 'melder {uitkomst}' of 'kortsluiting' is, de proef telt niet (BUG #643, nog niet getest op de baan).");
                uitkomst = null;
            }
            // WAT (BUG #631): was er tijdens deze proefrit een korte kortsluitpiek (de loc stond even stil op een blokgrens en reed daarna verder), dan telt de
            // uitkomst niet: de proef wordt opnieuw gedaan. WAAROM (simulatie met kortsluitpieken, start 8): na zo'n stop op de grens 1/12 kwam de loc bij 11
            // uit in plaats van 12, en het halveren wees daarop adres 12 en 3 aan (bestaan niet).
            if (uitkomst is not null && _k.Pieken631 > pieken631 && Environment.GetEnvironmentVariable("ZONDER631B") != "1")
            {
                _log.Info($"Tijdens de proef op {via} -> {m} ({r.Tekst()}) was er een korte kortsluitpiek; deze uitkomst telt niet, de proef wordt opnieuw gedaan (BUG #631, nog niet getest op de baan).");
                uitkomst = null;
            }
            // WAT (BUG #647): gaf de proef kortsluiting op de grens met de volgende melder en loste de kortsluitproef dat op met een andere wissel, dan hoort
            // die wissel bij deze overgang (een overloop: twee wissels samen). De proef telt dan niet en wordt opnieuw gedaan met die wissel erbij.
            // WAAROM (Marco 24-12): "wissel 1 andersom" (11 -> 12, alleen wissel 1 afbuigend) liep steeds vast in de overloop 12 -> 5 (wissel 2 rechtdoor) en
            // werd vastgelegd als 'wissel 1 afbuigend: kortsluiting'; de overloop 12 <-> 5 ontbrak in de kaart en de loc kwam er telkens weer klem.
            if (uitkomst == StapUitkomst.Kortsluiting && _ksOpl644 is (int m644, int a644, bool v644) && m644 == m && !stand.ContainsKey(a644)
                && poging < 2 && Environment.GetEnvironmentVariable("ZONDER647") != "1")
            {
                _log.Info($"Proef {via} -> {m} ({r.Tekst()}): de kortsluiting op de grens werd opgeheven door wissel {a644} {(v644 ? "afbuigend" : "rechtdoor")}; die hoort bij deze overgang (overloop). De proef wordt opnieuw gedaan met wissel {a644} erbij (BUG #647, nog niet getest op de baan).");
                // BUG #651: de proefwissel(s) in de proefstand + deze wissel = een overloop; onthouden (ook voor alle volgende ritten)
                foreach (var (px, pv) in stand.Where(kv => kv.Key != a644 && _k.IsGevonden(kv.Key) && (_k.Zone(kv.Key).Contains(m) || (_grens605 is (_, int gn651) && _k.Zone(kv.Key).Contains(gn651)))).Take(1).ToList())
                    LeerOverloop651(px, pv, a644, v644, $"proef {via} -> {m}, #647");
                stand = new Dictionary<int, bool>(stand) { [a644] = v644 };
                herstel = null;
                uitkomst = null;
                vorigeAfwijking577 = null;   // BUG #651: de herhaling met de extra wissel is een nieuwe proef (14:51:19: #577 stopte hem omdat de reeks gelijk was)
            }
            // langs dezelfde weg terug tot 'via' (de proefstanden blijven staan tot de loc daar is)
            int viaIndex = idxM >= 1 ? idxM - 1 : Math.Max(0, reeks.LastIndexOf(via));
            // BUG #453: de terugrit kan zelf ook een proef zijn (zie TerugritProef453)
            bool terug453 = false;
            if (uitkomst is int uu453 && terugProef?.Invoke(uu453) is { Count: > 0 } terugStand453 && idxM >= 1 && reeks.Count == idxM + 2 && _k.LocMelder == reeks[^1])
            { await TerugritProef453(richting, reeks, viaIndex, terugStand453); terug453 = true; }
            // na een terugrit-proef staat de loc op 'via' of (als die niet goed ging) ergens anders: dan niet blind 'langs dezelfde weg' verder
            if (!terug453 || reeks.Contains(_k.LocMelder)) await TerugNaarIndex(richting, reeks, viaIndex);
            // WAT (BUG #577): ging de proef twee keer op precies dezelfde manier anders dan gepland, dan klopt de geplande weg niet: niet nog eens proberen.
            // WAAROM (log 17-12 11:07-11:10): vier keer dezelfde rit 24 -> 32 -> 31 -> 17 en terug naar 24, vlak bij het stootjuk.
            string afw577 = string.Join(",", reeks);
            if (uitkomst is null && afw577 == vorigeAfwijking577 && (Environment.GetEnvironmentVariable("ZONDER577") != "1" && Environment.GetEnvironmentVariable("ZONDER577B") != "1"))
            { _log.Waarschuwing($"De proef op {via} -> {m} ({r.Tekst()}) ging twee keer op dezelfde manier anders dan gepland ({afw577}); niet nog eens (BUG #577)."); return null; }
            vorigeAfwijking577 = afw577;
            if (uitkomst is null) { _log.Info("De proef ging niet zoals gepland; opnieuw."); continue; }
            // WAT (BUG #599): de tegenspraak is "melder Y of kortsluiting", en deze proef gaf een kortsluiting precies op de grens met melder Y (de loc stond
            // al half op Y). Dan zegt deze proef niets: het verschil tussen de twee uitkomsten is alleen of melder Y nog net gezien werd vóór de kortsluiting.
            // WAAROM (kopsporenbaan vuil start 17): zo werd adres 2 vastgelegd als wissel bij 416 (vals); de kortsluiting kwam in beide ritten van wissel 7.
            if (Environment.GetEnvironmentVariable("MET599") == "1" && uitkomst == StapUitkomst.Kortsluiting && _grensMelder599 > 0 && _enkel599 && _tegenspraak599 is (int ua, int ub)
                && (ua == StapUitkomst.Kortsluiting && ub == _grensMelder599 || ub == StapUitkomst.Kortsluiting && ua == _grensMelder599))
            {
                _log.Waarschuwing($"Proef {via} -> {m} ({r.Tekst()}): kortsluiting op de grens met melder {_grensMelder599}; dat is geen bruikbare uitkomst voor 'melder {_grensMelder599} of kortsluiting' (BUG #599, nog niet getest op de baan).");
                return null;
            }
            _log.Vondst($"Proef {via} -> {m} ({r.Tekst()}): {StapUitkomst.Tekst(uitkomst.Value)}.");
            // proefstanden van nog niet gevonden adressen terug (de loc staat nu een melder voor de knoop)
            var basis = _adressen.Where(a => !_k.IsGevonden(a) && Fysiek(a) != BasisStand(a)).ToDictionary(a => a, a => BasisStand(a));
            // BUG #398 (simulatie met start op 17): de terugrit kwam ergens anders uit (21 -> 24 -> 129 in plaats van 14); de proefstanden (10, 11) gingen toen op 129 terug,
            // waarna de weg terug (129 -> 24) niet meer klopte en de loc in de binnenring opgesloten raakte. Alleen terugzetten als de loc echt terug is waar hij hoort.
            bool terugGoed = _k.LocMelder == reeks[Math.Clamp(viaIndex, 0, reeks.Count - 1)];
            if (basis.Count > 0 && ProefPlek(_k.LocMelder) && terugGoed) await ZetStand(basis, "proef terug");
            return uitkomst;
        }
        return null;
    }

    /// <summary>BUG #453: uitslag van de laatste terugrit-proef: null = niet gedaan of niets te concluderen, true = de loc week direct na de knoop af
    /// (de wissel zit in de groep die op de terugweg om stond), false = de loc kwam gewoon terug (de wissel zit daar niet in).</summary>
    private bool? _terugUitslag453;

    /// <summary>
    /// WAT (BUG #453): de rit terug na een proef gebruiken als tweede proef. De loc staat op de uitkomst, net voorbij de knoop. Een groep nog verdachte adressen
    /// gaat om naar de stand die eerder kortsluiting gaf; dan rijdt de loc terug. Rijdt hij gewoon terug tot 'via', dan zit de wissel niet in die groep.
    /// Komt hij direct na de knoop op een andere melder uit, dan zit hij er wel in: dan langs dezelfde weg terug naar de uitkomst, de groep terugzetten en
    /// alsnog naar 'via'.
    /// WAAROM (Marco 29-11 16:16, "veel sneller"): de wissel die bij de heenweg vanaf een gesplitste tak kortsluiting gaf (regel #169), wordt op de terugweg
    /// van de puntzijde bereden; in de verkeerde stand stuurt hij de loc dan naar de andere tak, zonder kortsluiting. Zo levert de terugrit, die toch al
    /// gereden moest worden, dezelfde informatie als een extra proef.
    /// </summary>
    private async Task TerugritProef453(Richting richting, List<int> reeks, int viaIndex, Dictionary<int, bool> terugStand)
    {
        if (!ProefPlek(_k.LocMelder)) return;
        int m = reeks[^2], via = reeks[viaIndex];
        var terug = new List<int>();
        for (int j = reeks.Count - 2; j >= viaIndex; j--) terug.Add(reeks[j]);
        var vorig = terugStand.Keys.ToDictionary(x => x, Fysiek);
        _log.Stap($"De terugrit is ook een proef: adres {string.Join(", ", terugStand.Keys)} {(terugStand.Count == 1 ? "staat" : "staan")} nu zoals bij de kortsluiting (BUG #453, nog niet getest op de baan).");
        if (!await ZetStand(terugStand, "proef op de terugweg")) return;   // geen extra rit: telt niet als proef
        var r2 = await Rijd(new RitOpdracht2 { Richting = richting.Om(), Verwacht = terug, StopBijAfwijking = true, Reden = "terug langs dezelfde weg (ook een proef)", Herstel = vorig, NietVastleggen = Environment.GetEnvironmentVariable("MET453V") != "1" });
        var q = r2.Reeks;
        if (r2.Einde == RitEinde2.Geparkeerd && r2.AfwijkingIndex is null && q.Count >= 1 && q[^1] == via)
        {
            _terugUitslag453 = false;
            _log.Info($"Terugrit-proef: gewoon terug tot melder {via}; daaruit wordt niets geconcludeerd (alleen een afwijking telt).");
            return;
        }
        if (q.Count >= 3 && q[0] == reeks[^1] && q[1] == m && q[2] != via && r2.Einde != RitEinde2.Kortsluiting)
        {
            _terugUitslag453 = true;
            _log.Vondst($"Terugrit-proef: na melder {m} naar melder {q[2]} in plaats van {via}: de wissel zit bij adres {string.Join(", ", terugStand.Keys)}.");
            await TerugNaarIndex(richting.Om(), q, 0);
            if (_k.LocMelder == q[0] && ProefPlek(_k.LocMelder)) await ZetStand(vorig, "terugrit-proef terug");
            return;
        }
        _log.Info("De terugrit-proef ging niet zoals gepland; geen conclusie (BUG #453).");
    }

    /// <summary>WAT: de stand van de proefwissels waarmee de stap via -> m (richting r) eerder wel goed ging (geen kortsluiting); leeg als die niet bekend is.</summary>
    private Dictionary<int, bool> HerstelStand(int via, int m, Richting r, IReadOnlyDictionary<int, bool> stand)
    {
        var goed = _k.Stappen.Where(s => s.Melder == m && s.Richting == r && s.Uitkomst > 0 && (s.Via == via || via == 0))
                             .OrderBy(s => s.Afgeleid).ThenByDescending(s => s.Aantal).FirstOrDefault();
        return goed is null ? new Dictionary<int, bool>() : stand.Keys.ToDictionary(a => a, a => goed.Stand.Contains(a));
    }

    /// <summary>WAT: rijdt de loc na een proef langs de gereden weg terug tot melder reeks[<paramref name="doel"/>] (en daarna eventueel nog naar
    /// <paramref name="verder"/>) en parkeert daar. WAAROM: met dezelfde wisselstanden is de weg terug altijd berijdbaar; pas daarna gaan de proefstanden terug.</summary>
    private async Task TerugNaarIndex(Richting h, List<int> reeks, int doel, int verder = 0)
    {
        doel = Math.Clamp(doel, 0, reeks.Count - 1);
        // Waar staat de loc nu? Normaal op het eind van de rit; na een blokproef op een korte melder kan hij een melder verder staan.
        int eind = reeks.LastIndexOf(_k.LocMelder);
        var terug = new List<int>();
        if (eind < 0 && _k.LocRichting == h && _k.LocVia == reeks[^1]) { terug.Add(reeks[^1]); eind = reeks.Count - 1; }
        else if (eind < 0) { eind = reeks.Count - 1; _k.LocMelder = reeks[^1]; _k.LocVia = reeks.Count >= 2 ? reeks[^2] : 0; _k.LocRichting = h; }
        else if (_k.LocRichting == h) { _k.LocVia = eind >= 1 ? reeks[eind - 1] : _k.LocVia; }
        for (int j = eind - 1; j >= doel; j--) terug.Add(reeks[j]);
        if (verder > 0) terug.Add(verder);
        if (terug.Count == 0) return;
        _monitor.Bijwerken();
        await Rijd(new RitOpdracht2 { Richting = h.Om(), Verwacht = terug, StopBijAfwijking = true, Reden = "terug langs dezelfde weg" });
    }

    /// <summary>WAT: mag hier een nog niet gevonden adres omgezet worden? Alleen op een melder die geen kruising is (niet aan beide kanten twee of meer buren,
    /// niet afhankelijk van de ingang) en die niet heel kort is. WAAROM: een nog niet gevonden wissel kan overal liggen; in het midden van een gewone
    /// melder staat de loc er niet op, maar op een Engelse wissel (zoals melder 24) ligt de tong overal onder de loc (simulatie: wissel 10 bij melder 24).</summary>
    private readonly HashSet<Toestand> _binnen598 = new();
    private int _grensMelder599;

    private static void Dbg598(string reden) { if (Environment.GetEnvironmentVariable("DEBUG598") == "1") Console.WriteLine("      proefstart: " + reden); }

    private bool ProefPlek(int m)
    {
        if (m <= 0) return false;
        if (_k.KantBuren(m, Richting.Vooruit).Count >= 2 && _k.KantBuren(m, Richting.Achteruit).Count >= 2) return false;
        if (_k.ViaAfhankelijk(m, Richting.Vooruit) || _k.ViaAfhankelijk(m, Richting.Achteruit)) return false;
        if (_k.SoloTijd.TryGetValue(m, out var t) && t > 0 && t < 1.0) return false;
        return true;
    }

    // ================================================================ dekking: nog niet gevonden adressen over de bekende baan testen

    /// <summary>Een rit waarin alle nog niet gevonden adressen die op dat stuk nog niet getest zijn tegelijk omgezet worden.</summary>
    internal sealed class DekkingRit
    {
        public Toestand Start;
        public List<int> Pad = new();
        public Dictionary<int, bool> Eis = new();
        public List<int> Adressen = new();
        public int Winst;
        public string Sleutel = "";
        public string Omschrijving = "";
        /// <summary>BUG #641: index in Pad van de melder vóór het stootjuk waar de loc omkeert (0 = niet omkeren).</summary>
        public int Omkeer;
        /// <summary>BUG #660: de rit begint met omkeren: de loc rijdt eerst naar deze plek (zelfde melder als Start, andere richting) en keert daar om.</summary>
        public Toestand? PlanStart660;
    }

    /// <summary>WAT: zoekt vanaf de bereikbare plekken het stuk bekende baan (hoogstens 25 stappen in één richting, zonder wissels om te zetten onderweg) waarop
    /// het meeste nog te testen is. WAAROM: alle nog niet gevonden adressen tegelijk omzetten en een lang stuk rijden test veel in één rit; adressen die niet
    /// bestaan (bijv. 3, 4, 7, 8, 11, 12) vallen zo snel af.</summary>
    private IEnumerable<DekkingRit> DekkingRitten()
    {
        var open = _adressen.Where(a => !_k.IsGevonden(a)).ToList();
        if (open.Count == 0) yield break;
        var kaart = Dijkstra();
        var ritten = new List<(DekkingRit Rit, double Score)>();
        bool dbg = Environment.GetEnvironmentVariable("MARCO2_DEBUG") == "1";
        // WAT (BUG #660): ook vanaf een plek waar de loc eerst omkeert (zelfde melder, andere richting, zonder 'via'). WAAROM (voorbeeldbaan Inglenook): op een
        // stuk tussen twee stootjukken (31 - 32) kwam elke bereikbare toestand vlak voor een stootjuk uit ("pad te kort"); de dekkingsrit vanaf 31 na het
        // omkeren werd nooit bekeken, er werd geen enkel adres getest en de verkenning stond toch op 'voltooid' (2 van de 4 melders, 0 van de 2 wissels).
        var plekken660 = kaart.Kosten.OrderBy(kv => kv.Value).Take(60).ToList();
        // Standaard UIT (MET660=1 = aan): in de simulatie Miniworld (vuil, zaad 1, start 13, streng) gaf het de valse wissel 3 en op de kopsporenbaan
        // (vuil, zaad 3, start 26) 'voltooid' met 19 van de 22 melders.
        if (Environment.GetEnvironmentVariable("MET660") == "1")
            foreach (var (s0, kost0) in plekken660.ToList())
            {
                var om = new Toestand(s0.M, 0, s0.H.Om());
                if (!plekken660.Any(p => p.Key.Equals(om))) plekken660.Add(new KeyValuePair<Toestand, int>(om, kost0 + 1));
            }
        foreach (var (s, kost) in plekken660)
        {
            var rit = SimuleerDekking(s, open);
            if (rit is not null && s.Via == 0 && !kaart.Kosten.ContainsKey(s))
            {
                // de loc kan hier alleen komen door eerst in de andere richting op deze melder aan te komen en dan om te keren
                var aankomst = kaart.Kosten.Keys.Where(k => k.M == s.M && k.H == s.H.Om()).OrderBy(k => kaart.Kosten[k]).FirstOrDefault();
                if (aankomst.M == 0) continue;
                rit.PlanStart660 = aankomst;
            }
            if (dbg) _log.Info($"DEBUG dekking vanaf {s.M}<{s.Via}{s.H}: {(rit is null ? "geen (" + _dekkingWaarom + ")" : $"winst {rit.Winst} pad {string.Join("-", rit.Pad)}")}");
            if (rit is null || rit.Winst == 0) continue;
            ritten.Add((rit, rit.Winst / (double)(kost + rit.Pad.Count + 6)));
        }
        // de beste paar (de taakkeuze neemt de goedkoopste die ook echt te plannen is)
        foreach (var (rit, _) in ritten.OrderByDescending(x => x.Score).Take(5)) yield return rit;
    }

    private string _dekkingWaarom = "";
    private DekkingRit? SimuleerDekking(Toestand s, List<int> open)
    {
        var rit = new DekkingRit { Start = s, Pad = { s.M } };
        var t = s;
        var gebruikt = new HashSet<string>();
        var eisVanStap411 = new List<List<int>>();   // per stap de eisen die die stap als eerste toevoegde (BUG #411)
        // WAT (BUG #598): de stand die nodig is om op het begin van de rit aan te komen (Via -> M) telt mee: de rit kan geen stap nemen waarvoor een wissel
        // anders moet staan dan bij het binnenkomen. WAAROM (simulatie ballonlus): de rit 6-5-4-3 begon met binnenkomen 3 -> 6 (wissel 1 afbuigend) en had
        // voor 4 -> 3 wissel 1 rechtdoor nodig: in een keerlus komt de loc twee keer over dezelfde wissel. Die rit was nooit uit te voeren en de verkenning
        // bleef daardoor 'niet af'. Zonder bekende eis (of ZONDER598=1) blijft het zoals het was.
        Dictionary<int, bool> binnen598 = new();
        // (alleen voor een beginplek waarvoor de dekkingsrit eerder niet te plannen was: altijd toepassen maakte de ritten korter en de simulaties met vuil
        // spoor langzamer, 133 -> 154 min, met één valse wissel op de kopsporenbaan)
        if (s.Via > 0 && _binnen598.Contains(s) && Environment.GetEnvironmentVariable("ZONDER598") != "1" && Environment.GetEnvironmentVariable("ZONDER598B") != "1" && EisVoorOvergang(s.Via, s.M, s.H) is { } e598)
            binnen598 = e598.Where(kv => _k.IsGevonden(kv.Key) && _k.RelevantInKnoop(s.Via, s.H).Contains(kv.Key)).ToDictionary(kv => kv.Key, kv => kv.Value);   // alleen gevonden wissels van deze knoop
        for (int stap = 0; stap < 25; stap++)
        {
            var opties = _k.Mogelijkheden(t.Via, t.M, t.H).Where(o => o.Uitkomst > 0 && o.Eis.All(e => (!rit.Eis.TryGetValue(e.Key, out var v) || v == e.Value)
                && (!binnen598.TryGetValue(e.Key, out var b598) || b598 == e.Value))).ToList();
            if (opties.Count == 0)
            {
                // WAT (BUG #641): eindigt het stuk bij een kopspoor (na deze melder is het in deze richting doodlopend, stootjuk), dan keert de loc hier om en
                // rijdt de rit in de andere richting verder terug, met dezelfde wisselstanden: zo wordt een kopspoor heen én terug in één rit getest.
                // WAAROM (Marco 23-12: "alle wissels 1 keer om en de ronde rijden", ook voor andere banen): op de kopsporenbaan liggen 15 van de 22 stukken in
                // geen enkele ronde; daar ging elke richting als aparte dekkingsrit, met steeds een stuk rijden ertussen om bij het begin te komen.
                // (standaard uit, MET641=1: in de meting met 10 toevalsreeksen 2 valse wissels meer dan zonder, en niet sneller)
                if (rit.Omkeer == 0 && rit.Pad.Count >= 2 && Environment.GetEnvironmentVariable("MET641") == "1"
                    && _k.Stappen.Any(x => x.Melder == t.M && x.Richting == t.H && x.Uitkomst == StapUitkomst.Doodlopend && !x.Afgeleid)
                    && !_k.Stappen.Any(x => x.Melder == t.M && x.Richting == t.H && x.Uitkomst > 0))
                {
                    rit.Omkeer = rit.Pad.Count - 1;
                    t = new Toestand(t.M, 0, t.H.Om());
                    continue;
                }
                break;
            }
            // WAT: kies de tak met de meeste nog niet geteste overgangen, en kijk daarbij ook één stap verder.
            // WAAROM (BUG #421, simulatie start 13): bij 24 (achteruit vanaf 21) was 24 -> 14 en 24 -> 129 gelijk 'nieuw' gewogen op deze stap alleen;
            // de rit koos steeds 14, zodat 24 -> 129 -> 14 nooit getest werd en adressen 3, 4, 7, 8, 11, 12 niet 'zonder effect' werden.
            int Ongetest421(int van, int naar) => open.Count(a => !_k.IsGetest(a, van, naar));
            int Verder421((int Uitkomst, Dictionary<int, bool> Eis, bool Terugval, int Aantal) o)
            {
                var volgende = _k.Mogelijkheden(t.M, o.Uitkomst, t.H).Where(o2 => o2.Uitkomst > 0
                    && o2.Eis.All(e => (!rit.Eis.TryGetValue(e.Key, out var v1) || v1 == e.Value) && (!o.Eis.TryGetValue(e.Key, out var v2) || v2 == e.Value)));
                return volgende.Select(o2 => Ongetest421(o.Uitkomst, o2.Uitkomst)).DefaultIfEmpty(0).Max();
            }
            var keuze = opties.OrderByDescending(o => 2 * Ongetest421(t.M, o.Uitkomst) + Verder421(o)).ThenByDescending(o => o.Aantal).First();
            var sleutel = $"{t.M}>{keuze.Uitkomst}";
            // WAT: met één wisselstand kan de loc niet twee keer door dezelfde melder naar dezelfde opvolger rijden als hij er de tweede keer van een
            // andere voorganger binnenkomt: dan komt hij via een ander been van een wissel binnen, en die wissel moet daarvoor anders staan. De rit
            // stopt dan vóór die tweede keer.
            // WAAROM (BUG #411, simulatie met sectiescheiding, start 17: 349 keer dezelfde lus): de dekkingsrit 21 - 24 - 129 - 10 - ... - 4 - 129 - 10 zette
            // wissel 9 afbuigend voor 4 -> 129, maar daarmee gaf 24 -> 129 kortsluiting; zo eindeloos.
            int nu411 = rit.Pad.Count - 1;
            bool tweedeKeer411 = false;
            for (int k = 1; k < nu411; k++)
                if (rit.Pad[k] == t.M && rit.Pad[k + 1] == keuze.Uitkomst && rit.Pad[k - 1] != rit.Pad[nu411 - 1]) tweedeKeer411 = true;
            if (tweedeKeer411)
            {
                // de laatste stap (binnenkomen van de andere kant) weer weghalen, met de eisen die alleen die stap had
                rit.Pad.RemoveAt(nu411);
                if (eisVanStap411.Count > 0) foreach (var a in eisVanStap411[^1]) rit.Eis.Remove(a);
                break;
            }
            var nieuw411 = keuze.Eis.Keys.Where(a => !rit.Eis.ContainsKey(a)).ToList();
            eisVanStap411.Add(nieuw411);
            foreach (var (a, v) in keuze.Eis) rit.Eis[a] = v;
            rit.Pad.Add(keuze.Uitkomst);
            if (!gebruikt.Add(sleutel)) break;
            t = new Toestand(keuze.Uitkomst, t.M, t.H);
        }
        if (rit.Pad.Count < 2) { _dekkingWaarom = "pad te kort"; return null; }
        var adressen = new HashSet<int>();
        // BUG #397: adressen die op een stuk van deze rit samen met een ander adres kortsluiting gaven, gaan in deze rit niet om
        var nietSamen = new HashSet<int>();
        var stukken = Enumerable.Range(1, rit.Pad.Count - 1).Select(i => $"{rit.Pad[i - 1]}>{rit.Pad[i]}").ToHashSet();
        foreach (var g in _k.NietSamen)
        {
            var delen = g.Split('|');
            if (!stukken.Contains(delen[1])) continue;
            var (van, naar) = (int.Parse(delen[1].Split('>')[0]), int.Parse(delen[1].Split('>')[1]));
            var groep = delen[0].Split(',').Select(int.Parse).Where(open.Contains).ToList();
            // hoogstens één van de groep: die op deze rit nog het meest te testen heeft (een die al ergens anders uit de groep weg moest, telt niet)
            // WAT (BUG #629): is de groep groot (standaard 9 of meer adressen; met 4 gaf de simulatie met vuil spoor valse wissels), dan mag de helft van de groep tegelijk om in plaats van één.
            // WAAROM (log Marco 22-12 08:32): een kortsluiting door een combinatie gaf een groep van 28 adressen; daarna testte elke dekkingsrit over die stukken
            // maar één adres (meer dan 2 uur rijden voor adressen zonder effect). Met de helft gaat het als halveren: geeft de helft weer een kortsluiting door een
            // combinatie, dan ontstaat vanzelf een kleinere groep (de helft daarvan), tot hoogstens 3 adressen (de kruiswissel-gevallen uit #397: weer één tegelijk).
            int max629 = Environment.GetEnvironmentVariable("ZONDER629") != "1" && groep.Count >= (int.TryParse(Environment.GetEnvironmentVariable("DREMPEL629"), out var d629) ? d629 : 9) ? (groep.Count + 1) / 2 : 1;
            var volgorde629 = groep.Where(a => !nietSamen.Contains(a))
                .OrderByDescending(a => Enumerable.Range(1, rit.Pad.Count - 1).Count(i => !_k.IsGetest(a, rit.Pad[i - 1], rit.Pad[i]))).ThenBy(a => a).ToList();
            // al gevonden wissels uit de groep (de waarschijnlijke combinatie, zoals 9 en 10 van de kruiswissel) blijven hoogstens één tegelijk; alleen de nog niet
            // gevonden adressen gaan met de helft tegelijk (MET629ALLES=1: de helft van de hele groep, eerste poging, gaf in de simulatie met twee trajecten een fout)
            var houd = max629 == 1 || Environment.GetEnvironmentVariable("MET629ALLES") == "1" ? volgorde629.Take(max629).ToHashSet()
                : volgorde629.Where(_k.IsGevonden).Take(1).Concat(volgorde629.Where(a => !_k.IsGevonden(a)).Take((groep.Count(a => !_k.IsGevonden(a)) + 1) / 2)).ToHashSet();
            foreach (var a in groep) if (!houd.Contains(a)) nietSamen.Add(a);
        }
        // WAT (BUG #662): een adres dat de rit zelf in een vaste stand nodig heeft (rit.Eis), wordt in deze rit niet gevarieerd: het telt niet als getest.
        // WAAROM (voorbeeldbaan Inglenook, start op 33): wissel 1 moest afbuigend staan om 33 en 34 te bereiken; "adres 1 omgezet" (= afbuigend) gaf dan
        // natuurlijk "geen effect" en wissel 1 werd als 'zonder effect' afgeschreven, terwijl hij rechtdoor naar 32 gaat. Ook niet: een adres dat nu al in de
        // 'omgezette' stand staat (de kortsluitproef liet hem zo staan): omzetten verandert dan niets.
        // Standaard UIT (MET662=1 = aan): op de kopsporenbaan (vuil, zaad 3, start 12) werden zo wissel 19 en 20 nooit omgezet en stopte de verkenning met 11 van de 22 melders.
        bool met662 = Environment.GetEnvironmentVariable("MET662") == "1";
        for (int i = 1; i < rit.Pad.Count; i++)
            foreach (var a in open) if (!nietSamen.Contains(a) && !(met662 && (rit.Eis.ContainsKey(a) || Fysiek(a) != BasisStand(a))) && !_k.IsGetest(a, rit.Pad[i - 1], rit.Pad[i])) { adressen.Add(a); rit.Winst++; }
        // de nog niet gevonden adressen gaan op de startplek om: dat moet een geschikte plek zijn (geen kruising, niet te kort)
        if (!ProefPlek(s.M)) { _dekkingWaarom = "geen proefplek"; return null; }
        // de wissels die de rit nodig heeft, moeten op de startplek veilig om te zetten zijn
        foreach (var (a, v) in rit.Eis)
        {
            if (Fysiek(a) == v) continue;
            var zone = _k.Zone(a);
            if (zone.Contains(s.M)) { _dekkingWaarom = $"wissel {a} ligt hier"; return null; }
        }
        rit.Adressen = adressen.OrderBy(a => a).ToList();
        rit.Sleutel = $"D|{s.M}|{s.Via}|{s.H}|{string.Join(",", rit.Pad)}|{string.Join(",", rit.Adressen)}";
        rit.Omschrijving = $"adres {string.Join(", ", rit.Adressen)} tegelijk omgezet testen over {string.Join(" - ", rit.Pad)} ({s.H.Tekst()}" + (rit.Omkeer > 0 ? $", omkeren bij {rit.Pad[rit.Omkeer]})" : ")");
        if (rit.Omkeer > 0 && rit.Omkeer == rit.Pad.Count - 1) rit.Omkeer = 0;   // niets na het omkeren
        return rit;
    }

    /// <summary>WAT: de dekkingsrit uitvoeren. Komt de loc ergens anders uit (of kortsluiting), dan rijdt hij langs dezelfde weg terug tot een melder vóór die knoop
    /// en gaan de adressen daar terug; de tegenspraak-taak zoekt daarna uit welk adres het was.</summary>
    private async Task<bool> DoeDekking(Taak t)
    {
        var d = t.Dekking!;
        if (!await VoerPlanUit(t.Plan!)) return false;
        if (!Hier.Equals(d.PlanStart660 ?? d.Start)) return false;   // BUG #660: met omkeren begint de rit op dezelfde melder in de andere richting
        var zet = new Dictionary<int, bool>(d.Eis);
        foreach (var a in d.Adressen) zet[a] = !BasisStand(a);
        if (!await ZetStand(zet, "dekking")) return false;
        var basis = d.Adressen.ToDictionary(a => a, a => BasisStand(a));
        // BUG #641: met omkeren bij een kopspoor eerst tot de melder vóór het stootjuk, daarna in de andere richting de rest
        var pad1 = d.Omkeer > 0 ? d.Pad.Take(d.Omkeer + 1).ToList() : d.Pad;
        var uit = await Rijd(new RitOpdracht2 { Richting = d.Start.H, Verwacht = pad1.Skip(1).ToList(), StopBijAfwijking = true, Reden = "adressen testen", Herstel = basis });
        var reeks = uit.Reeks;
        int goed = 0;
        for (int i = 1; i < reeks.Count && i < pad1.Count && reeks[i] == pad1[i]; i++)
        {
            foreach (var a in d.Adressen) _k.MarkeerGetest(a, pad1[i - 1], pad1[i]);
            goed = i;
        }
        bool afwijking = uit.Einde is RitEinde2.Kortsluiting or RitEinde2.Doodlopend || uit.AfwijkingIndex is not null;
        if (!afwijking && d.Omkeer > 0 && goed == d.Omkeer)
        {
            var pad2 = d.Pad.Skip(d.Omkeer).ToList();   // begint met de omkeermelder
            var uit2 = await Rijd(new RitOpdracht2 { Richting = d.Start.H.Om(), Verwacht = pad2.Skip(1).ToList(), StopBijAfwijking = true, Reden = "adressen testen (terug uit het kopspoor)", Herstel = basis });
            int goed2 = 0;
            for (int i = 1; i < uit2.Reeks.Count && i < pad2.Count && uit2.Reeks[i] == pad2[i]; i++)
            {
                foreach (var a in d.Adressen) _k.MarkeerGetest(a, pad2[i - 1], pad2[i]);
                goed2 = i;
            }
            bool afw2 = uit2.Einde is RitEinde2.Kortsluiting or RitEinde2.Doodlopend || uit2.AfwijkingIndex is not null;
            if (!afw2)
            {
                _log.Info($"Adres {string.Join(", ", d.Adressen)}: geen effect op {string.Join(" - ", d.Pad)} (heen en terug, BUG #641).");
                if (!ProefPlek(uit2.Reeks[^1]))
                {
                    int j = uit2.Reeks.Count - 2;
                    while (j > 0 && !ProefPlek(uit2.Reeks[j])) j--;
                    await TerugNaarIndex(d.Start.H.Om(), uit2.Reeks, j);
                }
                await ZetStand(basis, "dekking terug");
                return true;
            }
            _log.Vondst($"Met adres {string.Join(", ", d.Adressen)} omgezet ging de loc op de terugweg na melder {uit2.Reeks[Math.Min(goed2, uit2.Reeks.Count - 1)]} ergens anders heen ({(uit2.Einde == RitEinde2.Kortsluiting ? "kortsluiting" : uit2.Einde == RitEinde2.Doodlopend ? "doodlopend" : "melder " + uit2.Reeks[^1])}); dat wordt uitgezocht.");
            await TerugNaarIndex(d.Start.H.Om(), uit2.Reeks, Math.Max(0, goed2 - 1), goed2 == 0 ? 0 : 0);
            await ZetStand(basis, "dekking terug");
            return true;
        }
        if (!afwijking && d.Omkeer > 0) afwijking = true;   // (de heenweg kwam niet tot het omkeerpunt)
        if (!afwijking)
        {
            _log.Info($"Adres {string.Join(", ", d.Adressen)}: geen effect op {string.Join(" - ", d.Pad)}.");
            // terugzetten mag alleen op een geschikte plek (niet op een kruising); anders eerst langs dezelfde weg terug tot zo'n plek
            if (!ProefPlek(reeks[^1]))
            {
                int j = reeks.Count - 2;
                while (j > 0 && !ProefPlek(reeks[j])) j--;
                await TerugNaarIndex(d.Start.H, reeks, j);
            }
            await ZetStand(basis, "dekking terug");
            return true;
        }
        _log.Vondst($"Met adres {string.Join(", ", d.Adressen)} omgezet ging de loc na melder {reeks[Math.Min(goed, reeks.Count - 1)]} ergens anders heen ({(uit.Einde == RitEinde2.Kortsluiting ? "kortsluiting" : uit.Einde == RitEinde2.Doodlopend ? "doodlopend" : "melder " + reeks[^1])}); dat wordt uitgezocht.");
        // terug tot een melder vóór de knoop waar het anders ging (een hele melder ervandaan), dan pas de adressen terug
        await TerugNaarIndex(d.Start.H, reeks, Math.Max(0, goed - 1), goed == 0 ? d.Start.Via : 0);
        await ZetStand(basis, "dekking terug");
        return true;
    }
}
