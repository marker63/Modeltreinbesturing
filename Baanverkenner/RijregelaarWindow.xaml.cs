using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Threading;
using Baanverkenner.Kern;
using Modeltreinbesturing.Hardware;

namespace Baanverkenner;

/// <summary>
/// WAT: venster om een loc met de hand te laten rijden (schuifregelaar omhoog = vooruit, omlaag = achteruit) en de locfuncties
/// (licht F0, F1 t/m F28) te schakelen. Alle logica zit in <see cref="Rijregelaar"/> (Baanverkenner.Kern); dit venster geeft alleen
/// de knoppen door. WAAROM (Marco 29-11 08:33): een losse module om alle blokken van rijspanning te voorzien en de loc zelf te besturen.
/// </summary>
public partial class RijregelaarWindow : Window
{
    private readonly Func<IHardwareInterface?> _hw;
    private readonly Func<bool> _verkenningBezig;
    private readonly IReadOnlyList<int> _blokken;
    private readonly DispatcherTimer _timer;
    private Rijregelaar? _regelaar;
    private readonly List<ToggleButton> _functieKnoppen = new();
    private bool _bijwerken;

    /// <param name="hw">De huidige verbinding van het hoofdscherm (kan later wijzigen door ontkoppelen/verbinden).</param>
    /// <param name="locAdres">Decoderadres uit het hoofdscherm (2. Testloc), als beginwaarde.</param>
    /// <param name="stappen">Rijstappen uit het hoofdscherm, als beginwaarde.</param>
    /// <param name="blokken">Alle Dinamo-blokken uit het hoofdscherm (4. Dinamo -> Blokken).</param>
    /// <param name="verkenningBezig">True zolang er een verkenning of controle loopt: dan is de regelaar geblokkeerd.</param>
    public RijregelaarWindow(Func<IHardwareInterface?> hw, int locAdres, int stappen, IReadOnlyList<int> blokken, Func<bool> verkenningBezig)
    {
        InitializeComponent();
        _hw = hw;
        _verkenningBezig = verkenningBezig;
        _blokken = blokken;
        AdresBox.Text = locAdres > 0 ? locAdres.ToString() : "";
        StappenCombo.ItemsSource = new[] { 14, 28, 126 };
        StappenCombo.SelectedItem = stappen is 14 or 28 or 126 ? stappen : 28;

        // WAT: één knop per functie; F0 heet "Licht".
        for (int f = 0; f <= 28; f++)
        {
            var knop = new ToggleButton { Content = Rijregelaar.FunctieNaam(f), Tag = f, MinWidth = f == 0 ? 96 : 52, Margin = new Thickness(0, 0, 6, 6), Padding = new Thickness(6, 4, 6, 4) };
            knop.Checked += Functie_Gewijzigd;
            knop.Unchecked += Functie_Gewijzigd;
            _functieKnoppen.Add(knop);
            FunctiePaneel.Children.Add(knop);
        }

        PreviewKeyDown += Venster_PreviewKeyDown;

        // WAT: een paar keer per seconde de stand van de schuifregelaar versturen (alleen als hij veranderd is).
        // WAAROM: zie Rijregelaar.ZetRegelaar - elk commando gaat naar alle blokken en Dinamo verstuurt één bericht per 0,2 s.
        _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(300) };
        _timer.Tick += (_, _) => Tik();
        _timer.Start();

