namespace Baanverkenner.Kern;

/// <summary>
/// WAT (BUG #658, Marco 24-12: "houd bij iedere sectieovergang bij welke wisselstand je daar had staan en zet deze in een tabel die ik mee kan lezen,
/// verversen om de 2 s net als het melderschema"): de regels voor het venster "Overgangen en wisselstanden". Eén regel per gereden overgang
/// (van melder, richting, via, uitkomst) met de wisselstand (welke adressen afbuigend stonden), hoe vaak, hoe lang het duurde en wanneer het laatst.
/// Regels die bij een splitsing horen (na dezelfde melder in dezelfde richting meerdere uitkomsten) worden gemarkeerd: daar ligt een wissel.
/// WAAROM: alles stond al in de kennis (StapWaarneming), maar alleen in de voortgang (JSON); Marco wil meelezen en helpen.
/// </summary>
public static class OvergangenTabel
{
    public sealed record Regel(string Laatst, int Van, string Richting, string Via, string Naar, string Wissels, int Aantal, string Seconden, string Splitsing, string Opmerking);

    public static List<Regel> Maak(Kennis2 k)
    {
        var stappen = k.Stappen.ToList();   // kopie: de verkenner werkt de lijst bij terwijl het venster leest
        var split = stappen.Where(x => !x.Afgeleid).GroupBy(x => (x.Melder, x.Richting)).Where(g => g.Select(x => x.Uitkomst).Distinct().Count() >= 2).Select(g => g.Key).ToHashSet();
        var tellen = TellendeWissels(k);
        var lijst = new List<Regel>();
        foreach (var x in stappen.OrderByDescending(x => x.Laatst))
        {
            // BUG #671: alleen de wissels die voor DEZE overgang tellen, met hun stand op dat moment (niet meer alle wissels die toen afbuigend stonden)
            var hier = new SortedSet<int>(tellen.GetValueOrDefault((x.Melder, x.Richting)) ?? new());
            if (x.Uitkomst > 0) hier.UnionWith(tellen.GetValueOrDefault((x.Uitkomst, x.Richting.Om())) ?? new());
            string opm = x.Afgeleid ? "afgeleid (andere richting)" : x.Terug ? "terugrit" : "";
            if (k.Stoorders653.Any(f => f.StartsWith($"{x.Melder}|{x.Richting}|"))) opm = (opm.Length > 0 ? opm + "; " : "") + "bekende kortsluitoorzaak";
            lijst.Add(new Regel(x.Laatst == default ? "" : x.Laatst.ToString("HH:mm:ss"), x.Melder, x.Richting.Tekst(), x.Via > 0 ? x.Via.ToString() : "",
                StapUitkomst.Tekst(x.Uitkomst), hier.Count == 0 ? (tellen.Count == 0 ? "(nog geen wissel gevonden)" : "geen wissel") : string.Join(", ", hier.Select(a => $"{a} {(x.Stand.Contains(a) ? "afbuigend" : "rechtdoor")}")), x.Aantal,
                x.Metingen > 0 ? x.Seconden.ToString("0.0") : "", split.Contains((x.Melder, x.Richting)) ? "WISSEL" : "", opm));
        }
        return lijst;
    }

    /// <summary>
    /// WAT (BUG #671, Marco 26-12: "er staan veel te veel wisselstanden bij een rit tussen 2 secties", "wissels die fysiek niet bestaan moeten eruit"):
    /// per (melder, richting) de wissels waarvan BEWEZEN is dat ze daar de uitkomst bepalen (Kennis2.Relevant: gevonden door één adres om te zetten en
    /// verder alles gelijk te houden). Voor een overgang A -> B tellen de wissels na A in die richting (de loc rijdt de wissel van de puntzijde op) en
    /// de wissels na B in de andere richting (de loc rijdt de wissel vanaf een tak op; staat hij verkeerd, dan kortsluiting).
    /// WAAROM: de tabel toonde de hele wisselstand van dat moment (alle adressen die afbuigend stonden, ook adressen waar fysiek geen wissel zit), waardoor
    /// het leek alsof bijv. wissel 5 en 9 nodig waren om van 11 naar 4 te rijden. Adressen zonder bewezen invloed worden nergens meer genoemd.
    /// </summary>
    public static Dictionary<(int Melder, Richting R), HashSet<int>> TellendeWissels(Kennis2 k)
    {
        var res = new Dictionary<(int, Richting), HashSet<int>>();
        foreach (var (sleutel, adressen) in k.Relevant.ToList())
        {
            var (_, melder, r) = Kennis2.Ontleed(sleutel);
            if (!res.TryGetValue((melder, r), out var set)) res[(melder, r)] = set = new();
            set.UnionWith(adressen);
        }
        return res;
    }

