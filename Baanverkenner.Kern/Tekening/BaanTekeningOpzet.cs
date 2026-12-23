namespace Baanverkenner.Kern.Tekening;

/// <summary>
/// BUG #635 (Marco 23-12): een eerste baantekening maken uit een verkenning (baankaart), die Marco daarna met de hand verder aanpast.
///
/// WAT: alleen de VERBINDINGEN zijn zeker (welke sectie aan welke vastzit, welke wissel waar ligt en welke poot rechtdoor is); de VORM wordt berekend:
/// de secties worden zo neergelegd dat hun lengtes (uit de rijtijden van de verkenning) ongeveer kloppen. De melder waar de loc bij de start van de
/// verkenning stond (of een andere gekozen melder) komt linksonder (Marco 23-12: "de loc bij het opstarten daar zetten waar je de linkse onderste hoek
/// wilt hebben"; testbaan: melder 5).
///
/// HOE: elke sectie (melder) heeft twee uiteinden (vooruit-kant en achteruit-kant). Elke overgang uit de verkenning wordt een kort verbindingsstuk
/// tussen twee uiteinden. Een uiteinde met twee verbindingen is een wissel (de eigen sectie is de puntzijde). De plek van alle uiteinden wordt berekend
/// met 'stress majorization' (afstanden in het netwerk = afstanden op de tekening), daarna gedraaid/gespiegeld zodat de gekozen melder linksonder ligt.
/// Puur rekenwerk, geen WPF: zo is het te testen in CompileCheck. Het programma (Modeltreinbesturing) maakt er symbolen van.
/// </summary>
public sealed class BaanTekeningOpzet
{
    /// <summary>Een uiteinde van een sectie: melder + kant (Vooruit = de kant waar de loc vooruit rijdend uitkomt).</summary>
    public readonly record struct Eind(int Melder, Richting Kant);

    public sealed class SectieLijn
    {
        public int Melder;
        public int? Blok;
        public double LengteCm;
        public Eind A, B;   // A = achteruit-kant, B = vooruit-kant
    }

    public sealed class WisselPlek
    {
        /// <summary>Het uiteinde waar de wissel ligt (de eigen sectie is de puntzijde/instroom).</summary>
        public Eind Punt;
        /// <summary>Wisseladres uit de verkenning (0 = niet bekend welke wissel dit is).</summary>
        public int Adres;
        /// <summary>Alle adressen die bij deze splitsing horen (bijv. een overloop 5+6, of de twee motoren van een kruiswissel).</summary>
        public List<int> Adressen = new();
        /// <summary>Het uiteinde aan de rechtdoor-poot en aan de afbuigende poot (null als het niet bekend is welke poot welke is).</summary>
        public Eind? Rechtdoor, Afbuigend;
        /// <summary>De twee uiteinden waarmee deze wissel verbonden is (volgorde zonder betekenis als Rechtdoor/Afbuigend onbekend zijn).</summary>
        public Eind Poot1, Poot2;
    }

    public List<SectieLijn> Secties { get; } = new();
    public List<WisselPlek> Wissels { get; } = new();
    /// <summary>Verbindingsstukken (overgangen) tussen twee uiteinden.</summary>
    public List<(Eind Van, Eind Naar)> Verbindingen { get; } = new();
    /// <summary>Positie van elk uiteinde op de tekening (schermcoördinaten: y naar beneden), in de tekeneenheid (pixels).</summary>
    public Dictionary<Eind, (double X, double Y)> Positie { get; } = new();
    public int HoekMelder { get; private set; }
    public List<string> Opmerkingen { get; } = new();

    /// <summary>Gemiddelde verkensnelheid (cm/s) om rijtijden naar lengtes om te rekenen (testbaan: gemeten lengtes / rijtijden ≈ 14).</summary>
    public const double CmPerSeconde = 14;

