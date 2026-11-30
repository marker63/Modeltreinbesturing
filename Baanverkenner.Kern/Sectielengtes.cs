using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Baanverkenner.Kern;

// =====================================================================================================================
//  SECTIELENGTES METEN MET EEN GEIJKTE LOC (BUG #455, Marco 29-11 13:07)
//
//  WAT: een loc waarvan de snelheid per rijstap bekend is (de snelheidsijking, ijken.json) rijdt over de baan; de tijd tussen 'melder k bezet' en
//  'melder k+1 bezet' maal de snelheid is de lengte van sectie k. Dat kan op twee manieren:
//   1. een aparte meetrit (BaanVerkenner2.MeetSectielengtes455): de loc rijdt alle bekende overgangen op één vaste lage stap, meerdere keren en in
//      beide richtingen;
//   2. een snelle schatting achteraf uit een verkenningslog (UitLog): alleen de stukken waarop de loc al een hele sectie op dezelfde stap reed.
//  WAAROM (Marco 29-11 13:07): "Kan je van alle secties nu de lengte berekenen als er een geijkte trein door rijdt? Dit zal niet gaan voor
//  kopsporen/sporen eindigend tegen stootjuk." Met de lengtes kan later op tijd afgeremd worden (#444) en kan een ijktraject zonder meetlint.
//
//  HOE:
//  - Een sectie telt alleen als de loc er al met de meetstap op kwam en de stap tot de volgende melder niet veranderde (geen aanloop, geen afremmen),
//    en als er ervoor al een hele sectie op die stap gereden is (een decoder met optrekvertraging is dan op snelheid).
//  - Een kopspoor of stootjuk-sectie heeft geen volgende melder en wordt dus vanzelf niet gemeten.
//  - Per sectie wordt per doorgang (binnenkomen van de ene buur, verlaten naar de andere) apart geteld: in een sectie met een wissel is de weg
//    rechtdoor anders dan afbuigend. Zo hoeft de wisselstand niet bekend te zijn.
//  - Uitkomst = mediaan van de metingen; de spreiding wordt getoond. Te weinig metingen, grote spreiding, verschil tussen de twee richtingen
//    (mogelijke helling) en een melder die steeds te laat of te vroeg meldt worden gemarkeerd.
//  - Niets wordt automatisch overgenomen: Marco bevestigt eerst (scherm 'Sectielengtes').
// =====================================================================================================================

/// <summary>Eén keer dat de kop van de loc een sectie helemaal doorreed op een constante stap.</summary>
public sealed class SectieDoorgang
{
    public int Melder { get; set; }
    /// <summary>De melder waar de loc vandaan kwam.</summary>
    public int Van { get; set; }
    /// <summary>De melder die daarna bezet werd.</summary>
    public int Naar { get; set; }
    /// <summary>Rijrichting van de decoder (voor de snelheid uit de ijking; null = onbekend, dan het gemiddelde van beide richtingen).</summary>
    public bool? DecoderVooruit { get; set; }
    public int Stap { get; set; }
    public double Seconden { get; set; }
    public DateTime Tijd { get; set; }
}

/// <summary>De uitkomst voor één sectie bij één doorgang (de twee buren, in beide richtingen samen).</summary>
public sealed class SectieLengte
{
    public int Melder { get; set; }
    /// <summary>De buren aan beide kanten (laagste nummer eerst): de weg door de sectie.</summary>
    public int BuurA { get; set; }
    public int BuurB { get; set; }
    public double LengteCm { get; set; }
    public int Aantal { get; set; }
    /// <summary>Verschil tussen de grootste en kleinste meting, in procenten van de lengte.</summary>
    public double SpreidingProcent { get; set; }
    /// <summary>Mediaan van de metingen in de richting BuurA -> BuurB, en andersom (null = niet gemeten).</summary>
    public double? HeenCm { get; set; }
    public double? TerugCm { get; set; }
    public List<double> MetingenCm { get; set; } = new();
    public string Opmerking { get; set; } = "";
}

public sealed class SectieMetingResultaat
{
    public DateTime Datum { get; set; }
    public string Bron { get; set; } = "";
    public int LocAdres { get; set; }
    public List<SectieLengte> Secties { get; set; } = new();
    public List<string> Opmerkingen { get; set; } = new();
    /// <summary>Doorgangen die niet gebruikt konden worden (geen snelheid voor die stap in de ijking).</summary>
    public int ZonderSnelheid { get; set; }

