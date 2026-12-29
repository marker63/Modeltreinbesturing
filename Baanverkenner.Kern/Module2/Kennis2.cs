using System.Text.Json.Serialization;

namespace Baanverkenner.Kern;

// =====================================================================================================================
//  BAANVERKENNER MODULE 2 - wat de verkenner weet
//
//  WAT: alle kennis van module 2 over de baan, in één bestand dat ook in de voortgang (VerkenStatus.Module2) bewaard wordt.
//  WAAROM: module 1 hield zijn kennis op veel plekken tegelijk bij (overgangen, doorgangen, kortsluitpunten, oplossingen, eisen),
//  waardoor die elkaar konden tegenspreken. Module 2 heeft één bron van waarheid: de gereden STAPPEN. De baankaart (rapport,
//  melderschema, blokkenschema, wisselstraten) wordt daar telkens opnieuw uit opgebouwd (zie BaanVerkenner2.Kaart.cs).
//
//  Begrippen:
//   - Stap: de loc kwam vanaf melder Via melder Melder binnen, reed in Richting verder en kwam bij Uitkomst
//     (een melder, of 0 = doodlopend, of -1 = kortsluiting), met de wissels in Stand (Dinamo-commando's die afbuigend stonden).
//   - Ingang: (Via, Melder, Richting). Bij een gewone melder hangt de uitkomst niet van Via af; bij een Engelse wissel in één
//     melder (zoals melder 24) wel. Daarom wordt Via altijd bewaard.
//   - Knoop: het stuk spoor tussen twee melders waar de wissels liggen. Twee melder-einden horen bij dezelfde knoop als de loc
//     van het ene naar het andere is gereden. Een wissel die bij een knoop hoort, telt mee bij elke stap door die knoop, in
//     beide richtingen (een wissel van achteren bereden in de verkeerde stand geeft kortsluiting).
//   - Relevant: de wissels waarvan bewezen is dat ze de uitkomst van een ingang veranderen (gevonden door één adres om te zetten
//     en verder alles gelijk te houden).
// =====================================================================================================================

/// <summary>Uitkomst van een stap: een meldernummer (&gt; 0), of een van deze twee bijzondere waarden.</summary>
public static class StapUitkomst
{
    /// <summary>Er kwam geen nieuwe melder: einde spoor (stootjuk) of de loc kon niet verder.</summary>
    public const int Doodlopend = 0;
    /// <summary>Dinamo meldde kortsluiting.</summary>
    public const int Kortsluiting = -1;
    public static string Tekst(int u) => u > 0 ? $"melder {u}" : u == Doodlopend ? "doodlopend" : "kortsluiting";
}

/// <summary>Eén gereden (of afgeleide) stap. Zie de uitleg bovenaan dit bestand.</summary>
public class StapWaarneming
{
    /// <summary>Melder waar de loc vandaan kwam (0 = onbekend, bijv. bij de start).</summary>
    public int Via { get; set; }
    public int Melder { get; set; }
    public Richting Richting { get; set; }
    /// <summary>Alle wisseladressen die afbuigend stonden (Dinamo-commando), gesorteerd.</summary>
    public List<int> Stand { get; set; } = new();
    /// <summary>Melder (&gt; 0), 0 = doodlopend, -1 = kortsluiting.</summary>
    public int Uitkomst { get; set; }
    public int Aantal { get; set; }
    /// <summary>Niet zelf gereden maar afgeleid: de omgekeerde van een gereden doorgang (dezelfde wisselstanden, andere richting).</summary>
    public bool Afgeleid { get; set; }
    /// <summary>De loc keerde in <see cref="Melder"/> om en reed terug naar waar hij vandaan kwam (dan is Via niet bekend).</summary>
    public bool Terug { get; set; }
    public DateTime Laatst { get; set; }
    /// <summary>Gemeten rijtijd (s) van het binnenkomen van Melder tot het binnenkomen van Uitkomst, omgerekend naar verkensnelheid (0 = niet gemeten).</summary>
    public double Seconden { get; set; }
    public int Metingen { get; set; }

    [JsonIgnore] public string IngangSleutel => Kennis2.Sleutel(Via, Melder, Richting);
    public override string ToString() => $"{(Via > 0 ? Via + " -> " : "")}{Melder} ({Richting.Tekst()}) -> {StapUitkomst.Tekst(Uitkomst)} [{(Stand.Count == 0 ? "alle rechtdoor" : "afbuigend " + string.Join(",", Stand))}]";
}

/// <summary>Een gevonden wissel: bij ingang (Via, Melder, Richting) gaf adres <see cref="Adres"/> rechtdoor <see cref="Rechtdoor"/> en afbuigend
/// <see cref="Afbuigend"/> (melder, 0 = doodlopend, -1 = kortsluiting, null = nog niet los gereden), met de andere relevante wissels in <see cref="Stand"/>.</summary>
public class WisselVondst2
{
    public int Adres { get; set; }
    public int Via { get; set; }
    public int Melder { get; set; }
    public Richting Richting { get; set; }
    public int? Rechtdoor { get; set; }
    public int? Afbuigend { get; set; }
    public List<int> Stand { get; set; } = new();
    public DateTime Tijd { get; set; }
}

/// <summary>Alles wat module 2 weet; wordt in de voortgang bewaard zodat stoppen en hervatten niets kost.</summary>
public class Kennis2
{
    public List<StapWaarneming> Stappen { get; set; } = new();
    /// <summary>Per ingang (sleutel <see cref="Sleutel"/>) de wisseladressen die daar bewezen invloed hebben.</summary>
    public Dictionary<string, List<int>> Relevant { get; set; } = new();
    public List<WisselVondst2> Vondsten { get; set; } = new();
    /// <summary>BUG #591: de rondritten (werkwijze van Marco) zijn gedaan; bij hervatten niet opnieuw.</summary>
    public bool RondeKlaar591 { get; set; }
    /// <summary>BUG #592: hoe vaak de loc kwijtraakte na een melder in een richting (sleutel "melder|richting").</summary>
    public Dictionary<string, int> Kwijt592 { get; set; } = new();
    /// <summary>BUG #592: stukken waar de loc steeds kwijtraakt (vuil, defect, los contact?); worden gemeden tot het eind.</summary>
    public HashSet<string> Verdacht592 { get; set; } = new();
    /// <summary>BUG #592: ook aan het eind niet gelukt: blijft gemeden en staat als waarschuwing in het rapport.</summary>
    public HashSet<string> Definitief592 { get; set; } = new();
    /// <summary>BUG #592: de laatste poging op de verdachte stukken is begonnen.</summary>
    public bool EindPoging592 { get; set; }
    /// <summary>Per adres de overgangen ("a-b", kleinste melder eerst) waarover het adres al omgezet is zonder dat er iets veranderde.</summary>
    public Dictionary<int, List<string>> Getest { get; set; } = new();
    /// <summary>Dinamo-blok per melder.</summary>
    public Dictionary<int, int> Blokken { get; set; } = new();
    /// <summary>Hoe lang (s, op kruipsnelheid) de loc alléén op deze melder staat als hij er doorheen rijdt; voor netjes in het midden parkeren.</summary>
    public Dictionary<int, double> SoloTijd { get; set; } = new();
    /// <summary>BUG #585: langste gemeten tijd x snelheid tussen twee melders (maat voor het langste stuk) en het aantal metingen.</summary>
    public double LangsteStuk585 { get; set; }
    public int StukMetingen585 { get; set; }
    /// <summary>Laatst gestuurde (en teruggemelde) Dinamo-stand per adres (true = afbuigend).</summary>
    public Dictionary<int, bool> Standen { get; set; } = new();
    /// <summary>Waar de loc staat: melder, waar hij vandaan kwam (0 = onbekend) en in welke kaartrichting hij reed.</summary>
    public int LocMelder { get; set; }
    public int LocVia { get; set; }
    public Richting LocRichting { get; set; }
    /// <summary>De loc is door een keerlus gereden: decoder 'vooruit' is nu kaartrichting 'achteruit'.</summary>
    public bool Omgedraaid { get; set; }
    /// <summary>Taken die na herhaalde pogingen zijn overgeslagen (sleutel), zodat de verkenning niet blijft hangen.</summary>
    public List<string> Overgeslagen { get; set; } = new();
    public Dictionary<string, int> Mislukt { get; set; } = new();
    public int Ritten { get; set; }
    public int Kortsluitingen { get; set; }
    public int Experimenten { get; set; }
    public DateTime Gestart { get; set; }

