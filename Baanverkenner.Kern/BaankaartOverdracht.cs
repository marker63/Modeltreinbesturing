namespace Baanverkenner.Kern;

/// <summary>Vaste plek waar de Baanverkenner de baankaart neerzet voor de import in Modeltreinbesturing
/// (twee losse programma's op dezelfde pc).</summary>
public static class BaankaartOverdracht
{
    public static string Map => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Modeltreinbesturing", "Baanverkenner", "voor_import");

    public static string Pad => Path.Combine(Map, "baankaart_voor_import.json");

    public static string Zet(Baankaart kaart)
    {
        Directory.CreateDirectory(Map);
        File.WriteAllText(Pad, kaart.AlsJson(), new System.Text.UTF8Encoding(false));
        return Pad;
    }

    /// <summary>Is er een nog niet verwerkte baankaart klaargezet? Geeft het tijdstip terug.</summary>
    public static DateTime? Klaar() => File.Exists(Pad) ? File.GetLastWriteTime(Pad) : null;

    /// <summary>WAT (BUG #485): de nieuwste baankaart op deze pc: de klaargezette of verwerkte kaart in voor_import, of de kaart in de voortgang van
    /// de Baanverkenner (voortgang.json), welke het laatst gewijzigd is. Null als er geen is of het bestand niet te lezen is.
    /// WAAROM: "Controleer mijn baan" legt de tekening naast wat de verkenning op de echte baan gezien heeft, zonder dat je een bestand hoeft te kiezen.</summary>
    public static Baankaart? LaatsteKaart(out string? bron)
    {
        bron = null;
        try
        {
            var kandidaten = new List<string>();
            if (Directory.Exists(Map)) kandidaten.AddRange(Directory.GetFiles(Map, "*.json"));
            string voortgang = Path.Combine(Path.GetDirectoryName(Map)!, "voortgang.json");
            if (File.Exists(voortgang)) kandidaten.Add(voortgang);
            foreach (var pad in kandidaten.OrderByDescending(File.GetLastWriteTime))
            {
                try
                {
                    var tekst = File.ReadAllText(pad);
                    using var doc = System.Text.Json.JsonDocument.Parse(tekst);
                    var json = doc.RootElement.ValueKind == System.Text.Json.JsonValueKind.Object && doc.RootElement.TryGetProperty("Kaart", out var k) ? k.GetRawText() : tekst;
                    var kaart = Baankaart.VanJson(json);
                    if (kaart is null || kaart.Melders.Count == 0) continue;
                    bron = pad;
                    return kaart;
                }
                catch { /* volgende proberen */ }
            }
        }
        catch { }
        return null;
    }

    /// <summary>Markeert de overdracht als verwerkt (hernoemt het bestand, zodat het niet nog eens aangeboden wordt).</summary>
    public static void MarkeerVerwerkt()
    {
        try
        {
            if (!File.Exists(Pad)) return;
            string doel = Path.Combine(Map, $"baankaart_verwerkt_{DateTime.Now:yyyy-MM-dd_HHmmss}.json");
            File.Move(Pad, doel);
        }
        catch { /* niet erg: het bestand wordt dan nog een keer aangeboden */ }
    }
}
