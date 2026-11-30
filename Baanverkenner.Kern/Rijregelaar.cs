using Modeltreinbesturing.Hardware;

namespace Baanverkenner.Kern;

// =====================================================================================================================
//  RIJREGELAAR - handbediening van één loc (Marco 29-11 08:33)
//
//  WAT: een loc met de hand laten rijden met een schuifregelaar (omhoog = vooruit, omlaag = achteruit, midden = stilstand) en alle
//  locfuncties (F0 = licht, F1 t/m F28) aan/uit zetten. Elk commando gaat naar ALLE ingestelde Dinamo-blokken tegelijk.
//  WAAROM: bij Dinamo gaat een rijcommando altijd via een blok. Zonder verkenning weet het programma niet in welk blok de loc staat;
//  door het commando naar alle blokken te sturen rijdt de loc overal waar hij ook staat, en ook over de blokgrenzen heen.
//  Het venster (RijregelaarWindow) bevat alleen de knoppen; alle logica staat hier, zodat hij zonder baan getest kan worden.
// =====================================================================================================================

public sealed class Rijregelaar : IDisposable
{
    private readonly IHardwareInterface _hw;
    private readonly object _slot = new();
    private readonly bool[] _functies = new bool[29];

    /// <summary>De verbinding waarmee deze regelaar werkt (het venster maakt een nieuwe regelaar als de verbinding wisselt).</summary>
    public IHardwareInterface Hardware => _hw;
    /// <summary>Decoderadres van de loc.</summary>
    public int LocAdres { get; }
    /// <summary>Rijstappen van de decoder (14, 28 of 126): ook de hoogste stand van de schuifregelaar.</summary>
    public int Stappen { get; }
    /// <summary>De blokken waar elk commando naartoe gaat (leeg bij een centrale die de decoder rechtstreeks aanstuurt).</summary>
    public IReadOnlyList<int> Blokken { get; }

    /// <summary>De gewenste stand van de schuifregelaar: positief = vooruit, negatief = achteruit, 0 = stilstand.</summary>
    public int Gewenst { get; private set; }
    /// <summary>De stand die het laatst echt naar de centrale is gestuurd (null = nog niets gestuurd).</summary>
    public int? Verstuurd { get; private set; }
    /// <summary>Laatste rijrichting; die blijft bij stilstand staan, zodat de verlichting niet omspringt.</summary>
    public bool Vooruit { get; private set; } = true;

    /// <summary>Meldingen voor het venster (bijv. "niet verbonden").</summary>
    public event Action<string>? Melding;

    /// <summary>BUG #468: eigen manier van versturen (Modeltreinbesturing: via de HardwareBeheerder, die analoge locs en de regel "nooit twee locs in
    /// één blok" afhandelt). Null = rechtstreeks naar de centrale (Baanverkenner).</summary>
    private readonly Action<int, bool, int, bool>? _stuur;     // (stap, vooruit, blok, urgent)
    private readonly Action<int, bool, int>? _functie;          // (nummer, aan, blok)

    public Rijregelaar(IHardwareInterface hw, int locAdres, int stappen, IEnumerable<int> blokken,
                       Action<int, bool, int, bool>? stuur = null, Action<int, bool, int>? functie = null)
    {
        _hw = hw;
        _stuur = stuur;
        _functie = functie;
        LocAdres = locAdres;
        Stappen = stappen is 14 or 28 or 63 or 126 ? stappen : 28;   // 63 = analoge loc (BUG #468)
        // WAT: alleen bij een centrale die een blok nodig heeft (Dinamo) worden de blokken gebruikt; anders één commando zonder blok.
        Blokken = hw.LocCommandoVereistBlok ? blokken.Where(b => b > 0).Distinct().OrderBy(b => b).ToList() : new List<int>();
        if (Blokken.Count > 0) _hw.BezetmeldingGewijzigd += OpMelder;
    }

    // WAT: wordt er ergens een melder bezet (de loc rijdt een nieuwe sectie in), dan bij de volgende keer versturen de stand opnieuw naar alle blokken sturen.
    // WAAROM: bij Dinamo komt een rijcommando alleen aan in het blok waar de loc op dat moment staat (zo werkt ook de verkenner: "rijstroom ook naar het blok
    // van de nieuwe melder"). Zonder herhaling zou de loc op een blokgrens stil kunnen blijven staan (gezien in de simulatie bij de snelheidsijking).
    private volatile bool _herhaal;
    private void OpMelder(int melder, bool bezet) { if (bezet) _herhaal = true; }

    /// <summary>Meldt zich af bij de centrale (het venster roept dit aan bij sluiten of een andere loc).</summary>
    public void Dispose() { if (Blokken.Count > 0) _hw.BezetmeldingGewijzigd -= OpMelder; }

    /// <summary>WAT: de schuifregelaar is verschoven. Alleen onthouden; het versturen gebeurt in <see cref="VerstuurIndienGewijzigd"/>.
    /// WAAROM: tijdens het schuiven komen er tientallen waarden per seconde; elk commando gaat naar alle blokken en Dinamo verstuurt
    /// één bericht per 0,2 s. Alles direct versturen gaf dan een achterstand van seconden.</summary>
    public void ZetRegelaar(int waarde)
    {
        lock (_slot) Gewenst = Math.Clamp(waarde, -Stappen, Stappen);
    }