    public static string Sleutel(int via, int melder, Richting r) => $"{via}>{melder}:{(r == Richting.Vooruit ? "v" : "a")}";
    public static string OvergangSleutel(int a, int b) => a < b ? $"{a}-{b}" : $"{b}-{a}";

    // ---------------------------------------------------------------- vastleggen

    /// <summary>WAT: legt een gereden stap vast (of telt hem op als hij al bekend is). WAAROM: elke rit is bewijs; een stap die vaker
    /// gezien is, is betrouwbaarder. Bij een doorgang (Via &gt; 0, uitkomst een melder) wordt ook de omgekeerde stap afgeleid: met
    /// dezelfde wisselstanden kan de loc dezelfde weg terug (de wissels waar hij overheen reed liggen dan goed).</summary>
    public StapWaarneming Leg(int via, int melder, Richting r, IEnumerable<int> stand, int uitkomst, DateTime nu, bool terug = false, double seconden = 0, bool afleiden = true)
    {
        var st = stand.Distinct().OrderBy(a => a).ToList();
        // WAT (BUG #554): is al bewezen dat de loc vanaf deze melder (in deze richting) eerst over melder X komt, en sloeg de detectie X nu over (vuil spoor),
        // dan wordt de stap vastgelegd als 'melder -> X'. WAAROM: anders lijkt het alsof een wissel de uitkomst verandert, en begint er telkens opnieuw een
        // lange zoektocht naar dat adres (log 15-12 14:11-14:49: vijf keer "uitzoeken welk adres de stap 133 -> 141 verandert (129 of 142)").
        if (uitkomst > 0 && GemistTussen554(melder, r, uitkomst) is int tussen554) { uitkomst = tussen554; seconden = 0; }
        // WAT (BUG #597): een stap die fysiek niet kan, wordt niet vastgelegd: van melder X naar melder X, of in dezelfde rijrichting terug naar de melder
        // waar de loc net vandaan kwam (Via -> X -> Via). WAAROM (log Marco 17-12, tweede testbaan): een loc die op de grens van twee korte secties staat,
        // laat de melders om en om bezet zien; daar kwamen stappen als "414 -> 414" en "414 -> 408 -> 414" uit. Die gaven telkens een schijnbare tegenspraak
        // ("welk adres verandert 414 -> 413: melder 405 of melder 414?"), en de proeven daarvoor konden nergens beginnen: ruim een uur verloren.
        if (Environment.GetEnvironmentVariable("ZONDER597") != "1" && (via > 0 && via == melder || uitkomst > 0 && (uitkomst == melder || via > 0 && uitkomst == via)))
            return new StapWaarneming { Via = via, Melder = melder, Richting = r, Stand = st, Uitkomst = uitkomst, Terug = terug };
        var w = Stappen.FirstOrDefault(s => s.Via == via && s.Melder == melder && s.Richting == r && s.Terug == terug && !s.Afgeleid
                                            && s.Uitkomst == uitkomst && s.Stand.SequenceEqual(st));
        if (w is null)
        {
            w = new StapWaarneming { Via = via, Melder = melder, Richting = r, Stand = st, Uitkomst = uitkomst, Terug = terug };
            Stappen.Add(w);
        }
        w.Aantal++;
        w.Laatst = nu;
        if (seconden > 0) { w.Seconden = (w.Seconden * w.Metingen + seconden) / (w.Metingen + 1); w.Metingen++; }
        if (via > 0 && uitkomst > 0 && !terug && afleiden)
        {
            // de omgekeerde doorgang: van Uitkomst via Melder naar Via, andere richting
            var o = Stappen.FirstOrDefault(s => s.Afgeleid && s.Via == uitkomst && s.Melder == melder && s.Richting == r.Om() && s.Uitkomst == via && s.Stand.SequenceEqual(st));
            if (o is null) Stappen.Add(o = new StapWaarneming { Via = uitkomst, Melder = melder, Richting = r.Om(), Stand = st, Uitkomst = via, Afgeleid = true });
            o.Aantal++;
            o.Laatst = nu;
        }
        return w;
    }

    /// <summary>WAT: adres <paramref name="adres"/> heeft bewezen invloed bij ingang (via, melder, r). Geeft true als dat nieuw is.</summary>
    /// <summary>BUG #425: haalt een adres weg uit de relevante adressen van ingang (via, melder, r).</summary>
    public bool VerwijderRelevant(int via, int melder, Richting r, int adres)
    {
        var k = Sleutel(via, melder, r);
        if (!Relevant.TryGetValue(k, out var l) || !l.Remove(adres)) return false;
        if (l.Count == 0) Relevant.Remove(k);
        _knopen = null;
        return true;
    }

    public bool MaakRelevant(int via, int melder, Richting r, int adres)
    {
        var k = Sleutel(via, melder, r);
        if (!Relevant.TryGetValue(k, out var l)) Relevant[k] = l = new List<int>();
        if (l.Contains(adres)) return false;
        l.Add(adres); l.Sort();
        _knopen = null;
        return true;
    }

    /// <summary>WAT: adres is omgezet terwijl de loc van melder a naar melder b reed, zonder verschil. Per RIJRICHTING: een motor van een Engelse wissel
    /// doet alleen iets als de loc van de ene kant komt (21 -> 24 wel, 24 -> 21 niet). WAAROM: zo weet de verkenner welke stukken baan nog niet met dit adres zijn getest.</summary>
    public void MarkeerGetest(int adres, int a, int b)
    {
        if (!Getest.TryGetValue(adres, out var l)) Getest[adres] = l = new List<string>();
        var s = $"{a}>{b}";
        if (!l.Contains(s)) l.Add(s);
    }
    public bool IsGetest(int adres, int a, int b) => Getest.TryGetValue(adres, out var l) && l.Contains($"{a}>{b}");

    /// <summary>Alle gereden overgangen in beide rijrichtingen (van, naar).</summary>
    [JsonIgnore] public IEnumerable<(int Van, int Naar)> GerichteOvergangen => Overgangen.SelectMany(p => new[] { (p.A, p.B), (p.B, p.A) });

    /// <summary>De buren van melder m aan de kant waar de loc in richting r uitrijdt.</summary>
    public HashSet<int> KantBuren(int m, Richting r)
        => Stappen.Where(s => s.Melder == m && s.Richting == r && s.Uitkomst > 0).Select(s => s.Uitkomst)
                  .Concat(Stappen.Where(s => s.Uitkomst == m && s.Richting == r.Om()).Select(s => s.Melder)).ToHashSet();

    // ---------------------------------------------------------------- knopen (wisselgebieden)

    [JsonIgnore] private Dictionary<string, string>? _knopen;
    [JsonIgnore] private int _knopenVoor = -1;

