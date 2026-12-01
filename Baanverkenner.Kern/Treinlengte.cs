using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Baanverkenner.Kern;

// =====================================================================================================================
//  TREINLENGTE METEN MET EEN GEIJKTE LOC (BUG #471, opdracht Marco 30-11 08:39)
//
//  WAT: rijdt een geijkte loc (of trein) op een constante stap over de grens van sectie k naar sectie k+1, dan zijn beide melders bezet vanaf het moment
//  dat de kop over de grens gaat (melder k+1 bezet) tot het moment dat het laatste stroomafnemende deel sectie k verlaat (melder k vrij). Dus:
//      lengte = snelheid x (t_vrij(k) - t_bezet(k+1))                                   (methode 1, "overlap")
//  Een tweede manier, met een sectielengte S die al bekend is (ijktraject, meetlint):
//      lengte = snelheid x (t_vrij(k) - t_bezet(k)) - S                                 (methode 2, "bezetduur")
//  WAAROM (Marco 30-11 08:39): de lengte van een trein weten zonder meetlint, voor de lengtecontrole en het afremmen in Modeltreinbesturing.
//
//  LET OP:
//  - Alleen delen die stroom afnemen worden gezien (de loc zelf, wagons met weerstandsassen). Zonder weerstandsassen meet je alleen de loc:
//    "gemeten lengte = deel dat stroom afneemt".
//  - Dinamo meldt 'vrij' vaak later dan 'bezet' (afvalvertraging van de melder, TM44). Die vertraging d zit in beide methodes en maakt de trein
//    v x d te lang. Meet daarom op twee verschillende stappen: de tijd is lengte/v + d, dus met twee snelheden zijn lengte en d allebei te bepalen
//    (rechte lijn door tijd tegen 1/v). Met één stap wordt alleen gemeld hoeveel cm 0,1 s vertraging scheelt.
//  - Dinamo meldt in cycli van 0,2 s: elke meting heeft dus een onzekerheid van ongeveer 0,2 s x v; daarom de mediaan over veel grenzen.
//  - Dezelfde regels als de sectiemeting (#455): alleen op constante stap (geen optrekken, geen afremmen), ook tot het moment van 'vrij'.
//  - Niets wordt automatisch overgenomen: Marco bevestigt eerst (ijkvenster).
// =====================================================================================================================

/// <summary>Eén keer dat de trein over de grens van melder <see cref="Van"/> naar melder <see cref="Naar"/> reed op een constante stap.</summary>
public sealed class TreinlengteMeting
{
    public int Van { get; set; }
    public int Naar { get; set; }
    public int Stap { get; set; }
    /// <summary>Rijrichting van de decoder (null = onbekend: gemiddelde van vooruit en achteruit uit de ijking).</summary>
    public bool? DecoderVooruit { get; set; }
    /// <summary>t_vrij(Van) - t_bezet(Naar): hoe lang beide melders tegelijk bezet waren.</summary>
    public double OverlapSeconden { get; set; }
    /// <summary>t_vrij(Van) - t_bezet(Van): hoe lang melder Van bezet was.</summary>
    public double BezetSeconden { get; set; }
    public DateTime Tijd { get; set; }
}

/// <summary>De uitkomst van één methode.</summary>
public sealed class TreinlengteMethode
{
    public double? LengteCm { get; set; }
    public int Aantal { get; set; }
    /// <summary>Verschil tussen het 25e en 75e percentiel, in cm (de middelste helft van de metingen). LengteCm = gemiddelde zonder uitschieters.</summary>
    public double SpreidingCm { get; set; }
    public double? VooruitCm { get; set; }
    public double? AchteruitCm { get; set; }
}

/// <summary>Per gemeten stap: aantal metingen, snelheid (cm/s) uit de ijking en de gemiddelde overlap zonder uitschieters (s).</summary>
public sealed class TreinlengteStap
{
    public int Stap { get; set; }
    public int Aantal { get; set; }
    public double CmPerS { get; set; }
    public double OverlapS { get; set; }
    /// <summary>Onzekerheid van OverlapS (standaardfout, s).</summary>
    public double OnzekerheidS { get; set; }
}

