using System.Collections.Concurrent;
using System.Reflection;
using System.Runtime.Loader;
using System.Security.Cryptography;

namespace Baanverkenner.Kern.Aanpassingen;

// =====================================================================================================================================
// BUG #666 (Marco 26-12: "een file klaarzetten in C:\Marco waarmee je een deel van de software on the fly aanpast, zodat het proces gewoon
// doorloopt zonder acties van mij"; daarna: "bouw zo veel mogelijk, zodat het echt steeds meer zelflerend wordt").
//
// WAT: tijdens een verkenning kijkt de Baanverkenner vóór elke taak in de map C:\Marco\Aanpassingen. Staat daar een nieuw of gewijzigd
// aanpassingsbestand (*.dll), dan wordt het meteen ingeladen, zonder te stoppen. Een aanpassing is een klein stukje programmacode dat Claude
// maakt en eerst in de simulatie test. Het kan op vaste plekken in de verkenning meekijken en ingrijpen:
//   - vóór elke taak: de taak laten doorgaan, overslaan of de verkenning netjes stoppen;
//   - na elke taak: zien of hij gelukt is en of er iets nieuws geleerd is;
//   - altijd: de kennis bekijken en verbeteren (bijv. een fout feit vergeten), opdrachten geven zoals in STUUR.txt, proefschakelaars en
//     afstelwaarden (tijden, drempels) veranderen.
// Wordt het bestand weggehaald of vervangen, dan wordt de oude aanpassing uitgezet en geldt meteen weer het gewone gedrag.
//
// WAAROM: tot nu toe moest Marco bij elke verbetering wachten op een nieuwe zip, die uitpakken en de verkenning opnieuw starten. Met dit
// mechanisme kan Claude een lus of een kleine fout verhelpen terwijl de loc gewoon doorrijdt.
//
// VEILIGHEID: alleen bestanden uit die ene map, elke aanpassing staat met naam en vingerafdruk (SHA-256) in het logboek, een aanpassing die
// drie keer een fout geeft wordt uitgezet, en een fout in een aanpassing kan de verkenning zelf nooit laten vastlopen (alles wordt opgevangen).
// Een aanpassing draait wel met dezelfde rechten als de Baanverkenner zelf; daarom komen ze alleen van Claude, na testen in de simulatie.
// =====================================================================================================================================

/// <summary>Wat een aanpassing vóór een taak beslist.</summary>
public enum TaakBesluit
{
    /// <summary>Gewoon doorgaan (standaard).</summary>
    Doorgaan,
    /// <summary>Deze taak nu overslaan (hij komt aan het eind nog één keer terug, zoals elke overgeslagen taak).</summary>
    Overslaan,
    /// <summary>De verkenning netjes stoppen; de voortgang blijft bewaard.</summary>
    StopVerkenning,
}

/// <summary>
/// WAT: wat een aanpassing kan. Alle methoden hebben een standaard die niets doet, zodat een aanpassing alleen hoeft te maken wat ze nodig heeft.
/// WAAROM interface met standaardmethoden: nieuwe haakpunten in een volgende versie maken oude aanpassingen niet kapot.
/// </summary>
public interface IAanpassing
{
    /// <summary>Korte naam, bijv. "666a lus 11-4 doorbreken".</summary>
    string Naam { get; }
    /// <summary>In gewone woorden wat de aanpassing doet en waarom (komt in het logboek).</summary>
    string Omschrijving { get; }
    /// <summary>Eén keer, direct na het inladen.</summary>
    void Start(AanpassingContext ctx) { }
    /// <summary>Vóór elke taak. taak = de omschrijving zoals in het logboek ("Taak: ...").</summary>
    TaakBesluit VoorTaak(AanpassingContext ctx, string taak) => TaakBesluit.Doorgaan;
    /// <summary>Na elke taak: gelukt, en of er een nieuw feit geleerd is.</summary>
    void NaTaak(AanpassingContext ctx, string taak, bool gelukt, bool nieuwFeit) { }
    /// <summary>Bij elke kortsluiting (melder waar de loc stond, rijrichting).</summary>
    void BijKortsluiting(AanpassingContext ctx, int melder, Richting richting) { }
    /// <summary>Eén keer, vlak voor het uitzetten (bestand weggehaald of vervangen, of einde verkenning).</summary>
    void Stop(AanpassingContext ctx) { }
}