        MaakRegelaar();
    }

    /// <summary>WAT: (opnieuw) een regelaar maken voor het ingevulde adres en de rijstappen. De vorige loc wordt eerst stilgezet.</summary>
    private void MaakRegelaar()
    {
        _regelaar?.Stop();
        _regelaar?.Dispose();
        var hw = _hw();
        if (hw is null) { _regelaar = null; ToonMelding("Niet verbonden: verbind eerst in het hoofdscherm (1. Verbinding)."); WerkBij(); return; }
        if (!int.TryParse(AdresBox.Text.Trim(), out int adres) || adres < 1 || adres > 10239)
        {
            _regelaar = null;
            ToonMelding("Vul een geldig decoderadres in (1 t/m 10239) en klik op 'Overnemen'.");
            WerkBij();
            return;
        }
        int stappen = StappenCombo.SelectedItem is int s ? s : 28;
        _regelaar = new Rijregelaar(hw, adres, stappen, _blokken);
        _regelaar.Melding += m => Dispatcher.InvokeAsync(() => ToonMelding(m));
        _bijwerken = true;
        Regelaar.Minimum = -_regelaar.Stappen;
        Regelaar.Maximum = _regelaar.Stappen;
        Regelaar.TickFrequency = _regelaar.Stappen > 28 ? 2 : 1;
        Regelaar.LargeChange = Math.Max(2, _regelaar.Stappen / 7);
        Regelaar.Value = 0;
        foreach (var k in _functieKnoppen) k.IsChecked = false;
        _bijwerken = false;
        BlokkenTekst.Text = hw.LocCommandoVereistBlok
            ? (_regelaar.Blokken.Count == 0 ? "Blokken: geen ingesteld - vul in het hoofdscherm bij 4. Dinamo de blokken in." : $"Commando's gaan naar alle blokken: {string.Join(", ", _regelaar.Blokken)}.")
            : $"Centrale {hw.Naam}: de decoder wordt rechtstreeks aangestuurd.";
        if (hw.LocCommandoVereistBlok && _regelaar.Blokken.Count > 4)
            BlokkenTekst.Text += $" Dinamo verstuurt één bericht per 0,2 s, dus een nieuwe stand is na ongeveer {_regelaar.Blokken.Count * 0.2:0.0} s in alle blokken.";
        ToonMelding($"Loc {adres} ({stappen} rijstappen) klaar. Schuif omhoog = vooruit, omlaag = achteruit; spatie = stop.");
        WerkBij();
    }

    private void Tik()
    {
        // WAT: is er intussen opnieuw verbonden (andere verbinding), dan een nieuwe regelaar voor die verbinding.
        if (_hw() is { } hw && (_regelaar is null ? int.TryParse(AdresBox.Text.Trim(), out _) && !AdresBox.IsKeyboardFocusWithin : !ReferenceEquals(_regelaar.Hardware, hw))) MaakRegelaar();
        WerkBij();
        if (_regelaar is null || Geblokkeerd) return;
        _regelaar.VerstuurIndienGewijzigd();
    }

    /// <summary>WAAROM: tijdens een verkenning of controle stuurt de verkenner de loc; twee bestuurders tegelijk geeft rare ritten.</summary>
    private bool Geblokkeerd => _verkenningBezig() || _hw() is not { Verbonden: true };

    /// <summary>WAT: knoppen aan/uit zetten en de stand tonen.</summary>
    private void WerkBij()
    {
        bool aan = _regelaar is not null && !Geblokkeerd;
        Regelaar.IsEnabled = aan;
        StopKnop.IsEnabled = aan;
        foreach (var k in _functieKnoppen) k.IsEnabled = aan;
        NoodstopKnop.IsEnabled = _hw() is not null;
        if (_verkenningBezig())
        {
            StandTekst.Text = "Verkenning bezig";
            if (_regelaar is not null && (_regelaar.Gewenst != 0 || _regelaar.Verstuurd is not null))
            {
                _regelaar.Vergeet();
                _bijwerken = true; Regelaar.Value = 0; _bijwerken = false;
            }
        }
        else if (_regelaar is null) StandTekst.Text = "-";
        else
        {
            int w = _regelaar.Gewenst;
            StandTekst.Text = w == 0 ? "Stilstand" : w > 0 ? $"Vooruit {w}" : $"Achteruit {-w}";
        }
    }

    private void ToonMelding(string tekst) => MeldingTekst.Text = tekst;

    private void Regelaar_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_bijwerken || _regelaar is null) return;
        _regelaar.ZetRegelaar((int)Math.Round(e.NewValue));
        WerkBij();
    }

    private void Stop_Click(object sender, RoutedEventArgs e) => Stop();

    private void Stop()
    {
        if (_regelaar is null) return;
        _regelaar.Stop();
        _bijwerken = true;
        Regelaar.Value = 0;
        _bijwerken = false;
        WerkBij();
    }

    private void Noodstop_Click(object sender, RoutedEventArgs e)
    {
        if (_regelaar is not null) _regelaar.Noodstop();
        else _hw()?.Noodstop();
        _bijwerken = true;
        Regelaar.Value = 0;
        _bijwerken = false;
        ToonMelding("Noodstop gegeven: de centrale heeft de rijspanning weggehaald.");
        WerkBij();
    }

    private void Overnemen_Click(object sender, RoutedEventArgs e) => MaakRegelaar();

    private void Functie_Gewijzigd(object sender, RoutedEventArgs e)
    {
        if (_bijwerken || _regelaar is null || sender is not ToggleButton { Tag: int nr } knop) return;
        _regelaar.ZetFunctie(nr, knop.IsChecked == true);
    }

    /// <summary>WAT: pijltje omhoog/omlaag = één stap sneller vooruit/achteruit, PageUp/PageDown = grotere stap, spatie = stop.</summary>
    private void Venster_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (_regelaar is null || !Regelaar.IsEnabled) return;
        if (e.OriginalSource is TextBox) return;   // in het adresvak gewoon typen
        switch (e.Key)
        {
            case Key.Space: Stop(); e.Handled = true; break;
            case Key.Up: Regelaar.Value = Math.Min(Regelaar.Maximum, Regelaar.Value + 1); e.Handled = true; break;
            case Key.Down: Regelaar.Value = Math.Max(Regelaar.Minimum, Regelaar.Value - 1); e.Handled = true; break;
            case Key.PageUp: Regelaar.Value = Math.Min(Regelaar.Maximum, Regelaar.Value + Regelaar.LargeChange); e.Handled = true; break;
            case Key.PageDown: Regelaar.Value = Math.Max(Regelaar.Minimum, Regelaar.Value - Regelaar.LargeChange); e.Handled = true; break;
        }
    }

    /// <summary>WAT: bij sluiten de loc stilzetten. WAAROM: anders rijdt hij door zonder dat er nog een regelaar open is.</summary>
    private void Window_Closing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        _timer.Stop();
        if (_regelaar is not null && !_verkenningBezig() && _hw() is { Verbonden: true }) _regelaar.Stop();
        _regelaar?.Dispose();
    }
}
