using System.Net;
using System.Text;

namespace Baanverkenner.Kern;

/// <summary>
/// WAT (BUG #529): leest ALLEEN-LEZEN de configuratie van het Dinamo-systeem uit en maakt er een rapport van: protocolversie, type en firmware van
/// de centrale (RM-U/RM-C/UCCI), welke subsystemen er zijn (TM44/TM-H/UCCI-s, PM32, OC32) met status en firmware, de stand van de dipswitches, de
/// piekbelasting, de opties en alle 64 configuratievariabelen (actief en opgeslagen).
/// WAAROM (Marco 13-12): "een volledige configuratie van mijn Dinamo systeem, met alle settings en welke hardware er in gebruik is ... ik wil
/// alleen ALLE settings van alle hardware uitlezen" (zoals de Status- en "Get Config"-knoppen van DinamoConfig, maar zonder iets in te stellen).
/// Bron: Dinamo Interface Specificatie 3.2, §3.1 Systeemcommando's. Alleen opvraag-commando's worden verstuurd (DinamoHardware.StuurLeesverzoek529
/// weigert al het andere).
/// Niet uit te lezen met deze specificatie: de instellingen IN de modules zelf (TM44/TM-H: HFI, alarm- en schakelaarvertraging, PWM, OCD, master/
/// slave; PM32: pulstijden en stroom; OC32-configuratie). Daarvoor zijn de eigen protocollen van die modules nodig (subsysteemcommando's).
/// </summary>
public sealed class DinamoConfiguratie
{
    public string? ProtocolVersie;
    public int? SysteemType;
    public string? SysteemVersie;
    public int? Dipswitches;            // bits s1..s4, 1 = uit
    public int? Restcapaciteit;
    public int? TmActief, TmFout, TmIsTmcc;   // bits per TM-H/TMCC 0..15
    public int? Pm32Actief;             // bits per PM32 0..7
    public int? Opties;
    /// <summary>BUG #530: antwoord op systeeminfo type 31 (niet in de specificatie; DinamoConfig vraagt dit bij "Status" en toont een licentiecode).</summary>
    public int? Licentie;
    public readonly int?[] CvActief = new int?[64];
    public readonly int?[] CvOpgeslagen = new int?[64];
    public readonly SortedDictionary<(int TT, int Index), Subsysteem> Subsystemen = new();
    public readonly List<string> Onbekend = new();
    public DateTime Tijd = DateTime.Now;

    public sealed record Subsysteem(int TT, int Index, bool Fout, bool Idle, bool Actief, int Type, string Versie);

    /// <summary>De opvraag-commando's, in de volgorde waarin ze verstuurd worden.</summary>
    public static IEnumerable<byte[]> Verzoeken()
    {
        yield return new byte[] { 0x01, 0x02 };                 // protocolversie
        yield return new byte[] { 0x01, 0x0A };                 // systeemversie (type centrale + firmware)
        foreach (byte t in new byte[] { 0, 1, 2, 3, 4, 6, 31 }) yield return new byte[] { 0x01, 0x03, t };   // systeeminfo (niet 127: dat wist de piek; 31 = wat DinamoConfig vraagt, #530)
        yield return new byte[] { 0x01, 0x0D };                 // opties
        for (int tt = 0; tt < 4; tt++)
            for (int y = 0; y < 32; y++) yield return new byte[] { 0x01, 0x0B, (byte)((tt << 5) | y) };   // subsysteeminfo
        for (int cv = 0; cv < 64; cv++)
        {
            yield return new byte[] { 0x01, 0x0E, (byte)((cv & 0x07) << 4), (byte)(((cv >> 3) & 0x07) << 4) };   // actieve waarde
            yield return new byte[] { 0x01, 0x0F, (byte)((cv & 0x07) << 4), (byte)(((cv >> 3) & 0x07) << 4) };   // opgeslagen waarde
        }
    }