/// <summary>
/// WAT: wat de verkenner aan een aanpassing laat zien en laat doen. De verkenner vult de functies in; zo hoeft een aanpassing de binnenkant van de
/// verkenner niet te kennen en blijft hij werken als die binnenkant in een volgende versie verandert.
/// </summary>
public sealed record AanpassingContext
{
    /// <summary>Alles wat de verkenner weet (melders, stappen, wisselvondsten, standen, tellers). Mag gelezen en (voorzichtig) aangepast worden.</summary>
    public required Kennis2 Kennis { get; init; }
    public required VerkenLog Log { get; init; }
    public required Func<DateTime> Klok { get; init; }
    /// <summary>Voert één regel uit zoals in STUUR.txt (OVERLOOP, STOORDER, VERGEET, SLA OVER, SCHAKEL, ZET, NOTITIE, STOP); geeft terug wat er gebeurde.</summary>
    public required Func<string, string> Opdracht { get; init; }
    /// <summary>De melders die nu bezet zijn.</summary>
    public required Func<IReadOnlyCollection<int>> Bezet { get; init; }
    /// <summary>De huidige taak (leeg tussen taken).</summary>
    public required Func<string> HuidigeTaak { get; init; }
    /// <summary>Geheugen dat bij deze aanpassing hoort (blijft bestaan zolang de verkenning loopt, ook als het bestand vervangen wordt).</summary>
    public Dictionary<string, string> Geheugen { get; init; } = new();

    public DateTime Nu => Klok();
    public void Info(string tekst) => Log.Info("AANPASSING: " + tekst);
    public void Waarschuwing(string tekst) => Log.Waarschuwing("AANPASSING: " + tekst);
}

/// <summary>
/// WAT (BUG #667): afstelwaarden (tijden, drempels) die tijdens het rijden veranderd kunnen worden, met "ZET naam waarde" in STUUR.txt of vanuit een
/// aanpassing. In de simulatie ook met de omgevingsvariabele AFSTEL_naam. Zonder aanpassing gelden de standaardwaarden uit de code.
/// WAAROM: veel lussen en vastlopers kwamen neer op één getal dat op Marco's baan net niet goed was (bijv. hoe vaak een taak mag mislukken).
/// Zo'n getal kan nu zonder nieuwe versie bijgesteld worden.
/// </summary>
public static class Afstelling
{
    /// <summary>De bekende afstelwaarden met standaard en uitleg (alleen deze namen worden geaccepteerd, zodat een typefout opvalt).</summary>
    public static readonly IReadOnlyDictionary<string, (double Standaard, string Uitleg)> Bekend = new Dictionary<string, (double, string)>(StringComparer.OrdinalIgnoreCase)
    {
        ["LusDrempel"] = (3, "na hoeveel keer dezelfde taak zonder nieuw feit de taak wordt overgeslagen (#656)"),
        ["LusSessie"] = (6, "na hoeveel keer zonder nieuw feit een taak de rest van de sessie niet meer komt (#656)"),
        ["MisluktDrempel"] = (2, "na hoeveel mislukte pogingen een taak wordt overgeslagen"),
        ["ZelfZoekenMinuten"] = (10, "hoeveel minuten de verkenner zelf zoekt voordat hij Marco iets vraagt (#305)"),
        ["MaxTaken"] = (900, "hoogste aantal taken in één verkenning"),
        ["DinamoHerstelSeconden"] = (120, "na hoeveel seconden zonder enkele terugmelding van wisselcommando's de Dinamo zelf hersteld wordt, per stap (#669; 0 = uit)"),
        ["StatusSeconden"] = (5, "hoe vaak (seconden) het live-statusbestand in C:\\Marco wordt bijgewerkt (#667)"),
    };