    /// <summary>Maakt de opzet. <paramref name="hoekMelder"/> = de melder die linksonder moet komen (0 = de startmelder van de verkenning).
    /// <paramref name="breedte"/> = breedte van de tekening in pixels; <paramref name="raster"/> = rastermaat (punten worden daarop afgerond).</summary>
    public static BaanTekeningOpzet Maak(Baankaart kaart, int hoekMelder = 0, double breedte = 1400, double raster = 16)
    {
        var o = new BaanTekeningOpzet();
        o.HoekMelder = hoekMelder > 0 ? hoekMelder : kaart.StartMelder;

        // --- overgangen: alleen wat minstens twee keer gereden is (een enkele waarneming kan een gemiste melder zijn, zoals 129 -> 9 op 22-12, #634)
        var overgangen = kaart.Overgangen.Where(x => x.AantalKeer >= 2).ToList();
        if (overgangen.Count == 0) overgangen = kaart.Overgangen.ToList();
        var melders = kaart.Melders.Select(m => m.Nummer)
            .Where(m => overgangen.Any(x => x.Van == m || x.Naar == m)).Distinct().OrderBy(m => m).ToList();
        var blok = kaart.Melders.GroupBy(m => m.Nummer).ToDictionary(g => g.Key, g => g.First().DinamoBlok);

        // --- lengte per sectie: gemiddelde rijtijd van de overgangen die bij deze melder beginnen × verkensnelheid
        foreach (var m in melders)
        {
            var tijden = overgangen.Where(x => x.Van == m && x.AantalMetingen > 0 && x.GemiddeldeSeconden > 0).Select(x => x.GemiddeldeSeconden).ToList();
            double lengte = tijden.Count > 0 ? Math.Clamp(tijden.Average() * CmPerSeconde, 20, 400) : 50;
            o.Secties.Add(new SectieLijn { Melder = m, Blok = blok.GetValueOrDefault(m), LengteCm = lengte, A = new Eind(m, Richting.Achteruit), B = new Eind(m, Richting.Vooruit) });
        }
        var inKaart = melders.ToHashSet();

        // --- verbindingen: X -> Y vooruit = X.vooruit-kant aan Y.achteruit-kant; achteruit = X.achteruit-kant aan Y.vooruit-kant
        var verb = new HashSet<(Eind, Eind)>();
        foreach (var x in overgangen)
        {
            if (!inKaart.Contains(x.Van) || !inKaart.Contains(x.Naar) || x.Van == x.Naar) continue;
            var (a, b) = x.Richting == Richting.Vooruit
                ? (new Eind(x.Van, Richting.Vooruit), new Eind(x.Naar, Richting.Achteruit))
                : (new Eind(x.Van, Richting.Achteruit), new Eind(x.Naar, Richting.Vooruit));
            if (!verb.Contains((a, b)) && !verb.Contains((b, a))) { verb.Add((a, b)); o.Verbindingen.Add((a, b)); }
        }

        // --- wissels: een uiteinde met twee verbindingen
        var buren = new Dictionary<Eind, List<Eind>>();
        foreach (var (a, b) in o.Verbindingen)
        {
            (buren.TryGetValue(a, out var la) ? la : buren[a] = new()).Add(b);
            (buren.TryGetValue(b, out var lb) ? lb : buren[b] = new()).Add(a);
        }
        // Waar ligt elke gevonden wissel? Een waarneming 'wissel X na melder M (richting R)' hoort bij het uiteinde (M, R) als daar de baan splitst.
        // Splitst hij daar niet maar heeft dat uiteinde één verbinding, dan ligt de wissel aan de overkant van die verbinding (in de volgende melder, zoals
        // wissel 6 en 9 in melder 129 en de kruiswissel in 24, #426). Is hij van achteren gevonden (één stand kortsluiting), dan aan de binnenkomstkant.
        var perSplitsing = new Dictionary<Eind, List<(int Adres, WisselWaarneming N, Eind Waarneming)>>();
        foreach (var wv in kaart.Wissels)
            foreach (var nw in wv.Waarnemingen)
            {
                var e0 = new Eind(nw.NaMelder, nw.Richting);
                Eind? plek = null;
                if (buren.TryGetValue(e0, out var b0) && b0.Count == 2) plek = e0;
                else if (b0 is { Count: 1 } && buren.TryGetValue(b0[0], out var b1) && b1.Count == 2) plek = b0[0];
                else if (nw.Via is int via0)
                {
                    var e1 = new Eind(nw.NaMelder, nw.Richting == Richting.Vooruit ? Richting.Achteruit : Richting.Vooruit);
                    if (buren.TryGetValue(e1, out var b2) && b2.Count == 2 && b2.Any(x => x.Melder == via0)) plek = e1;
                }
                if (plek is Eind pl) (perSplitsing.TryGetValue(pl, out var lst) ? lst : perSplitsing[pl] = new()).Add((wv.Adres, nw, e0));
            }
        foreach (var (e, lijst) in buren.Where(kv => kv.Value.Count == 2).OrderBy(kv => kv.Key.Melder).ThenBy(kv => kv.Key.Kant))
        {
            var w = new WisselPlek { Punt = e, Poot1 = lijst[0], Poot2 = lijst[1] };
            var hier = perSplitsing.GetValueOrDefault(e) ?? new();
            w.Adressen = hier.Select(t => t.Adres).Distinct().OrderBy(x => x).ToList();
            // welke poot rechtdoor is: alleen uit een waarneming precies op dit uiteinde (puntzijde) met een uitkomst bij één van de poten
            foreach (var (adres, nw, e0) in hier.Where(t => t.Waarneming == e))
            {
                int? r = nw.VolgendeBijRechtdoor, af = nw.VolgendeBijAfbuigend;
                if (r is int rr && lijst.Any(x => x.Melder == rr)) { w.Rechtdoor = lijst.First(x => x.Melder == rr); w.Afbuigend = lijst.First(x => x != w.Rechtdoor); w.Adres = adres; break; }
                if (af is int aa && lijst.Any(x => x.Melder == aa)) { w.Afbuigend = lijst.First(x => x.Melder == aa); w.Rechtdoor = lijst.First(x => x != w.Afbuigend); w.Adres = adres; break; }
            }
            // ligt de wissel niet op het uiteinde van de waarneming (verplaatst over één verbinding, of van achteren gevonden), dan zegt de waarneming wél
            // welke POOT de tak is waar de loc vandaan kwam: kwam hij met stand S door deze wissel heen (uitkomst = de melder van de wissel zelf, of bij
            // van achteren: de stand die geen kortsluiting gaf), dan is die tak de S-poot. Voorbeeld: "wissel 9 na melder 4 (achteruit): afbuigend -> 129"
            // = vanaf 4 kom je met wissel 9 afbuigend in 129, dus de tak naar 4 is de afbuigende poot van de wissel bij 129.
            if (w.Rechtdoor is null)
                foreach (var (adres, nw, e0) in hier.Where(t => t.Waarneming != e))
                {
                    Eind tk; bool? rechtdoorPoot;
                    if (lijst.Contains(e0))
                    {
                        // verplaatst over één verbinding: de tak is e0; met de stand waarvan de uitkomst de melder van de wissel zelf is, kom je erdoor
                        tk = e0;
                        rechtdoorPoot = nw.VolgendeBijRechtdoor == e.Melder ? true : nw.VolgendeBijAfbuigend == e.Melder ? false : null;
                    }
                    else if (e0.Melder == e.Melder && nw.Via is int vv && lijst.Count(x => x.Melder == vv) == 1)
                    {
                        // van achteren: de loc kwam vanaf 'via' binnen; de stand die een melder gaf (geen kortsluiting) is de poot van die tak
                        tk = lijst.First(x => x.Melder == vv);
                        bool r = nw.VolgendeBijRechtdoor is > 0 && !nw.KortsluitingBijRechtdoor, af = nw.VolgendeBijAfbuigend is > 0;
                        rechtdoorPoot = r && !af ? true : af && !r ? false : null;
                    }
                    else continue;
                    if (rechtdoorPoot is not bool rp) continue;
                    w.Adres = adres;
                    if (rp) { w.Rechtdoor = tk; w.Afbuigend = lijst.First(x => x != tk); }
                    else { w.Afbuigend = tk; w.Rechtdoor = lijst.First(x => x != tk); }
                    break;
                }
            if (w.Adres == 0 && w.Adressen.Count > 0) w.Adres = w.Adressen[0];
            if (w.Adressen.Count == 0) o.Opmerkingen.Add($"Bij melder {e.Melder} ({e.Kant.Tekst()}) splitst de baan, maar de verkenning weet niet welke wissel daar ligt.");
            else if (w.Rechtdoor is null) o.Opmerkingen.Add($"Wissel {string.Join("+", w.Adressen)} bij melder {e.Melder}: welke poot rechtdoor is staat niet vast (van achteren gevonden).");
            o.Wissels.Add(w);
        }

        // één adres hoort bij één splitsing: komt een adres op meer splitsingen voor, dan houdt de splitsing waar het met bekende poten gevonden is het,
        // de andere nemen een ander adres uit hun lijst (bijv. 129 vooruit: 9 in plaats van 10, want 10 hoort bij de kruiswissel 24)
        var vast = o.Wissels.Where(w => w.Rechtdoor is not null && w.Adres > 0).GroupBy(w => w.Adres).ToDictionary(g => g.Key, g => g.First());
        foreach (var w in o.Wissels)
        {
            if (w.Adres == 0 || !vast.TryGetValue(w.Adres, out var eigenaar) || eigenaar == w) continue;
            var ander = w.Adressen.FirstOrDefault(a => a != w.Adres && !vast.ContainsKey(a) && !o.Wissels.Any(x => x != w && x.Adres == a));
            w.Adres = ander; w.Rechtdoor = w.Afbuigend = null;
        }
        foreach (var g in o.Wissels.Where(w => w.Adres > 0).GroupBy(w => w.Adres).Where(g => g.Count() > 1))
            foreach (var w in g.Skip(1)) { w.Adres = w.Adressen.FirstOrDefault(a => !o.Wissels.Any(x => x.Adres == a)); }

        // een melder met aan beide kanten een splitsing die dezelfde adressen delen: een kruiswissel (Engelse wissel), hier als twee wissels getekend
        foreach (var sec in o.Secties)
        {
            var wa = o.Wissels.FirstOrDefault(w => w.Punt == sec.A); var wb = o.Wissels.FirstOrDefault(w => w.Punt == sec.B);
            if (wa is not null && wb is not null && wa.Adressen.Intersect(wb.Adressen).Any())
                o.Opmerkingen.Add($"Melder {sec.Melder} is waarschijnlijk een kruiswissel (Engelse wissel, adressen {string.Join("/", wa.Adressen.Union(wb.Adressen).OrderBy(x => x))}): hier getekend als twee wissels; vervang ze door het symbool Engelse wissel.");
        }

        // --- netwerk voor de vorm: uiteinden; sectie = lengte, verbinding = 30 cm (wissel-/kruisingsstuk zonder melder)
        var knopen = o.Secties.SelectMany(s => new[] { s.A, s.B }).ToList();
        var idx = knopen.Select((k, i) => (k, i)).ToDictionary(t => t.k, t => t.i);
        int n = knopen.Count;
        var d = new double[n, n];
        for (int i = 0; i < n; i++) for (int j = 0; j < n; j++) d[i, j] = i == j ? 0 : double.PositiveInfinity;
        foreach (var s in o.Secties) { int i = idx[s.A], j = idx[s.B]; d[i, j] = d[j, i] = s.LengteCm; }
        foreach (var (a, b) in o.Verbindingen) { int i = idx[a], j = idx[b]; d[i, j] = d[j, i] = Math.Min(d[i, j], 30); }
        for (int k = 0; k < n; k++) for (int i = 0; i < n; i++) for (int j = 0; j < n; j++) if (d[i, k] + d[k, j] < d[i, j]) d[i, j] = d[i, k] + d[k, j];
        // losse delen (twee trajecten): onderling op een vaste afstand zetten
        double maxD = 0; for (int i = 0; i < n; i++) for (int j = 0; j < n; j++) if (!double.IsInfinity(d[i, j])) maxD = Math.Max(maxD, d[i, j]);
        bool los = false;
        for (int i = 0; i < n; i++) for (int j = 0; j < n; j++) if (double.IsInfinity(d[i, j])) { d[i, j] = maxD * 1.2; los = true; }
        if (los) o.Opmerkingen.Add("De baan bestaat uit losse delen; die staan los naast elkaar.");

        var p = KlassiekeMds(d, n);
        Stress(p, d, n, 600);

        // --- draaien/spiegelen: de hoekmelder linksonder, liefst een liggende tekening
        int hoekA = idx.TryGetValue(new Eind(o.HoekMelder, Richting.Achteruit), out var ha) ? ha : -1;
        int hoekB = idx.TryGetValue(new Eind(o.HoekMelder, Richting.Vooruit), out var hb) ? hb : -1;
        if (hoekA < 0) o.Opmerkingen.Add($"Melder {o.HoekMelder} komt in de kaart niet voor; de tekening is niet gedraaid.");
        double besteScore = double.MaxValue; (bool Spiegel, double Hoek) besteT = (false, 0);
        for (int sp = 0; sp < 2 && hoekA >= 0; sp++)
            for (int g = 0; g < 360; g += 3)
            {
                var q = Transformeer(p, n, sp == 1, g);
                double minX = q.Min(t => t.X), maxX = q.Max(t => t.X), minY = q.Min(t => t.Y), maxY = q.Max(t => t.Y);
                double w = Math.Max(1e-6, maxX - minX), h = Math.Max(1e-6, maxY - minY);
                double mx = (q[hoekA].X + q[hoekB].X) / 2, my = (q[hoekA].Y + q[hoekB].Y) / 2;
                double u = (mx - minX) / w, v = (my - minY) / h;   // wiskundig: y omhoog, dus linksonder = kleine u en kleine v
                double score = u + v + 0.3 * Math.Max(0, h / w - 1);
                if (score < besteScore) { besteScore = score; besteT = (sp == 1, g); }
            }
        var e2 = Transformeer(p, n, besteT.Spiegel, besteT.Hoek);
        double x0 = e2.Min(t => t.X), x1 = e2.Max(t => t.X), y0 = e2.Min(t => t.Y), y1 = e2.Max(t => t.Y);
        double schaal = (breedte - 4 * raster) / Math.Max(1e-6, x1 - x0);
        for (int i = 0; i < n; i++)
        {
            double sx = 2 * raster + (e2[i].X - x0) * schaal;
            double sy = 2 * raster + (y1 - e2[i].Y) * schaal;   // scherm: y naar beneden
            o.Positie[knopen[i]] = (Math.Round(sx / raster) * raster, Math.Round(sy / raster) * raster);
        }
        // twee uiteinden van verschillende knopen op hetzelfde rasterpunt: een stapje opzij
        var bezet = new HashSet<(double, double)>();
        foreach (var k in knopen)
        {
            var pos = o.Positie[k];
            int poging = 0;
            while (!bezet.Add(pos) && poging++ < 20) pos = (pos.X + raster, pos.Y + (poging % 2 == 0 ? raster : 0));
            o.Positie[k] = pos;
        }
        return o;
    }