    /// <summary>WAT: verwerkt één antwoord (databytes, beginnend met 0000001). Geeft true als het herkend is.</summary>
    public bool Verwerk(byte[] p)
    {
        if (p.Length < 2 || p[0] != 0x01) return false;
        switch (p[1])
        {
            case 0x02 when p.Length >= 4:
                ProtocolVersie = Versie(p[2], p[3], hoofdletter: false);
                return true;
            case 0x0A when p.Length >= 5:
                SysteemType = p[2];
                SysteemVersie = Versie(p[3], p[4], hoofdletter: true);
                return true;
            case 0x03 when p.Length >= 3:
                return VerwerkSysteemInfo(p);
            case 0x0D when p.Length >= 3:
                Opties = p[2];
                return true;
            case 0x0B when p.Length >= 6:
            {
                int tt = (p[2] >> 5) & 0x03, y = p[2] & 0x1F;
                // BUG #530 (Wireshark-opname van DinamoConfig, 13-12): de RM-C zet soms bit 6 (buiten de specificatie, wisselt per antwoord): negeren.
                // Lege adressen op kanaal 1 komen terug als "idle" met versie 0.00; die tellen niet als gevonden module (zie Gevonden).
                Subsystemen[(tt, y)] = new Subsysteem(tt, y, (p[3] & 0x20) != 0, (p[3] & 0x10) != 0, (p[3] & 0x08) != 0, p[3] & 0x07,
                    (p[4] | p[5]) == 0 ? "" : Versie(p[4], p[5], hoofdletter: true));
                return true;
            }
            case 0x0E or 0x0F when p.Length >= 4:
            {
                int cv = ((p[2] >> 4) & 0x07) | (((p[3] >> 4) & 0x07) << 3);
                int waarde = (p[2] & 0x0F) | ((p[3] & 0x0F) << 4);
                (p[1] == 0x0E ? CvActief : CvOpgeslagen)[cv] = waarde;
                return true;
            }
        }
        Onbekend.Add(string.Join(" ", p.Select(b => b.ToString("X2"))));
        return false;
    }

    private bool VerwerkSysteemInfo(byte[] p)
    {
        // Type 0: (0000 s4 s3 s2 s1); type 1: (0010000)(cap); typen 2/3/4: 4 bytes met prefix 010/011/100; type 6: 2 bytes met prefix 110.
        if (p.Length == 3 && (p[2] & 0x70) == 0) { Dipswitches = p[2] & 0x0F; return true; }
        if (p.Length >= 4 && p[2] == 0x10) { Restcapaciteit = p[3]; return true; }
        if (p.Length >= 4 && p[2] == 0x1F) { Licentie = p[3]; return true; }   // BUG #530: type 31, niet in de specificatie (DinamoConfig vraagt het bij Status)
        int prefix = (p[2] >> 4) & 0x07;
        int bits = 0;
        for (int k = 2; k < p.Length; k++) bits |= (p[k] & 0x0F) << (4 * (k - 2));
        switch (prefix)
        {
            case 0b010: TmActief = bits; return true;
            case 0b011: TmFout = bits; return true;
            case 0b100: TmIsTmcc = bits; return true;
            case 0b110: Pm32Actief = bits; return true;
        }
        Onbekend.Add(string.Join(" ", p.Select(b => b.ToString("X2"))));
        return false;
    }

    /// <summary>Versie uit (0MMMmmm)(0sssbbb): bv. 3.12a. bbb = bugfix-letter (1 = a).</summary>
    public static string Versie(byte a, byte b, bool hoofdletter)
    {
        int major = (a >> 3) & 0x07, minor = a & 0x07, sub = (b >> 3) & 0x07, fix = b & 0x07;
        string letter = fix == 0 ? "" : ((char)((hoofdletter ? 'A' : 'a') + fix - 1)).ToString();
        return $"{major}.{minor}{sub}{letter}";
    }

    public static string SysteemTypeNaam(int? t) => t switch
    {
        1 => "RM-H", 2 => "RM-U", 3 => "RM-C", 10 => "UCCI of UCCI/E", null => "geen antwoord", _ => $"onbekend type {t}"
    };

    public static string SubsysteemNaam(Subsysteem s) => s.TT switch
    {
        0 or 1 => s.Type switch { 0 => "TM-H", 1 => s.TT == 0 ? "TM44 (subadres 1, secondary)" : "TM44 (subadres 0, primary)", 2 => "UCCI-s", _ => $"TM-familie type {s.Type}" },
        2 => s.Type == 0 ? "PM32" : $"PM32-familie type {s.Type}",
        _ => s.Type == 0 ? "OC32" : $"OC32-familie type {s.Type}",
    };