    /// <summary>Een melder-einde: het eind van <paramref name="m"/> waar de loc uitrijdt als hij in richting <paramref name="r"/> rijdt.</summary>
    public static string Einde(int m, Richting r) => $"{m}{(r == Richting.Vooruit ? "v" : "a")}";

    /// <summary>WAT: deelt alle melder-einden in knopen in (union-find over de gereden stappen). WAAROM: een wissel ligt in één knoop
    /// en telt daar in alle richtingen mee; zo wordt een wissel die vanaf de puntzijde gevonden is, ook van achteren gerespecteerd.</summary>
    private Dictionary<string, string> Knopen()
    {
        if (_knopen is not null && _knopenVoor == Stappen.Count) return _knopen;
        var ouder = new Dictionary<string, string>();
        string Vind(string x) { if (!ouder.TryGetValue(x, out var p)) { ouder[x] = x; return x; } if (p == x) return x; var w = Vind(p); ouder[x] = w; return w; }
        foreach (var s in Stappen)
        {
            var e = Einde(s.Melder, s.Richting);
            Vind(e);
            if (s.Uitkomst > 0)
            {
                // binnenkomen in Uitkomst in richting r = door het einde van Uitkomst aan de kant r.Om()
                var f = Einde(s.Uitkomst, s.Richting.Om());
                var a = Vind(e); var b = Vind(f);
                if (a != b) ouder[a] = b;
            }
        }
        var res = new Dictionary<string, string>();
        foreach (var k in ouder.Keys.ToList()) res[k] = Vind(k);
        _knopen = res; _knopenVoor = Stappen.Count;
        return res;
    }

    public string Knoop(int m, Richting r)
    {
        var e = Einde(m, r);
        return Knopen().TryGetValue(e, out var k) ? k : e;
    }

    /// <summary>De melders die aan knoop <paramref name="knoop"/> liggen.</summary>
    public HashSet<int> MeldersVanKnoop(string knoop)
        => Knopen().Where(kv => kv.Value == knoop).Select(kv => int.Parse(kv.Key[..^1])).ToHashSet();

    /// <summary>WAT: de wissels die bewezen invloed hebben in de knoop waar de loc uit melder m in richting r doorheen rijdt (alle ingangen van die knoop samen).</summary>
    /// <remarks>Niet de hele knoop maar het einde zelf en de einden die er direct mee verbonden zijn (de melders waar de loc vanaf dit einde uitkwam,
    /// aan hun binnenkomstkant). Bij een wisselgebied met een Engelse wissel (14 - 24 - 129) ligt anders melder 129 met beide kanten in één knoop, en
    /// eist de route 14 -> 129 -> 4 tegenstrijdige standen van wissel 9 terwijl de loc op 129 staat (simulatie 28-10).</remarks>
    public HashSet<int> RelevantInKnoop(int m, Richting r)
    {
        var einden = new HashSet<string> { Einde(m, r) };
        foreach (var s in Stappen) if (s.Melder == m && s.Richting == r && s.Uitkomst > 0) einden.Add(Einde(s.Uitkomst, s.Richting.Om()));
        foreach (var s in Stappen) if (s.Uitkomst == m && s.Richting == r.Om()) einden.Add(Einde(s.Melder, s.Richting));
        var res = new HashSet<int>();
        foreach (var (sleutel, adressen) in Relevant)
        {
            var (_, melder, richting) = Ontleed(sleutel);
            if (einden.Contains(Einde(melder, richting))) res.UnionWith(adressen);
        }
        return res;
    }

    /// <summary>WAT: de melders waar adres <paramref name="adres"/> (of een wissel die ermee meeschakelt) kan liggen: alle melders van de
    /// knopen waar het relevant is. WAAROM: zo'n wissel wordt nooit omgezet terwijl de loc op een van die melders staat (ontsporing).</summary>
    public HashSet<int> Zone(int adres)
    {
        var res = new HashSet<int>();
        if (ExtraZone.TryGetValue(adres, out var extra)) res.UnionWith(extra);   // BUG #395
        // BUG #426 (simulatie met ruis, start 25: "wissel 5 omgezet terwijl de loc erop stond" op melder 14): een melder waar de uitgang aantoonbaar van dit adres
        // afhangt (14 vooruit: 24 met 5 rechtdoor, 129 met 5 afbuigend) hoort altijd bij de zone, ook als het adres daar (nog) niet als relevant is vastgelegd.
        foreach (var g in Stappen.Where(x => x.Uitkomst > 0 && !x.Afgeleid).GroupBy(x => (x.Melder, x.Richting)))
        {
            var perUit = g.GroupBy(x => x.Uitkomst).Select(u => u.Select(x => x.Stand.Contains(adres)).Distinct().ToList()).ToList();
            if (perUit.Count >= 2 && perUit.All(st => st.Count == 1) && perUit.Select(st => st[0]).Distinct().Count() == 2) res.Add(g.Key.Melder);
        }
        foreach (var (sleutel, adressen) in Relevant)
        {
            if (!adressen.Contains(adres)) continue;
            var (_, melder, richting) = Ontleed(sleutel);
            // de melder zelf, waar de loc vanuit dat einde uitkwam, en wat vanaf de andere kant door hetzelfde einde binnenkwam (en die kant weer op kan)
            res.Add(melder);
            // (BUG #426: een verfijning 'tak met beide standen hoort niet bij de zone' is teruggedraaid: in de simulatie werd wissel 5 daardoor omgezet met de loc
            // op melder 14. De standen in de kennis zijn Dinamo-commando's, niet altijd wat er op de baan lag.)
            foreach (var s in Stappen.Where(s => s.Melder == melder && s.Richting == richting && s.Uitkomst > 0))
            {
                res.Add(s.Uitkomst);
                foreach (var t in Stappen.Where(t => t.Melder == s.Uitkomst && t.Richting == richting.Om() && t.Uitkomst > 0)) res.Add(t.Uitkomst);
            }
            foreach (var s in Stappen.Where(s => s.Uitkomst == melder && s.Richting == richting.Om())) res.Add(s.Melder);
        }
        return res;
    }

    public bool IsGevonden(int adres) => Relevant.Values.Any(l => l.Contains(adres));

    public static (int Via, int Melder, Richting R) Ontleed(string sleutel)
    {
        var p1 = sleutel.Split('>'); var p2 = p1[1].Split(':');
        return (int.Parse(p1[0]), int.Parse(p2[0]), p2[1] == "v" ? Richting.Vooruit : Richting.Achteruit);
    }

    // ---------------------------------------------------------------- voorspellen

    /// <summary>Kandidaten voor ingang (via, m, r): eerst de stappen met precies deze ingang; zijn die er niet, dan (als de melder niet
    /// van de ingang afhangt) de stappen vanaf een andere ingang aan dezelfde kant. <paramref name="terugval"/> = de tweede soort is gebruikt.</summary>
    private List<StapWaarneming> Kandidaten(int via, int m, Richting r, out bool terugval)
    {
        terugval = false;
        var eigen = Stappen.Where(s => s.Melder == m && s.Richting == r && s.Via == via && !s.Terug && via > 0).ToList();
        if (eigen.Count > 0) return eigen;
        terugval = true;
        if (ViaAfhankelijk(m, r)) return new List<StapWaarneming>();
        return Stappen.Where(s => s.Melder == m && s.Richting == r).ToList();
    }