    private static readonly ConcurrentDictionary<string, double> _gezet = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>De huidige waarde: eerst wat met ZET is gezet, dan AFSTEL_naam uit de omgeving, anders de standaard.</summary>
    public static double Getal(string naam)
    {
        if (_gezet.TryGetValue(naam, out var w)) return w;
        if (double.TryParse(Environment.GetEnvironmentVariable("AFSTEL_" + naam), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var e)) return e;
        return Bekend.TryGetValue(naam, out var b) ? b.Standaard : 0;
    }

    public static int Geheel(string naam) => (int)Math.Round(Getal(naam));

    /// <summary>Zet een waarde; geeft een foutmelding terug als de naam onbekend is.</summary>
    public static string Zet(string naam, double waarde)
    {
        if (!Bekend.ContainsKey(naam)) return $"onbekende afstelwaarde '{naam}' (bekend: {string.Join(", ", Bekend.Keys)})";
        _gezet[naam] = waarde;
        return $"{naam} = {waarde.ToString(System.Globalization.CultureInfo.InvariantCulture)} ({Bekend[naam].Uitleg})";
    }

    /// <summary>Alle met ZET gezette waarden weer terug naar standaard (bij het begin van een nieuwe verkenning, en in de tests).</summary>
    public static void Herstel() => _gezet.Clear();

    public static string Overzicht() => string.Join("; ", Bekend.Select(kv => $"{kv.Key}={Getal(kv.Key).ToString(System.Globalization.CultureInfo.InvariantCulture)}"));
}

/// <summary>
/// WAT (BUG #666): laadt de aanpassingen uit de map en houdt bij welke actief zijn. Elke aanpassing krijgt een eigen, weer op te ruimen
/// laadomgeving (AssemblyLoadContext); het bestand wordt in het geheugen gelezen, zodat het op de schijf niet vast zit en Claude het meteen kan vervangen.
/// </summary>
public sealed class AanpassingenLader
{
    private sealed class Geladen
    {
        public required string Bestand;
        public required string Vingerafdruk;
        public required AssemblyLoadContext Omgeving;
        public required List<IAanpassing> Aanpassingen;
        public int Fouten;
        public bool Uit;
    }

    /// <summary>De versie van de haakpunten. Een aanpassing kan dit nakijken; verhoogd als er iets wezenlijks verandert.</summary>
    public const int ApiVersie = 1;

    private readonly string _map;
    private readonly VerkenLog _log;
    private readonly Dictionary<string, Geladen> _geladen = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, Dictionary<string, string>> _geheugen = new();
    private DateTime _laatsteControle = DateTime.MinValue;

    public AanpassingenLader(string map, VerkenLog log) { _map = map; _log = log; }

    public string Map => _map;

    /// <summary>WAT: maakt de map met een LEESMIJ.txt aan als de bovenliggende map (C:\Marco) bestaat, zodat Marco ziet waar de aanpassingen komen.</summary>
    public void MaakMap()
    {
        try
        {
            var boven = Path.GetDirectoryName(_map);
            if (boven is null || !Directory.Exists(boven)) return;
            Directory.CreateDirectory(_map);
            var lees = Path.Combine(_map, "LEESMIJ.txt");
            if (!File.Exists(lees))
                File.WriteAllText(lees,
                    "In deze map zet Claude aanpassingen (*.dll) voor de Baanverkenner (BUG #666).\r\n" +
                    "De Baanverkenner kijkt voor elke taak in deze map: een nieuw bestand wordt meteen ingeladen, een vervangen bestand opnieuw,\r\n" +
                    "en een weggehaald bestand wordt uitgezet (dan geldt weer het gewone gedrag). Stoppen of opnieuw starten is niet nodig.\r\n" +
                    "In het logboek staat bij elke aanpassing 'AANPASSING INGELADEN' met naam, uitleg en vingerafdruk.\r\n" +
                    "Wilt u alle aanpassingen uitzetten: haal de .dll-bestanden uit deze map.\r\n");
        }
        catch { }
    }

    /// <summary>Namen van de actieve aanpassingen (voor het statusbestand en het logboek).</summary>
    public IReadOnlyList<string> Actief => _geladen.Values.Where(g => !g.Uit).SelectMany(g => g.Aanpassingen.Select(a => $"{a.Naam} ({g.Bestand})")).ToList();

