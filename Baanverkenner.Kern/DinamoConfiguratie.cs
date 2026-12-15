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
/// BUG #531: ook de instellingen IN de modules (TM-H/TM44: 12 parameters; PM32: pulstijden en schakelstroom), met de subsysteemcommando's die
/// DinamoConfig gebruikt (afgeleid uit Marco's Wireshark-opname van 13-12, niet uit een specificatie). OC32 nog niet.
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
        foreach (var v in CvVerzoeken(0)) yield return v;   // eerst alleen CV 0: de RM-C 1.30A antwoordt hier niet op (#531)
    }

    /// <summary>Verzoeken voor de actieve en opgeslagen waarde van één configuratievariabele van de centrale.</summary>
    public static IEnumerable<byte[]> CvVerzoeken(int cv)
    {
        yield return new byte[] { 0x01, 0x0E, (byte)((cv & 0x07) << 4), (byte)(((cv >> 3) & 0x07) << 4) };   // actieve waarde
        yield return new byte[] { 0x01, 0x0F, (byte)((cv & 0x07) << 4), (byte)(((cv >> 3) & 0x07) << 4) };   // opgeslagen waarde
    }

    /// <summary>
    /// WAT (BUG #531): de verzoeken om de instellingen IN de gevonden modules op te vragen, precies zoals DinamoConfig dat doet (Wireshark-opname
    /// van Marco, 13-12, "Get Configuration" op de tabbladen TMxx en PM32). Het zijn subsysteemcommando's (0000000)(TTYYYYY)(...):
    /// - TM-H/TM44: (0001000)(nn) met nn = parameter 1..12, +64 voor de opgeslagen (permanente) waarde. Antwoord (0001010)(nn)(waarde).
    /// - PM32: (0110000) = standaard pulstijd; (0110000)(apparaat) = pulstijd per magneetartikel; (0111000)(apparaat) = schakelstroom per
    ///   magneetartikel; +64 (0x40) voor de opgeslagen waarde. Antwoord: hetzelfde commando +1 (standaardtijd) of +2 (per apparaat).
    /// </summary>
    public IEnumerable<byte[]> ModuleVerzoeken()
    {
        foreach (var m in Gevonden.ToList())
        {
            byte adres = (byte)((m.TT << 5) | m.Index);
            if (m.TT is 0 or 1)
            {
                for (int nn = 1; nn <= 12; nn++) yield return new byte[] { 0x00, adres, 0x08, (byte)nn };
                for (int nn = 1; nn <= 12; nn++) yield return new byte[] { 0x00, adres, 0x08, (byte)(0x40 | nn) };
            }
            else if (m.TT == 2)
            {
                foreach (byte basis in new byte[] { 0x30, 0x70 })
                {
                    yield return new byte[] { 0x00, adres, basis };
                    for (int d = 0; d < 64; d++) yield return new byte[] { 0x00, adres, basis, (byte)d };
                    for (int d = 0; d < 64; d++) yield return new byte[] { 0x00, adres, (byte)(basis | 0x08), (byte)d };
                }
            }
        }
    }

    /// <summary>BUG #531: instellingen per module: (TT, adres) -> (parameter, opgeslagen?) -> waarde.</summary>
    public readonly Dictionary<(int TT, int Index), Dictionary<(int Param, bool Opgeslagen), int>> TmInstellingen = new();
    /// <summary>BUG #531: PM32: standaard pulstijd (actief/opgeslagen) en per magneetartikel pulstijd en schakelstroom.</summary>
    public readonly Dictionary<int, Pm32Config> Pm32 = new();
    public sealed class Pm32Config
    {
        public int? StandaardTijd, StandaardTijdOpgeslagen;
        public readonly int?[] Tijd = new int?[64], TijdOpgeslagen = new int?[64], Stroom = new int?[64], StroomOpgeslagen = new int?[64];
    }

    /// <summary>WAT (BUG #531): verwerkt een subsysteemantwoord (databytes beginnend met 0000000).</summary>
    private bool VerwerkSubsysteem(byte[] p)
    {
        if (p.Length < 3) return false;
        int tt = (p[1] >> 5) & 0x03, y = p[1] & 0x1F;
        if (tt is 0 or 1 && p.Length >= 5 && p[2] == 0x0A)
        {
            if (!TmInstellingen.TryGetValue((tt, y), out var d)) TmInstellingen[(tt, y)] = d = new();
            d[(p[3] & 0x3F, (p[3] & 0x40) != 0)] = p[4];
            return true;
        }
        if (tt == 2)
        {
            if (!Pm32.TryGetValue(y, out var c)) Pm32[y] = c = new Pm32Config();
            bool opg = (p[2] & 0x40) != 0;
            int cmd = p[2] & 0x3F;
            if (cmd == 0x31 && p.Length >= 4) { if (opg) c.StandaardTijdOpgeslagen = p[3]; else c.StandaardTijd = p[3]; return true; }
            if ((cmd == 0x32 || cmd == 0x3A) && p.Length >= 5 && p[3] < 64)
            {
                var doel = cmd == 0x32 ? (opg ? c.TijdOpgeslagen : c.Tijd) : (opg ? c.StroomOpgeslagen : c.Stroom);
                doel[p[3]] = p[4];
                return true;
            }
        }
        return false;
    }

    /// <summary>Namen van de 12 TM-parameters, in de volgorde van het tabblad TMxx in DinamoConfig (afgeleid, niet uit een specificatie).</summary>
    public static readonly string[] TmParamNamen =
    {
        "", "HFI-niveau (0..15)", "Alarmvertraging aan", "Alarmvertraging uit", "Schakelaarvertraging aan (bank 0)", "Schakelaarvertraging uit (bank 0)",
        "Schakelaarvertraging aan (bank 1)", "Schakelaarvertraging uit (bank 1)", "DC-shift", "PWM-multiplier", "OCD-mode", "Master/slave", "Power CTL (TM-H)"
    };

    /// <summary>Uitleg bij een TM-waarde waar die zeker is.</summary>
    public static string TmUitleg(int param, int waarde) => param switch
    {
        9 => $"{waarde * 80} Hz",
        11 => waarde switch { 0 => "Auto", 1 => "Master", 2 => "Slave", _ => "" },
        _ => ""
    };

    /// <summary>WAT: verwerkt één antwoord (databytes, beginnend met 0000001). Geeft true als het herkend is.</summary>
    public bool Verwerk(byte[] p)
    {
        lock (this) return VerwerkOnveilig(p);
    }

    private bool VerwerkOnveilig(byte[] p)
    {
        if (p.Length >= 3 && p[0] == 0x00) { if (VerwerkSubsysteem(p)) return true; Onbekend.Add(string.Join(" ", p.Select(b => b.ToString("X2")))); return false; }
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

        // BUG #531: instellingen in de modules zelf
        foreach (var ((tt, idx), tmd) in TmInstellingen.OrderBy(k => k.Key))
        {
            string naam = Subsystemen.TryGetValue((tt, idx), out var sub) ? SubsysteemNaam(sub) : "TM-module";
            sb.Append($"<h2>Instellingen {E(naam)} adres {idx}</h2><table><tr><th>#</th><th>Instelling</th><th>Actief</th><th>Opgeslagen (permanent)</th><th>Uitleg</th></tr>");
            for (int nn = 1; nn <= 12; nn++)
            {
                tmd.TryGetValue((nn, false), out int a0); bool ha = tmd.ContainsKey((nn, false));
                tmd.TryGetValue((nn, true), out int o0); bool ho = tmd.ContainsKey((nn, true));
                bool anders = ha && ho && a0 != o0;
                string uitleg = string.Join(" / ", new[] { ha ? TmUitleg(nn, a0) : "", ho && anders ? "opgeslagen: " + TmUitleg(nn, o0) : "" }.Where(x => x.Length > 0 && !x.EndsWith(": ")));
                sb.Append($"<tr{(anders ? " class=\"let\"" : "")}><td>{nn}</td><td>{E(TmParamNamen[nn])}</td><td>{(ha ? a0.ToString() : "–")}</td><td>{(ho ? o0.ToString() : "–")}</td><td>{E(uitleg)}</td></tr>");
            }
            sb.Append("</table>");
        }
        if (TmInstellingen.Count > 0)
            sb.Append("<p class=\"klein\">De namen van de instellingen volgen de volgorde van het tabblad TMxx in DinamoConfig (afgeleid uit de opname, niet uit een specificatie). ")
              .Append("Zeker: master/slave (0 = Auto, 1 = Master, 2 = Slave) en PWM-multiplier (x 80 Hz). Geel = actieve waarde wijkt af van de opgeslagen waarde. ")
              .Append("De vertragingen zijn in aantallen scans van de module.</p>");
        foreach (var (idx, c) in Pm32.OrderBy(k => k.Key))
        {
            static string Tijd(int? t) => t is int x ? (x == 0 ? "0 (niet ingesteld)" : $"{x} ({x * 1000 / 60} ms)") : "–";
            sb.Append($"<h2>Instellingen PM32 adres {idx}</h2><table>")
              .Append($"<tr><th>Standaard pulstijd actief</th><td>{Tijd(c.StandaardTijd)}</td></tr>")
              .Append($"<tr><th>Standaard pulstijd opgeslagen</th><td>{Tijd(c.StandaardTijdOpgeslagen)}</td></tr></table>");
            var afwijkend = Enumerable.Range(0, 64).Where(i => (c.Tijd[i] ?? 0) != 0 || (c.TijdOpgeslagen[i] ?? 0) != 0 || (c.Stroom[i] ?? 0) != 0 || (c.StroomOpgeslagen[i] ?? 0) != 0).ToList();
            int beantwoord = Enumerable.Range(0, 64).Count(i => c.Tijd[i] != null);
            if (afwijkend.Count == 0)
                sb.Append($"<p>Magneetartikelen 0 t/m 63: geen eigen pulstijd en geen afwijkende schakelstroom ingesteld (alle waarden 0 = standaardtijd en normale stroom; {beantwoord} van 64 beantwoord).</p>");
            else
            {
                sb.Append("<table><tr><th>Magneetartikel</th><th>Pulstijd actief</th><th>Pulstijd opgeslagen</th><th>Stroom actief</th><th>Stroom opgeslagen</th></tr>");
                foreach (int i in afwijkend)
                    sb.Append($"<tr><td>{i}</td><td>{Tijd(c.Tijd[i])}</td><td>{Tijd(c.TijdOpgeslagen[i])}</td><td>{c.Stroom[i]?.ToString() ?? "–"}</td><td>{c.StroomOpgeslagen[i]?.ToString() ?? "–"}</td></tr>");
                sb.Append("</table><p class=\"klein\">Stroom 0 = normaal; de andere waarden (laag/hoog/onbegrensd) zijn nog niet uit een opname bevestigd.</p>");
            }
        }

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

        sb.Append("<h2>Wat hier (nog) niet in staat</h2><p>De configuratie van OC32-modules (niet aanwezig in het systeem op 13-12, en niet opgenomen).</p>");
        if (Onbekend.Count > 0)
            sb.Append("<h2>Niet herkende antwoorden</h2><p class=\"klein\">").Append(E(string.Join(" | ", Onbekend))).Append("</p>");
        sb.Append("</body></html>");
        return sb.ToString();
    }

    /// <summary>
    /// WAT (BUG #549): wat de gevonden hardware kan aansturen, als voorstel voor de instellingen van een nieuwe verkenning:
    /// - TM-H op adres a: Dinamo-blokken a*8+1 t/m a*8+8 (bij Power CTL = dubbel vermogen maar 4 blokken: a*8+1 t/m a*8+4);
    ///   TM44 primary (subadres 0): a*8+1 t/m a*8+4, secondary (subadres 1): a*8+5 t/m a*8+8.
    /// - Bezetmelders van een TM-module op adres a: a*128+1 t/m a*128+32 (8 blokken x 4 secties; elke module heeft 128 schakelaaradressen, #552).
    /// - PM32 op adres i: wisseladressen i*64+1 t/m i*64+32 (64 adressen per PM32 in het Dinamo-protocol, waarvan 32 wissels).
    /// WAAROM (Marco 15-12): "bij een nieuwe verkenning eerst de hardware bepalen/uitlezen en dan zelf de aantallen secties, blokken en wissels
    /// invullen". De nummering is afgeleid uit de Dinamo-specificatie (128 blokken, 11-bits schakelaaradres, 9-bits uitgangsadres, 8 PM32's) en past
    /// bij Marco's Miniworld-baan (3 TM-H: blok 9 en melder 129 horen bij TM-H 1). Het blijft een VOORSTEL: in het scherm aan te passen.
    /// </summary>
    public sealed record Capaciteit549(string Blokken, int AantalBlokken, int HoogsteMelder, int WisselVan, int WisselTot, List<string> Uitleg);

    public Capaciteit549? BepaalCapaciteit549()
    {
        var blokken = new SortedSet<int>();
        var uitleg = new List<string>();
        int hoogsteMelder = 0, wisselVan = int.MaxValue, wisselTot = 0;
        foreach (var m in Gevonden.ToList())
        {
            int a = m.Index;
            if (m.TT is 0 or 1 && m.Type is 0 or 1)
            {
                int van, tot;
                if (m.Type == 0)   // TM-H
                {
                    bool dubbel = TmInstellingen.TryGetValue((m.TT, a), out var inst) && inst.TryGetValue((12, false), out int pc) && pc != 0;
                    van = a * 8 + 1; tot = a * 8 + (dubbel ? 4 : 8);
                    uitleg.Add($"{SubsysteemNaam(m)} adres {a}: blok {van}-{tot}{(dubbel ? " (dubbel vermogen)" : "")}, melders {a * 128 + 1}-{a * 128 + 32}");
                }
                else
                {
                    van = a * 8 + (m.TT == 1 ? 1 : 5); tot = van + 3;
                    uitleg.Add($"{SubsysteemNaam(m)} adres {a}: blok {van}-{tot}, melders {a * 128 + 1}-{a * 128 + 32}");
                }
                for (int b = van; b <= tot; b++) blokken.Add(b);
                hoogsteMelder = Math.Max(hoogsteMelder, a * 128 + 32);   // BUG #552: 8 blokken x 4 secties = 32 per module
            }
            else if (m.TT == 2)
            {
                int van = m.Index * 64 + 1, tot = m.Index * 64 + 32;
                wisselVan = Math.Min(wisselVan, van); wisselTot = Math.Max(wisselTot, tot);
                uitleg.Add($"{SubsysteemNaam(m)} adres {m.Index}: wisseladressen {van}-{tot}");
            }
            else uitleg.Add($"{SubsysteemNaam(m)} adres {m.Index}: geen blokken/melders/wissels afgeleid");
        }
        if (blokken.Count == 0 && wisselTot == 0) return null;
        // aaneengesloten reeksen als tekst ("1-8,17-20")
        var delen = new List<string>();
        int? begin = null, vorige = null;
        foreach (var b in blokken.Append(int.MaxValue))
        {
            if (begin is null) { begin = vorige = b; continue; }
            if (b == vorige + 1) { vorige = b; continue; }
            delen.Add(begin == vorige ? $"{begin}" : $"{begin}-{vorige}");
            begin = vorige = b;
        }
        return new Capaciteit549(string.Join(",", delen), blokken.Count, hoogsteMelder, wisselTot == 0 ? 0 : wisselVan, wisselTot, uitleg);
    }

    /// <summary>WAT (BUG #549): snel alleen de modules uitlezen (centrale, subsysteeminfo en Power CTL van de TM-H's), ~20 s, voor het voorstel
    /// van <see cref="BepaalCapaciteit549"/>. Alleen leescommando's.</summary>
    public async Task LeesModulesAsync(Func<byte[], bool> stuur, IProgress<string>? voortgang = null, int pauzeMs = 120, CancellationToken stop = default)
    {
        var lijst = new List<byte[]> { new byte[] { 0x01, 0x02 }, new byte[] { 0x01, 0x0A } };
        for (int tt = 0; tt < 4; tt++)
            for (int y = 0; y < 32; y++) lijst.Add(new byte[] { 0x01, 0x0B, (byte)((tt << 5) | y) });
        for (int i = 0; i < lijst.Count; i++)
        {
            stop.ThrowIfCancellationRequested();
            stuur(lijst[i]);
            if (i % 16 == 0) voortgang?.Report($"Hardware bepalen: {i}/{lijst.Count} modules gevraagd…");
            await Task.Delay(pauzeMs, stop);
        }
        await Task.Delay(1500, stop);
        List<byte[]> power;
        lock (this) power = Gevonden.Where(m => m.TT == 1 && m.Type == 0).Select(m => new byte[] { 0x00, (byte)((m.TT << 5) | m.Index), 0x08, 12 }).ToList();
        foreach (var v in power) { stuur(v); await Task.Delay(pauzeMs, stop); }
        await Task.Delay(1200, stop);
    }

    /// <summary>WAT: leest alles uit via de meegegeven verzendfunctie, met een pauze tussen de verzoeken zodat de gewone communicatie
    /// (bezetmeldingen, keepalive) gewoon doorloopt. Na het laatste verzoek nog even wachten op late antwoorden.</summary>
    public async Task LeesAsync(Func<byte[], bool> stuur, IProgress<string>? voortgang = null, int pauzeMs = 250, CancellationToken stop = default)
    {
        // Fase 1: centrale, modules en CV 0. Fase 2 (BUG #531): de overige CV's (alleen als CV 0 beantwoord is) en de instellingen in elke
        // gevonden module (TM-H/TM44 en PM32), zoals DinamoConfig met "Get Configuration" doet.
        async Task Stuur(List<byte[]> lijst, string fase)
        {
            for (int i = 0; i < lijst.Count; i++)
            {
                stop.ThrowIfCancellationRequested();
                stuur(lijst[i]);
                if (i % 10 == 0) voortgang?.Report($"Dinamo-configuratie uitlezen ({fase}): {i}/{lijst.Count} verzoeken verstuurd…");
                await Task.Delay(pauzeMs, stop);
            }
            await Task.Delay(1500, stop);
        }
        await Stuur(Verzoeken().ToList(), "centrale en modules");
        List<byte[]> fase2;
        lock (this)
        {
            fase2 = new List<byte[]>();
            if (CvActief[0] != null || CvOpgeslagen[0] != null)
                for (int cv = 1; cv < 64; cv++) fase2.AddRange(CvVerzoeken(cv));
            fase2.AddRange(ModuleVerzoeken());
        }
        await Stuur(fase2, "instellingen per module");
        voortgang?.Report("Wachten op de laatste antwoorden…");
        await Task.Delay(2000, stop);
        lock (this) voortgang?.Report($"Klaar: {Gevonden.Count()} module(s) gevonden, instellingen van {TmInstellingen.Count + Pm32.Count} module(s) gelezen.");
    }
}
