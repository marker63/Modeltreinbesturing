using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Modeltreinbesturing.Hardware;

namespace Baanverkenner.Kern;

// =====================================================================================================================
//  SNELHEIDSIJKING - de werkelijke snelheid van een loc per rijstap meten (Marco 29-11 09:19)
//
//  WAT: de loc rijdt heen en weer over een recht stuk baan (het ijktraject) waarvan de gebruiker per sectie de lengte heeft opgegeven.
//  Per rijstap wordt gemeten hoe lang de loc over elke sectie doet; lengte / tijd = snelheid. Standaard (Marco 29-11 10:43, zoals hij het in Koploper
//  doet): beginnen bij stap 6, dan omlaag tot de loc op schaal 10 km/u of langzamer rijdt (stap 1 is vaak zo laag dat de loc niet rijdt), daarna omhoog
//  tot de hoogste stap. Of zelf een lijst opgeven (bijv. 14-28).
//  Het resultaat is per stap de snelheid in cm/s (vooruit en achteruit) en omgerekend naar km/u op schaal (standaard 1:87).
//  WAAROM: Modeltreinbesturing moet later weten hoe snel een loc bij elke stap rijdt, om op tijd te kunnen afremmen en netjes voor
//  een sein of stootjuk te stoppen.
//
//  HOE er gemeten wordt:
//  - Een sectie is bezet zodra de eerste as erop komt. De tijd tussen 'sectie k bezet' en 'sectie k+1 bezet' is precies de tijd waarin
//    de kop van de loc sectie k aflegt: de lengte van de loc telt dus niet mee.
//  - De eerste sectie (waar de loc stilstaat) is aanloop en telt niet mee. Daarna tellen de secties waar de loc minstens 90% van zijn hoogste
//    gemeten snelheid had (totale lengte / totale tijd); 'stabiel' = minstens twee zulke secties (een decoder met optrekvertraging is dan op snelheid).
//  - Stoppen voor het stootjuk: het stopcommando gaat bij het binnenrijden van de voorlaatste sectie. Rijdt de loc daarna toch nog de
//    laatste sectie in (lange remweg), dan stopt hij bij de volgende stappen een sectie eerder. Kan dat niet meer (te weinig secties
//    over om te meten), dan stopt de ijking met de hogere stappen.
//  - Tussen twee ritten kruipt de loc naar het eind van het traject (op de kruipstap), zodat elke rit weer de volle lengte heeft.
//  Wissels worden niet gezet: kies een traject zonder wissels, of zet ze vooraf zelf goed.
// =====================================================================================================================

/// <summary>Eén sectie (melder) van het ijktraject, in rijvolgorde 'vooruit'.</summary>
public sealed class IjkSectie
{
    public int Melder { get; set; }
    /// <summary>Dinamo-blok dat deze sectie van rijspanning voorziet (0 = onbekend / niet nodig).</summary>
    public int Blok { get; set; }
    /// <summary>Lengte van de sectie in cm (door de gebruiker gemeten).</summary>
    public double LengteCm { get; set; }
}

/// <summary>Wat de gebruiker voor de ijking opgeeft.</summary>
public sealed class IjkInstellingen
{
    /// <summary>De blokken van het ijktraject, bijv. "10-12".</summary>
    public string Blokken { get; set; } = "";
    /// <summary>De secties in rijvolgorde: 'vooruit' rijdt van de eerste naar de laatste.</summary>
    public List<IjkSectie> Secties { get; set; } = new();
    /// <summary>Schaal van de modeltrein: 87 = H0 (1:87).</summary>
    public int Schaal { get; set; } = 87;
    /// <summary>De te meten rijstappen in volgorde, bijv. "14-28" of "14-28,2-13".</summary>
    public string Stappen { get; set; } = "14-28";
    /// <summary>Automatische volgorde (Marco 29-11 10:43, werkwijze uit Koploper): beginnen bij <see cref="BeginStap"/> (die rijdt zeker), dan stap voor stap
    /// omlaag tot de loc op schaal <see cref="MinKmh"/> km/u of langzamer rijdt (of niet meer rijdt), daarna vanaf de beginstap omhoog tot de hoogste stap.
    /// WAAROM: stap 1 is bij veel decoders zo laag dat de loc niet rijdt; omlaag meten tot een bruikbare kruipsnelheid geeft meteen de laagste bruikbare stap.
    /// Uit = de stappen uit <see cref="Stappen"/> in die volgorde.</summary>
    public bool Automatisch { get; set; } = true;
    /// <summary>Automatisch: de stap waarmee begonnen wordt (standaard 6 bij 28 rijstappen).</summary>
    public int BeginStap { get; set; } = 6;
    /// <summary>Automatisch: omlaag meten tot deze schaalsnelheid (km/u).</summary>
    public double MinKmh { get; set; } = 10;
    /// <summary>Automatisch: grootte van de stappen (1 bij 14/28 rijstappen; bij 126 rijstappen standaard 4).</summary>
    public int StapGrootte { get; set; } = 1;
    /// <summary>Ritten per stap; 2 = één keer vooruit en één keer achteruit.</summary>
    public int RittenPerStap { get; set; } = 2;
    /// <summary>Rijstap waarmee de loc naar het eind van het traject kruipt.</summary>
    public int Kruipstap { get; set; } = 5;
    /// <summary>Vervallen (BUG #443): de loc remt af in de voorlaatste sectie en stopt direct bij het inrijden van de laatste. Blijft alleen staan
    /// zodat een oud ijken.json nog gelezen kan worden.</summary>
    public double MargeCm { get; set; } = 15;
    /// <summary>Langer dan dit over één sectie = de loc rijdt niet (meer).</summary>
    public int MaxSecondenPerSectie { get; set; } = 60;

    // ---------------- Analoge loc (Marco 30-11 09:47: "ik zie niet hoe ik aan kan geven dat ik een analoge loc wil ijken") ----------------
    /// <summary>WAT: een analoge loc (geen decoder) ijken. Dan krijgen de blokken van het ijktraject een analoge rijspanning (Dinamo: snelheid 0..63 met
    /// polariteit = rijrichting) in plaats van een DCC-commando voor een decoderadres; de stappen zijn dan 1..63.</summary>
    public bool Analoog { get; set; }
    /// <summary>Analoog: blokken van het traject die andersom aangesloten zijn (zelfde rijrichting = de andere polariteit), bijv. "11". Leeg = geen.</summary>
    public string AnaloogOmgekeerdeBlokken { get; set; } = "";
    /// <summary>Analoog: HFI-licht aan op de blokken van het traject, zodat er ook stroom loopt (en de melder de loc ziet) als hij stilstaat.</summary>
    public bool AnaloogLicht { get; set; } = true;
    /// <summary>Analoog: eerst de aanloopstap zoeken (de laagste stap waarbij de loc echt rijdt) en daarmee kruipen. WAAROM: een analoge loc begint vaak pas
    /// bij stap 10 tot 20 te rijden; met de gewone kruipstap 5 zou hij blijven staan.</summary>
    public bool AanloopZoeken { get; set; } = true;
    /// <summary>
    /// BUG #476 (Marco 1-12 14:41: "kan je dit veranderen zodat hij in de voorlaatste sectie sneller remt (alleen bij ijken), zodat we meer secties
    /// gebruiken voor het ijken?"): bij het binnenrijden van de voorlaatste sectie de loc direct stilzetten (Dinamo-noodstop + snelheid 0), in plaats van
    /// geleidelijk afremmen. Dan hoeft het afremmen nooit een sectie eerder te beginnen en tellen bij elke stap alle secties tot de voorlaatste mee.
    /// Daarna kruipt de loc zoals altijd naar het eind van het traject. Alleen bij het ijken.
    /// </summary>
    public bool SnelStoppen { get; set; } = true;

    /// <summary>De blokken uit <see cref="AnaloogOmgekeerdeBlokken"/>.</summary>
    public HashSet<int> OmgekeerdeBlokken() => new VerkenInstellingen { DinamoBlokken = AnaloogOmgekeerdeBlokken ?? "" }.DinamoBlokLijst().ToHashSet();

    /// <summary>Ontleedt <see cref="Stappen"/> ("14-28,2-13") tot een lijst in de opgegeven volgorde; een bereik van hoog naar laag ("13-2") telt af.</summary>
    public List<int> StapLijst(int maxStap)
    {
        var res = new List<int>();
        foreach (var deel in (Stappen ?? "").Split(',', ';', ' '))
        {
            var d = deel.Trim();
            if (d.Length == 0) continue;
            var streep = d.Split('-');
            if (streep.Length == 2 && int.TryParse(streep[0], out int van) && int.TryParse(streep[1], out int tot))
            {
                int stap = tot >= van ? 1 : -1;
                for (int i = van; stap > 0 ? i <= tot : i >= tot; i += stap) if (i >= 1 && i <= maxStap && !res.Contains(i)) res.Add(i);
            }
            else if (int.TryParse(d, out int enkel) && enkel >= 1 && enkel <= maxStap && !res.Contains(enkel)) res.Add(enkel);
        }
        return res;
    }

    /// <summary>WAT: controleert de invoer; geeft een Nederlandse foutmelding of null.</summary>
    public string? Controleer(int maxStap)
    {
        if (Secties.Count < 4) return "Het ijktraject moet minstens 4 secties hebben (aanloop, twee om te meten, en een om in te stoppen).";
        if (Secties.FirstOrDefault(s => s.LengteCm > 0 && s.LengteCm < 10) is { } kort)
            return $"Melder {kort.Melder} is maar {kort.LengteCm:0.#} cm lang volgens de invoer. Klopt dat? Een sectie moet minstens 10 cm zijn (de meting deelt de lengte door de tijd).";
        if (Secties.Any(s => s.LengteCm <= 0)) return $"Vul van elke sectie de lengte in (cm). Ontbreekt bij melder {string.Join(", ", Secties.Where(s => s.LengteCm <= 0).Select(s => s.Melder))}.";
        if (Secties.Select(s => s.Melder).Distinct().Count() != Secties.Count) return "Elke melder mag maar één keer in het ijktraject staan.";
        if (Schaal < 1 || Schaal > 1000) return "De schaal moet tussen 1 en 1000 liggen (H0 = 87).";
        if (Automatisch)
        {
            if (BeginStap < 1 || BeginStap > maxStap) return $"De beginstap moet tussen 1 en {maxStap} liggen.";
            if (StapGrootte < 1 || StapGrootte > maxStap) return "De stapgrootte moet minstens 1 zijn.";
            if (MinKmh < 0 || MinKmh > 300) return "De ondergrens moet tussen 0 en 300 km/u liggen.";
        }
        else if (StapLijst(maxStap).Count == 0) return $"Geef de te meten rijstappen op (1 t/m {maxStap}), bijv. 14-{maxStap}.";
        if (Kruipstap < 1 || Kruipstap > maxStap) return $"De kruipstap moet tussen 1 en {maxStap} liggen.";
        if (RittenPerStap < 1 || RittenPerStap > 10) return "Ritten per stap: 1 t/m 10.";
        if (Analoog && Secties.Any(s => s.Blok <= 0)) return "Bij een analoge loc moet bij elke sectie het Dinamo-blok ingevuld zijn: alleen die blokken krijgen de analoge rijspanning.";
        return null;
    }

