using System.Windows;
using Baanverkenner.Kern;
using Baanverkenner.Kern.Tekening;
using Modeltreinbesturing.Model;

namespace Modeltreinbesturing;

/// <summary>
/// BUG #635 (Marco 23-12: "dit kan je er best bij maken, daarna kan je hem met de hand nog aanpassen"): maakt van een verkenning (baankaart) een
/// baantekening op een NIEUW tabblad van het baanontwerp, zodat de bestaande tekening blijft staan.
///
/// WAT: per melder een lijn (met een bezetmelder-symbool en het meldernummer erbij), per splitsing een wissel met het adres uit de verkenning (de poten
/// liggen vast aan de lijnen), en korte lijnen voor de verbindingen (wissel- en kruisingsstukken zonder melder). De vorm komt uit
/// <see cref="BaanTekeningOpzet"/> (berekend uit de rijtijden); de melder waar de loc bij de start stond (of een gekozen melder) komt linksonder.
/// WAAROM: het programma weet hoe alles aan elkaar zit, maar niet hoe de baan er echt uitziet. Dit geeft een begin dat Marco met de hand recht kan
/// zetten (lijnen verslepen, wissels draaien) en meteen kan gebruiken.
/// Wat niet vaststaat (welke poot rechtdoor is bij een van achteren gevonden wissel, een splitsing zonder bekend adres) staat in <see cref="Opmerkingen"/>.
/// </summary>
public static class BaanTekeningGenerator
{
    public sealed class Resultaat
    {
        public List<BaanSymbool> Symbolen { get; } = new();
        public List<string> Opmerkingen { get; } = new();
        /// <summary>Waar de blokken moeten komen (linkerbovenhoek van het bloksymbool, zoals BaanOntwerpBeheerder.PositieVanBlok).</summary>
        public List<(Blok Blok, Point Positie)> BlokPosities { get; } = new();
    }

    /// <summary>Maat van het bloksymbool en afstand van de blokankers tot het midden (zoals in BaanontwerpWindow: BlokGrootte 50, raster 16).</summary>
    private const double BlokGrootte = 50, BlokAnker = 16;

    /// <param name="blokken">De blokken van het project: een lijn wordt aan het blok gekoppeld waar die melder bij hoort (als dat bekend is).</param>
    /// <summary>Per wissel (index in de opzet) wat er anders moet dan de opzet zegt: poten verwisselen, omgekeerd bedraad, ander adres.</summary>
    private sealed record Aanpassing(bool PotenOm, bool Omgekeerd, int Adres);

    /// <param name="beoordeel">Optioneel: telt de problemen in een tekening (de tekeningcontrole #485 met de baankaart). Dan probeert de generator bij
    /// wissels waarvan het niet vaststaat (poten, omgekeerd bedraad, welk van de mogelijke adressen) de keuze die de minste problemen geeft.
    /// WAAROM: de verkenning weet bij een van achteren gevonden wissel of een kruiswissel niet altijd welke poot rechtdoor is of welke motor waar zit;
    /// de controle met de gereden routes weet dat wel (zelflerend, niets vast ingesteld).</param>
    public static Resultaat Maak(Baankaart kaart, int hoekMelder, int tabblad, IEnumerable<Blok> blokken, int eersteVolgnummer = 1,
        Func<Resultaat, int>? beoordeel = null, IEnumerable<Wissel>? bestaandeWissels = null)
    {
        var o = BaanTekeningOpzet.Maak(kaart, hoekMelder);
        var blokLijst0 = blokken.ToList();
        var bestaand = (bestaandeWissels ?? Enumerable.Empty<Wissel>()).Where(w => w.Adres > 0).GroupBy(w => w.Adres).ToDictionary(g => g.Key, g => g.First());
        var aanp = o.Wissels.Select(w => new Aanpassing(false, w.Adres > 0 && (kaart.OmgekeerdeWissels.Contains(w.Adres) || (bestaand.TryGetValue(w.Adres, out var bw) && bw.OmgekeerdePolariteit)), w.Adres)).ToArray();
        var beste = Bouw(kaart, o, aanp, tabblad, blokLijst0, eersteVolgnummer);
        if (beoordeel is null) return beste;
        int score = beoordeel(beste);
        for (int ronde = 0; ronde < 3 && score > 0; ronde++)
        {
            bool beter = false;
            for (int i = 0; i < aanp.Length && score > 0; i++)
            {
                // alle combinaties van: poten om, omgekeerd bedraad, een ander adres uit de lijst (geruild met de wissel die dat adres had, die desnoods
                // ook zijn poten om) - één stap tegelijk is soms niet genoeg (wissel 9: poten om én niet omgekeerd)
                var opties = new List<(Aanpassing Eigen, bool AnderPotenOm)>();
                foreach (var ad in new[] { aanp[i].Adres }.Concat(o.Wissels[i].Adressen.Where(a => a != aanp[i].Adres)))
                    foreach (bool po in new[] { false, true })
                        foreach (bool om in new[] { false, true })
                            foreach (bool apo in ad == aanp[i].Adres ? new[] { false } : new[] { false, true })
                            {
                                var e = aanp[i] with { Adres = ad, PotenOm = po ? !aanp[i].PotenOm : aanp[i].PotenOm, Omgekeerd = om ? !aanp[i].Omgekeerd : aanp[i].Omgekeerd };
                                if (e != aanp[i] || apo) opties.Add((e, apo));
                            }
                foreach (var (opt, anderPotenOm) in opties)
                {
                    var proef = (Aanpassing[])aanp.Clone(); proef[i] = opt;
                    // een adres dat een andere wissel al heeft, ruilen
                    if (opt.Adres != aanp[i].Adres) for (int j = 0; j < proef.Length; j++) if (j != i && proef[j].Adres == opt.Adres) proef[j] = proef[j] with { Adres = aanp[i].Adres, PotenOm = anderPotenOm ? !proef[j].PotenOm : proef[j].PotenOm };
                    var r = Bouw(kaart, o, proef, tabblad, blokLijst0, eersteVolgnummer);
                    int sc = beoordeel(r);
                    if (sc < score) { score = sc; aanp = proef; beste = r; beter = true; }
                }
            }
            if (!beter) break;
        }
        if (score > 0) beste.Opmerkingen.Add($"De tekeningcontrole vindt nog {score} punt(en); kijk die na in 'Baan controleren'.");
        return beste;
    }

