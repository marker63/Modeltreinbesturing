namespace Modeltreinbesturing.Hardware;

/// <summary>De standaard "hardware": doet niets echts, alles blijft pure software-
/// simulatie zoals de rest van Modeltreinbesturing al werkte. Dit is expliciet gemaakt als
/// een eigen implementatie (in plaats van "geen interface = null-checks overal") zodat
/// alle aanroepende code hetzelfde blijft, ongeacht of er straks wel/geen hardware is.</summary>
public class SimulatieHardware : IHardwareInterface
{
    public bool Verbonden { get; private set; }
    public string Naam => "Simulatie (geen hardware)";

    // (BUG #466: lege add/remove - deze hardware vuurt dit nooit; zo geen waarschuwing CS0067 "event is never used" in Visual Studio)
    public event Action<int, bool>? BezetmeldingGewijzigd { add { } remove { } }
    public event Action<string>? StatusBericht;
    // (BUG #466: lege add/remove - deze hardware vuurt dit nooit; zo geen waarschuwing CS0067 "event is never used" in Visual Studio)
    public event Action<bool>? KortsluitingStatusGewijzigd { add { } remove { } }

    public Task VerbindenAsync(string comPoort)
    {
        Verbonden = true;
        StatusBericht?.Invoke("Simulatiemodus actief - geen echte hardware aangesloten.");
        return Task.CompletedTask;
    }

    public void Ontkoppelen()
    {
        Verbonden = false;
    }

    public void ZetWissel(int adres, bool afbuigend)
    {
        HardwareCommunicatieLog.Log("Uit", $"[Simulatie] ZetWissel(adres={adres}, afbuigend={afbuigend}) - geen echte hardware, puur ter info.");
    }

    public void ZetSein(int adres, bool onveiligRood)
    {
        HardwareCommunicatieLog.Log("Uit", $"[Simulatie] ZetSein(adres={adres}, onveiligRood={onveiligRood}) - geen echte hardware, puur ter info.");
    }

    public void ZetLocSnelheid(int decoderAdres, int stap, bool vooruit, int blokNummer = 0, int stappen = 126)
    {
        HardwareCommunicatieLog.Log("Uit", $"[Simulatie] ZetLocSnelheid(decoderAdres={decoderAdres}, stap={stap}, vooruit={vooruit}) - geen echte hardware, puur ter info.");
    }

    /// <summary>BUG #458: in de simulatie ook analoge blokken (alleen in het log), zodat een analoge loc in de simulatie net zo rijdt als een DCC-loc.</summary>
    public bool OndersteuntAnaloog => true;
    public void ZetAnaloogSnelheid(int blokNummer, int snelheid, bool polariteitPositief, bool urgent = false) =>
        HardwareCommunicatieLog.Log("Uit", $"[Simulatie] Analoog blok {blokNummer}: snelheid {snelheid} van 63, polariteit {(polariteitPositief ? "positief" : "negatief")} - geen echte hardware.");
    public void ZetAnaloogLicht(int blokNummer, bool aan) =>
        HardwareCommunicatieLog.Log("Uit", $"[Simulatie] Analoog blok {blokNummer}: licht (HFI) {(aan ? "aan" : "uit")} - geen echte hardware.");

    public void ZetFunctie(int decoderAdres, int functieNummer, bool aan, int blokNummer = 0)
    {
        HardwareCommunicatieLog.Log("Uit", $"[Simulatie] ZetFunctie(decoderAdres={decoderAdres}, F{functieNummer}, aan={aan}) - geen echte hardware, puur ter info.");
    }

    public void Noodstop()
    {
        HardwareCommunicatieLog.Log("Uit", "[Simulatie] Noodstop() - geen echte hardware, de software-noodstop in TreinrouteWindow regelt dit al.");
    }
}