    /// <summary>WAT: stelt het ijktraject voor uit de baankaart: de melders in de gekozen blokken, in rijvolgorde 'vooruit'.
    /// Geeft null + reden als die melders geen enkel recht spoor vormen (een splitsing of meer stukken). De lengtes blijven 0 (invullen).</summary>
    public static (List<IjkSectie>? Secties, string? Reden) VoorstelUitKaart(Baankaart kaart, IEnumerable<int> blokken)
    {
        var bset = blokken.ToHashSet();
        var melders = kaart.Melders.Where(m => m.DinamoBlok is int b && bset.Contains(b)).ToDictionary(m => m.Nummer, m => m.DinamoBlok ?? 0);
        if (melders.Count == 0) return (null, "In de baankaart ligt geen enkele melder in deze blokken (is het Dinamo-blok van de melders al bepaald?).");
        // vooruit-buren binnen het traject
        var vooruit = kaart.Overgangen.Where(o => o.Richting == Richting.Vooruit && melders.ContainsKey(o.Van) && melders.ContainsKey(o.Naar) && o.Van != o.Naar)
            .Select(o => (o.Van, o.Naar)).Concat(kaart.Overgangen.Where(o => o.Richting == Richting.Achteruit && melders.ContainsKey(o.Van) && melders.ContainsKey(o.Naar) && o.Van != o.Naar)
            .Select(o => (Van: o.Naar, Naar: o.Van))).Distinct().ToList();
        var volgende = vooruit.GroupBy(x => x.Van).ToDictionary(g => g.Key, g => g.Select(x => x.Naar).Distinct().ToList());
        var vorige = vooruit.GroupBy(x => x.Naar).ToDictionary(g => g.Key, g => g.Select(x => x.Van).Distinct().ToList());
        if (volgende.Values.Any(l => l.Count > 1) || vorige.Values.Any(l => l.Count > 1))
            return (null, "De melders in deze blokken vormen geen recht spoor (er zit een splitsing in). Kies blokken zonder wissels, of vul de secties zelf in.");
        var begin = melders.Keys.Where(m => !vorige.ContainsKey(m)).ToList();
        if (begin.Count != 1) return (null, "De melders in deze blokken vormen niet één aaneengesloten stuk spoor (of een rondje). Vul de secties zelf in.");
        var res = new List<IjkSectie>();
        int cur = begin[0];
        while (true)
        {
            res.Add(new IjkSectie { Melder = cur, Blok = melders[cur] });
            if (!volgende.TryGetValue(cur, out var n) || res.Any(s => s.Melder == n[0])) break;
            cur = n[0];
        }
        if (res.Count != melders.Count) return (null, $"Niet alle melders in deze blokken liggen op één spoor ({string.Join(", ", melders.Keys.Except(res.Select(s => s.Melder)))} vallen erbuiten). Vul de secties zelf in.");
        return (res, null);
    }
}

/// <summary>Eén meetrit met één rijstap in één richting.</summary>
public sealed class IjkRit
{
    public int Stap { get; set; }
    public bool Vooruit { get; set; }
    /// <summary>Gemeten snelheid per sectie (cm/s), in rijvolgorde; de aanloopsectie ontbreekt.</summary>
    public List<IjkSectieMeting> Metingen { get; set; } = new();
    /// <summary>Snelheid van deze rit (cm/s): totale lengte / totale tijd over de secties waar de loc op snelheid was.</summary>
    public double? CmPerSeconde { get; set; }
    /// <summary>Minstens twee secties op snelheid gemeten.</summary>
    public bool Stabiel { get; set; }
    /// <summary>Melder waarbij het stopcommando gegeven werd.</summary>
    public int StopBijMelder { get; set; }
    /// <summary>Melders die de loc na het stopcommando nog binnenreed (remweg langer dan de stopsectie).</summary>
    public List<int> NaStopIngereden { get; set; } = new();
    /// <summary>Tijd (s) tussen het binnenrijden van de afremsectie en de laatste sectie.</summary>
    public double? SecondenAfremsectie { get; set; }
    /// <summary>De loc remde in de afremsectie nauwelijks af (zie Snelheidsijking.Rit).</summary>
    public bool AfremmenTeKort { get; set; }
    public string? Fout { get; set; }
    /// <summary>Melders die de loc passeerde zonder dat ze zich bezet meldden (Marco 29-11 10:46: vermoeden van een bedradingsfout bij 132).</summary>
    public List<int> Gemist { get; set; } = new();
    /// <summary>De loc reed wel (melders veranderden), maar haalde de volgende melder niet op tijd: langzamer dan de ondergrens.</summary>
    public bool TeLangzaam { get; set; }
    /// <summary>BUG #476: de loc is in de voorlaatste sectie direct stilgezet (noodstop) in plaats van geleidelijk afgeremd.</summary>
    public bool SnelGestopt { get; set; }
    /// <summary>BUG #489: de loc deed extreem lang over een sectie (veel langer dan verwacht uit zijn eigen snelheid): hij kwam niet vooruit. De rit is
    /// afgebroken; deze stap wordt niet nog eens gereden.</summary>
    public bool Vastgelopen { get; set; }
}

public sealed class IjkSectieMeting
{
    public int Melder { get; set; }
    public double Seconden { get; set; }
    public double CmPerSeconde { get; set; }
}

/// <summary>Uitkomst per rijstap.</summary>
public sealed class IjkStap
{
    public int Stap { get; set; }
    public double? Vooruit { get; set; }
    public double? Achteruit { get; set; }
    public bool Stabiel { get; set; }
    /// <summary>Gemiddelde van vooruit en achteruit (cm/s), of de enige gemeten richting.</summary>
    public double? Gemiddeld => Vooruit is double v && Achteruit is double a ? (v + a) / 2 : Vooruit ?? Achteruit;
    /// <summary>Het meeste aantal secties dat de loc na het stopcommando nog binnenreed.</summary>
    public int NaStopSecties { get; set; }
    public string Opmerking { get; set; } = "";
    /// <summary>km/u op schaal: cm/s x schaal x 0,036.</summary>
    public double? KmhOpSchaal(int schaal) => Gemiddeld * schaal * 0.036;
}

/// <summary>Het volledige ijkresultaat van één loc; wordt bewaard als JSON zodat Modeltreinbesturing het later kan inlezen.</summary>
public sealed class IjkResultaat
{
    public int LocAdres { get; set; }
    public int LocStappen { get; set; }
    /// <summary>Analoge loc (geen decoder): de stappen zijn de analoge snelheid 1..63 op de blokken (Dinamo).</summary>
    public bool Analoog { get; set; }
    /// <summary>Analoog: de laagste stap waarbij de loc ging rijden (0 = niet gezocht).</summary>
    public int AanloopStap { get; set; }
    public int Schaal { get; set; } = 87;
    public DateTime Datum { get; set; }
    public List<IjkSectie> Traject { get; set; } = new();
    public List<IjkStap> Stappen { get; set; } = new();
    public List<IjkRit> Ritten { get; set; } = new();
    public List<string> Opmerkingen { get; set; } = new();
    public bool Afgebroken { get; set; }
    /// <summary>BUG #471: de gemeten treinlengte (cm, deel dat stroom afneemt), pas na bevestiging in het ijkvenster ingevuld. Null = niet gemeten.
    /// Modeltreinbesturing neemt hem over in Trein.Lengte bij "Ijking uit de Baanverkenner overnemen".</summary>
    public double? TreinlengteCm { get; set; }
    /// <summary>BUG #471: hoe de treinlengte gemeten is (bijv. "meetrit op stap 8 en 16, gecorrigeerd").</summary>
    public string? TreinlengteBron { get; set; }

    public static readonly JsonSerializerOptions JsonOpties = new() { WriteIndented = true, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull };
    public string AlsJson() => JsonSerializer.Serialize(this, JsonOpties);
    public static IjkResultaat? VanJson(string json) => JsonSerializer.Deserialize<IjkResultaat>(json, JsonOpties);

    /// <summary>Eén regel van de snelhedenlijst om af te drukken (BUG #474): km/u op schaal, null = niet gemeten.</summary>
    public sealed record SnelheidKmh(int Stap, double? Vooruit, double? Achteruit, double? Gemiddeld);

    /// <summary>
    /// WAT (BUG #474, Marco 1-12 13:59: "een afdrukknop, waarbij alleen de snelheden in km/u worden afgedrukt zodat iemand die kan gebruiken in een
    /// ander iets"): per gemeten stap de snelheid in km/u op schaal (vooruit, achteruit, gemiddeld), afgerond op hele km/u, oplopend op stap.
    /// Alleen stappen waarin minstens één richting gemeten is.
    /// </summary>
    public List<SnelheidKmh> SnelhedenKmh()
    {
        double? K(double? cmPerS) => cmPerS is double v ? Math.Round(v * Schaal * 0.036) : null;
        return Stappen.Where(s => s.Vooruit is not null || s.Achteruit is not null).OrderBy(s => s.Stap)
            .Select(s => new SnelheidKmh(s.Stap, K(s.Vooruit), K(s.Achteruit), K(s.Gemiddeld))).ToList();
    }

    /// <summary>BUG #474: de kop boven de afgedrukte snelhedenlijst (welke loc, soort, schaal, datum).</summary>
    public string SnelhedenKop() => Analoog
        ? $"Analoge loc {LocAdres} - analoge snelheid 1-63 - schaal 1:{Schaal} - geijkt op {Datum:dd-MM-yyyy}"
        : $"Loc {LocAdres} - {LocStappen} rijstappen - schaal 1:{Schaal} - geijkt op {Datum:dd-MM-yyyy}";

    /// <summary>WAT: leesbaar verslag (tabel per stap) voor het scherm en om op te slaan.</summary>
    public string AlsTekst()
    {
        var c = System.Globalization.CultureInfo.GetCultureInfo("nl-NL");
        string G(double? x, string f = "0.0") => x is double d ? d.ToString(f, c) : "-";
        // Marco 29-11 11:07: "graag de snelheid in km/u tonen en niet in cm/s, dat zegt mij niet zo veel". Alles in km/u op schaal; cm/s blijft in de JSON.
        double? K(double? cmPerS) => cmPerS * Schaal * 0.036;
        var sb = new StringBuilder();
        sb.AppendLine("SNELHEIDSIJKING");
        sb.AppendLine(Analoog
            ? $"Analoge loc {LocAdres} (geen decoder, analoge snelheid 1-63 op de blokken{(AanloopStap > 0 ? $", rijdt vanaf stap {AanloopStap}" : "")}), schaal 1:{Schaal}, {Datum:dd-MM-yyyy HH:mm}{(Afgebroken ? " - AFGEBROKEN" : "")}"
            : $"Loc {LocAdres} ({LocStappen} rijstappen), schaal 1:{Schaal}, {Datum:dd-MM-yyyy HH:mm}{(Afgebroken ? " - AFGEBROKEN" : "")}");
        sb.AppendLine($"Ijktraject: {string.Join(" - ", Traject.Select(s => $"{s.Melder} ({G(s.LengteCm, "0")} cm)"))}");
        sb.AppendLine();
        sb.AppendLine($"Snelheden in km/u op schaal 1:{Schaal}.");
        sb.AppendLine("Stap | vooruit km/u | achteruit km/u | gemiddeld km/u | opmerking");
        foreach (var s in Stappen.OrderBy(x => x.Stap))
            sb.AppendLine($"{s.Stap,4} | {G(K(s.Vooruit), "0"),12} | {G(K(s.Achteruit), "0"),14} | {G(s.KmhOpSchaal(Schaal), "0"),14} | {s.Opmerking}");
        // WAT: per sectie de gemeten snelheid per rit, en een controle per sectie (Marco 29-11 10:46: "geef ook de gemeten snelheid per sectie weer, dan
        // kunnen we foutieve sectielengtes eruit filteren; ik denk dat er in sectie 132 een bedradingsfout zit").
        var secties = Traject.Select(x => x.Melder).ToList();
        if (Ritten.Count > 0)
        {
            sb.AppendLine();
            sb.AppendLine("GEMETEN SNELHEID PER SECTIE (km/u op schaal; - = niet gemeten, ! = melder meldde zich niet)");
            sb.AppendLine("Stap | richting  | " + string.Join(" | ", secties.Select(m => $"{m,6}")) + " | rit");
            foreach (var r in Ritten)
            {
                string Cel(int m) => r.Gemist.Contains(m) ? "!" : r.Metingen.FirstOrDefault(x => x.Melder == m) is { } mt ? K(mt.CmPerSeconde)!.Value.ToString("0", c) : "-";
                sb.AppendLine($"{r.Stap,4} | {(r.Vooruit ? "vooruit" : "achteruit"),-9} | " + string.Join(" | ", secties.Select(m => $"{Cel(m),6}")) + $" | {G(K(r.CmPerSeconde), "0")}");
            }
            var analyse = SectieControle();
            if (analyse.Count > 0)
            {
                sb.AppendLine();
                sb.AppendLine("CONTROLE PER SECTIE (gemeten snelheid t.o.v. de andere secties van dezelfde rit; 100% = klopt)");
                sb.AppendLine("Melder | lengte cm | metingen | gemiddeld | spreiding | geschatte lengte | niet gemeld | oordeel");
                foreach (var a in analyse)
                    sb.AppendLine($"{a.Melder,6} | {G(a.LengteCm, "0"),9} | {a.Metingen,8} | {(a.Verhouding is double v ? (v * 100).ToString("0", c) + "%" : "-"),9} | {(a.Spreiding is double sp ? (sp * 100).ToString("0", c) + "%" : "-"),9} | {G(a.GeschatteLengteCm, "0"),16} | {a.Gemist,11} | {a.Oordeel}");
            }
        }
        if (Opmerkingen.Count > 0)
        {
            sb.AppendLine();
            foreach (var o in Opmerkingen) sb.AppendLine("- " + o);
        }
        return sb.ToString();
    }

