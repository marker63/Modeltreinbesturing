using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Threading;
using Baanverkenner.Kern;
using Modeltreinbesturing.Model;

namespace Modeltreinbesturing;

/// <summary>
/// WAT (BUG #468, Marco 30-11 16:18): een loc uit het project met de hand laten rijden (schuifregelaar omhoog = vooruit, omlaag = achteruit) en de
/// locfuncties schakelen, vanuit het baanplan (kijkscherm), het baanontwerp en het blokkenschema. De logica is dezelfde als de rijregelaar van de
/// Baanverkenner (<see cref="Rijregelaar"/> in Baanverkenner.Kern); alleen het versturen gaat hier via de <see cref="HardwareBeheerder"/>.
/// WAAROM via de HardwareBeheerder: die zet een analoge loc om naar analoge blokspanning en stuurt nooit een commando naar het blok van een andere
/// (analoge) loc - de regel "nooit twee locs in één blok" (Marco 29-11 18:32).
/// Bij Dinamo gaat elk commando naar alle blokken van het project, zodat de loc overal rijdt waar hij staat (ook over blokgrenzen).
/// Een loc die op dat moment automatisch rijdt (treinroute) kan niet met de hand bestuurd worden: twee bestuurders tegelijk geeft rare ritten.
/// </summary>
public partial class RijregelaarWindow : Window
{
    private readonly HardwareBeheerder _hw;
    private readonly TreinBeheerder _treinen;
    private readonly BlokBeheerder _blokken;
    private readonly Func<Trein, bool> _rijdtAutomatisch;
    private readonly DispatcherTimer _timer;
    private Rijregelaar? _regelaar;
    private Trein? _loc;
    private readonly List<ToggleButton> _functieKnoppen = new();
    private bool _bijwerken;