    private static string Status(Subsysteem s)
    {
        var d = new List<string>();
        if (s.Actief) d.Add("actief (gevonden bij opstarten)");
        if (s.Idle) d.Add("idle (gevonden bij opstarten, nu offline)");
        if (s.Fout) d.Add(s.TT == 2 ? "hold" : "FOUT");
        return d.Count == 0 ? "niet gevonden" : string.Join(", ", d);
    }

    /// <summary>De gevonden modules (actief of idle).</summary>
    public IEnumerable<Subsysteem> Gevonden => Subsystemen.Values.Where(s => s.Actief || (s.Idle && s.Versie != ""));

    /// <summary>WAT: het rapport als HTML-pagina (afdrukbaar), in het Nederlands.</summary>
    public string MaakHtml()
    {
        static string E(string? s) => WebUtility.HtmlEncode(s ?? "");
        static string Bits(int? v, int n) => v is int x ? string.Join(", ", Enumerable.Range(0, n).Where(i => (x & (1 << i)) != 0)) is { Length: > 0 } l ? l : "geen" : "geen antwoord";
        var sb = new StringBuilder();
        sb.Append("<!doctype html><html lang=\"nl\"><head><meta charset=\"utf-8\"><title>Dinamo-configuratie</title><style>")
          .Append("body{font-family:Segoe UI,Arial,sans-serif;margin:24px;color:#222}h1{font-size:22px}h2{font-size:17px;margin-top:26px;border-bottom:1px solid #ccc}")
          .Append("table{border-collapse:collapse;margin:6px 0}td,th{border:1px solid #bbb;padding:3px 8px;font-size:13px;text-align:left}th{background:#eef}")
          .Append(".let{background:#fff4d6}.fout{color:#b00;font-weight:bold}.klein{color:#666;font-size:12px}@media print{button{display:none}}</style></head><body>")
          .Append("<button onclick=\"window.print()\">Afdrukken</button>")
          .Append($"<h1>Dinamo-configuratie</h1><p class=\"klein\">Uitgelezen op {Tijd:dd-MM-yyyy HH:mm:ss} met de Baanverkenner (alleen lezen, er is niets ingesteld).</p>");

        sb.Append("<h2>Centrale</h2><table>")
          .Append($"<tr><th>Type</th><td>{E(SysteemTypeNaam(SysteemType))}</td></tr>")
          .Append($"<tr><th>Firmware</th><td>{E(SysteemVersie ?? "geen antwoord")}</td></tr>")
          .Append($"<tr><th>Dinamo-protocol</th><td>{E(ProtocolVersie ?? "geen antwoord")}</td></tr>")
          .Append($"<tr><th>Dipswitches</th><td>{(Dipswitches is int d ? string.Join(", ", Enumerable.Range(0, 4).Select(i => $"S{i + 1} {((d & (1 << i)) != 0 ? "uit" : "aan")}")) : "geen antwoord")}</td></tr>")
          .Append($"<tr><th>Restcapaciteit bij piekbelasting</th><td>{(Restcapaciteit is int r ? $"{r} (0 = ooit volledig belast; maximaal 96 bij 22 MHz)" : "geen antwoord")}</td></tr>")
          .Append($"<tr><th>Licentiecode (systeeminfo 31)</th><td>{(Licentie?.ToString() ?? "geen antwoord")} <span class=\"klein\">(niet in de specificatie; volgens de DinamoConfig-handleiding is dit 1 voor hobbyisten en verenigingen)</span></td></tr>")
          .Append($"<tr><th>Opties</th><td>{(Opties is int opt ? $"{opt} (binair {Convert.ToString(opt, 2).PadLeft(7, '0')}; betekenis hangt af van type en firmware)" : "geen antwoord")}</td></tr>")
          .Append("</table>");

        sb.Append("<h2>Aangesloten modules</h2>");
        var gevonden = Gevonden.ToList();
        if (gevonden.Count == 0) sb.Append("<p>Geen modules gemeld (of de centrale ondersteunt het opvragen van subsysteeminfo niet; dat kan vanaf protocol 3.11).</p>");
        else
        {
            sb.Append("<table><tr><th>Module</th><th>Adres</th><th>Status</th><th>Firmware</th></tr>");
            foreach (var s in gevonden)
                sb.Append($"<tr><td>{E(SubsysteemNaam(s))}</td><td>{s.Index}</td><td{(s.Fout ? " class=\"fout\"" : "")}>{E(Status(s))}</td><td>{E(s.Versie)}</td></tr>");
            sb.Append("</table>");
        }
        sb.Append("<p class=\"klein\">Volgens de oudere systeeminfo: TM-H/TMCC actief: ").Append(E(Bits(TmActief, 16)))
          .Append("; met foutstatus: ").Append(E(Bits(TmFout, 16)))
          .Append("; daarvan TMCC: ").Append(E(Bits(TmIsTmcc, 16)))
          .Append("; PM32 actief: ").Append(E(Bits(Pm32Actief, 8))).Append(".</p>");