    /// <summary>WAT: de mediaan van de sectiesnelheden.</summary>
    public static double Mediaan(IEnumerable<double> x)
    {
        var l = x.OrderBy(v => v).ToList();
        if (l.Count == 0) return 0;
        return l.Count % 2 == 1 ? l[l.Count / 2] : (l[l.Count / 2 - 1] + l[l.Count / 2]) / 2;
    }

    /// <summary>WAT: de secties van een rit waarop de snelheid gebaseerd wordt: binnen 7% van de mediaan van de rit.
    /// WAAROM (Marco 29-11 10:46 en 11:25): een sectie met een verkeerd ingevulde lengte, een melder die te laat meldt of de aanloop (optrekken) trekt
    /// de snelheid van de rit anders scheef; de mediaan van drie of meer secties wordt daar niet door beïnvloed.</summary>
    public static List<IjkSectieMeting> OpSnelheid(List<IjkSectieMeting> m)
    {
        // twee secties en de eerste duidelijk langzamer: de loc trok nog op (bijv. vanuit stilstand helemaal aan het begin); alleen de tweede telt.
        if (m.Count == 2 && m[0].CmPerSeconde < 0.93 * m[1].CmPerSeconde) return new List<IjkSectieMeting> { m[1] };
        if (m.Count <= 2) return m;
        double med = Mediaan(m.Select(x => x.CmPerSeconde));
        var r = m.Where(x => Math.Abs(x.CmPerSeconde / med - 1) <= 0.07).ToList();
        return r.Count == 0 ? m : r;
    }

    /// <summary>WAT: is dit de eerste gemeten sectie van de rit en duidelijk (7%) langzamer dan de mediaan van de hele rit (de loc was nog aan het optrekken)?
    /// WAAROM de mediaan van de hele rit: met maar drie secties waarvan één een foute lengte heeft, zou de mediaan van 'de rest' juist door die foute sectie
    /// omhoog getrokken worden en de goede eerste sectie ten onrechte als aanloop weggelaten.</summary>
    private static bool Aanloop(IjkRit r, IjkSectieMeting m)
        => r.Metingen.Count >= 3 && ReferenceEquals(r.Metingen[0], m) && m.CmPerSeconde < 0.93 * Mediaan(r.Metingen.Select(x => x.CmPerSeconde));

    /// <summary>Uitkomst van de controle per sectie.</summary>
    public sealed record SectieOordeel(int Melder, double LengteCm, int Metingen, double? Verhouding, double? Spreiding, double? GeschatteLengteCm, int Gemist, string Oordeel);

    /// <summary>WAT: vergelijkt per sectie de gemeten snelheid met de snelheid van dezelfde rit (alleen ritten die op snelheid waren). Wijkt een sectie steeds
    /// dezelfde kant op af, dan klopt de opgegeven lengte waarschijnlijk niet (de geschatte lengte = opgegeven lengte / verhouding). Springt hij alle kanten op, of meldt
    /// de melder zich vaak niet, dan ligt het eerder aan de melder of de bedrading.</summary>
    public List<SectieOordeel> SectieControle()
    {
        // WAT: in rondes: eerst alle secties vergelijken; de sectie die het meest afwijkt (meer dan 7%) is verdacht en telt in de volgende ronde niet meer mee
        // als vergelijking voor de andere. WAAROM: met maar een paar secties per rit trekt één foute lengte de vergelijking van de andere mee (in de test
        // leken 132 en 136 dan ook fout, terwijl alleen 133 fout was).
        var verdacht = new HashSet<int>();
        Dictionary<int, List<double>> Verhoudingen()
        {
            var uit = Traject.ToDictionary(t => t.Melder, _ => new List<double>());
            foreach (var r in Ritten.Where(r => r.Stabiel))
            {
                var venster = r.Metingen.Count >= 3 ? r.Metingen.Where(m => !Aanloop(r, m)).ToList() : r.Metingen;
                foreach (var deze in venster)
                {
                    if (!uit.ContainsKey(deze.Melder)) continue;
                    var andere = venster.Where(m => m.Melder != deze.Melder && !verdacht.Contains(m.Melder)).Select(m => m.CmPerSeconde).OrderBy(x => x).ToList();
                    // minstens twee andere secties (één andere: niet te zeggen welke van de twee afwijkt); de mediaan. Is de afwijkende sectie al gevonden,
                    // dan is één andere (betrouwbare) sectie genoeg.
                    if (andere.Count < (verdacht.Count > 0 ? 1 : 2)) continue;
                    double refV = andere.Count % 2 == 1 ? andere[andere.Count / 2] : (andere[andere.Count / 2 - 1] + andere[andere.Count / 2]) / 2;
                    if (refV > 0) uit[deze.Melder].Add(deze.CmPerSeconde / refV);
                }
            }
            return uit;
        }
        var verh = Verhoudingen();
        for (int ronde = 0; ronde < Traject.Count; ronde++)
        {
            var slechtste = verh.Where(x => x.Value.Count > 0 && !verdacht.Contains(x.Key)).Select(x => (x.Key, Afw: Math.Abs(Math.Log(x.Value.Average())))).OrderByDescending(x => x.Afw).FirstOrDefault();
            if (slechtste.Key == 0 || slechtste.Afw < Math.Log(1.07)) break;
            verdacht.Add(slechtste.Key);
            var nieuw = Verhoudingen();
            foreach (var m in verh.Keys.ToList()) if (!verdacht.Contains(m) || nieuw[m].Count > 0) verh[m] = nieuw[m];
        }
        // WAT: 'melder meldt te laat': de sectie ervóór (in rijrichting) duurt langer en de sectie zelf even veel korter dan verwacht. Een foute lengte geeft
        // alleen een afwijking in de sectie zelf. WAAROM (Marco 29-11 10:46: "ik denk dat er in sectie 132 een bedradingsfout zit"): zo is een melder die te
        // laat (of te vroeg) meldt te onderscheiden van een verkeerd ingevulde lengte.
        var laat = Traject.ToDictionary(t => t.Melder, _ => new List<double>());
        var stemmen = Traject.ToDictionary(t => t.Melder, _ => 0);
        double L(int m) => Traject.First(t => t.Melder == m).LengteCm;
        foreach (var r in Ritten.Where(r => r.Stabiel && r.Metingen.Count >= 3))
        {
            var venster = r.Metingen.Where(m => !Aanloop(r, m)).Select(m => m.CmPerSeconde).OrderBy(x => x).ToList();
            if (venster.Count < 3) continue;
            double refV = venster.Count % 2 == 1 ? venster[venster.Count / 2] : (venster[venster.Count / 2 - 1] + venster[venster.Count / 2]) / 2;
            if (refV <= 0) continue;
            for (int k = 1; k < r.Metingen.Count; k++)
            {
                var vorige = r.Metingen[k - 1]; var deze = r.Metingen[k];
                if (!laat.ContainsKey(deze.Melder)) continue;
                double rVorige = vorige.Seconden - L(vorige.Melder) / refV, rDeze = deze.Seconden - L(deze.Melder) / refV;
                stemmen[deze.Melder]++;
                if (Math.Abs(rVorige) > 0.15 && Math.Abs(rDeze) > 0.15 && Math.Sign(rVorige) != Math.Sign(rDeze) && Math.Abs(rVorige + rDeze) < 0.6 * Math.Max(Math.Abs(rVorige), Math.Abs(rDeze)))
                    laat[deze.Melder].Add((rVorige - rDeze) / 2);   // positief = te laat
            }
        }
        var res = new List<SectieOordeel>();
        foreach (var sec in Traject)
        {
            var v = verh[sec.Melder];
            int gemist = Ritten.Count(r => r.Gemist.Contains(sec.Melder));
            double? gem = v.Count > 0 ? v.Average() : null;
            double? spr = v.Count > 1 ? Math.Sqrt(v.Select(x => (x - gem!.Value) * (x - gem.Value)).Average()) : null;
            string oordeel;
            var lt = laat[sec.Melder];
            if (gemist > 0 && gemist * 2 >= Ritten.Count(r => r.Metingen.Count > 0)) oordeel = $"melder meldt zich vaak niet ({gemist}x): bedrading of melder controleren";
            else if (lt.Count >= 2 && lt.Count * 2 >= stemmen[sec.Melder])
                oordeel = $"melder meldt zich ongeveer {Math.Abs(lt.Average()):0.0} s te {(lt.Average() > 0 ? "laat" : "vroeg")} (de sectie ervoor lijkt even veel trager): bedrading of melder controleren, de lengte lijkt goed";
            else if (v.Count == 0) oordeel = gemist > 0 ? $"{gemist}x niet gemeld" : "niet te beoordelen (aanloop, stopsectie, of te weinig andere secties om mee te vergelijken)";
            else if (spr is > 0.12) oordeel = "springt erg (melder meldt soms te vroeg of te laat?)";
            else if (gem is < 0.93 or > 1.07) oordeel = $"lengte klopt waarschijnlijk niet: eerder {sec.LengteCm / gem!.Value:0} cm" + (gemist > 0 ? $"; {gemist}x niet gemeld" : "");
            else oordeel = "klopt" + (gemist > 0 ? $" ({gemist}x niet gemeld)" : "");
            res.Add(new SectieOordeel(sec.Melder, sec.LengteCm, v.Count, gem, spr, gem is double g && g > 0 ? sec.LengteCm / g : null, gemist, oordeel));
        }
        return res;
    }
}

/// <summary>Voert de ijking uit met de echte centrale of de simulatie.</summary>
public sealed class Snelheidsijking
{
    private readonly IHardwareInterface _hw;
    private readonly IKlok _klok;
    private readonly VerkenLog _log;
    private readonly IjkInstellingen _ins;
    private readonly int _locAdres, _locStappen;
    private readonly List<IjkSectie> _s;
    private readonly Dictionary<int, int> _index;
    private readonly object _slot = new();
    // WAT: wanneer elke melder voor het laatst bezet werd (de 'kop' van de loc kwam erop), en welke nu bezet zijn.
    private readonly List<(int Melder, DateTime Tijd)> _binnen = new();
    private readonly HashSet<int> _bezet = new();
    private bool _kortsluiting;
    private int _meldingen;     // alle meldingen van de centrale (ook andere melders): 0 = er komt helemaal niets binnen
    private int _vrijGezien;    // een melder van het traject werd vrij: de loc heeft een sectie verlaten
    private double? _kruipCmPerS;
    private int _stopPositie;   // index in rijvolgorde waarbij het stopcommando gaat (n-2 = voorlaatste)
    // Analoge loc: alle blokken van het traject, de omgekeerd aangesloten blokken, en de stap waarmee gekropen wordt (bij analoog zelf gezocht).
    private readonly bool _analoog;
    private readonly List<int> _trajectBlokken;
    private readonly HashSet<int> _omgekeerd;
    private int _kruip;