    /// <summary>WAT: hangt de uitkomst vanuit melder m (richting r) af van de kant waar de loc binnenkwam? WAAROM: zo ja (Engelse wissel in
    /// één melder), dan mag een stap vanaf de ene ingang niet als voorspelling voor een andere ingang gebruikt worden.</summary>
    public bool ViaAfhankelijk(int m, Richting r)
    {
        var rel = RelevantInKnoop(m, r);
        var l = Stappen.Where(s => s.Melder == m && s.Richting == r && s.Via > 0 && !s.Terug).ToList();
        foreach (var a in l)
            foreach (var b in l)
                if (a.Via != b.Via && a.Uitkomst != b.Uitkomst && rel.All(x => a.Stand.Contains(x) == b.Stand.Contains(x))) return true;
        return false;
    }

    /// <summary>WAT: wat gebeurt er als de loc bij ingang (via, m, r) verder rijdt met de wissels in <paramref name="stand"/>? Alleen een antwoord als
    /// het eerder precies zo gereden is voor alle relevante wissels van de knoop (anders null = onbekend). WAAROM: module 2 rijdt bij het
    /// navigeren alleen wat al eens gelukt is; iets nieuws is altijd een bewuste proef.</summary>
    public (int Uitkomst, StapWaarneming Getuige, bool Terugval)? Voorspel(int via, int m, Richting r, Func<int, bool> stand)
    {
        var rel = RelevantInKnoop(m, r);
        var kand = Kandidaten(via, m, r, out bool terugval);
        var passend = kand.Where(s => rel.All(a => s.Stand.Contains(a) == stand(a))).ToList();
        var uit = passend.Select(s => s.Uitkomst).Distinct().ToList();
        if (uit.Count != 1) return null;
        var getuige = passend.OrderBy(s => s.Afgeleid).ThenBy(s => s.Terug).ThenByDescending(s => s.Aantal).First();
        return (uit[0], getuige, terugval);
    }

    /// <summary>WAT: alle uitkomsten die vanaf ingang (via, m, r) bekend zijn, elk met de wisselstand (alleen de relevante wissels) die erbij hoort.
    /// WAAROM: de routeplanner kiest daaruit de stap die hij nodig heeft.</summary>
    /// <summary>WAT: true tijdens de controle van de voltooide baan; dan tellen de standen uit de kortsluitproef mee in de eis (BUG #429). Een veld, geen
    /// eigenschap: het hoort niet in het opgeslagen bestand.</summary>
    public bool ProefInEis429;
    /// <summary>BUG #636: de motoren van de kruiswissel (uit de instellingen); daarvoor geldt de regel 'stand in beide richtingen' niet. Geen opgeslagen veld.</summary>
    [System.Text.Json.Serialization.JsonIgnore] public HashSet<int> KruisMotoren636 = new();

    /// <summary>WAT: de standen die bij de kortsluitproef na melder <paramref name="m"/> (<paramref name="r"/>) de kortsluiting ophieven (BUG #428/#429).</summary>
    public Dictionary<int, bool> ProefOplossingenBij(int m, Richting r)
    {
        var res = new Dictionary<int, bool>();
        foreach (var po in ProefOplossingen)
        {
            var d = po.Split('|');
            if (d.Length == 4 && d[0] == m.ToString() && d[1] == r.ToString() && int.TryParse(d[2], out var a) && bool.TryParse(d[3], out var v)) res[a] = v;
        }
        return res;
    }

