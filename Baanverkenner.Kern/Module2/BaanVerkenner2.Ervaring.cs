using System.Text.Json;

namespace Baanverkenner.Kern;

/// <summary>
/// BUG #668: het ervaringsgeheugen: wat in eerdere verkenningen bewezen is (overloopsets, bekende kortsluitoorzaken), met de plek waar de wissels
/// gevonden werden. Staat in C:\Marco\ervaring_baanverkenner.json en groeit met elke verkenning.
/// </summary>
public sealed class Ervaring668
{
    public sealed class Overloop
    {
        public int A1 { get; set; }
        public bool S1 { get; set; }
        public int A2 { get; set; }
        public bool S2 { get; set; }
        /// <summary>De melders rond wissel A1 en A2 (de melder waar hij gevonden werd en de melders die de twee standen opleverden), zodat herkend wordt
        /// of het dezelfde baan is. Een wissel kan van verschillende kanten gevonden worden; daarom melders en geen exacte plek.</summary>
        public List<int> Buren1 { get; set; } = new();
        public List<int> Buren2 { get; set; } = new();
        /// <summary>In hoeveel verkenningen dit geleerd is.</summary>
        public int Keer { get; set; }
    }

    public sealed class Stoorder
    {
        /// <summary>Zelfde vorm als Kennis2.Stoorders653: "melder|richting|adres|goedeStand".</summary>
        public string Feit { get; set; } = "";
        public int Keer { get; set; }
    }

    public List<Overloop> Overlopen { get; set; } = new();
    public List<Stoorder> Stoorders { get; set; } = new();
    public DateTime Bijgewerkt { get; set; }

    public static Ervaring668 Lees(string pad)
    {
        try { return File.Exists(pad) ? JsonSerializer.Deserialize<Ervaring668>(File.ReadAllText(pad)) ?? new() : new(); }
        catch { return new(); }
    }
}

public partial class BaanVerkenner2
{
    /// <summary>
    /// WAT (BUG #668, Marco 26-12: "bouw zo veel mogelijk, zodat het echt steeds meer zelflerend wordt en je mij steeds minder nodig hebt"):
    /// het programma onthoudt over verkenningen heen wat het bewezen heeft: welke wissels samen een overloop vormen (#651) en welke wisselstand bij een
    /// stap kortsluiting geeft (#653). Bij een volgende verkenning wordt die ervaring NIET blind overgenomen (het programma blijft zelflerend en moet ook
    /// op een andere baan werken): pas als dezelfde wissels in deze verkenning op dezelfde plek (zelfde melder en rijrichting) opnieuw gevonden zijn, geldt
    /// de ervaring weer. Zo komt de loc op Marco's baan niet nóg eens klem in overloop 1+2 voordat dat opnieuw geleerd is.
    /// WAAROM: elke nieuwe verkenning begon tot nu toe met niets; dezelfde kortsluitingen en klemmen moesten elke keer opnieuw uitgezocht worden.
    /// Uit: ZONDER668=1. Wissen: "ERVARING WEG" in STUUR.txt (of het bestand weggooien).
    /// </summary>
    private Ervaring668? _ervaring668;
    private string? _ervaringPad668;
    private readonly HashSet<string> _ervaringToegepast668 = new();
    private DateTime _ervaringBewaard668 = DateTime.MinValue;
    /// <summary>BUG #690: overlopen die deze verkenning verworpen heeft (kleinste adres, grootste adres); worden uit het ervaringsbestand gehaald.</summary>
    private readonly HashSet<(int, int)> _verworpen690 = new();

    private static bool Uit668 => Environment.GetEnvironmentVariable("ZONDER668") == "1";

    private string? ErvaringPad668()
    {
        if (Environment.GetEnvironmentVariable("ERVARING_BESTAND") is { Length: > 0 } e) return e;
        try
        {
            var map = AutoTussenstand.Map(_ins.AutoTussenstandMap);
            return Directory.Exists(map) ? Path.Combine(map, "ervaring_baanverkenner.json") : null;
        }
        catch { return null; }
    }

    /// <summary>De melders rond adres a in deze verkenning: waar hij gevonden werd en wat de twee standen opleverden.</summary>
    private HashSet<int> Buren668(int a) => _k.Vondsten.Where(v => v.Adres == a).SelectMany(v => new int?[] { v.Melder, v.Rechtdoor, v.Afbuigend }).Where(m => m > 0).Select(m => m!.Value).ToHashSet();