    /// <summary>Tussenstand voor het scherm (na elke rit).</summary>
    public event Action<IjkResultaat>? Bijgewerkt;
    public IjkResultaat Resultaat { get; }

    public Snelheidsijking(IHardwareInterface hw, IKlok klok, VerkenLog log, int locAdres, int locStappen, IjkInstellingen ins)
    {
        _hw = hw; _klok = klok; _log = log; _ins = ins;
        _analoog = ins.Analoog;
        _locAdres = locAdres; _locStappen = _analoog ? 63 : locStappen is 14 or 28 or 126 ? locStappen : 28;
        _s = ins.Secties.ToList();
        _trajectBlokken = _s.Select(x => x.Blok).Where(b => b > 0).Distinct().ToList();
        _omgekeerd = ins.OmgekeerdeBlokken();
        _kruip = ins.Kruipstap;
        _index = _s.Select((x, i) => (x.Melder, i)).ToDictionary(x => x.Melder, x => x.i);
        _stopPositie = _s.Count - 2;
        Resultaat = new IjkResultaat { LocAdres = locAdres, LocStappen = _locStappen, Analoog = _analoog, Schaal = ins.Schaal, Datum = klok.Nu, Traject = _s.Select(x => new IjkSectie { Melder = x.Melder, Blok = x.Blok, LengteCm = x.LengteCm }).ToList() };
    }

    private void OpMelder(int m, bool bezet)
    {
        lock (_slot)
        {
            _meldingen++;
            if (bezet) { if (_bezet.Add(m) && _index.ContainsKey(m)) _binnen.Add((m, _klok.Nu)); }
            else { _bezet.Remove(m); if (_index.ContainsKey(m)) _vrijGezien++; }
        }
        // WAT: elke melderwijziging ook in het logboek van de ijking (Marco 29-11 10:40: "in de tussentijd vergeet je de bezetmelders te loggen").
        // WAAROM: zo is achteraf te zien waar de loc reed en welke melder zich niet meldde (bijv. 144: wel 'vrij', maar nooit 'bezet').
        _log.Rijden($"  melder {m} {(bezet ? "bezet" : "vrij")}{(_index.ContainsKey(m) ? "" : " (niet op het ijktraject)")}");
    }

    private void OpKortsluiting(bool aan) { if (aan && _klok.Nu > _negeerKortTot476) _kortsluiting = true; }
    /// <summary>BUG #476: Dinamo meldt na een eigen noodstop (F-bit) een 'kortsluiting' terug; die telt tot dit moment niet (zoals in de verkenner).</summary>
    private DateTime _negeerKortTot476 = DateTime.MinValue;

    /// <summary>WAT: de hele ijking. Stopt de loc altijd aan het eind, ook bij een fout of afbreken.</summary>
    public async Task<IjkResultaat> VoerUit(CancellationToken token)
    {
        var fout = _ins.Controleer(_locStappen);
        if (fout is not null) throw new InvalidOperationException(fout);
        if (_analoog && !_hw.OndersteuntAnaloog) throw new InvalidOperationException("Deze centrale kan geen analoge rijspanning op een blok zetten (alleen Dinamo). Een analoge loc ijken kan hier niet.");
        _hw.BezetmeldingGewijzigd += OpMelder;
        _hw.KortsluitingStatusGewijzigd += OpKortsluiting;
        try
        {
            _log.Stap($"Snelheidsijking loc {_locAdres}: traject {string.Join(" - ", _s.Select(x => x.Melder))}, " +
                (_ins.Automatisch ? $"vanaf stap {_ins.BeginStap} omlaag tot {_ins.MinKmh:0} km/u op schaal, daarna omhoog tot stap {_locStappen}" : $"stappen {string.Join(",", _ins.StapLijst(_locStappen))}") + $", schaal 1:{_ins.Schaal}.");
            if (_analoog)
            {
                // WAT: licht (HFI) aan op de blokken van het traject. WAAROM: een stilstaande analoge loc trekt anders geen stroom en de melder ziet hem niet.
                _log.Stap($"Analoge loc: alleen de blokken van het ijktraject ({string.Join(", ", _trajectBlokken)}) krijgen analoge rijspanning, alle tegelijk met dezelfde " +
                          $"spanning{(_omgekeerd.Count > 0 ? $" (blok {string.Join(", ", _omgekeerd)} met omgekeerde polariteit)" : "")}; andere blokken worden niet aangeraakt (nog niet getest op de baan).");
                if (_ins.AnaloogLicht) foreach (var b in _trajectBlokken) _hw.ZetAnaloogLicht(b, true);
                Rij(0, true, urgent: true);   // eerst alles analoog op 0 (stil), zodat de loc niet op het DCC-signaal staat te brommen
                await _klok.Wacht(TimeSpan.FromSeconds(0.5), token);
            }
            await ZoekLoc(token);
            if (Plek() is null) throw new InvalidOperationException($"De loc is niet gevonden op het ijktraject: hij reed bij geen van de blokken {string.Join(", ", _s.Select(x => x.Blok).Where(b => b > 0).Distinct())} een van de melders {string.Join(", ", _s.Select(x => x.Melder))} in. Staat de loc op het ijktraject, en klopt het decoderadres?");
            if (_analoog && _ins.AanloopZoeken) await ZoekAanloop(token);
            // WAT: eerst naar het begin van het traject (achteruit), daar meten we ook de kruipsnelheid.
            await Parkeer(vooruit: false, token);
            bool vooruit = true;
            // WAT: één rijstap meten (RittenPerStap ritten, afwisselend vooruit en achteruit). Geeft true als de ijking moet stoppen.
            async Task<bool> Meet(int stap)
            {
                bool klaar = false;
                var ritten = new List<IjkRit>();
                for (int i = 0; i < _ins.RittenPerStap && !klaar; i++)
                {
                    token.ThrowIfCancellationRequested();
                    var rit = await Rit(stap, vooruit, token);
                    ritten.Add(rit);
                    Resultaat.Ritten.Add(rit);
                    if (_kortsluiting) { Resultaat.Opmerkingen.Add($"Kortsluiting tijdens de rit met stap {stap}: ijking gestopt."); Resultaat.Afgebroken = true; klaar = true; break; }
                    // WAT (BUG #489): kwam de loc op deze stap niet vooruit, dan eerst de kruipstap boven deze stap zetten, en dan pas naar het eind kruipen.
                    // WAAROM: de kruipstap ligt lager dan deze stap; rijdt de loc hier al niet vooruit, dan op de kruipstap zeker niet, en dan zou het
                    // parkeren net zo lang blijven hangen.
                    if (rit.Vastgelopen) VerhoogKruip(stap, $"de loc kwam op stap {stap} niet vooruit");
                    await Parkeer(vooruit, token);
                    vooruit = !vooruit;
                    if (rit.AfremmenTeKort)
                    {
                        // WAT: de loc remde in de voorlaatste sectie nauwelijks af: voortaan een sectie eerder beginnen met afremmen.
                        _stopPositie--;
                        if (_stopPositie < 3)
                        {
                            Resultaat.Opmerkingen.Add($"Bij stap {stap} remt de loc te traag af voor dit traject. Hogere stappen zijn niet gemeten; kies een langer traject of een kortere remvertraging (CV4).");
                            klaar = true;
                        }
                        else Resultaat.Opmerkingen.Add($"Vanaf stap {stap}: de loc remt traag af; het afremmen begint voortaan een sectie eerder.");
                    }
                    if (rit.Fout is not null && rit.Metingen.Count == 0 && rit.NaStopIngereden.Count == 0 && rit.StopBijMelder == 0) break;   // loc reed niet: volgende stap
                    // WAT (BUG #489): vastgelopen of te langzaam: deze stap niet nog een keer rijden. WAAROM: de tweede rit duurt net zo lang en levert niets op.
                    if (rit.Vastgelopen || rit.TeLangzaam) break;
                }
                Resultaat.Stappen.Add(Samenvatten(stap, ritten));
                Bijgewerkt?.Invoke(Resultaat);
                return klaar;
            }

            if (!_ins.Automatisch)
            {
                foreach (int stap in _ins.StapLijst(_locStappen)) if (await Meet(stap)) break;
            }
            else
            {
                int d = Math.Max(1, _ins.StapGrootte), begin = Math.Clamp(_ins.BeginStap, 1, _locStappen);
                // analoog: niet onder de aanloopstap beginnen (daar rijdt de loc niet)
                if (_analoog && Resultaat.AanloopStap > begin) begin = Math.Min(_locStappen, Resultaat.AanloopStap);
                bool gestopt = false;
                int kruipVoorOmlaag = _kruip;
                // omlaag: tot de loc op schaal MinKmh of langzamer rijdt, of niet meer rijdt
                for (int stap = begin; stap >= 1; stap -= d)
                {
                    if (await Meet(stap)) { gestopt = true; break; }
                    var r = Resultaat.Stappen[^1];
                    // WAT (BUG #490, analoog): reed de loc op deze stap goed in beide richtingen, dan wordt de kruipstap (en dus ook de stap waarnaar
                    // afgeremd wordt) deze stap + 1, als dat lager is dan nu. WAAROM (ijking loc 2296, 3-12 09:41): de aanloop-zoektocht vond stap 14
                    // (kruipen op 16), maar de meting omlaag liet zien dat de loc al op stap 6 reed. Stap 16 is 112 km/u op schaal: het afremmen ging
                    // van 165 naar 112 km/u ("remt nauwelijks af"), en bij stap 33 stopte de ijking daardoor ten onrechte.
                    if (_analoog && r.Vooruit is not null && r.Achteruit is not null && stap + 1 < _kruip
                        && !Resultaat.Ritten.Any(x => x.Stap == stap && (x.Vastgelopen || x.TeLangzaam)))
                    {
                        _log.Info($"Analoge loc reed op stap {stap} goed in beide richtingen: kruipen en afremmen voortaan naar stap {stap + 1} (was {_kruip}, BUG #490).");
                        _kruip = stap + 1;
                        _kruipCmPerS = null;   // wordt bij het volgende kruipen opnieuw gemeten
                    }
                    // WAT (BUG #489, Marco 3-12 09:14): kwam de loc op deze stap niet vooruit (extreem lang over een sectie), dan niet nog lager meten maar
                    // meteen door met de hogere stappen. WAAROM: lager rijdt hij nog langzamer; dat kost veel tijd en levert niets op.
                    if (Resultaat.Ritten.Any(x => x.Stap == stap && x.Vastgelopen))
                    {
                        Resultaat.Opmerkingen.Add($"Bij stap {stap} kwam de loc niet vooruit (extreem lang over een sectie): lager is niet gemeten, verder met de hogere stappen.");
                        _log.Waarschuwing($"Stap {stap}: de loc kwam niet vooruit; verder met de hogere stappen.");
                        break;
                    }
                    if (r.Gemiddeld is null)
                    {
                        bool reed = Resultaat.Ritten.Any(x => x.Stap == stap && x.TeLangzaam);
                        Resultaat.Opmerkingen.Add(reed ? $"Bij stap {stap} rijdt de loc langzamer dan de helft van de ondergrens: lager is niet gemeten."
                                                       : $"Bij stap {stap} rijdt de loc niet: lager is niet gemeten.");
                        break;
                    }
                    if (r.KmhOpSchaal(_ins.Schaal) <= _ins.MinKmh) { Resultaat.Opmerkingen.Add($"Stap {stap} = {r.KmhOpSchaal(_ins.Schaal):0} km/u op schaal (ondergrens {_ins.MinKmh:0} km/u): lager is niet gemeten."); break; }
                }
                if (_kruip < kruipVoorOmlaag)
                    Resultaat.Opmerkingen.Add($"Analoge loc: kruipen en afremmen gingen na de meting omlaag naar stap {_kruip} (was {kruipVoorOmlaag}, de stap uit de aanloop-zoektocht).");
                // omhoog: vanaf de beginstap tot de hoogste stap (de hoogste altijd meten)
                if (!gestopt)
                {
                    int laatste = begin;
                    for (int stap = begin + d; stap <= _locStappen; stap += d) { laatste = stap; if (await Meet(stap)) { gestopt = true; break; } }
                    if (!gestopt && laatste < _locStappen) await Meet(_locStappen);
                }
            }
            _log.Vondst("Snelheidsijking klaar.");
        }
        catch (OperationCanceledException) { Resultaat.Afgebroken = true; Resultaat.Opmerkingen.Add("Ijking afgebroken door de gebruiker."); throw; }
        finally
        {
            StopAlles(urgent: true);
            // Analoog: de blokken blijven analoog op 0 staan (stil); het eerste DCC-commando (verkenner, Modeltreinbesturing) zet ze vanzelf terug op DCC.
            if (_analoog && _ins.AnaloogLicht) try { foreach (var b in _trajectBlokken) _hw.ZetAnaloogLicht(b, false); } catch { }
            _hw.BezetmeldingGewijzigd -= OpMelder;
            _hw.KortsluitingStatusGewijzigd -= OpKortsluiting;
            Bijgewerkt?.Invoke(Resultaat);
        }
        return Resultaat;
    }