        sb.Append("<h2>Configuratievariabelen van de centrale (CV 0 t/m 63)</h2>")
          .Append("<p class=\"klein\">Hierin staan o.a. de instellingen die DinamoConfig op het tabblad RM-x toont (kanaalsnelheden, OM32-adressering, PM32 64 apparaten, vast DCC-adres 3). ")
          .Append("Welke CV welke instelling is, staat niet in de interfacespecificatie; daarom staan hier de ruwe waarden. Een streepje = de centrale gaf geen antwoord (ook DinamoConfig kreeg bij 'Get RM-x Config' op 13-12 geen antwoord van de RM-C 1.30A). Geel = actieve waarde wijkt af van de opgeslagen waarde (tijdelijk gewijzigd).</p>")
          .Append("<table><tr><th>CV</th><th>Actief</th><th>Opgeslagen</th><th>Binair (actief)</th></tr>");
        for (int cv = 0; cv < 64; cv++)
        {
            var a = CvActief[cv]; var o = CvOpgeslagen[cv];
            bool anders = a != null && o != null && a != o;
            sb.Append($"<tr{(anders ? " class=\"let\"" : "")}><td>{cv}</td><td>{(a?.ToString() ?? "–")}</td><td>{(o?.ToString() ?? "–")}</td><td>{(a is int x ? Convert.ToString(x, 2).PadLeft(8, '0') : "")}</td></tr>");
        }
        sb.Append("</table>");

        sb.Append("<h2>Wat hier (nog) niet in staat</h2><p>De instellingen die in de modules zelf staan: bij TM44/TM-H het HFI-niveau, de alarm- en schakelaarvertraging, DC-shift, ")
          .Append("PWM-multiplier, OCD-mode en master/slave; bij PM32 de pulstijden en de schakelstroom per magneetartikel; en de OC32-configuratie. Die worden met de eigen ")
          .Append("protocollen van die modules opgevraagd (TM44-interfacespecificatie, PM32- en OC32-handleiding), en die staan niet in de Dinamo Interface Specificatie 3.2.</p>");
        if (Onbekend.Count > 0)
            sb.Append("<h2>Niet herkende antwoorden</h2><p class=\"klein\">").Append(E(string.Join(" | ", Onbekend))).Append("</p>");
        sb.Append("</body></html>");
        return sb.ToString();
    }

    /// <summary>WAT: leest alles uit via de meegegeven verzendfunctie, met een pauze tussen de verzoeken zodat de gewone communicatie
    /// (bezetmeldingen, keepalive) gewoon doorloopt. Na het laatste verzoek nog even wachten op late antwoorden.</summary>
    public async Task LeesAsync(Func<byte[], bool> stuur, IProgress<string>? voortgang = null, int pauzeMs = 250, CancellationToken stop = default)
    {
        var lijst = Verzoeken().ToList();
        for (int i = 0; i < lijst.Count; i++)
        {
            stop.ThrowIfCancellationRequested();
            stuur(lijst[i]);
            if (i % 10 == 0) voortgang?.Report($"Dinamo-configuratie uitlezen: {i}/{lijst.Count} verzoeken verstuurd…");
            await Task.Delay(pauzeMs, stop);
        }
        voortgang?.Report("Wachten op de laatste antwoorden…");
        await Task.Delay(3000, stop);
        voortgang?.Report($"Klaar: {Gevonden.Count()} module(s) gevonden, {CvActief.Count(c => c != null)} van de 64 CV's beantwoord.");
    }
}
