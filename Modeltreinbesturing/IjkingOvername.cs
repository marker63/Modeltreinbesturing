using System.IO;
using Baanverkenner.Kern;
using Modeltreinbesturing.Model;

namespace Modeltreinbesturing;

// =====================================================================================================================
//  IJKING OVERNEMEN IN DE LOCINSTELLINGEN (BUG #463, Marco 30-11 13:31/13:33)
//
//  WAT: het resultaat van "Snelheden ijken" uit de Baanverkenner (map %AppData%\Modeltreinbesturing\Ijking, snelheidsijking_loc<nummer>.json)
//  wordt de stappentabel van de loc: per gemeten stap de snelheid in km/u op schaal (gemiddelde van vooruit en achteruit). "Geijkte snelheid" gaat aan,
//  en de soort loc gaat mee: een analoge ijking maakt de loc analoog (stappen 63), een DCC-ijking maakt hem digitaal met de rijstappen van de ijking.
//  WAAROM: met de gemeten snelheden kiest Modeltreinbesturing bij elke gewenste snelheid de juiste stap (BepaalDecoderStapVoorSnelheid), in plaats van
//  een lineaire schatting. Marco 13:33: "Neem je ook mee dat als ik bij ijken de loc analoog of digitaal zet naar de Modeltreinbesturingsmodule".
//  Stappen die niet gereden hebben (geen snelheid) komen er niet in; stap 0 = 0 km/u.
// =====================================================================================================================
public static class IjkingOvername
{
    /// <summary>De map waar de Baanverkenner de ijkingen bewaart.</summary>
    public static string IjkMap => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Modeltreinbesturing", "Ijking");

    /// <summary>Het bestand met de laatste ijking van deze loc (nummer = decoderadres of, bij een analoge loc, het locnummer), of null.</summary>
    public static string? BestandVoor(int nummer)
    {
        var pad = Path.Combine(IjkMap, $"snelheidsijking_loc{nummer}.json");
        return File.Exists(pad) ? pad : null;
    }

    /// <summary>WAT: een korte beschrijving van wat er zal veranderen (voor de vraag "overnemen?").</summary>
    public static string Beschrijving(Trein t, IjkResultaat r)
    {
        var regels = Tabel(r);
        var tekst = new List<string>
        {
            $"Ijking van {r.Datum:dd-MM-yyyy HH:mm}: {(r.Analoog ? "analoge loc" : $"DCC-loc met {r.LocStappen} rijstappen")} {r.LocAdres}, schaal 1:{r.Schaal}.",
            $"{regels.Count(x => x.Stap > 0)} gemeten stappen" + (regels.Count > 1 ? $" (stap {regels.Where(x => x.Stap > 0).Min(x => x.Stap)}: {regels.Where(x => x.Stap > 0).First().KmPerUur:0} km/u ... stap {regels.Max(x => x.Stap)}: {regels.Last().KmPerUur:0} km/u)." : ".")
        };
        if (t.IsAnaloog != r.Analoog) tekst.Add($"De loc wordt {(r.Analoog ? "ANALOOG (geen decoder)" : "DIGITAAL (DCC-decoder)")}, zoals bij de ijking.");
        if (!r.Analoog && t.DecoderStappen != r.LocStappen) tekst.Add($"Rijstappen decoder: {t.DecoderStappen} -> {r.LocStappen}.");
        if (t.DecoderAdres != r.LocAdres) tekst.Add($"Let op: de ijking is van nummer {r.LocAdres}, deze loc heeft {t.DecoderAdres}.");
        if (t.Stappentabel.Count > 0) tekst.Add($"De huidige stappentabel ({t.Stappentabel.Count} regels) wordt vervangen.");
        if (r.Afgebroken) tekst.Add("De ijking is afgebroken: alleen de stappen die gemeten zijn komen erin.");
        // BUG #471: de gemeten treinlengte gaat mee (lengtecontrole en afremmen)
        if (r.TreinlengteCm is double l && l > 0 && Math.Abs(t.Lengte - l) >= 0.5)
            tekst.Add($"Lengte van de trein: {(t.Lengte > 0 ? $"{t.Lengte:0} -> " : "")}{l:0} cm (gemeten{(string.IsNullOrEmpty(r.TreinlengteBron) ? "" : ", " + r.TreinlengteBron)}; alleen het deel dat stroom afneemt).");
        return string.Join(Environment.NewLine, tekst);
    }