    /// <summary>WAT (BUG #658, Marco 24-12: "zet er ook bij welke een Engelse wissel of een overloopwissel is, of een ander afwijkend spoorobject"):
    /// bijzondere spoorobjecten in gewone taal: de overloopsets (geleerd of uit de instellingen), de motoren van de Engelse wissel (instelling) en melders
    /// met vier of meer verschillende buren (waarschijnlijk een Engelse wissel of kruising), en melders waar het spoor doodloopt (stootjuk).</summary>
    public static List<string> Bijzonder(Kennis2 k, string? kruisMotoren = null)
    {
        var uit = new List<string>();
        foreach (var d in k.Overloop651.Select(e => e.Split('|')).Where(d => d.Length >= 4))
            uit.Add($"Overloop: wissel {d[0]} + {d[2]} (altijd samen {(d[1] == "True" ? "afbuigend" : "rechtdoor")} of samen terug)");
        if (!string.IsNullOrWhiteSpace(kruisMotoren)) uit.Add($"Engelse wissel: motoren {kruisMotoren} (instelling)");
        var buren = new Dictionary<int, HashSet<int>>();
        foreach (var x in k.Stappen.ToList().Where(x => x.Uitkomst > 0 && x.Melder > 0))
        {
            (buren.TryGetValue(x.Melder, out var a) ? a : buren[x.Melder] = new()).Add(x.Uitkomst);
            (buren.TryGetValue(x.Uitkomst, out var b) ? b : buren[x.Uitkomst] = new()).Add(x.Melder);
        }
        foreach (var (m, b) in buren.Where(kv => kv.Value.Count >= 4).OrderBy(kv => kv.Key))
            uit.Add($"Melder {m} heeft {b.Count} buren ({string.Join(", ", b.OrderBy(x => x))}): waarschijnlijk een Engelse wissel of kruising");
        foreach (var (m, b) in buren.Where(kv => kv.Value.Count == 3).OrderBy(kv => kv.Key))
            uit.Add($"Melder {m} heeft 3 buren ({string.Join(", ", b.OrderBy(x => x))}): hier ligt een wissel");
        foreach (var x in k.Stappen.ToList().Where(x => x.Uitkomst == StapUitkomst.Doodlopend).Select(x => (x.Melder, x.Richting)).Distinct())
            uit.Add($"Stootjuk: na melder {x.Melder} ({x.Richting.Tekst()}) loopt het spoor dood");
        return uit;
    }

    /// <summary>De kopregel boven de tabel: de stand van de gevonden wissels (BUG #671: alleen wissels die echt gevonden zijn), overloopsets en waar de loc staat.</summary>
    public static string Kop(Kennis2 k)
    {
        var gevonden = k.Relevant.Values.SelectMany(l => l).Distinct().OrderBy(a => a).ToList();
        var afb = gevonden.Select(a => $"{a} {(k.Standen.TryGetValue(a, out var st) && st ? "afbuigend" : "rechtdoor")}").ToList();
        var ov = k.Overloop651.Select(e => e.Split('|')).Where(d => d.Length >= 4).Select(d => $"{d[0]}+{d[2]}").ToList();
        return $"Loc op melder {k.LocMelder}{(k.LocVia > 0 ? $" (kwam van {k.LocVia})" : "")}, {k.LocRichting.Tekst()}.   Gevonden wissels nu: {(afb.Count == 0 ? "nog geen" : string.Join(", ", afb))}." +
               $"   Overloop: {(ov.Count == 0 ? "geen" : string.Join(", ", ov))}.   Overgangen: {k.Stappen.Count}, ritten: {k.Ritten}, kortsluitingen: {k.Kortsluitingen}." +
               (Bijzonder(k).Where(b => !b.StartsWith("Overloop") && !b.StartsWith("Stootjuk")).ToList() is { Count: > 0 } bz ? "\n" + string.Join("\n", bz) : "");
    }
}
