namespace Modeltreinbesturing.Hardware;

/// <summary>
/// WAT (BUG #669, Marco 26-12: "is er een commando om de Dinamo een reset te geven als je bijvoorbeeld 5 minuten geen enkele terugmelding van de
/// wisselcommando's hebt ontvangen"): beslist wanneer de Dinamo-aansturing zelf iets moet doen als wisselcommando's niet meer teruggemeld worden.
///   Stap 1 (na <see cref="Seconden"/> zonder terugmelding sinds het eerste onbevestigde commando): "Reset Fault" sturen (wist de foutstatus van de
///          Dinamo en alle modules), ook als de Dinamo zelf geen foutstatus meldt (24-12 16:09-16:17 meldde hij niets en voerde hij toch niets uit).
///   Stap 2 (weer <see cref="Seconden"/> later nog niets): de COM-poort sluiten en opnieuw openen (opnieuw verbinden) en de wissels waarvan het laatste
///          commando niet teruggemeld is, opnieuw sturen.
///   Stap 3 (nog steeds niets, en minstens 10 minuten na het begin, BUG #305): melden dat Marco de Dinamo uit en aan moet zetten.
/// Eén terugmelding van welke wissel dan ook = de Dinamo werkt weer: alles terug naar het begin.
/// WAAROM een aparte klasse zonder poort: zo is de beslissing in de simulatie/tests na te rekenen; de echte acties (poort, Dinamo) zitten in DinamoHardware.
/// </summary>
public sealed class WisselHerstel669
{
    public enum Actie { Niets, ResetFault, OpnieuwVerbinden, MarcoVragen }

    /// <summary>Wachttijd per stap in seconden (standaard 120; de Baanverkenner zet hem met "ZET DinamoHerstelSeconden n"). 0 = uit.</summary>
    public double Seconden { get; set; } = 120;

    /// <summary>Minimale tijd vanaf het begin van de uitval voordat Marco gevraagd wordt (BUG #305: eerst 10 minuten zelf proberen).</summary>
    public double MinimaalVoorVraagSeconden { get; set; } = 600;

    private double? _onbevestigdSinds;
    private double _stapSinds;
    public int Stap { get; private set; }

    /// <summary>Seconden sinds het eerste wisselcommando zonder terugmelding (null = alles teruggemeld).</summary>
    public double? OnbevestigdSinds => _onbevestigdSinds;

    /// <summary>Een wisselcommando is verstuurd (nu = seconden op een doorlopende klok).</summary>
    public void Commando(double nu) => _onbevestigdSinds ??= nu;

    /// <summary>Een terugmelding ontvangen: de Dinamo werkt, alles terug naar het begin. Geeft true als er een herstel liep (voor het logboek).</summary>
    public bool Terugmelding()
    {
        bool liep = Stap > 0;
        _onbevestigdSinds = null; Stap = 0;
        return liep;
    }

    /// <summary>Elke tik (200 ms) aangeroepen: welke actie moet nu gebeuren?</summary>
    public Actie Tik(double nu)
    {
        if (Seconden <= 0 || _onbevestigdSinds is not double begin) return Actie.Niets;
        switch (Stap)
        {
            case 0 when nu - begin >= Seconden: Stap = 1; _stapSinds = nu; return Actie.ResetFault;
            case 1 when nu - _stapSinds >= Seconden: Stap = 2; _stapSinds = nu; return Actie.OpnieuwVerbinden;
            case 2 when nu - _stapSinds >= Seconden && nu - begin >= MinimaalVoorVraagSeconden: Stap = 3; _stapSinds = nu; return Actie.MarcoVragen;
            default: return Actie.Niets;
        }
    }
}