    public static readonly JsonSerializerOptions JsonOpties = new() { WriteIndented = true };
    public string AlsJson() => JsonSerializer.Serialize(this, JsonOpties);
    public static SectieMetingResultaat? VanJson(string json) => JsonSerializer.Deserialize<SectieMetingResultaat>(json, JsonOpties);

    /// <summary>WAT: leesbare tabel per sectie (lengte, aantal metingen, spreiding, opmerking), voor het scherm en om op te slaan.</summary>
    public string AlsTekst()
    {
        var sb = new StringBuilder();
        sb.AppendLine($"Sectielengtes ({Bron}), {Datum:dd-MM-yyyy HH:mm}, loc {LocAdres}");
        sb.AppendLine("Melder  weg (buren)     lengte   metingen  spreiding  heen / terug       opmerking");
        foreach (var s in Secties.OrderBy(x => x.Melder).ThenBy(x => x.BuurA))
            sb.AppendLine($"{s.Melder,6}  {s.BuurA,4} - {s.BuurB,-8}  {s.LengteCm,6:0} cm  {s.Aantal,8}  {s.SpreidingProcent,7:0} %  {(s.HeenCm is double h ? $"{h:0}" : "-"),5} / {(s.TerugCm is double t ? $"{t:0}" : "-"),-5} cm   {s.Opmerking}");
        if (ZonderSnelheid > 0) sb.AppendLine($"{ZonderSnelheid} doorgang(en) niet gebruikt: voor die rijstap is geen snelheid in de ijking.");
        foreach (var o in Opmerkingen) sb.AppendLine(o);
        sb.AppendLine("Kopsporen en secties tegen een stootjuk worden niet gemeten (geen volgende melder). Nog niet getest op de baan.");
        return sb.ToString();
    }
}

public static class Sectielengtes
{
    /// <summary>WAT: de snelheid (cm/s) bij een rijstap volgens de ijking: precies gemeten, of lineair tussen de twee dichtstbijzijnde gemeten stappen.
    /// Buiten het gemeten gebied: null (niet gokken). <paramref name="vooruit"/> null = gemiddelde van beide richtingen.</summary>
    public static double? Snelheid(IjkResultaat ijk, int stap, bool? vooruit)
    {
        double? Waarde(IjkStap s) => vooruit is true ? s.Vooruit ?? s.Gemiddeld : vooruit is false ? s.Achteruit ?? s.Gemiddeld : s.Gemiddeld;
        var lijst = ijk.Stappen.Where(s => Waarde(s) is > 0).OrderBy(s => s.Stap).ToList();
        if (lijst.FirstOrDefault(s => s.Stap == stap) is { } exact) return Waarde(exact);
        var onder = lijst.LastOrDefault(s => s.Stap < stap);
        var boven = lijst.FirstOrDefault(s => s.Stap > stap);
        if (onder is null || boven is null) return null;
        double a = Waarde(onder)!.Value, b = Waarde(boven)!.Value;
        return a + (b - a) * (stap - onder.Stap) / (boven.Stap - onder.Stap);
    }

    /// <summary>WAT: haalt uit de melders van één rit (met per melder het moment van binnenkomen en de stap die daarna gold) de bruikbare doorgangen:
    /// sectie i telt als de loc al bij melder i-1 met dezelfde stap reed (een hele sectie op snelheid ervoor) en die stap tot melder i+1 bleef.
    /// WAAROM: in de eerste sectie trekt de loc op, in de laatste remt hij af (parkeren op kruipstap); die tijden zeggen niets over de lengte.</summary>
    public static List<SectieDoorgang> UitRit(IReadOnlyList<int> reeks, IReadOnlyList<(DateTime Tijd, int Stap)> binnen, bool? decoderVooruit, int? alleenStap = null)
    {
        var res = new List<SectieDoorgang>();
        int n = Math.Min(reeks.Count, binnen.Count);
        for (int i = 2; i + 1 < n; i++)
        {
            int stap = binnen[i].Stap;
            if (stap <= 0 || binnen[i - 1].Stap != stap || binnen[i - 2].Stap != stap) continue;
            if (alleenStap is int a && stap != a) continue;
            double sec = (binnen[i + 1].Tijd - binnen[i].Tijd).TotalSeconds;
            if (sec <= 0) continue;
            res.Add(new SectieDoorgang { Melder = reeks[i], Van = reeks[i - 1], Naar = reeks[i + 1], DecoderVooruit = decoderVooruit, Stap = stap, Seconden = sec, Tijd = binnen[i].Tijd });
        }
        return res;
    }