    /// <summary>WAT: de stappentabel uit de ijking: stap 0 = 0 km/u, daarna elke stap met een gemeten snelheid (km/u op de schaal van de ijking).</summary>
    public static List<DecoderStapSnelheid> Tabel(IjkResultaat r)
    {
        var res = new List<DecoderStapSnelheid> { new() { Stap = 0, KmPerUur = 0 } };
        foreach (var s in r.Stappen.Where(x => x.Stap > 0 && x.KmhOpSchaal(r.Schaal) is double k && k > 0).OrderBy(x => x.Stap))
            res.Add(new DecoderStapSnelheid { Stap = s.Stap, KmPerUur = Math.Round(s.KmhOpSchaal(r.Schaal)!.Value, 1) });
        return res;
    }

    /// <summary>
    /// WAT (BUG #464): de sectielengtes van het ijktraject (die Marco bij de ijking invulde) in de bezetmeldpunten van de blokken zetten.
    /// WAAROM: met lengte en geijkte snelheid rekent het rijden uit waar het moet beginnen met afremmen (Remplanner). Geeft de aangepaste melders.
    /// </summary>
    public static List<string> PasSectielengtesToe(IEnumerable<Blok> blokken, IjkResultaat r)
    {
        var res = new List<string>();
        foreach (var s in r.Traject.Where(x => x.Melder > 0 && x.LengteCm > 0))
            foreach (var b in blokken)
                foreach (var m in b.Bezetmeldpunten.Where(m => m.MeldernNummer == s.Melder && Math.Abs(m.LengteCm - s.LengteCm) > 0.5))
                {
                    res.Add($"melder {s.Melder} (blok {b.Nummer}): {(m.LengteCm > 0 ? $"{m.LengteCm:0} -> " : "")}{s.LengteCm:0} cm");
                    m.LengteCm = s.LengteCm;
                    m.LengteGeleerd = false;   // BUG #469: uit het ijktraject = ingevuld, niet meer overschrijven met geleerde metingen
                }
        return res;
    }

    /// <summary>
    /// WAT (BUG #467): vult ontbrekende sectielengtes (0) in de blokken zelf in uit wat de Baanverkenner al weet: het ijktraject (Baanverkenner\ijken.json)
    /// en de trajecten in de opgeslagen ijkingen (map Ijking, nieuwste eerst). Bestaande lengtes blijven staan.
    /// WAAROM (Marco 30-11 15:59, log 15:54: "geen vroeg remmen: de sectielengte is onbekend"): de lengtes staan al op de pc; Marco hoeft daar niet
    /// zelf nog een knop voor in te drukken. <paramref name="appDataMap"/> = %AppData%\Modeltreinbesturing (voor de test anders).
    /// </summary>
    public static List<string> VulOntbrekendeSectielengtes(IEnumerable<Blok> blokken, string? appDataMap = null)
    {
        appDataMap ??= Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Modeltreinbesturing");
        var bekend = new Dictionary<int, double>();
        void Neem(IEnumerable<IjkSectie> secties) { foreach (var s in secties) if (s.Melder > 0 && s.LengteCm > 0 && !bekend.ContainsKey(s.Melder)) bekend[s.Melder] = s.LengteCm; }
        try
        {
            var invoer = Path.Combine(appDataMap, "Baanverkenner", "ijken.json");
            if (File.Exists(invoer) && System.Text.Json.JsonSerializer.Deserialize<IjkInstellingen>(File.ReadAllText(invoer)) is { } ins) Neem(ins.Secties);
        }
        catch { /* onleesbaar: dan alleen de ijkingen */ }
        var ijkMap = Path.Combine(appDataMap, "Ijking");
        if (Directory.Exists(ijkMap))
            foreach (var f in new DirectoryInfo(ijkMap).GetFiles("snelheidsijking_loc*.json").OrderByDescending(f => f.LastWriteTimeUtc))
                try { if (IjkResultaat.VanJson(File.ReadAllText(f.FullName)) is { } r) Neem(r.Traject); } catch { }
        var res = new List<string>();
        foreach (var b in blokken)
            foreach (var m in b.Bezetmeldpunten.Where(m => m.LengteCm <= 0 && bekend.ContainsKey(m.MeldernNummer)))
            {
                m.LengteCm = bekend[m.MeldernNummer];
                res.Add($"melder {m.MeldernNummer} (blok {b.Nummer}): {m.LengteCm:0} cm");
            }
        return res;
    }