public sealed class TreinlengteResultaat
{
    public DateTime Datum { get; set; }
    public string Bron { get; set; } = "";
    public int LocAdres { get; set; }
    /// <summary>Methode 1: snelheid x overlap.</summary>
    public TreinlengteMethode Overlap { get; set; } = new();
    /// <summary>Methode 2: snelheid x bezetduur - bekende sectielengte (alleen voor melders met een bekende lengte).</summary>
    public TreinlengteMethode Bezetduur { get; set; } = new();
    /// <summary>Uit metingen op minstens twee snelheden: de lengte zonder de vrijmeld-vertraging (null = niet te bepalen).</summary>
    public double? GecorrigeerdCm { get; set; }
    /// <summary>Hoeveel later Dinamo 'vrij' meldt dan 'bezet' (seconden), uit dezelfde rechte lijn.</summary>
    public double? VertragingSeconden { get; set; }
    /// <summary>Hoe zeker de gecorrigeerde lengte is (standaardfout in cm, uit de spreiding van de metingen per stap).</summary>
    public double? OnzekerheidCm { get; set; }
    /// <summary>De voorgestelde lengte: gecorrigeerd als dat kon, anders methode 1.</summary>
    public double? VoorstelCm { get; set; }
    /// <summary>Per stap: aantal metingen, snelheid (cm/s) en mediaan van de overlap (s).</summary>
    public List<TreinlengteStap> PerStap { get; set; } = new();
    public List<string> Opmerkingen { get; set; } = new();
    public int ZonderSnelheid { get; set; }
    /// <summary>Alle losse metingen (om achteraf te kunnen controleren welke grens afwijkt).</summary>
    public List<TreinlengteMeting> Metingen { get; set; } = new();

    public static readonly JsonSerializerOptions JsonOpties = new() { WriteIndented = true };
    public string AlsJson() => JsonSerializer.Serialize(this, JsonOpties);

    /// <summary>WAT: leesbaar verslag voor het ijkvenster en om op te slaan.</summary>
    public string AlsTekst()
    {
        var c = CultureInfo.GetCultureInfo("nl-NL");
        string G(double? x, string f = "0") => x is double d ? d.ToString(f, c) : "-";
        string M(TreinlengteMethode m) => m.Aantal == 0 ? "geen metingen" :
            $"{G(m.LengteCm)} cm  ({m.Aantal} metingen, spreiding {G(m.SpreidingCm)} cm; vooruit {G(m.VooruitCm)} / achteruit {G(m.AchteruitCm)} cm)";
        var sb = new StringBuilder();
        sb.AppendLine($"TREINLENGTE ({Bron}), {Datum:dd-MM-yyyy HH:mm}, loc {LocAdres}");
        sb.AppendLine();
        sb.AppendLine($"Voorstel: {G(VoorstelCm)} cm  (gemeten lengte = het deel dat stroom afneemt: de loc en wagons met weerstandsassen)");
        sb.AppendLine();
        sb.AppendLine($"Methode 1 (snelheid x tijd dat beide melders bezet zijn):   {M(Overlap)}");
        sb.AppendLine($"Methode 2 (snelheid x bezetduur - bekende sectielengte):    {M(Bezetduur)}");
        if (GecorrigeerdCm is not null)
            sb.AppendLine($"Gecorrigeerd voor de vrijmeld-vertraging (twee snelheden):  {G(GecorrigeerdCm)} cm (± {G(OnzekerheidCm)} cm), Dinamo meldt 'vrij' {G(VertragingSeconden, "0.00")} s later dan 'bezet'");
        sb.AppendLine();
        sb.AppendLine("Stap | metingen | snelheid cm/s | overlap s | lengte zonder correctie");
        foreach (var p in PerStap.OrderBy(x => x.Stap))
            sb.AppendLine($"{p.Stap,4} | {p.Aantal,8} | {G(p.CmPerS, "0.0"),13} | {G(p.OverlapS, "0.00"),9} | {G(p.CmPerS * p.OverlapS)} cm");
        if (ZonderSnelheid > 0) sb.AppendLine($"{ZonderSnelheid} meting(en) niet gebruikt: voor die rijstap is geen snelheid in de ijking.");
        foreach (var o in Opmerkingen) sb.AppendLine(o);
        if (Metingen.Count > 0)
        {
            sb.AppendLine();
            sb.AppendLine("Losse metingen: grens | stap | richting | overlap s | bezet s");
            foreach (var m in Metingen.OrderBy(x => x.Tijd))
                sb.AppendLine($"{m.Van,5} -> {m.Naar,-5} | {m.Stap,4} | {(m.DecoderVooruit is bool v ? (v ? "vooruit" : "achteruit") : "?"),-9} | {m.OverlapSeconden.ToString("0.00", c),9} | {m.BezetSeconden.ToString("0.00", c),7}");
        }
        sb.AppendLine("Nog niet getest op de baan.");
        return sb.ToString();
    }
}

