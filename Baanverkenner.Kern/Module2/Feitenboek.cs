using System.Text;

namespace Baanverkenner.Kern;

/// <summary>
/// WAT (BUG #654): maakt het "feitenboek": alles wat de verkenner over de baan weet, in gewone taal en op één plek. Welke wissels gevonden zijn
/// (waar ze liggen en welke stand waarheen gaat), waar de loc na dezelfde melder in dezelfde richting op verschillende melders uitkwam (daar ligt een
/// wissel, met de wisselstanden van elke keer), welke wissels samen moeten (overloop), welke kortsluitingen al verklaard zijn, waar het spoor doodloopt,
/// waar de loc niet wegkwam, en de laatste wisselcommando's.
/// WAAROM (Marco 24-12: "jouw logica kan ik als mens nog steeds niet begrijpen"; "sla vooral wisselstanden op en waar ze in de baan zitten"): het logboek
/// is per rit; de feiten zaten verspreid in de voortgang en waren niet te lezen. Het feitenboek komt elke 10 minuten mee met de tussenstand.
/// </summary>
public static class Feitenboek
{
    public static string Maak(Kennis2 k, Baankaart kaart, DateTime nu)
    {
        var sb = new StringBuilder();
        // BUG #671 (Marco 26-12: "er worden heel veel wissels genoemd waarvan de wissel fysiek niet bestaat"): alleen de wissels die de verkenner echt
        // gevonden heeft (bewezen invloed); de andere adressen kregen alleen commando's (bijv. alle adressen tegelijk om een klem op te lossen, #649).
        var gevonden671 = k.Relevant.Values.SelectMany(l => l).ToHashSet();
        string Afb(IEnumerable<int> stand) { var l = stand.Where(gevonden671.Contains).OrderBy(x => x).ToList(); return l.Count == 0 ? "alle gevonden wissels rechtdoor" : "afbuigend: " + string.Join(", ", l); }
        string R(Richting r) => r.Tekst();
        sb.AppendLine("FEITENBOEK - wat de verkenner over de baan weet (BUG #654)");
        sb.AppendLine($"Gemaakt: {nu:yyyy-MM-dd HH:mm:ss}. Startmelder: {kaart.StartMelder}. De loc staat op melder {k.LocMelder}" + (k.LocVia > 0 ? $" (kwam van {k.LocVia}, {R(k.LocRichting)})" : "") + ".");
        sb.AppendLine($"Ritten: {k.Ritten}, kortsluitingen: {k.Kortsluitingen}, proeven: {k.Experimenten}. Melders: {string.Join(", ", kaart.Melders.Select(m => m.Nummer).OrderBy(x => x))}.");
        sb.AppendLine("(Richtingen zijn die van de testloc. 'Afbuigend'/'rechtdoor' zijn de commando's naar Dinamo.)");
        sb.AppendLine();

        sb.AppendLine("1. GEVONDEN WISSELS (adres, waar, welke stand gaat waarheen)");
        if (k.Vondsten.Count == 0) sb.AppendLine("   nog geen");
        foreach (var v in k.Vondsten.OrderBy(v => v.Adres).ThenBy(v => v.Tijd))
            sb.AppendLine($"   Wissel {v.Adres,-3} na melder {v.Melder} ({R(v.Richting)}{(v.Via > 0 ? $", vanaf {v.Via}" : "")}): rechtdoor -> {Uit(v.Rechtdoor)}, afbuigend -> {Uit(v.Afbuigend)}   [gevonden {v.Tijd:HH:mm}]");
        sb.AppendLine();

        sb.AppendLine("2. SPLITSINGEN: na dezelfde melder in dezelfde richting verschillende uitkomsten (daar ligt een wissel)");
        var groepen = k.Stappen.Where(x => !x.Afgeleid).GroupBy(x => (x.Melder, x.Richting)).Where(g => g.Select(x => x.Uitkomst).Distinct().Count() >= 2).OrderBy(g => g.Key.Melder);
        bool een = false;
        foreach (var g in groepen)
        {
            een = true;
            sb.AppendLine($"   Na melder {g.Key.Melder} ({R(g.Key.Richting)}):");
            foreach (var u in g.GroupBy(x => x.Uitkomst).OrderByDescending(u => u.Sum(x => x.Aantal)))
            {
                // per uitkomst: de wissels die bij ELKE waarneming afbuigend stonden (dat zijn de kandidaten voor die tak)
                var altijd = u.Select(x => (IEnumerable<int>)x.Stand).Aggregate((a, b) => a.Intersect(b)).Where(gevonden671.Contains).OrderBy(x => x).ToList();   // #671
                sb.AppendLine($"      -> {Uit(u.Key),-14} {u.Sum(x => x.Aantal),3}x; steeds afbuigend (gevonden wissels): {(altijd.Count == 0 ? "geen" : string.Join(", ", altijd))}; laatst {u.Max(x => x.Laatst):HH:mm} met {Afb(u.OrderByDescending(x => x.Laatst).First().Stand)}");
            }
        }
        if (!een) sb.AppendLine("   nog geen");
        sb.AppendLine();

        sb.AppendLine("3. WISSELS DIE SAMEN MOETEN (overloop, zelf geleerd, BUG #651)");
        if (k.Overloop651.Count == 0) sb.AppendLine("   nog geen");
        foreach (var e in k.Overloop651)
        {
            var d = e.Split('|');
            if (d.Length >= 4) sb.AppendLine($"   Wissel {d[0]} {(d[1] == "True" ? "afbuigend" : "rechtdoor")} hoort bij wissel {d[2]} {(d[3] == "True" ? "afbuigend" : "rechtdoor")} (en samen terug){(d.Length >= 5 ? $"  - bewijs: {d[4]}" : "")}");
        }
        sb.AppendLine();

        sb.AppendLine("3b. BIJZONDERE SPOOROBJECTEN (overloop, Engelse wissel, kruising, wissel, stootjuk)");
        var bz = OvergangenTabel.Bijzonder(k, kaart.KruisMotoren);
        if (bz.Count == 0) sb.AppendLine("   nog geen");
        foreach (var b in bz) sb.AppendLine("   " + b);
        sb.AppendLine();

        sb.AppendLine("4. VERKLAARDE KORTSLUITINGEN");
        foreach (var po in k.ProefOplossingen.OrderBy(x => x))
        {
            var d = po.Split('|');
            if (d.Length == 4) sb.AppendLine($"   Na melder {d[0]} ({(d[1] == "Vooruit" ? "vooruit" : "achteruit")}): wissel {d[2]} {(d[3] == "True" ? "afbuigend" : "rechtdoor")} hief de kortsluiting op (kortsluitproef).");
        }
        foreach (var f in k.Stoorders653.OrderBy(x => x))
        {
            var d = f.Split('|');
            if (d.Length == 4) sb.AppendLine($"   Na melder {d[0]} ({(d[1] == "Vooruit" ? "vooruit" : "achteruit")}): wissel {d[2]} {(d[3] == "True" ? "rechtdoor" : "afbuigend")} geeft kortsluiting (vast feit, BUG #653).");
        }
        if (k.ProefOplossingen.Count == 0 && k.Stoorders653.Count == 0) sb.AppendLine("   nog geen");
        sb.AppendLine();

        sb.AppendLine("5. DOODLOPEND SPOOR (stootjuk) EN PLEKKEN WAAR DE LOC NIET WEGKWAM");
        var dood = k.Stappen.Where(x => x.Uitkomst == StapUitkomst.Doodlopend).Select(x => $"na melder {x.Melder} ({R(x.Richting)})").Distinct().ToList();
        sb.AppendLine("   Doodlopend: " + (dood.Count == 0 ? "geen" : string.Join("; ", dood)));
        sb.AppendLine("   Niet weg (vuil/slecht contact, BUG #650): " + (k.NietWeg650.Count == 0 ? "geen" : string.Join("; ", k.NietWeg650.Select(kv => $"melder {kv.Key.Split('|')[0]} {kv.Key.Split('|')[1].ToLowerInvariant()} {kv.Value}x"))));
        sb.AppendLine();

        sb.AppendLine("6. BEWEZEN STAPPEN (melder -> volgende melder, aantal keer gereden)");
        foreach (var g in k.Stappen.Where(x => !x.Afgeleid && x.Uitkomst > 0).GroupBy(x => (x.Melder, x.Richting, x.Uitkomst)).OrderBy(g => g.Key.Melder).ThenBy(g => g.Key.Richting))
            sb.AppendLine($"   {g.Key.Melder,4} -> {g.Key.Uitkomst,-4} ({R(g.Key.Richting)}) {g.Sum(x => x.Aantal)}x");
        sb.AppendLine();

        sb.AppendLine("7. LAATSTE WISSELCOMMANDO'S (tijd, adres, stand, loc op melder, fase)");
        foreach (var e in k.WisselHistorie654.TakeLast(60))
        {
            var d = e.Split('|');
            if (d.Length >= 4) sb.AppendLine($"   {d[0]}  wissel {d[1],-3} {(d[2] == "True" ? "afbuigend" : "rechtdoor"),-10} loc op {d[3]}{(d.Length >= 5 ? "  (" + d[4] + ")" : "")}");
        }
        return sb.ToString();

        static string Uit(int? u) => u is null ? "nog niet gereden" : StapUitkomst.Tekst(u.Value);
    }
}