    public List<(int Uitkomst, Dictionary<int, bool> Eis, bool Terugval, int Aantal)> Mogelijkheden(int via, int m, Richting r)
    {
        var rel = RelevantInKnoop(m, r);
        var kand = Kandidaten(via, m, r, out bool terugval);
        var res = new List<(int, Dictionary<int, bool>, bool, int)>();
        foreach (var g in kand.GroupBy(s => string.Join(",", rel.OrderBy(a => a).Select(a => s.Stand.Contains(a) ? "A" : "R"))))
        {
            var uit = g.Select(s => s.Uitkomst).Distinct().ToList();
            // WAT (BUG #566): kwam de loc met dezelfde stand soms op melder X en soms op Y, en ligt Y voorbij X (X -> Y, of X -> Z -> Y, in dezelfde richting
            // gereden), dan is 'Y' vrijwel zeker een gemiste melder X (vuil spoor). Voor het plannen telt dan alleen X; de tegenspraak-taak blijft gewoon staan
            // om het met een rit te bevestigen (#554).
            // WAAROM (Marco 16-12 12:24, "waarom laat je de loc niet naar de nog ontbrekende secties rijden"): vanaf 142 kon de planner alleen nog naar 129, 133,
            // 141 en 152. Na 152 (achteruit) was zowel 405 als 413 gezien met dezelfde stand (413 ligt voorbij 405): daardoor kende de planner geen enkele weg
            // voorbij 152 meer, en de controlerit van #554 die het moest ophelderen was zelf ook niet te plannen. 18 taken bleven liggen en Marco moest uitzoeken
            // waar de blokken fysiek liggen.
            if (uit.Count > 1 && uit.All(u => u > 0) && Environment.GetEnvironmentVariable("ZONDER566") != "1")
            {
                bool Gereden(int x, int y) => Stappen.Any(s => s.Melder == x && s.Richting == r && s.Uitkomst == y && !s.Terug && !s.Afgeleid);
                bool Voorbij(int x, int y) => Gereden(x, y)
                    || Stappen.Any(s => s.Melder == x && s.Richting == r && s.Uitkomst > 0 && s.Uitkomst != y && !s.Terug && !s.Afgeleid && Gereden(s.Uitkomst, y));
                var echt566 = uit.Where(x => uit.All(y => y == x || Voorbij(x, y))).ToList();
                if (echt566.Count == 1)
                {
                    var sx = g.Where(s => s.Uitkomst == echt566[0]).ToList();
                    res.Add((echt566[0], rel.ToDictionary(a => a, a => sx[0].Stand.Contains(a)), terugval, sx.Sum(x => x.Aantal)));
                    continue;
                }
            }
            if (uit.Count != 1)
            {
                // tegenstrijdig: er is nog een onbekende wissel van invloed. WAT: toch een weg aanbieden, met de hele stand van een stap die wél doorreed (alle adressen
                // waarin hij verschilt van de stappen met een andere uitkomst horen bij de eis). WAAROM (BUG #387, Marco 08-11 11:26: "ik heb al vele malen de verkenning moeten
                // uitbreiden terwijl je gewoon zelf verder had kunnen gaan"; log 10:42-10:44): 14 -> 24 reed met de basisstand naar 21, maar met een stand waarin 4, 7, 8, 10, 11,
                // 13 en 14 om stonden gaf het kortsluiting. Die twee vielen in dezelfde groep, dus kende de planning geen enkele weg voorbij 24 meer; de loc pendelde tussen 13, 5 en 14
                // en de verkenning stopte als "niet af".
                // BUG #429 (controle Marco 26-11 09:56, kortsluiting 1): 'één weg per uitkomst' gold eerst voor ALLE groepen samen. Bij 8 -> 24 (achteruit) was er al een
                // weg naar 14 met wissel 5 rechtdoor; de weg met wissel 5 afbuigend (waarbij motor 13 afbuigend moet: met 13 rechtdoor gaf het kortsluiting) viel
                // daardoor weg, en een samengevoegde eis zonder motor 13 bleef over. Nu één weg per uitkomst per groep (per stand van de relevante wissels).
                int begin429 = res.Count;
                foreach (var goed in g.Where(x => x.Uitkomst > 0).OrderByDescending(x => x.Aantal))
                {
                    var anders = g.Where(x => x.Uitkomst != goed.Uitkomst).ToList();
                    var verschil = anders.SelectMany(x => x.Stand.Union(goed.Stand).Except(x.Stand.Intersect(goed.Stand))).Distinct().ToList();
                    var eis = rel.Union(verschil).Distinct().ToDictionary(a => a, a => goed.Stand.Contains(a));
                    if (verschil.Count == 0 || anders.Any(x => eis.All(e => x.Stand.Contains(e.Key) == e.Value))) continue;
                    if (res.Skip(begin429).Any(x => x.Item1 == goed.Uitkomst)) continue;
                    res.Add((goed.Uitkomst, eis, true, goed.Aantal));
                }
                continue;
            }
            var s0 = g.First();
            res.Add((uit[0], rel.ToDictionary(a => a, a => s0.Stand.Contains(a)), terugval, g.Sum(x => x.Aantal)));
        }
        // WAT: heeft de kortsluitproef na deze melder (in deze richting) een wissel gevonden die de kortsluiting ophief, dan komt die stand bij de eis, als die
        // uitkomst ook echt met die stand gereden is. WAAROM (BUG #429, controle Marco 26-11 09:26 en 09:46): twee keer kortsluiting na de kruiswissel 24
        // (achteruit, vanaf 8) op weg naar 14; beide keren hief motor 13 afbuigend het op. Die vondst stond wel in de kennis, maar de eis voor 24 -> 14 noemde
        // motor 13 niet, dus de controle zette hem niet en reed er de tweede keer weer in.
        var opl429 = ProefOplossingenBij(m, r);
        // Alleen tijdens de controle (ProefInEis429): tijdens het verkennen maakte dit de verkenning langer (simulatie start 5: 188 -> 225 ritten).
        if (opl429.Count > 0 && ProefInEis429)
            for (int i = 0; i < res.Count; i++)
            {
                var (uit, eis, tv, n) = res[i];
                if (uit <= 0) continue;
                var nieuw = new Dictionary<int, bool>(eis);
                foreach (var (a, v) in opl429)
                    if (!nieuw.ContainsKey(a) && kand.Any(s => s.Uitkomst == uit && s.Stand.Contains(a) == v && nieuw.All(e => s.Stand.Contains(e.Key) == e.Value)))
                        nieuw[a] = v;
                if (nieuw.Count != eis.Count) res[i] = (uit, nieuw, tv, n);
            }
        // WAT (BUG #636): een wisselstand geldt in beide richtingen. Is van een gevonden wissel bekend dat de loc vanaf melder 'uitkomst' door m (andere richting)
        // alleen met stand S bij 'via' uitkomt (de andere stand gaf kortsluiting of een andere melder), dan hoort S ook bij de eis voor via -> m -> uitkomst.
        // Alleen tijdens de controle en niet voor de motoren van de kruiswissel (daar ligt het verband anders).
        // WAAROM (controle Marco 23-12 08:26): 15 -> 8 -> 24 (achteruit) gaf kortsluiting met wissel 14 rechtdoor; bekend was alleen "24 -> 8 vooruit: wissel
        // 14 rechtdoor kortsluiting, afbuigend melder 15". Marco 17-10: "wisselstanden gelden in beide richtingen".
        if (ProefInEis429 && Environment.GetEnvironmentVariable("ZONDER636") != "1")
            for (int i = 0; i < res.Count; i++)
            {
                var (uit, eis, tv, n) = res[i];
                if (uit <= 0 || via <= 0) continue;
                var nieuw = new Dictionary<int, bool>(eis);
                foreach (var v in Vondsten.Where(v => v.Melder == m && v.Richting != r && v.Via == uit && !KruisMotoren636.Contains(v.Adres)))
                {
                    bool? s636 = v.Rechtdoor == via && v.Afbuigend != via ? false : v.Afbuigend == via && v.Rechtdoor != via ? true : null;
                    if (s636 is bool sv && !nieuw.ContainsKey(v.Adres)
                        && kand.Any(s => s.Uitkomst == uit && s.Stand.Contains(v.Adres) == sv && nieuw.All(e => s.Stand.Contains(e.Key) == e.Value)))
                        nieuw[v.Adres] = sv;
                }
                if (nieuw.Count != eis.Count) res[i] = (uit, nieuw, tv, n);
            }
        // WAT: is dezelfde uitkomst gezien met twee standen die maar in één adres verschillen, dan doet dat adres er voor deze uitkomst niet toe: er komt een extra
        // mogelijkheid bij zonder dat adres in de eis (alleen paren die allebei echt gereden zijn, dus geen ongeziene combinaties).
        // WAAROM (BUG #426, controle 18-11 14:16 en 14:25): 14 -> 129 eiste motor 10 rechtdoor en 129 -> 4 motor 10 afbuigend (de motoren van de kruiswissel horen bij
        // dezelfde knoop), terwijl 10 voor die stappen niet uitmaakt. Motor 10 moest dan omgezet worden met de loc op 14 of 129: de hele binnenring was in de helft
        // van de wisselstanden niet te plannen.
        for (int ronde = 0; ronde < 3; ronde++)
        {
            var erbij = new List<(int, Dictionary<int, bool>, bool, int)>();
            foreach (var grp in res.Where(x => x.Item1 > 0).GroupBy(x => x.Item1))
            {
                var lijst = grp.ToList();
                for (int i = 0; i < lijst.Count; i++)
                    for (int j = i + 1; j < lijst.Count; j++)
                    {
                        var (e1, e2) = (lijst[i].Item2, lijst[j].Item2);
                        if (e1.Count != e2.Count || !e1.Keys.All(e2.ContainsKey)) continue;
                        var versch = e1.Keys.Where(k => e1[k] != e2[k]).ToList();
                        if (versch.Count != 1) continue;
                        var kern = e1.Where(x => x.Key != versch[0]).ToDictionary(x => x.Key, x => x.Value);
                        if (res.Concat(erbij).Any(x => x.Item1 == grp.Key && x.Item2.Count == kern.Count && kern.All(k => x.Item2.TryGetValue(k.Key, out var w) && w == k.Value))) continue;
                        erbij.Add((grp.Key, kern, lijst[i].Item3 || lijst[j].Item3, lijst[i].Item4 + lijst[j].Item4));
                    }
            }
            if (erbij.Count == 0) break;
            res.AddRange(erbij);
        }
        // WAT (BUG #573): is na deze melder in deze richting al minstens twee keer "doodlopend" gezien, dan vervallen de wegen die alleen op een losse, minder vaak
        // geziene waarneming rusten (een terugval met de hele wisselstand als eis, niet verklaard door een gevonden wissel). Een weg die een gevonden wissel
        // verklaart (een tak die met de andere stand doodloopt) blijft gewoon staan.
        // WAAROM (Marco 17-12 09:46-09:49, versie 572 "je ramt nog steeds tegen het stootjuk in sectie 24"): het einde na 24 (vooruit) werd wel vastgelegd, maar
        // de planner hield een weg 24 -> 32 (vooruit) aan die ooit één keer gezien was met een andere stand van ~20 nog niet gevonden adressen. Die adressen konden
        // onderweg niet om (#389: "rijdt door en kijkt waar hij uitkomt"), dus reed de loc steeds weer tegen het stootjuk.
        // WAT (BUG #577): een stap via -> m die in dezelfde rijrichting meteen weer op 'via' uitkomt, kan niet (daarvoor moet de loc omkeren); zo'n waarneming
        // komt van een verwarde rijrichting en wordt niet als weg aangeboden. WAAROM (log 17-12 11:07-11:10): de proef "31 -> 32 (achteruit)" werd gepland als
        // 24 -> 32 -> 31 -> 32 achteruit; de loc reed vier keer 24 -> 17 en weer terug naar 24 (bij het stootjuk), steeds met "de proef ging niet zoals gepland".
        if (via > 0 && (Environment.GetEnvironmentVariable("ZONDER577") != "1" && Environment.GetEnvironmentVariable("ZONDER577A") != "1")) res.RemoveAll(x => x.Item1 == via);
        if (Environment.GetEnvironmentVariable("ZONDER573") != "1")
        {
            int dood573 = Stappen.Where(s => s.Melder == m && s.Richting == r && s.Uitkomst == StapUitkomst.Doodlopend && !s.Afgeleid).Sum(s => s.Aantal);
            if (dood573 >= 2) res.RemoveAll(x => x.Item1 > 0 && (x.Item3 || via == 0) && x.Item4 < dood573);   // via 0 = herkomst onbekend (na omkeren)
        }
        return res;
    }