public static class Treinlengte
{
    /// <summary>BUG #473: zo lang (s) moet de loc al op dezelfde stap rijden voordat een grens meetelt (als er nog geen twee hele secties op die stap waren).</summary>
    public const double AanloopSeconden = 8;

    /// <summary>
    /// WAT: haalt uit één rit de grensovergangen waarbij de trein op een constante stap reed, vanaf het binnenkomen van melder k tot melder k vrij werd.
    /// <paramref name="reeks"/> en <paramref name="binnen"/> zoals bij de sectiemeting (#455: per melder het moment van binnenkomen en de stap daarna, index 0 =
    /// de start); <paramref name="vrij"/> = alle vrij-meldingen in de rit.
    /// WAAROM: tijdens optrekken of afremmen klopt de snelheid uit de ijking niet; die grenzen worden overgeslagen (ook als er pas ná 'melder k+1 bezet'
    /// afgeremd wordt, maar vóór melder k vrij is: dan reed het eind van de trein langzamer).
    /// </summary>
    public static List<TreinlengteMeting> UitRit(IReadOnlyList<int> reeks, IReadOnlyList<(DateTime Tijd, int Stap)> binnen, IReadOnlyList<(int Melder, DateTime Tijd)> vrij,
        bool? decoderVooruit, int? alleenStap = null)
    {
        var res = new List<TreinlengteMeting>();
        int n = Math.Min(reeks.Count, binnen.Count);
        for (int i = 1; i + 1 < n; i++)
        {
            int k = reeks[i], k1 = reeks[i + 1], stap = binnen[i].Stap;
            if (stap <= 0) continue;
            // WAT: de loc moet op snelheid zijn als de kop over de grens gaat: de stap is al minstens twee secties gelijk (zoals #455), OF al minstens
            // AanloopSeconden gelijk. WAAROM (BUG #473, baan Marco 1-12): de secties zijn daar lang (melder 140 = 266 cm, bijna 50 s op stap 8); vanaf het
            // eind van het spoor (139) is de loc bij de grens 140 -> 132 allang op snelheid, en zonder deze regel telde die grens nooit mee.
            int s0 = i;
            while (s0 > 0 && binnen[s0 - 1].Stap == stap) s0--;
            if (i - s0 < 2 && (binnen[i + 1].Tijd - binnen[s0].Tijd).TotalSeconds < AanloopSeconden) continue;
            if (alleenStap is int a && stap != a) continue;
            // het laatste vrij van melder k voordat de trein melder k opnieuw binnenrijdt (een flikkering geeft eerst een te vroeg 'vrij')
            DateTime tot = DateTime.MaxValue;
            for (int j = i + 1; j < n; j++) if (reeks[j] == k) { tot = binnen[j].Tijd; break; }
            var tv = vrij.Where(x => x.Melder == k && x.Tijd >= binnen[i].Tijd && x.Tijd < tot).Select(x => x.Tijd).DefaultIfEmpty(DateTime.MinValue).Max();
            if (tv == DateTime.MinValue) continue;   // de trein stond aan het eind van de rit nog op melder k
            // de stap moet tot het moment van 'vrij' gelijk gebleven zijn
            bool constant = true;
            for (int j = i + 1; j < n && binnen[j].Tijd <= tv; j++) if (binnen[j].Stap != stap) { constant = false; break; }
            if (!constant) continue;
            res.Add(new TreinlengteMeting
            {
                Van = k, Naar = k1, Stap = stap, DecoderVooruit = decoderVooruit, Tijd = binnen[i + 1].Tijd,
                OverlapSeconden = (tv - binnen[i + 1].Tijd).TotalSeconds, BezetSeconden = (tv - binnen[i].Tijd).TotalSeconds
            });
        }
        return res;
    }