    /// <summary>WAT: zoekt waar de loc staat. 1) De laatst bekende melderstanden opnieuw laten melden en de stand van de melders twee keer opvragen.
    /// 2) Meldt zich nog steeds niets, dan op de kruipstap via ALLE blokken van het traject heen en weer rijden, steeds een stukje verder (10 t/m 160 s),
    /// tot er een melder van het traject bezet wordt.
    /// WAAROM (Marco 29-11 10:17: "je zegt direct ik heb de loc niet gevonden, terwijl de loc echt op het ijktraject staat"): Dinamo meldt een melder alleen
    /// als hij verandert, en beantwoordt de standvraag niet altijd (BUG #430). Een loc die al stilstond voordat de ijking begon, is dan onzichtbaar.
    /// Een rijcommando komt alleen aan in het blok waar de loc staat; daarom gaat het naar alle blokken van het traject tegelijk.</summary>
    private async Task ZoekLoc(CancellationToken token)
    {
        _hw.HerhaalBekendeMelderStanden();
        await _klok.Wacht(TimeSpan.FromSeconds(0.5), token);
        for (int poging = 0; poging < 2 && Plek() is null && _hw.KanMelderStatusOpvragen; poging++)
        {
            foreach (var x in _s) _hw.VraagMelderStatusOp(x.Melder);
            await _klok.Wacht(TimeSpan.FromSeconds(1.5 + 0.2 * _s.Count), token);
        }
        if (Plek() is not null) return;
        _log.Waarschuwing("Geen melder van het ijktraject meldt zich bezet: de loc wordt gezocht door hem op de kruipstap via alle blokken heen en weer te laten rijden.");
        // WAT: steeds langer heen en weer (10, 20, 40, 80, 160 s): Marco 29-11 10:29 "hij rijdt maar zeer korte tijd" - op de kruipstap en met secties van
        // bijna 3 m bleef de loc met 4-32 s binnen zijn eigen sectie, dus meldde er niets. Wordt onderweg een melder van het traject vrij, dan heeft de loc zijn
        // sectie verlaten en rijdt hij in dezelfde richting door tot de volgende melder zich bezet meldt.
        bool vooruit = true;
        foreach (int sec in new[] { 10, 20, 40, 80, 160 })
        {
            int n0 = Binnen(), v0 = _vrijGezien;
            _laatsteVooruit = vooruit;
            Rij(_kruip, vooruit);
            var b = await WachtOpBinnen(n0, TimeSpan.FromSeconds(sec), token);
            if (b is null && _vrijGezien > v0 && !_kortsluiting)
            {
                _log.Info("Er werd een melder van het traject vrij: de loc rijdt; doorrijden tot de volgende melder zich meldt.");
                b = await WachtOpBinnen(n0, TimeSpan.FromSeconds(_ins.MaxSecondenPerSectie * 2), token);
            }
            Rij(0, vooruit, urgent: true);
            await WachtTotStil(TimeSpan.FromSeconds(1.5), TimeSpan.FromSeconds(8), token);
            if (_kortsluiting) throw new InvalidOperationException("Kortsluiting tijdens het zoeken van de loc.");
            if (b is not null)
            {
                _log.Info($"Loc gevonden: melder {b.Value.Melder} werd bezet ({(vooruit ? "vooruit" : "achteruit")} gereden).");
                // de melder waar hij vandaan kwam kan zich ook nog stil bezet houden: buren opvragen (zoals #430)
                if (_hw.KanMelderStatusOpvragen) { foreach (var x in _s) _hw.VraagMelderStatusOp(x.Melder); await _klok.Wacht(TimeSpan.FromSeconds(1.5 + 0.2 * _s.Count), token); }
                return;
            }
            vooruit = !vooruit;
            // WAT (analoog): bij elke heen-en-weer de stap 4 hoger. WAAROM: de aanloopstap van een analoge loc is nog onbekend; op een te lage stap rijdt hij niet.
            if (_analoog && vooruit) _kruip = Math.Min(40, _kruip + 4);
        }
        // WAT: helemaal geen melding van de centrale (ook niet op de standvragen): dan ligt het waarschijnlijk niet aan de plek van de loc.
        if (_meldingen == 0)
            throw new InvalidOperationException("De centrale gaf tijdens het zoeken geen enkele meldermelding (ook geen antwoord op de standvraag van de melders). " +
                "Kijk of de melders werken (bijv. in het hoofdscherm of de hardwarelog), zet eventueel de Dinamo even uit en aan, en probeer het opnieuw.");
    }

    /// <summary>
    /// WAT (analoge loc): zoekt de laagste stap waarbij de loc echt rijdt. Begint bij de kruipstap en gaat steeds 2 hoger; per stap rijdt de loc tot
    /// 8 s (of tot hij een melder verlaat of binnenrijdt), van het dichtstbijzijnde eind van het traject af. De gevonden stap + 2 wordt de kruipstap.
    /// WAAROM: een analoge loc begint pas bij een bepaalde spanning te rijden (vaak stap 10-20 van 63), en dat verschilt per loc en per dag (warmte).
    /// Met een te lage kruipstap blijft hij staan; met een te hoge rijdt hij te hard het stootjuk in.
    /// </summary>
    private async Task ZoekAanloop(CancellationToken token)
    {
        int plek = Plek() ?? 0;
        bool vooruit = plek < _s.Count / 2;   // weg van het dichtstbijzijnde eind
        int start = Math.Max(1, Math.Min(_ins.Kruipstap, _kruip));
        _log.Stap($"Analoge loc: aanloopstap zoeken vanaf stap {start} ({(vooruit ? "vooruit" : "achteruit")}).");
        for (int stap = start; stap <= 40; stap += 2)
        {
            token.ThrowIfCancellationRequested();
            int n0 = Binnen(), v0 = _vrijGezien;
            _laatsteVooruit = vooruit;
            Rij(stap, vooruit);
            var eind = _klok.Nu + TimeSpan.FromSeconds(8);
            bool reed = false;
            while (_klok.Nu < eind && !_kortsluiting)
            {
                await _klok.Wacht(TimeSpan.FromMilliseconds(100), token);
                if (Binnen() > n0 || _vrijGezien > v0) { reed = true; break; }
            }
            Rij(0, vooruit, urgent: true);
            if (_kortsluiting) throw new InvalidOperationException($"Kortsluiting bij het zoeken van de aanloopstap (stap {stap}). Is een blok van het traject andersom aangesloten? Vul het dan in bij 'blokken andersom'.");
            if (reed)
            {
                Resultaat.AanloopStap = stap;
                _kruip = Math.Min(63, stap + 2);
                _log.Vondst($"Analoge loc rijdt vanaf stap {stap}; kruipen gaat op stap {_kruip} (nog niet getest op de baan).");
                Resultaat.Opmerkingen.Add($"Analoge loc: kwam in beweging bij stap {stap} (steeds 2 hoger geprobeerd, 8 s per stap; de echte aanloop kan iets lager liggen, zie de meting omlaag); gekropen op stap {_kruip}.");
                if (_ins.Automatisch && _ins.BeginStap < stap)
                    Resultaat.Opmerkingen.Add($"De beginstap ({_ins.BeginStap}) is lager dan de aanloopstap: er wordt bij stap {stap} begonnen.");
                await WachtTotStil(TimeSpan.FromSeconds(1.5), TimeSpan.FromSeconds(8), token);
                return;
            }
        }
        throw new InvalidOperationException("De analoge loc reed tot en met stap 40 niet weg. Staat de loc op het ijktraject, zijn de blokken goed ingevuld, en krijgt de loc stroom (wielen en sleepcontacten schoon)?");
    }

    private IjkStap Samenvatten(int stap, List<IjkRit> ritten)
    {
        // WAT: is er minstens één rit op snelheid gemeten, dan tellen alleen die ritten mee. WAAROM (BUG #444): begint het afremmen een sectie eerder, dan
        // heeft de rit daarna soms maar één sectie om te meten, terwijl de loc nog optrekt; die te lage waarde trok het gemiddelde van de stap omlaag.
        bool welStabiel = ritten.Any(r => r.CmPerSeconde is not null && r.Stabiel);
        double? Gem(bool v) { var l = ritten.Where(r => r.Vooruit == v && r.CmPerSeconde is not null && (r.Stabiel || !welStabiel)).Select(r => r.CmPerSeconde!.Value).ToList(); return l.Count == 0 ? null : l.Average(); }
        var s = new IjkStap
        {
            Stap = stap, Vooruit = Gem(true), Achteruit = Gem(false),
            Stabiel = welStabiel,
            NaStopSecties = ritten.Select(r => r.NaStopIngereden.Count).DefaultIfEmpty(0).Max()
        };
        var op = new List<string>();
        if (ritten.Any(r => r.Fout is not null)) op.Add(string.Join("; ", ritten.Where(r => r.Fout is not null).Select(r => r.Fout).Distinct()));
        if (s.Gemiddeld is not null && !s.Stabiel) op.Add("nog niet op snelheid (optrekvertraging?)");
        if (s.NaStopSecties > 0) op.Add($"na stop nog {s.NaStopSecties} sectie(s) doorgerold");
        s.Opmerking = string.Join(", ", op);
        double? K(double? v) => v * _ins.Schaal * 0.036;
        _log.Info($"Stap {stap}: vooruit {K(s.Vooruit)?.ToString("0") ?? "-"} km/u, achteruit {K(s.Achteruit)?.ToString("0") ?? "-"} km/u, gemiddeld {s.KmhOpSchaal(_ins.Schaal)?.ToString("0") ?? "-"} km/u op schaal 1:{_ins.Schaal}{(s.Opmerking.Length > 0 ? " (" + s.Opmerking + ")" : "")}.");
        return s;
    }

    private int LaatsteMelder(bool vooruit) => vooruit ? _s[^1].Melder : _s[0].Melder;
    private List<int> Volgorde(bool vooruit) => vooruit ? _s.Select(x => x.Melder).ToList() : _s.Select(x => x.Melder).Reverse().ToList();
    private IjkSectie Sectie(int m) => _s[_index[m]];

    /// <summary>WAT: index (in de vaste volgorde) van de sectie waar de kop van de loc nu is: de laatst bezet geworden melder die nog bezet is.</summary>
    private int? Plek()
    {
        lock (_slot)
        {
            for (int i = _binnen.Count - 1; i >= 0; i--) if (_bezet.Contains(_binnen[i].Melder)) return _index[_binnen[i].Melder];
            var b = _s.Select((x, i) => (x.Melder, i)).Where(x => _bezet.Contains(x.Melder)).Select(x => (int?)x.i).ToList();
            return b.Count == 0 ? null : b.Max();
        }
    }

    private int Binnen() { lock (_slot) return _binnen.Count; }
    private List<(int Melder, DateTime Tijd)> BinnenVanaf(int n) { lock (_slot) return _binnen.Skip(n).ToList(); }