    /// <summary>WAT: zijn er bij ingang (via, m, r) stappen met dezelfde stand van de relevante wissels maar een andere uitkomst? Dan geeft dit
    /// de twee standen terug. WAAROM: dan heeft een nog onbekend adres invloed (bijvoorbeeld wissel 14 achter de Engelse wissel), en moet uitgezocht worden welk.</summary>
    public (StapWaarneming A, StapWaarneming B)? Tegenstrijdig(int via, int m, Richting r)
    {
        var rel = RelevantInKnoop(m, r);
        var l = Stappen.Where(s => s.Melder == m && s.Richting == r && s.Via == via && !s.Terug).ToList();
        foreach (var a in l)
            foreach (var b in l)
                if (a.Uitkomst != b.Uitkomst && (!a.Afgeleid || !b.Afgeleid) && a.Aantal >= b.Aantal && rel.All(x => a.Stand.Contains(x) == b.Stand.Contains(x))) return (a, b);
        return null;
    }

    /// <summary>WAT: is waarneming <paramref name="b"/> één keer afgeleid (uit een rit in de andere richting) terwijl <paramref name="a"/> minstens 3 keer echt
    /// gereden is, dan telt b niet als tegenspraak (en ook niet als die andere uitkomst nooit echt in deze richting is gereden).
    /// WAAROM (BUG #432, Marco 27-11 11:14: "uitzoeken welk adres de stap 14 -> 24 (vooruit) verandert", terwijl de loc op het tweede traject stond): 14 -> 24
    /// vooruit kwam 5 keer echt op 21, en één keer 'afgeleid' op 29, uit een rit waarbij de loc onzeker op 29/21 begon. Zo'n taak kost ritten en houdt de verkenning
    /// "niet af" als hij niet te plannen is. Alleen gebruikt als er verder niets meer te plannen is (zie OverstemdeAfleidingen432): in de simulatie (start 5)
    /// was zo'n tegenspraak juist nuttig om een wissel te vinden (188 i.p.v. 260 ritten).</summary>
    private static bool Overstemd432(StapWaarneming a, StapWaarneming b, List<StapWaarneming> l)
    {
        if (!b.Afgeleid || b.Aantal > 1) return false;
        int echtA = l.Where(x => !x.Afgeleid && x.Uitkomst == a.Uitkomst).Sum(x => x.Aantal);
        bool echtB = l.Any(x => !x.Afgeleid && x.Uitkomst == b.Uitkomst);
        return echtA >= 3 && !echtB;
    }

    /// <summary>WAT: de afgeleide waarnemingen die alleen een tegenspraak geven en door minstens 3 echte ritten worden tegengesproken (BUG #432).</summary>
    public List<StapWaarneming> OverstemdeAfleidingen432()
    {
        var res = new List<StapWaarneming>();
        foreach (var g in Stappen.Where(s => !s.Terug && s.Via > 0).GroupBy(s => (s.Via, s.Melder, s.Richting)))
            if (Tegenstrijdig(g.Key.Via, g.Key.Melder, g.Key.Richting) is { } t)
            {
                var l = g.ToList();
                if (Overstemd432(t.A, t.B, l)) res.Add(t.B);
                else if (Overstemd432(t.B, t.A, l)) res.Add(t.A);
            }
        return res;
    }

    /// <summary>
    /// BUG #554: bewezen gemiste melders, als "melder|richting|tussen|verder": vanaf <c>melder</c> komt de loc in die richting altijd eerst over <c>tussen</c>;
    /// een waarneming 'melder -> verder' betekende dat de detectie van <c>tussen</c> even wegviel (vuil spoor, Marco 15-12). Bewaard zodat een hervatting het ook weet.
    /// </summary>
    public HashSet<string> GemisteMelders554 { get; set; } = new();
    /// <summary>
    /// BUG #555: hints uit het zelf oplossen van een kortsluiting: "melder|richting|adres|stand" (stand = de stand die de kortsluiting ophief, Dinamo).
    /// Per hint hoe vaak het gebeurde. Eén keer is geen bewijs; twee keer (op verschillende momenten) telt, samen met de kortsluiting zelf, als bevestiging.
    /// </summary>
    public Dictionary<string, int> Hints555 { get; set; } = new();

    /// <summary>
    /// BUG #559 (keerdriehoek, Marco 16-12): geleerde blokscheidingen waar de polariteit telt, als "melderA|melderB|blokA|blokB|tegengesteld".
    /// Bij de overgang tussen melder A (in blok A) en melder B (in blok B) moeten de twee blokken dezelfde polariteit hebben (tegengesteld = false) of juist
    /// tegengestelde (true, bij een keerdriehoek of keerlus). Geleerd met de polariteitsproef (3 keer bevestigd, zoals de kortsluitproef #414).
    /// </summary>
    public HashSet<string> PolGrenzen559 { get; set; } = new();
    /// <summary>BUG #609: hoe vaak de polariteitsproef na elkaar niets opleverde (0 zodra hij een keer helpt).</summary>
    public int PolNutteloos609 { get; set; }
    /// <summary>BUG #593: hoe vaak het omdraaien van een blok bij een melder de kortsluiting ophief zonder volledige bevestiging ("melder|blok").</summary>
    public Dictionary<string, int> PolHint593 { get; set; } = new();
    /// <summary>BUG #559: laatst gestuurde polariteit per Dinamo-blok (true = positief). Bij de start worden alle blokken positief gezet.</summary>
    public Dictionary<int, bool> Polariteit559 { get; set; } = new();

    /// <summary>BUG #559: de geleerde scheidingen als (melder A, melder B, blok A, blok B, tegengesteld).</summary>
    [JsonIgnore] public IEnumerable<(int A, int B, int BlokA, int BlokB, bool Tegen)> PolGrenzenLijst559 => PolGrenzen559.Select(g => g.Split('|'))
        .Where(d => d.Length == 5 && int.TryParse(d[0], out _) && int.TryParse(d[1], out _) && int.TryParse(d[2], out _) && int.TryParse(d[3], out _) && bool.TryParse(d[4], out _))
        .Select(d => (int.Parse(d[0]), int.Parse(d[1]), int.Parse(d[2]), int.Parse(d[3]), bool.Parse(d[4])));

    /// <summary>BUG #559: er is een scheiding gevonden waar de blokken tegengestelde polariteit moeten hebben: dan heeft de baan een keerdriehoek of
    /// keerlus, en kan de loc na een rondje dus echt "andersom" over de baan rijden (anders dan op de Miniworld-baan, #422).</summary>
    [JsonIgnore] public bool KeerlusBewezen559 => PolGrenzenLijst559.Any(g => g.Tegen);

    /// <summary>BUG #559: legt een polariteits-scheiding vast (vervangt een eerdere voor hetzelfde melderpaar).</summary>
    public void LegPolGrens559(int a, int b, int blokA, int blokB, bool tegen)
    {
        if (a > b) (a, b, blokA, blokB) = (b, a, blokB, blokA);
        PolGrenzen559.RemoveWhere(g => g.StartsWith($"{a}|{b}|"));
        PolGrenzen559.Add($"{a}|{b}|{blokA}|{blokB}|{tegen}");
    }