    private static double Percentiel(List<double> gesorteerd, double p)
    {
        if (gesorteerd.Count == 0) return 0;
        double pos = p * (gesorteerd.Count - 1);
        int lo = (int)Math.Floor(pos), hi = (int)Math.Ceiling(pos);
        return gesorteerd[lo] + (gesorteerd[hi] - gesorteerd[lo]) * (pos - lo);
    }

    /// <summary>
    /// WAT: het gemiddelde zonder de uitschieters (bij 5 of meer metingen vallen de laagste en hoogste 20 % weg).
    /// WAAROM: Dinamo meldt in cycli van 0,2 s, dus elke overlap is een veelvoud van 0,2 s (bijv. steeds 0,8 of 1,0 s bij een echte 0,93 s). De mediaan
    /// kiest dan één van die twee waarden; het gemiddelde komt (omdat de cyclus los staat van de plek van de trein) gemiddeld goed uit.
    /// </summary>
    internal static double GetrimdGemiddelde(IEnumerable<double> waarden)
    {
        var s = waarden.OrderBy(x => x).ToList();
        if (s.Count == 0) return 0;
        int weg = s.Count >= 5 ? (int)Math.Floor(s.Count * 0.2) : 0;
        return s.Skip(weg).Take(s.Count - 2 * weg).Average();
    }

    private static double Sd(IEnumerable<double> x)
    {
        var l = x.ToList();
        if (l.Count < 2) return 0;
        double g = l.Average();
        return Math.Sqrt(l.Sum(v => (v - g) * (v - g)) / (l.Count - 1));
    }

    private static TreinlengteMethode Vat(IEnumerable<(double Cm, bool? Vooruit)> metingen)
    {
        var l = metingen.ToList();
        var s = l.Select(x => x.Cm).OrderBy(x => x).ToList();
        if (s.Count == 0) return new TreinlengteMethode();
        var vo = l.Where(x => x.Vooruit == true).Select(x => x.Cm).ToList();
        var ac = l.Where(x => x.Vooruit == false).Select(x => x.Cm).ToList();
        return new TreinlengteMethode
        {
            LengteCm = Math.Round(GetrimdGemiddelde(s), 1), Aantal = s.Count, SpreidingCm = Math.Round(Percentiel(s, 0.75) - Percentiel(s, 0.25), 1),
            VooruitCm = vo.Count > 0 ? Math.Round(GetrimdGemiddelde(vo), 1) : null, AchteruitCm = ac.Count > 0 ? Math.Round(GetrimdGemiddelde(ac), 1) : null
        };
    }