    /// <summary>WAT: is dit dezelfde overloop als in de ervaring? Elke wissel moet minstens één melder gemeen hebben met de ervaring en samen minstens drie.
    /// WAAROM: een wissel wordt soms van de andere kant gevonden (simulatie: wissel 1 bij 9 -> 1 in de ene, bij 13 -> 5 in de andere verkenning), maar de
    /// melders eromheen blijven dezelfde; op een andere baan met dezelfde adressen is drie gedeelde melders vrijwel uitgesloten.</summary>
    private bool ZelfdePlek668(Ervaring668.Overloop o)
    {
        var b1 = Buren668(o.A1); var b2 = Buren668(o.A2);
        if (!b1.Overlaps(o.Buren1) || !b2.Overlaps(o.Buren2)) return false;
        return b1.Union(b2).Intersect(o.Buren1.Union(o.Buren2)).Count() >= 3;
    }

    /// <summary>WAT: neemt ervaring over waarvan de wissels nu op dezelfde plek gevonden zijn. Na elke taak aangeroepen (kost bijna niets).</summary>
    internal void PasErvaringToe668()
    {
        if (Uit668) return;
        if (_ervaring668 is null)
        {
            _ervaringPad668 = ErvaringPad668();
            _ervaring668 = _ervaringPad668 is null ? new() : Ervaring668.Lees(_ervaringPad668);
            if (_ervaring668.Overlopen.Count + _ervaring668.Stoorders.Count > 0)
                _log.Info($"Ervaring uit eerdere verkenningen: {_ervaring668.Overlopen.Count} overloopset(s), {_ervaring668.Stoorders.Count} bekende kortsluitoorzaak/-oorzaken. " +
                          "Die gelden pas weer als dezelfde wissels in deze verkenning op dezelfde plek gevonden zijn (BUG #668, nog niet getest op de baan).");
        }
        foreach (var o in _ervaring668.Overlopen)
        {
            string sl = $"O{o.A1}+{o.A2}";
            if (_ervaringToegepast668.Contains(sl) || !_k.IsGevonden(o.A1) || !_k.IsGevonden(o.A2)) continue;
            if (_verworpen690.Contains((Math.Min(o.A1, o.A2), Math.Max(o.A1, o.A2)))) continue;
            if (!ZelfdePlek668(o)) continue;
            _ervaringToegepast668.Add(sl);
            int voor = _k.Overloop651.Count;
            LeerOverloop651(o.A1, o.S1, o.A2, o.S2, $"ervaring uit {o.Keer} eerdere verkenning(en), beide wissels nu weer op dezelfde plek gevonden (#668)");
            if (_k.Overloop651.Count > voor) _log.Info($"(BUG #668: overloop {o.A1}+{o.A2} uit de ervaring overgenomen.)");
        }
        // WAT (BUG #690): een overloop waarvan een wissel later alleen bij een Engelse wissel/kruising blijkt te liggen (#673), alsnog vergeten, en ook uit het
        // ervaringsbestand halen. WAAROM (log Marco 29-12 09:38): de valse overloop 9+10 kwam uit de ervaring terug, omdat melder 129 op dat moment nog maar 3
        // buren had; pas om 09:43 werd de vierde gezien. #673 keek alleen op het moment van leren.
        if (Environment.GetEnvironmentVariable("ZONDER673") != "1")
            foreach (var e in _k.Overloop651.ToList())
            {
                var d = e.Split('|');
                if (d.Length < 4 || !int.TryParse(d[0], out var x1) || !int.TryParse(d[2], out var x2)) continue;
                if (d.Length >= 5 && d[4] == "stuurbestand") continue;
                if (!InKruising673(x1) && !InKruising673(x2)) continue;
                _k.Overloop651.Remove(e);
                _verworpen690.Add((Math.Min(x1, x2), Math.Max(x1, x2)));
                _log.Waarschuwing($"Overloop {x1}+{x2} wordt vergeten: wissel {(InKruising673(x1) ? x1 : x2)} ligt bij een melder met vier of meer buren (Engelse wissel of kruising); " +
                                  "daar horen wissels niet als overloop bij elkaar. Ook uit het ervaringsgeheugen gehaald (BUG #690, nog niet getest op de baan).");
            }
        foreach (var st in _ervaring668.Stoorders)
        {
            var d = st.Feit.Split('|');
            if (d.Length != 4 || !int.TryParse(d[0], out var m) || !Enum.TryParse<Richting>(d[1], out var r) || !int.TryParse(d[2], out var a) || !bool.TryParse(d[3], out var goed)) continue;
            if (_ervaringToegepast668.Contains(st.Feit) || _k.Stoorders653.Contains(st.Feit)) continue;
            // zelfde voorwaarde als #653: de wissel moet in deze verkenning bij deze stap gevonden zijn
            if (!_k.Vondsten.Any(v => v.Adres == a && v.Melder == m && v.Richting == r)) continue;
            _ervaringToegepast668.Add(st.Feit);
            _k.Stoorders653.Add(st.Feit);
            _log.Vondst($"Uit de ervaring ({st.Keer} eerdere verkenning(en)): bij de stap na melder {m} ({r.Tekst()}) geeft wissel {a} {(goed ? "rechtdoor" : "afbuigend")} kortsluiting; " +
                        $"de wissel is nu weer op die plek gevonden, dus dit geldt weer (BUG #668, nog niet getest op de baan).");
        }
    }