    /// <summary>
    /// WAT (BUG #562): het Dinamo-blok dat volgens de vaste indeling van een TM-H bij melder <paramref name="m"/> hoort: TM-module a = (m-1)/128,
    /// o = (m-1) - 128a; blok = 8a + 1 + 4*(bit 4 van o) + (o mod 8)/2. Elk blok heeft 4 secties (o, o+1, o+8, o+9).
    /// WAAROM (Marco 16-12 "zie je nog een mogelijkheid om de verkenning efficiënter te maken"): alle 30 blokproeven op de Miniworld-baan en 26 van de 28
    /// op de tweede testbaan klopten precies met deze indeling (de twee andere, melder 16 en 392, zijn waarschijnlijk foute blokproeven). Een blokproef
    /// kostte tot 8 minuten; met dit blok als eerste kandidaat is het één korte kruiprit. Alleen een voorspelling: de blokproef blijft het bewijs.
    /// </summary>
    public static int VoorspelBlok562(int m)
    {
        if (m <= 0) return 0;
        int a = (m - 1) / 128, o = (m - 1) - 128 * a;
        if (o >= 32) return 0;   // buiten de 32 secties van een TM-H
        return 8 * a + 1 + 4 * ((o >> 4) & 1) + ((o & 7) >> 1);
    }

    public static string GemistSleutel554(int melder, Richting r, int tussen, int verder) => $"{melder}|{r}|{tussen}|{verder}";

    /// <summary>BUG #554: de melder die tussen <paramref name="melder"/> en <paramref name="verder"/> ligt volgens een bewezen gemiste melder (anders null).</summary>
    public int? GemistTussen554(int melder, Richting r, int verder)
    {
        foreach (var g in GemisteMelders554)
        {
            var d = g.Split('|');
            if (d.Length == 4 && d[0] == melder.ToString() && d[1] == r.ToString() && d[3] == verder.ToString() && int.TryParse(d[2], out var x)) return x;
        }
        return null;
    }

    /// <summary>
    /// WAT (BUG #554): gaven twee waarnemingen vanaf dezelfde ingang twee verschillende melders, en is het ene uitkomst-melder een bekende buur VOORBIJ de andere
    /// (melder -> X en ook X -> Y in dezelfde richting), dan kan 'melder -> Y' een gemiste melder X zijn. Geeft (mogelijke ruis, de waarneming die het
    /// verklaart) terug, of (null, null). WAAROM: op een vuile baan valt de detectie geregeld even weg; dat is geen wissel.
    /// </summary>
    public (StapWaarneming? Ruis, StapWaarneming? Echt) MogelijkGemist554(StapWaarneming a, StapWaarneming b)
    {
        if (a.Uitkomst <= 0 || b.Uitkomst <= 0 || a.Richting != b.Richting || a.Uitkomst == b.Uitkomst) return (null, null);
        bool Voorbij(StapWaarneming echt, StapWaarneming ruis)
            => Stappen.Any(s => s.Melder == echt.Uitkomst && s.Richting == echt.Richting && s.Uitkomst == ruis.Uitkomst && !s.Terug);
        bool ab = Voorbij(a, b), ba = Voorbij(b, a);
        if (ab && !ba) return (b, a);
        if (ba && !ab) return (a, b);
        return (null, null);
    }

    /// <summary>Alle melders die ooit gezien zijn.</summary>
    /// <summary>BUG #382: melders die als spook herkend zijn (geen echte sectie); bewaard zodat een hervatting ze ook negeert.</summary>
    public List<int> Spookmelders { get; set; } = new();
    /// <summary>BUG #553: wisseladressen die meer dan 10 keer geen terugmelding van Dinamo gaven terwijl andere adressen wel teruggemeld werden
    /// ("onbekende wissels", Marco 15-12): daar zit geen PM32-uitgang op. Ze worden niet meer getest.</summary>
    public List<int> GeenTerugmelding553 { get; set; } = new();
    /// <summary>BUG #567: melders waarvan het Dinamo-blok aan het eind van de verkenning voorspeld is uit de TM-H-indeling (geen blokproef).</summary>
    public List<int> VoorspeldeBlokken567 { get; set; } = new();
    /// <summary>BUG #459: hoe vaak een melder bezet raakte vlak na een stroompiek (rijstroom op alle blokken of een kortsluitmelding), terwijl de loc op zijn
    /// eigen melder bleef staan. Twee keer = geen echte melder (spook, zie <see cref="VerwijderSpook"/>). Bewaard, zodat een hervatting verder telt.</summary>
    public Dictionary<int, int> Stroompiek459 { get; set; } = new();
    /// <summary>BUG #393: melders waar de loc stil en als enige bezette melder op stond: die bestaan echt en zijn nooit een spookmelder.</summary>
    public HashSet<int> Echt { get; set; } = new();
    /// <summary>BUG #395: per adres de melders waarop de loc stond toen het omzetten van dat adres een kortsluiting ophief: daar ligt de wissel (onder de loc).
    /// Hoort bij de zone van die wissel, zodat hij daar nooit wordt omgezet en de planning er rekening mee houdt.</summary>
    public Dictionary<int, HashSet<int>> ExtraZone { get; set; } = new();
    /// <summary>BUG #397: "a,b,c|van>naar": van deze adressen hoogstens één omzetten in een dekkingsrit die over dit stuk komt (samen gaven ze daar kortsluiting).</summary>
    public HashSet<string> NietSamen { get; set; } = new();
    /// <summary>BUG #631: aantal korte kortsluitpieken (vanzelf weg, niet teruggekomen) waarna de loc gewoon verder reed.</summary>
    public int Pieken631 { get; set; }
    /// <summary>BUG #410: per melder de rijstroom-truc die de loc daar weer liet rijden ("blok,richting" of "blok,richting,tweede blok"),
    /// geleerd tijdens het zoeken per blok (#408). Wordt de volgende keer als eerste geprobeerd.</summary>
    public Dictionary<int, string> BlokTruc { get; set; } = new();
    /// <summary>BUG #420: uitweg-taken waarvan vaststaat dat er geen uitweg is ("U|..."-sleutel). Anders dan Overgeslagen wordt dit niet gewist als ergens
    /// anders iets nieuws gevonden wordt.</summary>
    public HashSet<string> GeenUitweg { get; set; } = new();
    /// <summary>
    /// BUG #421: wissels die bij een kortsluitproef de kortsluiting opheften: "melder|richting|adres|stand" (stand true = afbuigend, Dinamo).
    /// Daarmee rijdt de verkenner die stap later opnieuw, nu met die stand, om te zien welke melder er achter de wissel ligt (Marco 14-11 15:22).
    /// </summary>
    public HashSet<string> ProefOplossingen { get; set; } = new();
    /// <summary>BUG #687: alleen voor de overgangentabel: welke wissel (omzetten) een kortsluiting zelf ophief, "melder|richting|adres|stand" -> aantal keer.
    /// (Het terugzetten staat al in Hints555.) Heeft geen invloed op het rijden.</summary>
    public Dictionary<string, int> KsOpgelost687 { get; set; } = new();
    /// <summary>BUG #651: zelf geleerde overloopsets: "adresA|standA|adresB|standB" (fysieke stand, true = afbuigend). Staat A in standA, dan moet B in standB
    /// (en andersom); ook samen terug naar de andere stand. Geleerd uit een kortsluiting op de grens die alleen met beide wissels samen verdween.</summary>
    public List<string> Overloop651 { get; set; } = new();
    /// <summary>BUG #650: hoe vaak de loc per "melder|richting" niet wegkwam terwijl het spoor daar doorloopt (vuil spoor/slecht contact); voor het rapport.</summary>
    public Dictionary<string, int> NietWeg650 { get; set; } = new();
    /// <summary>BUG #653: "melder|richting|adres|goedeStand": bij deze stap geeft het adres in de andere stand kortsluiting (bewezen met de kortsluitproef).</summary>
    public HashSet<string> Stoorders653 { get; set; } = new();
    /// <summary>BUG #654 (Marco 24-12: "houd echt heel goed bij welke wissels je hebt geschakeld en wanneer"): de laatste 300 wisselcommando's
    /// als "tijd|adres|stand|locmelder|reden" (stand true = afbuigend), voor het feitenboek.</summary>
    public List<string> WisselHistorie654 { get; set; } = new();
    /// <summary>BUG #655: hoe vaak een stap "van|naar|richting" gezien werd terwijl de kaart hem tegensprak (#422).</summary>
    public Dictionary<string, int> Tegen655 { get; set; } = new();
    /// <summary>BUG #656: per taak hoe vaak hij begon zonder dat er een nieuw feit bij kwam ("taak" -> aantal), om lussen te stoppen.</summary>
    public Dictionary<string, int> Lus656 { get; set; } = new();
    /// <summary>BUG #605: bij een kortsluitproef op de grens van twee melders: de melder aan de andere kant (sleutel melder|richting|adres).</summary>
    public Dictionary<string, int> ProefNaar605 { get; set; } = new();