    internal static double Mediaan(IEnumerable<double> x) => IjkResultaat.Mediaan(x);

    /// <summary>WAT: van alle doorgangen de lengte per sectie (per weg door de sectie) berekenen en markeren wat opvalt.</summary>
    public static SectieMetingResultaat Bereken(IEnumerable<SectieDoorgang> doorgangen, IjkResultaat ijk, string bron, DateTime datum, int minMetingen = 3)
    {
        var res = new SectieMetingResultaat { Bron = bron, Datum = datum, LocAdres = ijk.LocAdres };
        var metLengte = new List<(SectieDoorgang D, double Cm)>();
        foreach (var d in doorgangen)
        {
            if (Snelheid(ijk, d.Stap, d.DecoderVooruit) is double v) metLengte.Add((d, v * d.Seconden));
            else res.ZonderSnelheid++;
        }
        foreach (var g in metLengte.GroupBy(x => (x.D.Melder, A: Math.Min(x.D.Van, x.D.Naar), B: Math.Max(x.D.Van, x.D.Naar))))
        {
            var cm = g.Select(x => x.Cm).ToList();
            double med = Mediaan(cm);
            var heen = g.Where(x => x.D.Van == g.Key.A).Select(x => x.Cm).ToList();
            var terug = g.Where(x => x.D.Van == g.Key.B).Select(x => x.Cm).ToList();
            res.Secties.Add(new SectieLengte
            {
                Melder = g.Key.Melder, BuurA = g.Key.A, BuurB = g.Key.B, LengteCm = Math.Round(med, 1), Aantal = cm.Count,
                SpreidingProcent = med > 0 ? Math.Round(100 * (cm.Max() - cm.Min()) / med, 1) : 0,
                HeenCm = heen.Count > 0 ? Math.Round(Mediaan(heen), 1) : null, TerugCm = terug.Count > 0 ? Math.Round(Mediaan(terug), 1) : null,
                MetingenCm = cm.Select(x => Math.Round(x, 1)).ToList()
            });
        }
        // WAT: een melder die steeds te laat meldt, maakt de sectie ervoor (gereden naar die melder toe) langer en die sectie zelf korter. Dat is te zien aan
        // de buren: rijdend NAAR melder m is elke buursectie langer dan rijdend VAN m af. Te vroeg = andersom. Een helling geeft juist een verschil per richting
        // in de sectie zelf (bergop rijdt de loc langzamer dan geijkt) zonder dat de buren meedoen.
        // WAAROM (opdracht Marco: "afwijkende melders (te laat/vroeg) en mogelijke hellingen markeren").
        var verschilNaar = new Dictionary<int, List<double>>();   // per melder m: (lengte rijdend naar m) - (lengte rijdend van m), in de buursecties
        foreach (var s in res.Secties.Where(x => x.HeenCm is not null && x.TerugCm is not null))
        {
            verschilNaar.TryAdd(s.BuurB, new()); verschilNaar[s.BuurB].Add(s.HeenCm!.Value - s.TerugCm!.Value);   // heen = A -> B = naar B toe
            verschilNaar.TryAdd(s.BuurA, new()); verschilNaar[s.BuurA].Add(s.TerugCm!.Value - s.HeenCm!.Value);
        }
        var laatVroeg = new Dictionary<int, double>();
        foreach (var (m, l) in verschilNaar)
            if (l.Count >= 2 && (l.All(x => x > 4) || l.All(x => x < -4))) laatVroeg[m] = l.Average();   // 4 cm: de Dinamo-cyclus (0,2 s) geeft al 2-3 cm
        foreach (var (m, gem) in laatVroeg)
            res.Opmerkingen.Add($"Melder {m} meldt mogelijk steeds {(gem > 0 ? "te laat" : "te vroeg")} (ongeveer {Math.Abs(gem):0} cm): de secties ernaast zijn rijdend naar {m} toe {(gem > 0 ? "langer" : "korter")} dan rijdend ervan af.");
        foreach (var s in res.Secties)
        {
            var op = new List<string>();
            if (s.Aantal < minMetingen) op.Add($"weinig metingen ({s.Aantal})");
            if (s.SpreidingProcent > 10) op.Add("grote spreiding");
            if (s.HeenCm is double h && s.TerugCm is double t && s.LengteCm > 0 && Math.Abs(h - t) / s.LengteCm > 0.08)
            {
                if (laatVroeg.ContainsKey(s.BuurA) || laatVroeg.ContainsKey(s.BuurB))
                    op.Add($"verschil heen/terug past bij melder {string.Join(" of ", new[] { s.BuurA, s.BuurB }.Where(laatVroeg.ContainsKey))}");
                else op.Add($"heen en terug verschillen {Math.Abs(h - t) / s.LengteCm * 100:0} %: mogelijk een helling");
            }
            if (laatVroeg.TryGetValue(s.Melder, out var lv)) op.Add($"melder {s.Melder} meldt mogelijk {(lv > 0 ? "te laat" : "te vroeg")}: lengte {(lv > 0 ? "te kort" : "te lang")} gemeten");
            if (s.HeenCm is null || s.TerugCm is null) op.Add("maar in één richting gemeten");
            s.Opmerking = string.Join("; ", op);
        }
        res.Secties = res.Secties.OrderBy(x => x.Melder).ThenBy(x => x.BuurA).ToList();
        return res;
    }