    /// <summary>WAT: kijkt in de map naar nieuwe, gewijzigde en weggehaalde bestanden (hooguit één keer per seconde echte tijd, het kijken zelf kost bijna niets).</summary>
    public void Controleer(Func<AanpassingContext> maakContext, bool altijd = false)
    {
        if (!altijd && (DateTime.UtcNow - _laatsteControle).TotalSeconds < 1) return;
        _laatsteControle = DateTime.UtcNow;
        string[] bestanden;
        try { bestanden = Directory.Exists(_map) ? Directory.GetFiles(_map, "*.dll") : Array.Empty<string>(); }
        catch { return; }
        var namen = bestanden.Select(Path.GetFileName).ToHashSet(StringComparer.OrdinalIgnoreCase);
        // weggehaald -> uitzetten
        foreach (var weg in _geladen.Keys.Where(n => !n.Contains('|') && !namen.Contains(n)).ToList())
        {
            _log.Waarschuwing($"AANPASSING: bestand {weg} is weggehaald; de aanpassing wordt uitgezet en het gewone gedrag geldt weer (BUG #666).");
            Ontlaad(weg, maakContext);
        }
        foreach (var pad in bestanden)
        {
            var naam = Path.GetFileName(pad);
            byte[] bytes;
            try { bytes = File.ReadAllBytes(pad); } catch { continue; }   // wordt misschien nog geschreven: volgende keer
            if (bytes.Length == 0) continue;
            string vinger = Convert.ToHexString(SHA256.HashData(bytes))[..16];
            if (_geladen.TryGetValue(naam, out var oud))
            {
                if (oud.Vingerafdruk == vinger) continue;
                _log.Waarschuwing($"AANPASSING: bestand {naam} is vervangen; de oude versie wordt uitgezet (BUG #666).");
                Ontlaad(naam, maakContext);
            }
            Laad(naam, bytes, vinger, maakContext);
        }
    }

    private void Laad(string naam, byte[] bytes, string vinger, Func<AanpassingContext> maakContext)
    {
        var omgeving = new AssemblyLoadContext("Aanpassing_" + naam, isCollectible: true);
        var g = new Geladen { Bestand = naam, Vingerafdruk = vinger, Omgeving = omgeving, Aanpassingen = new() };
        try
        {
            // De Baanverkenner-onderdelen zelf (Baanverkenner.Kern, Hardware, .NET) komen uit de gewone laadomgeving: de aanpassing ziet dezelfde
            // kennis en dezelfde typen als de verkenner. Alleen de aanpassing zelf komt in de eigen omgeving.
            var asm = omgeving.LoadFromStream(new MemoryStream(bytes));
            foreach (var t in asm.GetTypes().Where(t => typeof(IAanpassing).IsAssignableFrom(t) && !t.IsAbstract && t.GetConstructor(Type.EmptyTypes) is not null))
                g.Aanpassingen.Add((IAanpassing)Activator.CreateInstance(t)!);
        }
        catch (Exception ex)
        {
            var reden = ex is ReflectionTypeLoadException rtl ? string.Join("; ", rtl.LoaderExceptions.Where(e => e is not null).Select(e => e!.Message).Distinct()) : ex.Message;
            _log.Fout($"AANPASSING: {naam} kon niet geladen worden: {reden}. Het gewone gedrag blijft gelden (BUG #666).");
            g.Uit = true;
            _geladen[naam] = g;   // onthouden (met vingerafdruk), anders wordt het elke seconde opnieuw geprobeerd
            try { omgeving.Unload(); } catch { }
            return;
        }
        _geladen[naam] = g;
        if (g.Aanpassingen.Count == 0) { _log.Waarschuwing($"AANPASSING: {naam} bevat geen aanpassing (IAanpassing) en doet dus niets (BUG #666)."); return; }
        foreach (var a in g.Aanpassingen)
        {
            _log.Vondst($"AANPASSING INGELADEN: '{a.Naam}' uit {naam} (vingerafdruk {vinger}): {a.Omschrijving} (BUG #666, nog niet getest op de baan).");
            Roep(g, a, "Start", () => a.Start(Ctx(a, maakContext)));
        }
    }