    /// <param name="rijdtAutomatisch">True als de loc nu een automatische rit (treinroute) rijdt.</param>
    public RijregelaarWindow(HardwareBeheerder hw, TreinBeheerder treinen, BlokBeheerder blokken, Func<Trein, bool> rijdtAutomatisch, Trein? beginLoc = null)
    {
        InitializeComponent();
        _hw = hw;
        _treinen = treinen;
        _blokken = blokken;
        _rijdtAutomatisch = rijdtAutomatisch;

        for (int f = 0; f <= 28; f++)
        {
            var knop = new ToggleButton { Content = Rijregelaar.FunctieNaam(f), Tag = f, MinWidth = f == 0 ? 96 : 52, Margin = new Thickness(0, 0, 6, 6), Padding = new Thickness(6, 4, 6, 4) };
            knop.Checked += Functie_Gewijzigd;
            knop.Unchecked += Functie_Gewijzigd;
            _functieKnoppen.Add(knop);
            FunctiePaneel.Children.Add(knop);
        }
        PreviewKeyDown += Venster_PreviewKeyDown;

        // WAT: de locs uit het project; de eerste keuze is de meegegeven loc, anders de eerste die op de baan staat.
        var lijst = _treinen.Treinen.Where(t => t.DecoderAdres > 0).ToList();
        LocCombo.ItemsSource = lijst.Select(t => new LocKeuze(t, $"{t.Omschrijving} ({(t.IsAnaloog ? "analoog, nr" : "adres")} {t.DecoderAdres})")).ToList();
        LocCombo.DisplayMemberPath = nameof(LocKeuze.Tekst);
        var begin = beginLoc ?? lijst.FirstOrDefault(t => _blokken.Blokken.Any(b => _blokken.LocOpBlok(b) == t)) ?? lijst.FirstOrDefault();
        LocCombo.SelectedItem = ((IEnumerable<LocKeuze>)LocCombo.ItemsSource).FirstOrDefault(k => k.Trein == begin);
        if (lijst.Count == 0) ToonMelding("Er zijn nog geen locs met een adres: eerst in Beheren -> Treinen beheren een loc aanmaken.");

        // WAT: een paar keer per seconde de stand versturen (alleen als hij veranderd is). WAAROM: zie Rijregelaar.ZetRegelaar.
        _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(300) };
        _timer.Tick += (_, _) => Tik();
        _timer.Start();
    }

    private sealed record LocKeuze(Trein Trein, string Tekst);

    private void LocCombo_SelectionChanged(object sender, SelectionChangedEventArgs e) => MaakRegelaar();

    /// <summary>WAT: een regelaar maken voor de gekozen loc. De vorige loc wordt eerst stilgezet.</summary>
    private void MaakRegelaar()
    {
        _regelaar?.Stop();
        _regelaar?.Dispose();
        _regelaar = null;
        _loc = (LocCombo.SelectedItem as LocKeuze)?.Trein;
        if (_loc is null) { WerkBij(); return; }
        var loc = _loc;
        int adres = loc.DecoderAdres;
        int stappen = loc.IsAnaloog ? 63 : loc.DecoderStappen;
        var blokken = _blokken.Blokken.Select(b => b.Nummer).Where(n => n > 0).Distinct().OrderBy(n => n).ToList();
        bool vooruitOmgekeerd = loc.OmgekeerdeRijrichting;
        _regelaar = new Rijregelaar(_hw.Huidige, adres, stappen, blokken,
            stuur: (stap, vooruit, blok, urgent) =>
            {
                bool v = vooruitOmgekeerd ? !vooruit : vooruit;   // zie Trein.OmgekeerdeRijrichting
                if (urgent && stap == 0) _hw.StuurStopNaarAlleBlokken(adres, v, new[] { blok }, stappen);
                else _hw.StuurLocSnelheidCommando(adres, stap, v, blok, stappen);
            },
            functie: (nr, aan, blok) => _hw.StuurFunctieCommando(adres, nr, aan, blok));
        _regelaar.Melding += m => Dispatcher.InvokeAsync(() => ToonMelding(m));
        _bijwerken = true;
        Regelaar.Minimum = -_regelaar.Stappen;
        Regelaar.Maximum = _regelaar.Stappen;
        Regelaar.TickFrequency = _regelaar.Stappen > 28 ? 2 : 1;
        Regelaar.LargeChange = Math.Max(2, _regelaar.Stappen / 7);
        Regelaar.Value = 0;
        foreach (var k in _functieKnoppen) { k.IsChecked = false; k.Visibility = loc.IsAnaloog && (int)k.Tag! > 0 ? Visibility.Collapsed : Visibility.Visible; }
        _bijwerken = false;
        var plek = _blokken.Blokken.FirstOrDefault(b => _blokken.LocOpBlok(b) == loc);
        BlokkenTekst.Text = (plek is null ? "Staat niet op de baan (niet geplaatst). " : $"Staat in blok {plek.Nummer}. ")
            + (_hw.Huidige.LocCommandoVereistBlok ? $"Commando's gaan naar alle blokken ({blokken.Count}); nooit naar het blok van een andere analoge loc." : $"Centrale {_hw.Huidige.Naam}: de decoder wordt rechtstreeks aangestuurd.")
            + (loc.IsAnaloog ? " Analoge loc: rijden = analoge spanning op het blok, licht = HFI; andere functies bestaan niet." : "");
        ToonMelding($"{loc.Omschrijving} klaar ({stappen} rijstappen). Schuif omhoog = vooruit, omlaag = achteruit; spatie = stop. Nog niet getest op de baan.");
        WerkBij();
    }

    private void Tik()
    {
        // WAT: is er intussen een andere verbinding gemaakt, dan een nieuwe regelaar voor die verbinding.
        if (_regelaar is not null && !ReferenceEquals(_regelaar.Hardware, _hw.Huidige)) MaakRegelaar();
        WerkBij();
        if (_regelaar is null || Geblokkeerd) return;
        _regelaar.VerstuurIndienGewijzigd();
    }

    /// <summary>WAAROM: tijdens een automatische rit van deze loc stuurt het rijvenster hem; twee bestuurders tegelijk geeft rare ritten.</summary>
    private bool Geblokkeerd => !_hw.Huidige.Verbonden || (_loc is not null && _rijdtAutomatisch(_loc));

    private void WerkBij()
    {
        bool aan = _regelaar is not null && !Geblokkeerd;
        Regelaar.IsEnabled = aan;
        StopKnop.IsEnabled = aan;
        foreach (var k in _functieKnoppen) k.IsEnabled = aan;
        NoodstopKnop.IsEnabled = _hw.Huidige.Verbonden;
        if (_loc is not null && _rijdtAutomatisch(_loc))
        {
            StandTekst.Text = "Rijdt automatisch";
            if (_regelaar is not null && (_regelaar.Gewenst != 0 || _regelaar.Verstuurd is not null))
            {
                _regelaar.Vergeet();
                _bijwerken = true; Regelaar.Value = 0; _bijwerken = false;
            }
        }
        else if (!_hw.Huidige.Verbonden) StandTekst.Text = "Niet verbonden";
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
        _bijwerken = true; Regelaar.Value = 0; _bijwerken = false;
        WerkBij();
    }

    private void Noodstop_Click(object sender, RoutedEventArgs e)
    {
        if (_regelaar is not null) _regelaar.Noodstop();
        else if (_hw.Huidige.Verbonden) _hw.Huidige.Noodstop();
        _bijwerken = true; Regelaar.Value = 0; _bijwerken = false;
        ToonMelding("Noodstop gegeven: de centrale heeft de rijspanning weggehaald.");
        WerkBij();
    }

    private void Functie_Gewijzigd(object sender, RoutedEventArgs e)
    {
        if (_bijwerken || _regelaar is null || sender is not ToggleButton { Tag: int nr } knop) return;
        _regelaar.ZetFunctie(nr, knop.IsChecked == true);
    }

    /// <summary>WAT: pijltje omhoog/omlaag = één stap, PageUp/PageDown = grotere stap, spatie = stop.</summary>
    private void Venster_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (_regelaar is null || !Regelaar.IsEnabled) return;
        if (e.OriginalSource is TextBox or ComboBox) return;
        switch (e.Key)
        {
            case Key.Space: Stop(); e.Handled = true; break;
            case Key.Up: Regelaar.Value = Math.Min(Regelaar.Maximum, Regelaar.Value + 1); e.Handled = true; break;
            case Key.Down: Regelaar.Value = Math.Max(Regelaar.Minimum, Regelaar.Value - 1); e.Handled = true; break;
            case Key.PageUp: Regelaar.Value = Math.Min(Regelaar.Maximum, Regelaar.Value + Regelaar.LargeChange); e.Handled = true; break;
            case Key.PageDown: Regelaar.Value = Math.Max(Regelaar.Minimum, Regelaar.Value - Regelaar.LargeChange); e.Handled = true; break;
        }
    }

    /// <summary>WAT: bij sluiten de loc stilzetten (behalve als hij automatisch rijdt). WAAROM: anders rijdt hij door zonder regelaar.</summary>
    private void Window_Closing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        _timer.Stop();
        if (_regelaar is not null && _hw.Huidige.Verbonden && !(_loc is not null && _rijdtAutomatisch(_loc))) _regelaar.Stop();
        _regelaar?.Dispose();
    }
}