    private static readonly Regex TijdRegel = new(@"^(\d{4}-\d\d-\d\d \d\d:\d\d:\d\d[.,]\d+)\s+\S+\s+(.*)$");
    private static readonly Regex Rijstroom = new(@"Rijstroom: snelheid (\d+) (vooruit|achteruit)");
    private static readonly Regex MelderBezet = new(@"^melder (\d+)(?: \(blok \d+\))? bezet \(na ");
    private static readonly Regex RitBegin = new(@"^Rit .*vanaf melder (\d+)");

    /// <summary>
    /// WAT (deel 2, snelle schatting): haalt uit een baanverkenner-log (module 2) de doorgangen. Per rit: de startmelder, elke 'melder X bezet'-regel
    /// met de tijd, en de rijstap uit de 'Rijstroom'-regels. Daarna dezelfde regels als bij de meetrit (UitRit): alleen secties op constante snelheid.
    /// WAAROM: een verkenning rijdt al uren over de baan; zonder extra rit is zo al een eerste schatting te maken. De rijrichting van de decoder staat niet
    /// in het log (alleen de kaartrichting), daarom wordt het gemiddelde van vooruit en achteruit uit de ijking gebruikt.
    /// </summary>
    public static List<SectieDoorgang> UitLog(IEnumerable<string> regels)
    {
        var res = new List<SectieDoorgang>();
        List<int>? reeks = null; List<(DateTime, int)>? binnen = null;
        int stap = 0;
        void Sluit() { if (reeks is not null && binnen is not null) res.AddRange(UitRit(reeks, binnen, null)); reeks = null; binnen = null; }
        foreach (var r in regels)
        {
            var m = TijdRegel.Match(r);
            if (!m.Success) continue;
            if (!DateTime.TryParse(m.Groups[1].Value.Replace(',', '.'), CultureInfo.InvariantCulture, DateTimeStyles.None, out var tijd)) continue;
            var tekst = m.Groups[2].Value.Trim();
            if (RitBegin.Match(tekst) is { Success: true } rb)
            {
                Sluit();
                reeks = new List<int> { int.Parse(rb.Groups[1].Value) }; binnen = new List<(DateTime, int)>();
                stap = 0;
                continue;
            }
            if (reeks is null || binnen is null) continue;
            if (Rijstroom.Match(tekst) is { Success: true } rs)
            {
                int nieuw = int.Parse(rs.Groups[1].Value);
                if (binnen.Count == 0) binnen.Add((tijd, nieuw));                       // de start
                else if (nieuw != stap) binnen[^1] = (binnen[^1].Item1, -1);             // stap veranderd binnen deze sectie: die en de vorige tellen niet
                stap = nieuw;
                continue;
            }
            if (MelderBezet.Match(tekst) is { Success: true } mb)
            {
                if (binnen.Count == 0) binnen.Add((tijd, 0));
                reeks.Add(int.Parse(mb.Groups[1].Value));
                binnen.Add((tijd, stap));
                continue;
            }
            if (tekst.StartsWith("Rit klaar") || tekst.Contains("KORTSLUITING") || tekst.StartsWith("Noodstop")) Sluit();
        }
        Sluit();
        return res;
    }
}