    /// <summary>Klassieke MDS (twee grootste eigenvectoren van de dubbel-gecentreerde afstandsmatrix, via machtsiteratie): een vaste, herhaalbare startvorm.</summary>
    private static (double X, double Y)[] KlassiekeMds(double[,] d, int n)
    {
        var b = new double[n, n];
        var rij = new double[n]; double tot = 0;
        for (int i = 0; i < n; i++) for (int j = 0; j < n; j++) { double v = d[i, j] * d[i, j]; rij[i] += v / n; tot += v / (n * (double)n); }
        for (int i = 0; i < n; i++) for (int j = 0; j < n; j++) b[i, j] = -0.5 * (d[i, j] * d[i, j] - rij[i] - rij[j] + tot);
        double[] Eigen(double[]? weg, out double lambda)
        {
            var v = Enumerable.Range(0, n).Select(i => Math.Sin(i * 1.7 + 0.3) + 0.5).ToArray();
            lambda = 0;
            for (int it = 0; it < 300; it++)
            {
                if (weg is not null) { double pr = v.Zip(weg, (a, c) => a * c).Sum(); for (int i = 0; i < n; i++) v[i] -= pr * weg[i]; }
                var w = new double[n];
                for (int i = 0; i < n; i++) for (int j = 0; j < n; j++) w[i] += b[i, j] * v[j];
                double norm = Math.Sqrt(w.Sum(x => x * x));
                if (norm < 1e-12) break;
                lambda = norm;
                for (int i = 0; i < n; i++) v[i] = w[i] / norm;
            }
            return v;
        }
        var e1 = Eigen(null, out var l1); var e2 = Eigen(e1, out var l2);
        return Enumerable.Range(0, n).Select(i => (e1[i] * Math.Sqrt(Math.Max(l1, 0)), e2[i] * Math.Sqrt(Math.Max(l2, 0)))).ToArray();
    }