    /// <summary>
    /// WAT (BUG #476): de loc direct stilzetten. Dinamo: noodstop (F-bit: de rijstroom is even weg, de loc staat meteen stil) en snelheid 0 met voorrang
    /// naar de blokken van het traject; de noodstop blijft aan tot die commando's verstuurd zijn, zodat de loc daarna niet met de oude snelheid verder
    /// rijdt. Analoge loc: spanning 0 (er is geen decoder die nog doorremt). Andere centrales: snelheid 0 met voorrang.
    /// WAAROM: geleidelijk afremmen kost bij hoge stappen (en een decoder met remvertraging, CV4) een hele sectie of meer; dan telt die sectie niet mee
    /// voor de meting. De ijking gebruikt alleen de tijden tot de voorlaatste sectie, dus hoe de loc daarna stopt maakt voor de meting niet uit.
    /// LET OP: de Dinamo-noodstop geldt kort (ongeveer een seconde) voor de hele baan.
    /// </summary>
    /// <summary>BUG #476: snel stoppen alleen bij een DCC-loc. Een analoge loc heeft geen decoder met remvertraging (spanning 0 = stil); daar bleef het zoals
    /// het was (in de simulatie werden de hoge analoge stappen met snel stoppen iets minder nauwkeurig: gemiddeld 2,3 i.p.v. 1,9% afwijking).</summary>
    private bool SnelStoppen => _ins.SnelStoppen && !_analoog;

    private async Task SnelStop(bool vooruit, CancellationToken token)
    {
        bool dinamo = !_analoog && _hw.LocCommandoVereistBlok;
        if (dinamo) { _negeerKortTot476 = _klok.Nu + TimeSpan.FromSeconds(4); _hw.Noodstop(); }
        Rij(0, vooruit, urgent: true);
        _log.Rijden("Snel stoppen in de voorlaatste sectie (noodstop, BUG #476).");
        if (!dinamo) return;
        var eind = _klok.Nu + TimeSpan.FromMilliseconds(200 * Math.Max(1, BlokkenVanafHier().Count) + 300);
        var volgendeF = _klok.Nu + TimeSpan.FromMilliseconds(400);
        while (_klok.Nu < eind)
        {
            await _klok.Wacht(TimeSpan.FromMilliseconds(100), token);
            if (_klok.Nu >= volgendeF) { _hw.Noodstop(); volgendeF = _klok.Nu + TimeSpan.FromMilliseconds(400); _negeerKortTot476 = _klok.Nu + TimeSpan.FromSeconds(4); }
        }
    }

    /// <summary>WAT: de blokken van het traject, het blok van de huidige sectie eerst (dat commando komt dan het eerst aan).</summary>
    private List<int> BlokkenVanafHier()
    {
        int plek = Plek() ?? 0;
        return _s.Select((x, i) => (x.Blok, Afstand: Math.Abs(i - plek))).Where(x => x.Blok > 0).OrderBy(x => x.Afstand).Select(x => x.Blok).Distinct().ToList();
    }

    /// <summary>WAT: stuurt de rijstap naar de blokken van het traject. <paramref name="dichtbij"/> = alleen het blok van de huidige sectie en het eerstvolgende.
    /// WAAROM: bij Dinamo komt een rijcommando alleen aan in het blok waar de loc op dat moment staat (net als bij de verkenner: "rijstroom ook naar het blok van
    /// de nieuwe melder"). Daarom bij elke nieuwe melder opnieuw sturen; alleen de dichtstbijzijnde blokken, anders kost elk bericht 0,2 s extra.</summary>
    private void Rij(int stap, bool vooruit, bool urgent = false, bool dichtbij = false)
    {
        _huidigeStap = stap; _huidigVooruit = vooruit;
        if (stap == 0) _remplan.Clear();
        if (_analoog)
        {
            // WAT: analoge loc: alle blokken van het traject dezelfde analoge snelheid; polariteit = rijrichting (andersom voor een omgekeerd aangesloten blok).
            // WAAROM: zo hebben twee buurblokken altijd precies dezelfde spanning en polariteit; de loc rijdt over de blokscheiding zonder kortsluiting of
            // schok (zelfde idee als de Dinamo-koppeling uit ANALOGE_LOCS_PLAN.md §2). Blokken buiten het traject worden nooit analoog gemaakt, dus een
            // DCC-loc daar merkt er niets van.
            foreach (var b in _trajectBlokken) _hw.ZetAnaloogSnelheid(b, Math.Clamp(stap, 0, 63), vooruit ^ _omgekeerd.Contains(b), urgent);
            return;
        }
        if (!_hw.LocCommandoVereistBlok)
        {
            if (urgent) _hw.ZetLocSnelheidUrgent(_locAdres, stap, vooruit, 0, _locStappen); else _hw.ZetLocSnelheid(_locAdres, stap, vooruit, 0, _locStappen);
            return;
        }
        if (urgent) _hw.VerwijderWachtendeSnelheidscommandosVoor(_locAdres);
        foreach (var b in dichtbij ? BlokkenVanafHier().Take(2) : BlokkenVanafHier())
            if (urgent) _hw.ZetLocSnelheidUrgent(_locAdres, stap, vooruit, b, _locStappen); else _hw.ZetLocSnelheid(_locAdres, stap, vooruit, b, _locStappen);
    }

    private bool _laatsteVooruit = true;
    private void StopAlles(bool urgent) { try { if (_hw.Verbonden) Rij(0, _laatsteVooruit, urgent); } catch { } }

    /// <summary>WAT: hoe lang de loc over sectie <paramref name="melder"/> mag doen voordat we zeggen dat hij niet (meer) rijdt: minstens
    /// <see cref="IjkInstellingen.MaxSecondenPerSectie"/>, en lang genoeg om de sectie met de helft van de ondergrens (km/u op schaal) af te leggen.
    /// WAAROM (Marco 29-11 11:03: "ik zie alle bezetmelders wijzigen en jij zegt dat de loc bij stap 6 niet rijdt"): op stap 6 deed de loc ruim een
    /// minuut over sectie 140 (266 cm); na 60 s gaf de ijking op en noteerde 'rijdt niet', terwijl hij gewoon reed.</summary>
    private TimeSpan MaxTijdOver(int melder)
    {
        double vMin = Math.Max(1.0, _ins.MinKmh / 2 / (_ins.Schaal * 0.036));   // cm/s
        double lengte = _index.TryGetValue(melder, out var i) ? _s[i].LengteCm : 0;
        return TimeSpan.FromSeconds(Math.Max(_ins.MaxSecondenPerSectie, lengte / vMin + 10));
    }

    /// <summary>
    /// WAT (BUG #489): na hoeveel tijd we zeggen dat de loc op sectie <paramref name="melder"/> niet vooruitkomt. Is de snelheid in deze rit al gemeten
    /// (<paramref name="ritCmPerS"/>), dan 3x de verwachte tijd; anders 4x de tijd met de snelheid van de dichtstbijzijnde stap die al gemeten is. Altijd
    /// minstens 20 s. null = nog niets bekend (dan geldt alleen <see cref="MaxTijdOver"/>).
    /// WAAROM (Marco 3-12 09:14): "de analoge loc rijdt dusdanig langzaam dat hij niet vooruit komt ... nu staat hij in een soort oneindigheid die heel veel
    /// tijd kost en niets oplevert". De vaste grens (MaxTijdOver) is ruim, omdat een loc die echt langzaam rijdt wel gemeten moet worden; maar een loc die
    /// veel langzamer gaat dan hij zelf net nog reed, rijdt niet meer echt (een analoge loc blijft op een lage spanning hangen).
    /// </summary>
    private TimeSpan? VastgelopenNa(int melder, double? ritCmPerS, int stap)
    {
        double lengte = _index.TryGetValue(melder, out var i) ? _s[i].LengteCm : 0;
        if (lengte <= 0) return null;
        double? v = ritCmPerS; double factor = 3;
        if (v is null)
        {
            // dichtstbijzijnde stap met een gemeten snelheid (bij een lagere stap is de loc langzamer, dus dan is de grens ruim)
            var refRit = Resultaat.Ritten.Where(r => r.CmPerSeconde is > 0).OrderBy(r => Math.Abs(r.Stap - stap)).ThenByDescending(r => r.Stap).FirstOrDefault();
            if (refRit is null) return null;
            v = refRit.CmPerSeconde; factor = 4;
        }
        if (v is not > 0) return null;
        return TimeSpan.FromSeconds(Math.Max(20, factor * lengte / v.Value));
    }

    /// <summary>WAT (BUG #489): de hoogste kruipstap waarheen automatisch verhoogd wordt (analoog 40, net als bij het zoeken; DCC een derde van de stappen).</summary>
    private int MaxKruip => _analoog ? 40 : Math.Max(_ins.Kruipstap + 4, _locStappen / 3);

    /// <summary>WAT (BUG #489): de kruipstap verhogen tot boven <paramref name="bovenStap"/> (analoog +2, DCC +1), niet hoger dan <see cref="MaxKruip"/>.
    /// Geeft true als hij echt hoger werd. WAAROM: op een kruipstap waarop de loc niet vooruitkomt, blijft het parkeren hangen.</summary>
    private bool VerhoogKruip(int bovenStap, string reden)
    {
        // ligt de kruipstap al boven de stap waarop de loc niet vooruitkwam, dan hoeft hij niet hoger
        int nieuw = Math.Min(MaxKruip, Math.Max(_kruip, bovenStap + (_analoog ? 2 : 1)));
        if (nieuw <= _kruip) return false;
        _log.Waarschuwing($"Kruipstap {_kruip} -> {nieuw}: {reden} (BUG #489).");
        Resultaat.Opmerkingen.Add($"Kruipstap verhoogd van {_kruip} naar {nieuw}: {reden}.");
        _kruip = nieuw;
        _kruipCmPerS = null;   // de oude kruipsnelheid geldt niet meer
        return true;
    }

    /// <summary>WAT: wacht tot de loc een nieuwe melder binnenrijdt; geeft die melder en de tijd, of null na <paramref name="max"/>.</summary>
    private async Task<(int Melder, DateTime Tijd)?> WachtOpBinnen(int vanaf, TimeSpan max, CancellationToken token)
    {
        var eind = _klok.Nu + max;
        while (_klok.Nu < eind)
        {
            if (_kortsluiting) return null;
            var n = BinnenVanaf(vanaf);
            if (n.Count > 0) return n[0];
            RampTik();
            await _klok.Wacht(TimeSpan.FromMilliseconds(50), token);
        }
        return null;
    }

    // ---------------- Afremmen in de voorlaatste sectie (Marco 29-11 11:25 en 12:37) ----------------
    // WAT: bij het inrijden van de afremsectie (de voorlaatste) wordt een remplan gemaakt: uit de lengte van de sectie(s) tot de laatste sectie en de
    // snelheid van de loc volgt een gelijkmatige vertraging, zodat de loc aan het eind van de afremsectie net op de parkeerstap rijdt. De rijstap gaat
    // daarna in kleine stapjes, verdeeld over die tijd, omlaag. In de laatste sectie stopt de loc direct.
    // WAAROM (Marco 29-11 11:25): "je zou langzaam afremmen in de voorlaatste sectie en in de laatste sectie direct stoppen". En (12:37): "je remt nu
    // direct van bijv. stap 10 naar stap 6 in de voorlaatste sectie; dit kost extra tijd" - daarna kroop de loc de rest van de sectie op stap 6.
    // Nu remt hij geleidelijk over de hele sectie en komt hij pas op het eind op de parkeerstap.
    private readonly Queue<(DateTime Tijd, int Stap)> _remplan = new();
    private bool _huidigVooruit = true;
    private int _huidigeStap;

    /// <summary>Welk deel van de afremafstand het remplan gebruikt. WAAROM: de rest is reserve voor de vertraging van Dinamo (elk bericht 0,2 s)
    /// en de remvertraging van de decoder; de loc moet vóór de laatste sectie op de parkeerstap rijden.</summary>
    private const double RemDeel = 0.75;