    /// <summary>WAT: neemt de ijking over in de loc. Geeft false (en verandert niets) als er geen enkele gemeten stap is.</summary>
    public static bool PasToe(Trein t, IjkResultaat r)
    {
        var tabel = Tabel(r);
        if (tabel.Count <= 1) return false;
        t.Stappentabel = tabel;
        t.StappentabelSchaal = r.Schaal > 0 ? r.Schaal : 87;   // BUG #464
        t.GebruikGeijkteSnelheid = true;
        t.IsAnaloog = r.Analoog;
        t.DecoderStappen = r.Analoog ? 63 : r.LocStappen is 14 or 28 or 126 ? r.LocStappen : t.DecoderStappen;
        if (r.TreinlengteCm is double l && l > 0) t.Lengte = Math.Round(l);   // BUG #471
        return true;
    }

    /// <summary>
    /// WAT (BUG #516/#517): zorgt dat elke geijkte loc in de lijst staat: voor elke ijking (snelheidsijking_loc&lt;nummer&gt;.json) zonder loc met dat
    /// decoderadres/locnummer komt er een nieuwe loc bij met de ijking erin (stappentabel, analoog of digitaal met de rijstappen, treinlengte).
    /// Uitzondering: nummers in 'verwijderd' (locs die Marco zelf in Treinen beheren verwijderd heeft). Een bestaande loc wordt niet veranderd.
    /// WAAROM: Marco 9-12 "neem je als ik een onbekende trein ijk deze gelijk over (toevoegen dus), ook of het een analoge of digitale trein is", en
    /// daarna "ik zou wel graag zien dat deze locs gelijk toegevoegd worden, dat scheelt een hoop kansen op fouten": dus ook na het laden van een
    /// ander project (#517: eerst werd een ijking maar één keer bekeken, waardoor een ander project de loc nooit kreeg).
    /// Geeft de nieuwe locs (al toegevoegd aan 'treinen') met hun ijking.
    /// </summary>
    public static List<(Trein Loc, IjkResultaat Ijking)> VoegOnbekendeLocsToe516(List<Trein> treinen, string ijkMap, ISet<int> verwijderd)
    {
        var nieuw = new List<(Trein, IjkResultaat)>();
        if (!Directory.Exists(ijkMap)) return nieuw;
        foreach (var f in new DirectoryInfo(ijkMap).GetFiles("snelheidsijking_loc*.json").OrderBy(f => f.LastWriteTimeUtc))
        {
            IjkResultaat? r;
            try { r = IjkResultaat.VanJson(File.ReadAllText(f.FullName)); } catch { continue; }   // wordt misschien nog geschreven: volgende keer
            if (r is null || r.LocAdres <= 0 || verwijderd.Contains(r.LocAdres)) continue;
            if (treinen.Any(t => t.DecoderAdres == r.LocAdres)) continue;   // bestaande loc: niets automatisch veranderen
            var loc = new Trein
            {
                Omschrijving = r.Analoog ? $"Analoge loc {r.LocAdres} (geijkt {r.Datum:d-M})" : $"Loc {r.LocAdres} (geijkt {r.Datum:d-M})",
                DecoderAdres = r.LocAdres,
            };
            if (!PasToe(loc, r)) continue;   // geen enkele gemeten stap: geen loc aanmaken
            treinen.Add(loc);
            nieuw.Add((loc, r));
        }
        return nieuw;
    }

    /// <summary>BUG #517: de nummers van geijkte locs die Marco zelf verwijderd heeft (één per regel); die worden niet opnieuw toegevoegd.</summary>
    public static string VerwijderdBestand517 => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Modeltreinbesturing", "ijking-locs-verwijderd.txt");

    public static HashSet<int> LeesVerwijderd517()
    {
        try { return File.Exists(VerwijderdBestand517) ? File.ReadAllLines(VerwijderdBestand517).Select(x => int.TryParse(x.Trim(), out int n) ? n : 0).Where(n => n > 0).ToHashSet() : new(); }
        catch { return new(); }
    }

    /// <summary>BUG #517: een loc wordt verwijderd: is er een ijking van, dan onthouden dat hij niet terug moet komen.</summary>
    public static void OnthoudVerwijderd517(int nummer)
    {
        if (nummer <= 0 || BestandVoor(nummer) is null) return;
        try
        {
            var set = LeesVerwijderd517();
            if (set.Add(nummer)) { Directory.CreateDirectory(Path.GetDirectoryName(VerwijderdBestand517)!); File.WriteAllLines(VerwijderdBestand517, set.OrderBy(x => x).Select(x => x.ToString())); }
        }
        catch { /* niet erg: dan komt hij bij de volgende start terug */ }
    }
}