    /// <summary>
    /// WAT: schrijft wat deze verkenning bewezen heeft bij in het ervaringsbestand (hooguit eens per halve minuut echte tijd, en aan het eind).
    /// Alleen feiten die deze verkenning zelf geleerd heeft (niet de feiten die uit de ervaring kwamen) tellen als een extra keer bevestigd.
    /// </summary>
    internal void BewaarErvaring668(bool altijd = false)
    {
        if (Uit668 || _ervaring668 is null || _ervaringPad668 is null) return;
        if (!altijd && (DateTime.UtcNow - _ervaringBewaard668).TotalSeconds < 30) return;
        _ervaringBewaard668 = DateTime.UtcNow;
        try
        {
            var schijf = Ervaring668.Lees(_ervaringPad668);   // een andere verkenning (of Claude) kan het bestand intussen bijgewerkt hebben
            bool veranderd = schijf.Overlopen.RemoveAll(o => _verworpen690.Contains((Math.Min(o.A1, o.A2), Math.Max(o.A1, o.A2)))) > 0;   // BUG #690
            foreach (var e in _k.Overloop651)
            {
                var d = e.Split('|');
                if (d.Length < 4 || !int.TryParse(d[0], out var a1) || !bool.TryParse(d[1], out var s1) || !int.TryParse(d[2], out var a2) || !bool.TryParse(d[3], out var s2)) continue;
                bool uitErvaring = d.Length >= 5 && d[4].Contains("#668");
                if (d.Length >= 5 && d[4] == "stuurbestand") continue;   // door Claude/Marco ingevoerd, niet zelf bewezen
                var p1 = Buren668(a1); var p2 = Buren668(a2);
                if (p1.Count == 0 || p2.Count == 0) continue;
                var o = schijf.Overlopen.FirstOrDefault(x => (x.A1 == a1 && x.A2 == a2) || (x.A1 == a2 && x.A2 == a1));
                if (o is null) { schijf.Overlopen.Add(o = new Ervaring668.Overloop { A1 = a1, S1 = s1, A2 = a2, S2 = s2 }); veranderd = true; }
                var (q1, q2) = o.A1 == a1 ? (p1, p2) : (p2, p1);
                foreach (var p in q1) if (!o.Buren1.Contains(p)) { o.Buren1.Add(p); veranderd = true; }
                foreach (var p in q2) if (!o.Buren2.Contains(p)) { o.Buren2.Add(p); veranderd = true; }
                if (!uitErvaring && _ervaringToegepast668.Add("K" + e)) { o.Keer++; veranderd = true; }
            }
            foreach (var f in _k.Stoorders653)
            {
                var s = schijf.Stoorders.FirstOrDefault(x => x.Feit == f);
                if (s is null) { schijf.Stoorders.Add(s = new Ervaring668.Stoorder { Feit = f }); veranderd = true; }
                if (!_ervaringToegepast668.Contains(f) && _ervaringToegepast668.Add("K" + f)) { s.Keer++; veranderd = true; }
            }
            if (!veranderd) return;
            schijf.Bijgewerkt = DateTime.Now;
            File.WriteAllText(_ervaringPad668 + ".tmp", JsonSerializer.Serialize(schijf, new JsonSerializerOptions { WriteIndented = true }));
            File.Move(_ervaringPad668 + ".tmp", _ervaringPad668, true);
        }
        catch (Exception ex) { _log.Info($"Ervaring bewaren lukte niet: {ex.Message} (BUG #668)."); }
    }

    /// <summary>STUUR.txt "ERVARING WEG": het ervaringsbestand leegmaken (bijv. na een verbouwing van de baan).</summary>
    private string WisErvaring668()
    {
        var pad = _ervaringPad668 ?? ErvaringPad668();
        if (pad is null) return "geen ervaringsbestand";
        try { if (File.Exists(pad)) File.Move(pad, pad + $".weg_{DateTime.Now:yyyyMMdd_HHmmss}", true); } catch (Exception ex) { return "fout: " + ex.Message; }
        _ervaring668 = new();
        return "ervaringsbestand gewist (bewaard als .weg_...), deze verkenning begint met lege ervaring";
    }
}