    /// <summary>De stap waarmee de loc het laatste stuk naar het stootjuk rijdt: de beginstap (standaard 6), en nooit hoger dan de kruipstap.</summary>
    /// <summary>(Analoog: altijd de kruipstap, want lager dan de aanloopstap blijft een analoge loc staan.)</summary>
    private int ParkeerStap => _analoog ? Math.Max(1, _kruip) : Math.Max(1, Math.Min(_kruip, _ins.BeginStap));

    /// <summary>WAT: de verwachte snelheid (cm/s) bij rijstap <paramref name="stap"/>, uit wat al gemeten is: de afgeronde stappen, de kruipsnelheid en
    /// (<paramref name="nuStap"/>, <paramref name="nuCmPerS"/>) de snelheid in deze rit. Tussen twee gemeten stappen rechtlijnig; daarbuiten evenredig met de stap.
    /// WAAROM: om het remplan te maken moet bekend zijn hoe snel de loc op de tussenliggende stappen rijdt.</summary>
    private double VerwachteSnelheid(int stap, int nuStap, double? nuCmPerS)
    {
        var punten = new SortedDictionary<int, double>();
        foreach (var st in Resultaat.Stappen) if (st.Gemiddeld is double g && g > 0) punten[st.Stap] = g;
        if (_kruipCmPerS is double k && k > 0) punten.TryAdd(_kruip, k);
        if (nuCmPerS is double v && v > 0) punten[nuStap] = v;
        if (punten.Count == 0) return 0;
        if (punten.TryGetValue(stap, out var p)) return p;
        var lager = punten.Where(x => x.Key < stap).Select(x => (x.Key, x.Value)).LastOrDefault();
        var hoger = punten.Where(x => x.Key > stap).Select(x => (x.Key, x.Value)).FirstOrDefault();
        if (lager.Key > 0 && hoger.Key > 0) return lager.Value + (hoger.Value - lager.Value) * (stap - lager.Key) / (hoger.Key - lager.Key);
        var dichtst = lager.Key > 0 ? lager : hoger;
        return dichtst.Value * stap / dichtst.Key;
    }

    /// <summary>WAT: maakt het remplan van de huidige stap naar <paramref name="naarStap"/> over <paramref name="afstandCm"/> (de afremsectie(s)).
    /// <paramref name="nuCmPerS"/> = de gemeten snelheid in deze rit (null = uit eerdere metingen schatten).</summary>
    private void StartAfremmen(int naarStap, double afstandCm, double? nuCmPerS)
    {
        _remplan.Clear();
        int van = _huidigeStap, doel = Math.Min(naarStap, van);
        if (doel >= van) return;
        double vNu = nuCmPerS ?? VerwachteSnelheid(van, van, null);
        double vDoel = VerwachteSnelheid(doel, van, nuCmPerS);
        double d = RemDeel * afstandCm;
        // WAT: elk rijcommando gaat naar de 2 dichtstbijzijnde blokken = 2 berichten van 0,2 s; vaker dan elke 0,4 s versturen heeft geen zin.
        double minInterval = _analoog ? Math.Max(0.4, 0.2 * _trajectBlokken.Count) : _hw.LocCommandoVereistBlok ? 0.4 : 0.2;
        if (vNu <= 0 || vDoel <= 0 || vDoel >= vNu || d <= 0)
        {
            // geen bruikbare snelheden: in een paar gelijke stukken terug, verdeeld over 2 s
            int n0 = Math.Min(van - doel, 4);
            for (int k = 1; k <= n0; k++) _remplan.Enqueue((_klok.Nu + TimeSpan.FromSeconds((k - 1) * 2.0 / n0), van - (int)Math.Round((double)(van - doel) * k / n0)));
            _log.Rijden($"Afremmen van stap {van} naar stap {doel} (geen snelheden bekend: in {n0} stukjes).");
            RampTik();
            return;
        }
        // gelijkmatige vertraging a over afstand d: v(t) = vNu - a t, tot vDoel; tijd T = 2 d / (vNu + vDoel)
        double a = (vNu * vNu - vDoel * vDoel) / (2 * d);
        double T = 2 * d / (vNu + vDoel);
        int n = Math.Max(1, Math.Min(van - doel, (int)Math.Floor(T / minInterval)));
        var stappen = new List<int>();
        for (int k = 1; k <= n; k++)
        {
            // WAT: het k-de commando gaat op (k-1)/n van de remtijd en vraagt de stap die past bij de snelheid aan het eind van dat stukje.
            // WAAROM: de decoder heeft even nodig om de nieuwe stap te halen; zo loopt hij niet achter op het plan.
            double vDan = vNu - a * T * k / n;
            int st = k == n ? doel : Enumerable.Range(doel, van - doel + 1).OrderBy(x => Math.Abs(VerwachteSnelheid(x, van, nuCmPerS) - vDan)).First();
            st = Math.Clamp(st, doel, stappen.Count > 0 ? stappen[^1] : van - 1);
            if (stappen.Count > 0 && st == stappen[^1]) continue;
            stappen.Add(st);
            _remplan.Enqueue((_klok.Nu + TimeSpan.FromSeconds(T * (k - 1) / n), st));
        }
        _log.Rijden($"Afremmen over {afstandCm:0} cm: van stap {van} ({Kmh(vNu):0} km/u) naar stap {doel} ({Kmh(vDoel):0} km/u) in {T:0.0} s, via {string.Join(" > ", stappen)}.");
        RampTik();
    }

    private double Kmh(double cmPerS) => cmPerS * _ins.Schaal * 0.036;

    /// <summary>WAT: verstuurt de volgende stap(pen) van het remplan zodra het zover is. Wordt elke 50 ms aangeroepen tijdens het wachten op een melder.</summary>
    private void RampTik()
    {
        int? st = null;
        while (_remplan.Count > 0 && _klok.Nu >= _remplan.Peek().Tijd) st = _remplan.Dequeue().Stap;
        if (st is int s1 && s1 != _huidigeStap) Rij(s1, _huidigVooruit, dichtbij: true);
    }

    /// <summary>WAT: wacht tot er <paramref name="stil"/> lang geen nieuwe melder meer bezet wordt (de loc staat stil).</summary>
    private async Task WachtTotStil(TimeSpan stil, TimeSpan max, CancellationToken token)
    {
        var begin = _klok.Nu;
        int n = Binnen();
        var laatste = _klok.Nu;
        while (_klok.Nu - begin < max)
        {
            await _klok.Wacht(TimeSpan.FromMilliseconds(100), token);
            int nu = Binnen();
            if (nu != n) { n = nu; laatste = _klok.Nu; }
            else if (_klok.Nu - laatste >= stil) return;
        }
    }

