using System.Linq;
using System.Windows;
using System.Windows.Threading;
using Baanverkenner.Kern;

namespace Baanverkenner;

/// <summary>BUG #658 (Marco 24-12): toont elke gereden sectieovergang met de wisselstand van dat moment (zie <see cref="OvergangenTabel"/>);
/// ververst elke 2 s, net als het melderschema, zodat Marco tijdens het rijden kan meelezen.</summary>
public partial class OvergangenWindow : Window
{
    private readonly Func<Kennis2?> _bron;
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(2) };
    private string _vorige = "";

    public OvergangenWindow(Func<Kennis2?> bron)
    {
        InitializeComponent();
        _bron = bron;
        Ververs(true);
        _timer.Tick += (_, _) => { if (AutoVerversen.IsChecked == true) Ververs(false); };
        _timer.Start();
        Closed += (_, _) => _timer.Stop();
    }

    /// <summary>Leest de kennis opnieuw; alleen als er iets veranderd is wordt de tabel vervangen (dan blijft scrollen rustig).
    /// Een fout (de verkenner werkt de lijst net bij) wordt genegeerd: de volgende keer lukt het wel.</summary>
    private void Ververs(bool altijd)
    {
        try
        {
            var k = _bron();
            if (k is null) { KopTekst.Text = "Nog geen verkenning met module 2 bezig."; return; }
            var regels = OvergangenTabel.Maak(k);
            if (AlleenSplitsingen.IsChecked == true) regels = regels.Where(r => r.Splitsing.Length > 0).ToList();
            // BUG #676 (Marco 26-12: "24 vooruit via 14 naar 21 en in dezelfde seconde 21 achteruit via 29 naar 24, hoe moet ik dit lezen?"): de berekende
            // regels voor de andere richting staan standaard uit; alleen wat echt gereden is.
            if (OokAfgeleid.IsChecked != true) regels = regels.Where(r => !r.Opmerking.StartsWith("afgeleid")).ToList();
            string sleutel = OvergangenTabel.Kop(k) + "|" + regels.Count + "|" + string.Join(";", regels.Take(5).Select(r => r.Laatst + r.Van + r.Naar + r.Aantal));
            KopTekst.Text = OvergangenTabel.Kop(k);
            if (!altijd && sleutel == _vorige) return;
            _vorige = sleutel;
            Tabel.ItemsSource = regels;
        }
        catch { /* volgende keer */ }
    }

    private void Ververs_Click(object sender, RoutedEventArgs e) => Ververs(true);
}