    /// <summary>WAT: zoekt een melder X die tussen a en b ligt (a -> X -> b), terwijl de loc met precies dezelfde wisselstand ook rechtstreeks van a naar b reed.
    /// Een echte melder kan de loc niet overslaan; dan is X een spook (Dinamo-ingang die zonder sectie bezet raakt).
    /// WAAROM (BUG #382, Marco 05-11 10:12/10:52): melder 268 bestaat niet, maar Dinamo meldde hem tussen 25 en 17. Module 2 legde hem als melder vast; de taak "blok van 268
    /// bepalen" kon nooit lukken, en de verkenning stopte steeds met "nog NIET af".</summary>
    public int? ZoekSpook()
    {
        foreach (var x in Stappen.Where(s => !s.Afgeleid && s.Uitkomst > 0 && s.Via > 0))
        {
            int a = x.Via, m = x.Melder, b = x.Uitkomst;
            if (Spookmelders.Contains(m)) continue;
            // BUG #391 (Marco 09-11, ronde 13:58-14:57): melder 129 (de kruiswissel) werd als spookmelder weggegooid na één verkeerd vastgelegde stap (10 -> 24 bij een rit
            // die op de grens van 129 en 10 begon). Een melder waar de loc minstens een seconde alleen op stond, bestaat echt (268 was maar 0,2 s bezet).
            if (SoloTijd.TryGetValue(m, out var solo) && solo >= 1.0) continue;
            // BUG #393 (Marco 09-11 17:23, verkenning 15:56-17:13 met versie 391): ook melder 24 en 14 (bij de kruiswissel) werden weggegooid; de loc reed er zo snel overheen
            // dat de tijd alleen op de melder korter was dan 1 s. Een melder met een gevonden Dinamo-blok, of waar de loc stil en alleen op stond, bestaat altijd echt.
            if (Blokken.ContainsKey(m) || Echt.Contains(m)) continue;
            var naarM = Stappen.Where(s => !s.Afgeleid && s.Melder == a && s.Richting == x.Richting && s.Uitkomst == m).ToList();
            var naarB = Stappen.Where(s => !s.Afgeleid && s.Melder == a && s.Richting == x.Richting && s.Uitkomst == b).ToList();
            // BUG #586: pas een spook als het minstens 2 keer zo gezien is (één verkeerde melding maakte een echte kopspoormelder tot spook)
            if (naarM.Any(s1 => naarB.Any(s2 => s1.Stand.SequenceEqual(s2.Stand))) && (Environment.GetEnvironmentVariable("ZONDER586") == "1" || naarM.Sum(s1 => s1.Aantal) >= 2)) return m;
        }
        return null;
    }

    /// <summary>BUG #382: haalt een spookmelder uit alle waarnemingen; a -> X -> b wordt a -> b.</summary>
    public void VerwijderSpook(int m)
    {
        if (!Spookmelders.Contains(m)) Spookmelders.Add(m);
        foreach (var s in Stappen.Where(s => s.Uitkomst == m).ToList())
        {
            var verder = Stappen.FirstOrDefault(t => t.Melder == m && t.Via == s.Melder && t.Richting == s.Richting && t.Uitkomst > 0 && t.Uitkomst != m);
            if (verder is not null && !Stappen.Any(t => t != s && t.Melder == s.Melder && t.Via == s.Via && t.Richting == s.Richting && t.Uitkomst == verder.Uitkomst && t.Stand.SequenceEqual(s.Stand)))
                s.Uitkomst = verder.Uitkomst;
            else Stappen.Remove(s);
        }
        Stappen.RemoveAll(s => s.Melder == m);
        foreach (var s in Stappen.Where(s => s.Via == m)) s.Via = 0;
        SoloTijd.Remove(m);
        // BUG #391: een wisselvondst die op de spookmelder steunde, opnieuw bekijken (log 14:13: "adres 14 na melder 29: rechtdoor -> 30, afbuigend -> 268"; zonder 268
        // gaan beide standen naar 30, dus is adres 14 daar helemaal geen wissel). Geeft de vondst daarna in beide standen hetzelfde, dan vervalt hij.
        foreach (var v in Vondsten.ToList())
        {
            var sleutel = Sleutel(v.Via, v.Melder, v.Richting);
            bool weg = v.Melder == m || v.Via == m;
            if (!weg && (v.Rechtdoor == m || v.Afbuigend == m))
            {
                var st = Stappen.Where(x => x.Melder == v.Melder && x.Richting == v.Richting && (x.Via == v.Via || x.Via == 0) && x.Uitkomst != m).ToList();
                int? Uit(bool afb) { var u = st.Where(x => x.Stand.Contains(v.Adres) == afb).Select(x => x.Uitkomst).Distinct().ToList(); return u.Count == 1 ? u[0] : null; }
                if (v.Rechtdoor == m) v.Rechtdoor = Uit(false);
                if (v.Afbuigend == m) v.Afbuigend = Uit(true);
                weg = v.Rechtdoor is null && v.Afbuigend is null || v.Rechtdoor is int x1 && v.Afbuigend == x1;
            }
            if (!weg) continue;
            Vondsten.Remove(v);
            if (Relevant.TryGetValue(sleutel, out var l)) { l.Remove(v.Adres); if (l.Count == 0) Relevant.Remove(sleutel); }
        }
        foreach (var k in Relevant.Keys.ToList()) { var (via, mm, _) = Ontleed(k); if (via == m || mm == m) Relevant.Remove(k); }
    }

    [JsonIgnore] public IEnumerable<int> Melders => Stappen.Select(s => s.Melder).Concat(Stappen.Where(s => s.Uitkomst > 0).Select(s => s.Uitkomst)).Concat(Stappen.Where(s => s.Via > 0).Select(s => s.Via)).Distinct();

    /// <summary>Alle overgangen (melderparen) die ooit gereden zijn.</summary>
    [JsonIgnore] public IEnumerable<(int A, int B)> Overgangen => Stappen.Where(s => s.Uitkomst > 0).Select(s => s.Melder < s.Uitkomst ? (s.Melder, s.Uitkomst) : (s.Uitkomst, s.Melder)).Distinct();
}