    /// <summary>WAT: één meetrit met stap <paramref name="stap"/>. De loc staat aan het begin van het traject (in rijrichting gezien).</summary>
    private async Task<IjkRit> Rit(int stap, bool vooruit, CancellationToken token)
    {
        var rit = new IjkRit { Stap = stap, Vooruit = vooruit };
        var volg = Volgorde(vooruit);
        // WAT: de loc kan op twee secties tegelijk staan (na het stoppen net in de laatste sectie); de verste bezette sectie is het begin.
        int start;
        lock (_slot) start = volg.Select((m, i) => (m, i)).Where(x => _bezet.Contains(x.m)).Select(x => x.i).DefaultIfEmpty(-1).Max();
        if (start < 0) start = Math.Max(0, volg.IndexOf(_s[Plek() ?? 0].Melder));
        int eindPos = volg.Count - 1;
        // BUG #476: bij snel stoppen altijd bij het binnenrijden van de voorlaatste sectie (nooit een sectie eerder)
        int stopPos = SnelStoppen ? Math.Max(start + 2, eindPos - 1) : Math.Max(start + 2, Math.Min(_stopPositie, eindPos - 1));   // hier begint het afremmen
        _log.Rijden(SnelStoppen
            ? $"Meetrit stap {stap} {(vooruit ? "vooruit" : "achteruit")} vanaf melder {volg[start]}, direct stilzetten bij melder {volg[Math.Min(stopPos, eindPos)]} (snel stoppen, BUG #476)."
            : $"Meetrit stap {stap} {(vooruit ? "vooruit" : "achteruit")} vanaf melder {volg[start]}, afremmen bij melder {volg[Math.Min(stopPos, eindPos)]}, stoppen bij melder {volg[eindPos]}.");
        _laatsteVooruit = vooruit;
        int n0 = Binnen();
        Rij(stap, vooruit);
        var tijden = new Dictionary<int, DateTime>();
        // WAT: de lengte van de afremsectie(s): van melder volg[p] tot de laatste sectie.
        double AfstandTotEind(int p) => Enumerable.Range(p, Math.Max(0, eindPos - p)).Sum(i => Sectie(volg[i]).LengteCm);
        // WAT: de snelheid in deze rit tot nu toe (mediaan van de gemeten secties), voor het remplan. null = nog niets gemeten.
        double? SnelheidTotNu()
        {
            var v = new List<double>();
            for (int k = start + 1; k < eindPos; k++)
                if (tijden.TryGetValue(volg[k], out var a1) && tijden.TryGetValue(volg[k + 1], out var a2) && (a2 - a1).TotalSeconds > 0)
                    v.Add(Sectie(volg[k]).LengteCm / (a2 - a1).TotalSeconds);
            return v.Count == 0 ? null : IjkResultaat.Mediaan(v);
        }
        int verwacht = start + 1;
        // WAT (BUG #489): de wachttijd per sectie is één vaste eindtijd, die pas opnieuw begint als de loc echt de volgende melder bereikt.
        // WAAROM (hardwarelog 3-12 08:59-09:17, analoge loc 2296 op stap 5): melder 140 (266 cm) knipperde steeds vrij/bezet, omdat de loc op die lage
        // spanning stotterde. Elke nieuwe 'bezet' van die melder (achter de loc) liet de wachttijd opnieuw beginnen, zodat de grens van 177 s nooit
        // bereikt werd: 18 minuten in één sectie.
        int deadlineVoor = -1; DateTime deadline = DateTime.MinValue; TimeSpan maxTijd = TimeSpan.Zero, wacht = TimeSpan.Zero; bool vastGrens = false; int vrij0 = 0;
        while (verwacht <= eindPos)
        {
            if (deadlineVoor != verwacht)
            {
                maxTijd = MaxTijdOver(volg[verwacht - 1]);
                // WAT (BUG #489): vóór het afremmen ook een kortere grens uit de snelheid die de loc zelf al reed (deze rit, of anders de dichtstbijzijnde
                // gemeten stap). Duurt de sectie veel langer dan dat, dan komt de loc niet vooruit en stopt de rit meteen.
                // WAAROM (Marco 3-12 09:14): de analoge loc reed zo langzaam dat hij niet vooruit kwam; de ijking bleef dan minutenlang per sectie wachten.
                var vastNa = verwacht <= stopPos ? VastgelopenNa(volg[verwacht - 1], SnelheidTotNu(), stap) : null;
                vastGrens = vastNa is TimeSpan vn && vn < maxTijd;
                wacht = vastGrens ? vastNa!.Value : maxTijd;
                deadline = _klok.Nu + wacht; deadlineVoor = verwacht; vrij0 = _vrijGezien;
            }
            var rest = deadline - _klok.Nu;
            var b = await WachtOpBinnen(n0 + tijden.Count, rest > TimeSpan.FromMilliseconds(50) ? rest : TimeSpan.FromMilliseconds(50), token);
            if (b is null)
            {
                bool reed = _vrijGezien > vrij0 || tijden.Count > 0;
                if (verwacht <= stopPos)
                {
                    rit.Fout = _kortsluiting ? "kortsluiting" : vastGrens
                        ? $"melder {volg[verwacht]} niet bereikt binnen {wacht.TotalSeconds:0} s, veel langer dan verwacht: de loc komt niet vooruit (BUG #489)"
                        : reed
                        ? $"melder {volg[verwacht]} niet bereikt binnen {maxTijd.TotalSeconds:0} s: de loc rijdt wel, maar langzamer dan de ondergrens"
                        : $"melder {volg[verwacht]} niet bereikt binnen {maxTijd.TotalSeconds:0} s (rijdt de loc met stap {stap}?)";
                    rit.TeLangzaam = reed && !vastGrens;
                    rit.Vastgelopen = vastGrens && !_kortsluiting;
                    if (rit.Vastgelopen) _log.Waarschuwing($"Stap {stap}: de loc deed langer dan {wacht.TotalSeconds:0} s over sectie {volg[verwacht - 1]} en komt niet vooruit; rit afgebroken.");
                }
                Rij(0, vooruit, urgent: true);
                break;
            }
            int pos = volg.IndexOf(b.Value.Melder);
            if (pos != verwacht)
            {
                // WAT: een andere melder dan de volgende (ruis, of een gemiste melding). Melder die achter de loc ligt negeren; een overgeslagen melder = meting ongeldig.
                if (pos > verwacht)
                {
                    rit.Fout = $"melder {volg[verwacht]} meldde zich niet (wel {b.Value.Melder})";
                    for (int g = verwacht; g < pos; g++) rit.Gemist.Add(volg[g]);   // voor de sectiecontrole in het verslag
                    tijden[b.Value.Melder] = b.Value.Tijd; verwacht = pos + 1;
                    if (pos >= eindPos) { Rij(0, vooruit, urgent: true); break; }
                    if (pos >= stopPos && rit.StopBijMelder == 0 && SnelStoppen) { rit.StopBijMelder = b.Value.Melder; await SnelStop(vooruit, token); rit.SnelGestopt = true; break; }
                    if (pos >= stopPos && rit.StopBijMelder == 0) { rit.StopBijMelder = b.Value.Melder; Rij(_huidigeStap, vooruit, dichtbij: true); StartAfremmen(ParkeerStap, AfstandTotEind(pos), SnelheidTotNu()); }
                    else Rij(_huidigeStap, vooruit, dichtbij: true);   // ook hier de rijstap naar het nieuwe blok
                    continue;
                }
                tijden[-tijden.Count - 1] = b.Value.Tijd;   // telt mee voor de volgorde in _binnen, maar niet als meting
                continue;
            }
            tijden[b.Value.Melder] = b.Value.Tijd;
            if (pos == eindPos) { Rij(0, vooruit, urgent: true); verwacht++; break; }   // laatste sectie: direct stoppen
            if (pos == stopPos && SnelStoppen) { rit.StopBijMelder = b.Value.Melder; await SnelStop(vooruit, token); rit.SnelGestopt = true; break; }   // BUG #476
            if (pos == stopPos) { rit.StopBijMelder = b.Value.Melder; Rij(_huidigeStap, vooruit, dichtbij: true); StartAfremmen(ParkeerStap, AfstandTotEind(pos), SnelheidTotNu()); }
            else Rij(_huidigeStap, vooruit, dichtbij: true);
            verwacht++;
        }
        // WAT: is de loc in de afremsectie nauwelijks langzamer gegaan (de decoder remt traag, of de sectie is kort), dan voortaan een sectie eerder afremmen.
        if (stap >= 2 * ParkeerStap && rit.StopBijMelder != 0 && tijden.TryGetValue(rit.StopBijMelder, out var tAf) && tijden.TryGetValue(volg[eindPos], out var tEind))
        {
            rit.SecondenAfremsectie = Math.Round((tEind - tAf).TotalSeconds, 2);
            rit.AfremmenTeKort = true;   // voorlopig; hieronder vergeleken met de gemeten snelheid
        }
        // WAT: snelheid per sectie: van 'sectie k bezet' tot 'sectie k+1 bezet' = lengte van sectie k.
        for (int k = start + 1; k < stopPos; k++)
        {
            if (!tijden.TryGetValue(volg[k], out var t1) || !tijden.TryGetValue(volg[k + 1], out var t2)) continue;
            double sec = (t2 - t1).TotalSeconds;
            if (sec <= 0) continue;
            rit.Metingen.Add(new IjkSectieMeting { Melder = volg[k], Seconden = Math.Round(sec, 2), CmPerSeconde = Math.Round(Sectie(volg[k]).LengteCm / sec, 2) });
        }
        // WAT: de snelheid van de rit = totale lengte / totale tijd over de secties waar de loc op snelheid was (vanaf de eerste sectie met minstens 90% van
        // de hoogste gemeten snelheid). WAAROM: Dinamo meldt een melder pas bij de volgende cyclus (tot 0,2 s later); over meer secties samen middelt die fout
        // uit. De optrekvertraging (eerste secties langzamer) valt er zo buiten.
        if (rit.Metingen.Count > 0)
        {
            var venster = IjkResultaat.OpSnelheid(rit.Metingen);
            double lengte = venster.Sum(x => Sectie(x.Melder).LengteCm), sec = venster.Sum(x => x.Seconden);
            rit.CmPerSeconde = sec > 0 ? Math.Round(lengte / sec, 2) : null;
            rit.Stabiel = venster.Count >= 2;
        }
        if (rit.AfremmenTeKort)
        {
            // WAT: op volle snelheid zou de loc over de afremsectie(s) L/v doen. Met het remplan duurt het (ook met de vertraging van Dinamo) bijna 2x zo lang;
            // minder dan 1,3x zo lang = de decoder remt veel trager af dan gevraagd (grote remvertraging, CV4) en de loc rijdt de laatste sectie te snel in.
            double vol = rit.CmPerSeconde is double v && v > 0 ? AfstandTotEind(volg.IndexOf(rit.StopBijMelder)) / v : double.MaxValue;
            // WAT (BUG #490): de grens hangt af van hoeveel langzamer de stap is waarnaar afgeremd wordt. Is die stap zelf al bijna even snel (bijv. 112
            // tegen 165 km/u), dan duurt de afremsectie ook bij perfect remmen maar weinig langer dan op volle snelheid; dan is 1,3x geen eerlijke eis.
            // Doel minstens 2x zo langzaam: 1,3 (zoals altijd); doel even snel: 1,0 (nooit 'te traag'). Doelsnelheid onbekend: 1,3.
            double? vDoel = ParkeerStap == _kruip && _kruipCmPerS is > 0 ? _kruipCmPerS
                : Resultaat.Ritten.Where(x => x.Stap == ParkeerStap && x.CmPerSeconde is > 0).Select(x => x.CmPerSeconde!.Value).DefaultIfEmpty(0).Average() is double gem && gem > 0 ? gem : null;
            double factor = rit.CmPerSeconde is double vr && vr > 0 && vDoel is double vd ? 1 + 0.3 * Math.Clamp(vr / vd - 1, 0, 1) : 1.3;
            rit.AfremmenTeKort = rit.SecondenAfremsectie < factor * vol;
            if (rit.AfremmenTeKort) _log.Waarschuwing($"De loc remde in de afremsectie (melder {rit.StopBijMelder}) nauwelijks af voordat hij de laatste sectie inreed.");
        }
        await WachtTotStil(TimeSpan.FromSeconds(3), TimeSpan.FromSeconds(30), token);
        // kruipsnelheid onthouden als dit de kruipstap was
        if (stap == _kruip && rit.CmPerSeconde is double kv) _kruipCmPerS = kv;
        return rit;
    }

    /// <summary>WAT: laat de loc op de kruipstap naar het eind van het traject rijden (in <paramref name="vooruit"/>) ; in de voorlaatste sectie
    /// afremmen en bij het inrijden van de laatste sectie direct stoppen (BUG #443), zodat de volgende rit (andersom) de volle lengte heeft. Onderweg wordt de kruipsnelheid gemeten.</summary>
    private async Task Parkeer(bool vooruit, CancellationToken token)
    {
        var volg = Volgorde(vooruit);
        int eind = volg.Count - 1;
        int? plek = Plek();
        int pos = plek is int p ? volg.IndexOf(_s[p].Melder) : -1;
        if (pos >= eind) return;   // staat al in de laatste sectie (bijv. na een lange remweg): niet verder kruipen
        _log.Rijden($"Naar het {(vooruit ? "vooruit" : "achteruit")}-eind van het traject kruipen (melder {volg[eind]}).");
        _laatsteVooruit = vooruit;
        int n0 = Binnen();
        Rij(_kruip, vooruit);
        DateTime? vorigeTijd = null; int vorigePos = -1;
        int verhoogd = 0;
        // WAT (BUG #489): één vaste eindtijd per sectie; die begint pas opnieuw als de loc echt een sectie verder komt (of de kruipstap omhoog gaat).
        // WAAROM: een stotterende loc laat de melder van zijn eigen sectie vrij/bezet knipperen; dat telde eerder als 'iets gebeurd' en liet de
        // wachttijd steeds opnieuw beginnen (zie de meetrit hierboven).
        DateTime deadline = DateTime.MinValue; bool nieuweSectie = true, magVerhogen = false;
        while (true)
        {
            if (nieuweSectie)
            {
                int sectie = vorigePos >= 0 ? volg[vorigePos] : volg[Math.Max(0, pos)];
                var max = MaxTijdOver(sectie) * 2;
                // WAT (BUG #489): komt de loc op de kruipstap niet vooruit, dan de kruipstap verhogen en verder kruipen, in plaats van minutenlang te
                // wachten en daarna de hele ijking af te breken. Grens: 4x de tijd met de gemeten kruipsnelheid; nog niet gemeten = de gewone grens
                // (zonder de x2).
                var vast = _kruipCmPerS is double kv && kv > 0 && _index.TryGetValue(sectie, out var si)
                    ? TimeSpan.FromSeconds(Math.Max(20, 4 * _s[si].LengteCm / kv)) : MaxTijdOver(sectie);
                magVerhogen = verhoogd < 6 && _kruip < MaxKruip;
                deadline = _klok.Nu + (magVerhogen && vast < max ? vast : max);
                nieuweSectie = false;
            }
            var rest = deadline - _klok.Nu;
            var b = await WachtOpBinnen(n0, rest > TimeSpan.FromMilliseconds(50) ? rest : TimeSpan.FromMilliseconds(50), token);
            if (b is null && magVerhogen && !_kortsluiting && VerhoogKruip(_kruip, $"de loc kwam bij het kruipen naar melder {volg[eind]} niet vooruit"))
            {
                verhoogd++;
                nieuweSectie = true;
                Rij(_kruip, vooruit);   // naar alle blokken van het traject: de loc kan tussen twee blokken staan
                continue;
            }
            if (b is null) { Rij(0, vooruit, urgent: true); throw new InvalidOperationException(_kortsluiting ? "Kortsluiting tijdens het kruipen naar het eind van het ijktraject." : $"De loc bereikte melder {volg[eind]} niet op de kruipstap {_kruip}. Staat de loc goed, en rijdt hij op deze stap?"); }
            n0++;
            int bp = volg.IndexOf(b.Value.Melder);
            if (bp < 0) continue;
            // BUG #489: een melder achter (of gelijk aan) de vorige is geknipper, geen vooruitgang: de eindtijd blijft staan.
            if (vorigePos >= 0 && bp <= vorigePos) continue;
            if (vorigeTijd is DateTime vt && bp == vorigePos + 1)
            {
                double sec = (b.Value.Tijd - vt).TotalSeconds;
                if (sec > 0) _kruipCmPerS = Sectie(volg[vorigePos]).LengteCm / sec;
            }
            vorigeTijd = b.Value.Tijd; vorigePos = bp; nieuweSectie = true;
            // Marco 29-11 11:25: in de voorlaatste sectie langzaam afremmen, in de laatste sectie direct stoppen (niet meer doorkruipen naar het stootjuk).
            if (bp >= eind) break;
            if (bp == eind - 1) { Rij(_huidigeStap, vooruit, dichtbij: true); StartAfremmen(ParkeerStap, Sectie(volg[bp]).LengteCm, _huidigeStap == _kruip ? _kruipCmPerS : null); }
            else Rij(_huidigeStap, vooruit, dichtbij: true);
        }
        Rij(0, vooruit, urgent: true);
        await WachtTotStil(TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(10), token);
    }
}