    private void Ontlaad(string naam, Func<AanpassingContext> maakContext)
    {
        if (!_geladen.Remove(naam, out var g)) return;
        if (!g.Uit) foreach (var a in g.Aanpassingen) Roep(g, a, "Stop", () => a.Stop(Ctx(a, maakContext)));
        g.Aanpassingen.Clear();
        try { if (g.Omgeving.IsCollectible) g.Omgeving.Unload(); } catch { }
    }

    /// <summary>Alles uitzetten (einde verkenning).</summary>
    public void StopAlles(Func<AanpassingContext> maakContext)
    {
        foreach (var n in _geladen.Keys.ToList()) Ontlaad(n, maakContext);
    }

    private AanpassingContext Ctx(IAanpassing a, Func<AanpassingContext> maak)
    {
        if (!_geheugen.TryGetValue(a.Naam, out var gh)) _geheugen[a.Naam] = gh = new();
        return maak() with { Geheugen = gh };
    }

    /// <summary>WAT: roept een aanpassing aan en vangt elke fout op. Na drie fouten wordt het bestand uitgezet.</summary>
    private T? Roep<T>(Geladen g, IAanpassing a, string wat, Func<T> f)
    {
        try { return f(); }
        catch (Exception ex)
        {
            g.Fouten++;
            _log.Fout($"AANPASSING '{a.Naam}' gaf een fout in {wat}: {ex.GetType().Name}: {ex.Message} ({g.Fouten}e fout; BUG #666).");
            if (g.Fouten >= 3 && !g.Uit) { g.Uit = true; _log.Waarschuwing($"AANPASSING '{a.Naam}' gaf drie fouten en wordt uitgezet; het gewone gedrag geldt weer (BUG #666)."); }
            return default;
        }
    }

    private void Roep(Geladen g, IAanpassing a, string wat, Action f) => Roep<object?>(g, a, wat, () => { f(); return null; });

    /// <summary>Vóór een taak: de eerste aanpassing die iets anders dan Doorgaan zegt, beslist.</summary>
    public TaakBesluit VoorTaak(Func<AanpassingContext> maak, string taak)
    {
        foreach (var g in _geladen.Values.Where(x => !x.Uit).ToList())
            foreach (var a in g.Aanpassingen.ToList())
            {
                var b = Roep(g, a, "VoorTaak", () => a.VoorTaak(Ctx(a, maak), taak));
                if (b != TaakBesluit.Doorgaan)
                {
                    _log.Waarschuwing($"AANPASSING '{a.Naam}': taak '{taak}' -> {(b == TaakBesluit.Overslaan ? "overslaan" : "verkenning stoppen")} (BUG #666).");
                    return b;
                }
            }
        return TaakBesluit.Doorgaan;
    }

    public void NaTaak(Func<AanpassingContext> maak, string taak, bool gelukt, bool nieuw)
    {
        foreach (var g in _geladen.Values.Where(x => !x.Uit).ToList())
            foreach (var a in g.Aanpassingen.ToList()) Roep(g, a, "NaTaak", () => a.NaTaak(Ctx(a, maak), taak, gelukt, nieuw));
    }

    public void BijKortsluiting(Func<AanpassingContext> maak, int melder, Richting r)
    {
        foreach (var g in _geladen.Values.Where(x => !x.Uit).ToList())
            foreach (var a in g.Aanpassingen.ToList()) Roep(g, a, "BijKortsluiting", () => a.BijKortsluiting(Ctx(a, maak), melder, r));
    }

    /// <summary>Voor de tests: een aanpassing direct toevoegen zonder bestand (zelfde afhandeling als een geladen bestand).</summary>
    public void VoegToe(IAanpassing a, Func<AanpassingContext> maak, string bestand = "(test)")
    {
        var g = new Geladen { Bestand = bestand, Vingerafdruk = "test", Omgeving = AssemblyLoadContext.Default, Aanpassingen = new() { a } };
        _geladen[bestand + "|" + a.Naam] = g;
        _log.Vondst($"AANPASSING INGELADEN: '{a.Naam}' ({bestand}): {a.Omschrijving} (BUG #666).");
        Roep(g, a, "Start", () => a.Start(Ctx(a, maak)));
    }
}