    /// <summary>Stress majorization (Gansner e.a.): verschuift elke knoop zo dat de afstanden op de tekening de netwerkafstanden benaderen (gewicht 1/d²).</summary>
    private static void Stress((double X, double Y)[] p, double[,] d, int n, int rondes)
    {
        for (int it = 0; it < rondes; it++)
            for (int i = 0; i < n; i++)
            {
                double sx = 0, sy = 0, sw = 0;
                for (int j = 0; j < n; j++)
                {
                    if (i == j || d[i, j] <= 0) continue;
                    double w = 1 / (d[i, j] * d[i, j]);
                    double dx = p[i].X - p[j].X, dy = p[i].Y - p[j].Y, l = Math.Sqrt(dx * dx + dy * dy);
                    if (l < 1e-9) { dx = 1e-3 * (i - j); dy = 1e-3; l = Math.Sqrt(dx * dx + dy * dy); }
                    sx += w * (p[j].X + d[i, j] * dx / l); sy += w * (p[j].Y + d[i, j] * dy / l); sw += w;
                }
                if (sw > 0) p[i] = (sx / sw, sy / sw);
            }
    }

    private static (double X, double Y)[] Transformeer((double X, double Y)[] p, int n, bool spiegel, double hoekGraden)
    {
        double a = hoekGraden * Math.PI / 180, c = Math.Cos(a), s = Math.Sin(a);
        var q = new (double X, double Y)[n];
        for (int i = 0; i < n; i++) { double x = spiegel ? -p[i].X : p[i].X, y = p[i].Y; q[i] = (c * x - s * y, s * x + c * y); }
        return q;
    }
}