    private static Resultaat Bouw(Baankaart kaart, BaanTekeningOpzet o, Aanpassing[] aanp, int tabblad, List<Blok> blokken, int eersteVolgnummer)
    {
        var res = new Resultaat();
        res.Opmerkingen.AddRange(o.Opmerkingen);
        var blokLijst = blokken;
        Blok? BlokVan(int melder) => blokLijst.FirstOrDefault(b => b.Bezetmeldpunten.Any(p => p.MeldernNummer == melder));
        Point Pos(BaanTekeningOpzet.Eind e) => new(o.Positie[e].X, o.Positie[e].Y);
        int volgnummer = eersteVolgnummer;

        // --- wissels: op het uiteinde, de rechtdoor-poot in de richting van de rechtdoor-tak (afgerond op 45 graden)
        var wisselVan = new Dictionary<BaanTekeningOpzet.Eind, (Wissel W, BaanTekeningOpzet.WisselPlek P, BaanTekeningOpzet.Eind R, BaanTekeningOpzet.Eind A)>();
        for (int wi = 0; wi < o.Wissels.Count; wi++)
        {
            var wp = o.Wissels[wi];
            var r = wp.Rechtdoor ?? wp.Poot1;
            var a = wp.Afbuigend ?? (r == wp.Poot1 ? wp.Poot2 : wp.Poot1);
            if (aanp[wi].PotenOm) (r, a) = (a, r);
            var p = Pos(wp.Punt);
            double hoekR = Math.Atan2(Pos(r).Y - p.Y, Pos(r).X - p.X) * 180 / Math.PI;
            double hoofd = Math.Round(hoekR / 45) * 45;
            double hoekA = Math.Atan2(Pos(a).Y - p.Y, Pos(a).X - p.X) * 180 / Math.PI;
            double verschil = ((hoekA - hoofd) % 360 + 540) % 360 - 180;   // -180..180
            var w = new Wissel
            {
                Tabblad = tabblad, X = p.X, Y = p.Y, Adres = aanp[wi].Adres, HoofdrichtingGraden = ((hoofd % 360) + 360) % 360,
                AfbuigingLinksom = verschil < 0,
                OmgekeerdePolariteit = aanp[wi].Omgekeerd,
            };
            res.Symbolen.Add(w);
            wisselVan[wp.Punt] = (w, wp, r, a);
            if (wp.Adressen.Count > 1 || wp.Adres == 0 || wp.Rechtdoor is null)
                res.Symbolen.Add(new Tekst { Tabblad = tabblad, X = p.X + 10, Y = p.Y - 22,
                    Inhoud = wp.Adressen.Count == 0 ? "wissel ?" : $"W{string.Join("+", wp.Adressen)}" + (wp.Rechtdoor is null ? " (poten?)" : "") });
        }

        // het punt waar een lijn bij uiteinde 'e' moet beginnen/eindigen als hij naar 'naar' gaat: bij een wissel de juiste poot
        (Point Punt, Wissel? Anker) Aansluiting(BaanTekeningOpzet.Eind e, BaanTekeningOpzet.Eind? naar)
        {
            if (!wisselVan.TryGetValue(e, out var wv)) return (Pos(e), null);
            var poten = BaanOntwerpBeheerder.WisselAnkerpunten(wv.W).ToList();   // [instroom, rechtdoor, afbuigend]
            int i = naar is null ? 0 : naar == wv.R ? 1 : naar == wv.A ? 2 : 0;
            return (poten[i], wv.W);
        }

        // --- per blok één bloksymbool, op de langste sectie van dat blok (zo kan het programma de weg tussen blokken over de wissels vinden)
        var blokOp = new Dictionary<int, Blok>();   // melder -> blok waarvan het symbool op deze sectie komt
        foreach (var g in o.Secties.Select(s => (s, b: BlokVan(s.Melder))).Where(t => t.b is not null).GroupBy(t => t.b!))
            blokOp[g.OrderByDescending(t => t.s.LengteCm).First().s.Melder] = g.Key;

        // per uiteinde zonder wissel: de lijn (en het punt) waarop een verbindingslijn moet aansluiten (lijn aan lijn, zodat de weg doorloopt)
        var eindLijn = new Dictionary<BaanTekeningOpzet.Eind, (Lijn Lijn, int Index)>();

        // --- secties: lijn van uiteinde A naar B, met bezetmelder en nummer in het midden (met bloksymbool: twee lijnen, A -> blok en blok -> B)
        foreach (var s in o.Secties)
        {
            var blok = BlokVan(s.Melder);
            var (pa, wa) = Aansluiting(s.A, null);
            var (pb, wb) = Aansluiting(s.B, null);
            var midden = new Point(Math.Round((pa.X + pb.X) / 2 / 16) * 16, Math.Round((pa.Y + pb.Y) / 2 / 16) * 16);
            if (blokOp.TryGetValue(s.Melder, out var bs))
            {
                // ankers op 16 px links/rechts (meer liggend) of boven/onder (meer staand) van het midden
                bool liggend = Math.Abs(pb.X - pa.X) >= Math.Abs(pb.Y - pa.Y);
                var ankA = liggend ? new Point(midden.X + (pa.X <= pb.X ? -BlokAnker : BlokAnker), midden.Y) : new Point(midden.X, midden.Y + (pa.Y <= pb.Y ? -BlokAnker : BlokAnker));
                var ankB = new Point(2 * midden.X - ankA.X, 2 * midden.Y - ankA.Y);
                res.BlokPosities.Add((bs, new Point(midden.X - BlokGrootte / 2, midden.Y - BlokGrootte / 2)));
                var l1 = new Lijn { Tabblad = tabblad, X = pa.X, Y = pa.Y, GekoppeldBlok = blok, Volgnummer = volgnummer++ };
                l1.VoegPuntToe(pa, null, wa); l1.VoegPuntToe(ankA, bs, null);
                var l2 = new Lijn { Tabblad = tabblad, X = ankB.X, Y = ankB.Y, GekoppeldBlok = blok, Volgnummer = volgnummer++ };
                l2.VoegPuntToe(ankB, bs, null); l2.VoegPuntToe(pb, null, wb);
                res.Symbolen.Add(l1); res.Symbolen.Add(l2);
                eindLijn[s.A] = (l1, 0); eindLijn[s.B] = (l2, 1);
                midden = new Point(midden.X + 20, midden.Y + 20);   // bezetmelder/nummer naast het blok
            }
            else
            {
                var lijn = new Lijn { Tabblad = tabblad, X = pa.X, Y = pa.Y, GekoppeldBlok = blok, Volgnummer = volgnummer++ };
                lijn.VoegPuntToe(pa, null, wa);
                lijn.VoegPuntToe(pb, null, wb);
                res.Symbolen.Add(lijn);
                eindLijn[s.A] = (lijn, 0); eindLijn[s.B] = (lijn, 1);
            }
            res.Symbolen.Add(new Bezetmelder { Tabblad = tabblad, X = midden.X, Y = midden.Y, MeldernNummer = s.Melder, GekoppeldBlok = blok });
            res.Symbolen.Add(new Tekst { Tabblad = tabblad, X = midden.X + 8, Y = midden.Y + 8, Inhoud = s.Blok is int b ? $"{s.Melder} (blok {b})" : $"{s.Melder}" });
        }

        // --- verbindingen: van poot naar poot (of naar het uiteinde van de volgende sectie)
        foreach (var (van, naar) in o.Verbindingen)
        {
            var (p1, w1) = Aansluiting(van, naar);
            var (p2, w2) = Aansluiting(naar, van);
            if ((p1 - p2).Length < 1) continue;   // valt samen: geen lijn nodig
            var lijn = new Lijn { Tabblad = tabblad, X = p1.X, Y = p1.Y, Volgnummer = volgnummer++ };
            // geen wissel aan dit eind: vastmaken aan de lijn van de sectie (lijn aan lijn)
            var (la1, ia1) = w1 is null && eindLijn.TryGetValue(van, out var e1) ? e1 : (null, -1);
            var (la2, ia2) = w2 is null && eindLijn.TryGetValue(naar, out var e2) ? e2 : (null, -1);
            lijn.VoegPuntToe(p1, null, w1, la1, ia1);
            lijn.VoegPuntToe(p2, null, w2, la2, ia2);
            res.Symbolen.Add(lijn);
        }

        res.Symbolen.Add(new Tekst { Tabblad = tabblad, X = 16, Y = 4,
            Inhoud = $"Gemaakt uit de verkenning van {(kaart.Bijgewerkt.Kind == DateTimeKind.Utc ? kaart.Bijgewerkt.ToLocalTime() : kaart.Bijgewerkt):dd-MM-yyyy HH:mm} (melder {o.HoekMelder} linksonder). Alleen de verbindingen zijn zeker; de vorm is berekend. Pas hem met de hand aan." });
        return res;
    }
}