    /// <summary>
    /// WAT: berekent de treinlengte met beide methodes en, als er op minstens twee duidelijk verschillende snelheden gemeten is, de lengte zonder de
    /// vrijmeld-vertraging. <paramref name="sectielengtes"/> = melder -> bekende lengte in cm (voor methode 2; mag leeg zijn).
    /// WAAROM: zie de uitleg bovenaan dit bestand.
    /// </summary>
    public static TreinlengteResultaat Bereken(IEnumerable<TreinlengteMeting> metingen, IjkResultaat ijk, IReadOnlyDictionary<int, double>? sectielengtes, string bron, DateTime datum)
    {
        var res = new TreinlengteResultaat { Bron = bron, Datum = datum, LocAdres = ijk.LocAdres };
        var metV = new List<(TreinlengteMeting M, double V)>();
        foreach (var m in metingen)
        {
            res.Metingen.Add(m);
            if (Sectielengtes.Snelheid(ijk, m.Stap, m.DecoderVooruit) is double v && v > 0) metV.Add((m, v));
            else res.ZonderSnelheid++;
        }
        res.Overlap = Vat(metV.Select(x => (x.V * x.M.OverlapSeconden, x.M.DecoderVooruit)));
        if (sectielengtes is not null)
            res.Bezetduur = Vat(metV.Where(x => sectielengtes.TryGetValue(x.M.Van, out var s) && s > 0).Select(x => (x.V * x.M.BezetSeconden - sectielengtes[x.M.Van], x.M.DecoderVooruit)));
        foreach (var g in metV.GroupBy(x => x.M.Stap))
            res.PerStap.Add(new TreinlengteStap { Stap = g.Key, Aantal = g.Count(), CmPerS = Math.Round(Sectielengtes.Mediaan(g.Select(x => x.V)), 2), OverlapS = Math.Round(GetrimdGemiddelde(g.Select(x => x.M.OverlapSeconden)), 3),
                OnzekerheidS = g.Count() >= 2 ? Sd(g.Select(x => x.M.OverlapSeconden)) / Math.Sqrt(g.Count()) : 0 });
        res.PerStap = res.PerStap.OrderBy(x => x.Stap).ToList();

        // WAT: de vrijmeld-vertraging. Per stap het gemiddelde van de overlap zonder uitschieters tegen 1/snelheid; een rechte lijn
        // tijd = lengte x (1/v) + d. De helling is de lengte zonder vertraging, het snijpunt d de vertraging.
        // WAAROM: bij één snelheid zijn lengte en vertraging niet uit elkaar te halen (beide maken de overlap langer).
        var punten = res.PerStap.Where(p => p.Aantal >= 2).Select(p => (X: 1 / p.CmPerS, Y: p.OverlapS, W: (double)p.Aantal, Se: p.OnzekerheidS)).ToList();
        if (punten.Count >= 2 && punten.Max(p => p.X) / punten.Min(p => p.X) >= 1.25)
        {
            double sw = punten.Sum(p => p.W), mx = punten.Sum(p => p.W * p.X) / sw, my = punten.Sum(p => p.W * p.Y) / sw;
            double sxx = punten.Sum(p => p.W * (p.X - mx) * (p.X - mx)), sxy = punten.Sum(p => p.W * (p.X - mx) * (p.Y - my));
            double l = sxy / sxx, d = my - l * mx;
            if (l > 0)
            {
                res.GecorrigeerdCm = Math.Round(l, 1);
                // onzekerheid van de helling: elke stap draagt bij met zijn eigen standaardfout (minstens de helft van een Dinamo-cyclus / wortel(n))
                double varL = punten.Sum(p => Math.Pow(p.W * (p.X - mx) / sxx, 2) * Math.Pow(Math.Max(p.Se, 0.1 / Math.Sqrt(p.W)), 2));
                res.OnzekerheidCm = Math.Round(Math.Sqrt(varL), 1);
                if (res.OnzekerheidCm > Math.Max(3, 0.1 * l))
                    res.Opmerkingen.Add($"De correctie is nog onzeker (± {res.OnzekerheidCm:0} cm): meet meer grenzen per stap, of kies de stappen verder uit elkaar.");
                res.VertragingSeconden = Math.Round(d, 3);
                // een duidelijk negatieve vertraging kan niet ('vrij' kan niet eerder gemeld worden dan het gebeurt): dan is de lijn door ruis scheef
                // getrokken en is de gewone meting (methode 1) betrouwbaarder
                if (d < -0.1) res.Opmerkingen.Add($"Let op: de vertraging komt negatief uit ({d:0.00} s); dat kan niet echt. De correctie is waarschijnlijk door ruis scheef: het voorstel gebruikt methode 1. Meet met stappen die verder uit elkaar liggen (bijv. de tweede stap 2x de eerste) of meer metingen per stap.");
            }
            else res.Opmerkingen.Add("De metingen op de verschillende stappen passen niet bij elkaar (de lengte komt op 0 of negatief uit): geen correctie. Controleer de ijking.");
        }
        else if (res.Overlap.Aantal > 0 && res.PerStap.Count > 0)
        {
            var p = res.PerStap.MaxBy(x => x.Aantal);
            res.Opmerkingen.Add($"Alleen op één snelheid gemeten: de vrijmeld-vertraging van Dinamo zit nog in de lengte (bij stap {p.Stap}, {p.CmPerS:0.0} cm/s, maakt elke 0,1 s vertraging de trein {p.CmPerS * 0.1:0.0} cm te lang). Meet ook op een tweede stap om dat te corrigeren.");
        }
        res.VoorstelCm = res.GecorrigeerdCm is double gc && res.VertragingSeconden >= -0.1 ? gc : res.Overlap.LengteCm;

        if (res.Overlap.Aantal is > 0 and < 5) res.Opmerkingen.Add($"Weinig metingen ({res.Overlap.Aantal}): de uitkomst is onzeker.");
        if (res.PerStap.Count > 0)
        {
            double vMax = res.PerStap.Max(x => x.CmPerS);
            res.Opmerkingen.Add($"Dinamo meldt in cycli van 0,2 s: elke losse meting kan tot {0.2 * vMax:0} cm afwijken; het gemiddelde over {res.Overlap.Aantal} metingen (zonder uitschieters) is nauwkeuriger.");
        }
        if (res.Overlap.LengteCm is double l1 && res.Bezetduur.LengteCm is double l2 && Math.Abs(l1 - l2) > Math.Max(3, 0.15 * Math.Abs(l1)))
            res.Opmerkingen.Add($"Methode 1 en 2 verschillen {Math.Abs(l1 - l2):0} cm: waarschijnlijk klopt een bekende sectielengte niet, of een melder meldt te laat of te vroeg bezet.");
        if (res.Overlap.Aantal > 0 && sectielengtes is { Count: > 0 } && res.Bezetduur.Aantal == 0)
            res.Opmerkingen.Add("Methode 2: geen van de gemeten melders heeft een bekende sectielengte.");
        if (res.Overlap.LengteCm is double lo && lo <= 0)
            res.Opmerkingen.Add("De overlap is 0 of negatief: de melders waren niet tegelijk bezet. Mogelijk zit er een stuk zonder melder tussen de secties, of neemt alleen een as midden onder de loc stroom af.");
        if (res.Overlap.VooruitCm is double vv && res.Overlap.AchteruitCm is double aa && Math.Abs(vv - aa) > Math.Max(3, 0.15 * Math.Abs(res.Overlap.LengteCm ?? 0)))
            res.Opmerkingen.Add($"Vooruit en achteruit verschillen {Math.Abs(vv - aa):0} cm: controleer de ijking per richting (of de stroomafname zit niet midden onder de trein).");
        return res;
    }