    /// <summary>WAT: verstuurt de gewenste stand naar alle blokken als die anders is dan de laatst verstuurde. Geeft true als er iets verstuurd is.
    /// Het venster roept dit een paar keer per seconde aan.</summary>
    public bool VerstuurIndienGewijzigd()
    {
        int w;
        lock (_slot) { w = Gewenst; if (Verstuurd == w && !(_herhaal && w != 0)) return false; }
        _herhaal = false;
        if (!_hw.Verbonden) { Melding?.Invoke("Niet verbonden met de centrale: eerst verbinden."); return false; }
        bool vooruit = w > 0 || (w == 0 && Vooruit);
        // WAT: nog niet verstuurde snelheidscommando's voor deze loc weggooien; de nieuwe stand gaat toch naar alle blokken.
        // WAAROM: Dinamo verstuurt één bericht per 0,2 s en voegt niets samen. Met 8 blokken kost één stand al 1,6 s; bij doorschuiven liep de
        // wachtrij anders steeds verder op en reageerde de loc pas seconden later.
        _hw.VerwijderWachtendeSnelheidscommandosVoor(LocAdres);
        // WAT: bij het omkeren van de rijrichting eerst stilstand in de oude richting (een decoder remt dan netjes af in plaats van te schokken).
        if (Verstuurd is int v && v != 0 && w != 0 && (v > 0) != (w > 0))
            StuurAlleBlokken(0, v > 0, urgent: false);
        StuurAlleBlokken(Math.Abs(w), vooruit, urgent: false);
        lock (_slot) { Verstuurd = w; Vooruit = vooruit; }
        return true;
    }

    /// <summary>WAT: zet de loc stil (regelaar naar het midden) en stuurt dat met voorrang, vóór al het andere verkeer.</summary>
    public void Stop()
    {
        lock (_slot) Gewenst = 0;
        if (!_hw.Verbonden) return;
        _hw.VerwijderWachtendeSnelheidscommandosVoor(LocAdres);
        StuurAlleBlokken(0, Vooruit, urgent: true);
        lock (_slot) Verstuurd = 0;
    }

    /// <summary>WAT: noodstop van de hele baan (de centrale haalt overal de rijspanning weg), en de regelaar naar het midden.</summary>
    public void Noodstop()
    {
        lock (_slot) { Gewenst = 0; Verstuurd = null; }
        if (_hw.Verbonden) _hw.Noodstop();
    }

    /// <summary>WAT: de verkenner neemt de loc over: regelaar naar het midden zonder iets te versturen; na de verkenning wordt eerst
    /// stilstand verstuurd. WAAROM: anders zou de regelaar na de verkenning zijn oude stand niet meer opnieuw sturen.</summary>
    public void Vergeet()
    {
        lock (_slot) { Gewenst = 0; Verstuurd = null; }
    }

    /// <summary>Huidige stand van functie F<paramref name="nummer"/> (0 = licht).</summary>
    public bool Functie(int nummer) => nummer is >= 0 and <= 28 && _functies[nummer];

    /// <summary>WAT: zet functie F0 (licht) t/m F28 aan of uit, via alle blokken.</summary>
    public void ZetFunctie(int nummer, bool aan)
    {
        if (nummer is < 0 or > 28) return;
        if (!_hw.Verbonden) { Melding?.Invoke("Niet verbonden met de centrale: eerst verbinden."); return; }
        _functies[nummer] = aan;
        if (_functie is not null) { if (Blokken.Count == 0) _functie(nummer, aan, 0); else foreach (var b in Blokken) _functie(nummer, aan, b); return; }
        if (Blokken.Count == 0) _hw.ZetFunctie(LocAdres, nummer, aan);
        else foreach (var b in Blokken) _hw.ZetFunctie(LocAdres, nummer, aan, b);
    }

    private void StuurAlleBlokken(int stap, bool vooruit, bool urgent)
    {
        if (_stuur is not null) { if (Blokken.Count == 0) _stuur(stap, vooruit, 0, urgent); else foreach (var b in Blokken) _stuur(stap, vooruit, b, urgent); return; }
        if (Blokken.Count == 0)
        {
            if (urgent) _hw.ZetLocSnelheidUrgent(LocAdres, stap, vooruit, 0, Stappen);
            else _hw.ZetLocSnelheid(LocAdres, stap, vooruit, 0, Stappen);
            return;
        }
        foreach (var b in Blokken)
        {
            if (urgent) _hw.ZetLocSnelheidUrgent(LocAdres, stap, vooruit, b, Stappen);
            else _hw.ZetLocSnelheid(LocAdres, stap, vooruit, b, Stappen);
        }
    }

    /// <summary>WAT: de naam van een functieknop. F0 heet "Licht"; de rest gewoon F1 t/m F28.</summary>
    public static string FunctieNaam(int nummer) => nummer == 0 ? "Licht (F0)" : $"F{nummer}";
}