    private static readonly Regex TijdRegel = new(@"^(\d{4}-\d\d-\d\d \d\d:\d\d:\d\d[.,]\d+)\s+(.*)$");
    private static readonly Regex HwMelder = new(@"\bIn\b.*=\s*melder (\d+) (bezet|vrij)\s*$");
    private static readonly Regex Rijstroom = new(@"Rijstroom: snelheid (\d+) (vooruit|achteruit)");
    private static readonly Regex MelderBezet = new(@"\bmelder (\d+)(?: \(blok \d+\))? bezet \(na ");
    private static readonly Regex RitBegin = new(@"\bRit .*vanaf melder (\d+)");

    private static bool LeesTijd(string r, out DateTime tijd, out string rest)
    {
        tijd = default; rest = "";
        var m = TijdRegel.Match(r);
        if (!m.Success) return false;
        rest = m.Groups[2].Value;
        return DateTime.TryParse(m.Groups[1].Value.Replace(',', '.'), CultureInfo.InvariantCulture, DateTimeStyles.None, out tijd);
    }

    /// <summary>
    /// WAT (snelle schatting zonder te rijden): de ritten en rijstappen uit een baanverkenner-log (module 2), met de echte meldtijden van Dinamo uit het
    /// hardwarelog van dezelfde sessie ("In ... = melder N bezet/vrij"). Daarna dezelfde regels als bij de meetrit (UitRit).
    /// WAAROM: het verkenningslog bevat geen vrij-meldingen, het hardwarelog wel (met de tijd waarop Dinamo ze stuurde). De tijd 'bezet' in het verkenningslog
    /// komt na het ontdenderen; daarom wordt voor elke melder de bijbehorende Dinamo-melding (tot 3 s eerder) gebruikt.
    /// </summary>
    public static List<TreinlengteMeting> UitLogs(IEnumerable<string> verkenRegels, IEnumerable<string> hardwareRegels)
    {
        var hw = new List<(int Melder, bool Bezet, DateTime Tijd)>();
        foreach (var r in hardwareRegels)
            if (LeesTijd(r, out var t, out var rest) && HwMelder.Match(rest) is { Success: true } m)
                hw.Add((int.Parse(m.Groups[1].Value), m.Groups[2].Value == "bezet", t));
        hw = hw.OrderBy(x => x.Tijd).ToList();
        var res = new List<TreinlengteMeting>();
        List<int>? reeks = null; List<(DateTime, int)>? binnen = null; DateTime ritStart = default;
        int stap = 0;
        void Sluit(DateTime eind)
        {
            if (reeks is not null && binnen is not null && binnen.Count > 0)
            {
                var vrij = hw.Where(x => !x.Bezet && x.Tijd >= ritStart && x.Tijd <= eind.AddSeconds(1)).Select(x => (x.Melder, x.Tijd)).ToList();
                res.AddRange(UitRit(reeks, binnen, vrij, null));
            }
            reeks = null; binnen = null;
        }
        DateTime laatste = default;
        foreach (var r in verkenRegels)
        {
            if (!LeesTijd(r, out var tijd, out var tekst)) continue;
            laatste = tijd;
            if (RitBegin.Match(tekst) is { Success: true } rb)
            {
                Sluit(tijd);
                reeks = new List<int> { int.Parse(rb.Groups[1].Value) }; binnen = new List<(DateTime, int)>();
                ritStart = tijd; stap = 0;
                continue;
            }
            if (reeks is null || binnen is null) continue;
            if (Rijstroom.Match(tekst) is { Success: true } rs)
            {
                int nieuw = int.Parse(rs.Groups[1].Value);
                if (binnen.Count == 0) binnen.Add((tijd, nieuw));
                else if (nieuw != stap) binnen[^1] = (binnen[^1].Item1, -1);   // stap veranderd binnen deze sectie: telt niet
                stap = nieuw;
                continue;
            }
            if (MelderBezet.Match(tekst) is { Success: true } mb)
            {
                int melder = int.Parse(mb.Groups[1].Value);
                if (binnen.Count == 0) binnen.Add((tijd, 0));
                // de echte Dinamo-tijd: de laatste 'bezet' van deze melder tot 3 s vóór de logregel
                var echt = hw.LastOrDefault(x => x.Bezet && x.Melder == melder && x.Tijd <= tijd.AddSeconds(0.5) && x.Tijd >= tijd.AddSeconds(-3));
                reeks.Add(melder);
                binnen.Add(echt.Melder == melder ? (echt.Tijd, stap) : (tijd, -1));   // geen Dinamo-melding gevonden: niet gebruiken
                continue;
            }
            if (tekst.Contains("Rit klaar") || tekst.Contains("KORTSLUITING") || tekst.Contains("Noodstop")) Sluit(tijd);
        }
        Sluit(laatste);
        return res;
    }
}
