using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Threading;
using GtTelemetry.App.Input;

namespace GtTelemetry.App;

// The Force feedback card: NFSU2's own wheel effects, played on the wheel (Input/Nfsu2ForceFeedback.cs), or GTA VI's,
// made from the car's motion and the game's rumble (Input/GtaWheel.cs). Each game keeps its own strengths. The Wheel &
// pedals card (GTA VI) is here too: the virtual pad the wheel drives the game with.
public partial class MainWindow
{
    private sealed record FfbRow(string Mark, string Name, string Detail, double Opacity);

    private Nfsu2ForceFeedback? ffb;
    private GtaWheel? gtaWheel;
    private DispatcherTimer? ffbTimer;
    private bool ffbLoading;
    private string ffbShown = "";
    private bool? ffbShownForGta;

    private bool FfbForGta => state.UsesVodka;

    private void SetUpFfb()
    {
        ChromeExtension.Write();   // keeps a loaded extension up to date with the app
        LoadFfbSettings();
        var window = new WindowInteropHelper(this).Handle;
        ffb = new Nfsu2ForceFeedback(state, window);
        gtaWheel = new GtaWheel(state, window);
        ffbTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(100) };
        ffbTimer.Tick += (_, _) => ShowFfb();
        ffbTimer.Start();
    }

    /// <summary>The card's controls from the settings of the game it's for (NFSU2's or GTA's).</summary>
    private void LoadFfbSettings()
    {
        ffbLoading = true;
        var s = state.Settings;
        bool gta = FfbForGta;
        ffbShownForGta = gta;
        FfbEnabledBox.IsChecked = gta ? s.GtaFfbEnabled : s.FfbEnabled;
        FfbEnabledBox.Content = gta ? "Force feedback on the wheel" : "Play the game's wheel effects";
        FfbStrengthSlider.Value = gta ? s.GtaFfbStrength : s.FfbStrength;
        FfbConstantSlider.Value = gta ? s.GtaFfbCornering : s.FfbConstant;
        FfbVibrationSlider.Value = gta ? s.GtaFfbVibration : s.FfbVibration;
        FfbSpringSlider.Value = gta ? s.GtaFfbSpring : s.FfbSpring;
        FfbDamperSlider.Value = gta ? s.GtaFfbDamper : s.FfbDamper;
        FfbConstantLabel.Text = gta ? "Cornering" : "Steering force";
        FfbConstantLabel.ToolTip = FfbConstantSlider.ToolTip = gta
            ? "The pull of the tyres as the car corners: the wheel gets heavier in a turn and lighter when the car slides."
            : "The force the game puts on the steering as the car turns and grips.";
        FfbVibrationLabel.ToolTip = FfbVibrationSlider.ToolTip = gta
            ? "The game's own rumble (bumps, crashes, gunfire, the engine), as the wheel's vibration."
            : "Road, engine and impact vibrations.";
        FfbSpringLabel.ToolTip = FfbSpringSlider.ToolTip = gta
            ? "Pulls the wheel back to the middle like a real car, measured against Full lock on the Controls tab: some when stopped, firmer with speed."
            : "The spring that centres the wheel (when stopped).";
        FfbDamperLabel.ToolTip = FfbDamperSlider.ToolTip = gta
            ? "Weight in the wheel, a little more with speed. Steadies strong wheels."
            : "The weight the game adds to the wheel.";
        FfbInvertBox.IsChecked = s.GtaFfbInvert;
        FfbGtaRow.Visibility = gta ? Visibility.Visible : Visibility.Collapsed;
        ChromeExtensionButton.Visibility = gta ? Visibility.Collapsed : Visibility.Visible;
        GtaWheelBox.IsChecked = s.GtaWheelEnabled;
        LoadFfbWheels();
        ffbShown = "";
        ffbLoading = false;
    }

    private void ChromeExtension_Click(object sender, RoutedEventArgs e)
    {
        if (!ChromeExtension.Write())
        {
            MessageBox.Show(this, $"Couldn't write the extension to {ChromeExtension.Folder}.", "Chrome extension", MessageBoxButton.OK, MessageBoxImage.Error);
            return;
        }
        try { Clipboard.SetText(ChromeExtension.Folder); } catch { }
        bool chrome = ChromeExtension.OpenChrome();
        MessageBox.Show(this,
            (chrome ? "Chrome is open on its extensions page.\n\n" : "Open Chrome and go to chrome://extensions.\n\n") +
            "1. Turn on Developer mode (top right).\n" +
            "2. Click Load unpacked.\n" +
            "3. Paste the folder into the address bar (it's on the clipboard) and click Select Folder:\n" +
            $"    {ChromeExtension.Folder}\n" +
            "4. Reload nfsu2.xyz.\n\n" +
            "If it's already there, click its reload arrow instead.",
            "Chrome extension", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private void ShutdownFfb()
    {
        ffbTimer?.Stop();
        ffb?.Dispose();
        ffb = null;
        gtaWheel?.Dispose();
        gtaWheel = null;
    }

    private void LoadFfbWheels()
    {
        var wheels = FfbPlayer.Wheels();
        bool was = ffbLoading;
        ffbLoading = true;
        FfbWheelBox.ItemsSource = wheels;
        FfbWheelBox.SelectedItem = wheels.FirstOrDefault(w => w.Instance.ToString() == state.Settings.FfbWheel) ?? wheels.FirstOrDefault();
        ffbLoading = was;
    }

    // GTA's effect names, for what they are there.
    private static readonly Dictionary<string, string> GtaEffectNames = new()
    {
        ["Constant"] = "Cornering", ["Spring"] = "Centring", ["Damper"] = "Damper", ["Sine"] = "Vibration",
    };

    private void ShowFfb()
    {
        if (ffbShownForGta != FfbForGta) LoadFfbSettings();
        if (GtaWheelCard.Visibility == Visibility.Visible && gtaWheel != null) ShowGtaWheel(gtaWheel);
        if (FfbCard.Visibility != Visibility.Visible) return;
        bool gta = FfbForGta;
        string status;
        bool error;
        IReadOnlyList<FfbShown> list;
        if (gta && gtaWheel != null) (status, error, list) = (gtaWheel.FfbStatus, gtaWheel.FfbError, gtaWheel.Effects);
        else if (!gta && ffb != null) (status, error, list) = (ffb.Status, ffb.HasError, ffb.Effects);
        else return;
        FfbStatus.Text = status;
        FfbStatus.Foreground = error ? (System.Windows.Media.Brush)FindResource("ErrorTextBrush") : (System.Windows.Media.Brush)FindResource("TextSecondaryBrush");
        string key = string.Join("|", list.Select(e => $"{e.Slot}{e.Name}{e.Detail}{e.Playing}"));
        if (key == ffbShown) return;
        ffbShown = key;
        FfbList.ItemsSource = list.OrderByDescending(e => e.Playing).ThenBy(e => e.Slot)
            .Select(e => new FfbRow(e.Playing ? "" : "", gta ? GtaEffectNames.GetValueOrDefault(e.Name, e.Name) : e.Name, e.Detail, e.Playing ? 1.0 : 0.5)).ToList();
    }

    private void ShowGtaWheel(GtaWheel w)
    {
        GtaPadStatus.Text = w.PadStatus + (w.ModStatus is { } mod && !w.InGame ? "\n" + mod : "");
        GtaPadStatus.Foreground = w.PadError ? (System.Windows.Media.Brush)FindResource("ErrorTextBrush") : (System.Windows.Media.Brush)FindResource("TextSecondaryBrush");
        var p = w.Pad;
        var m = state.Gta.Latest.Motion;
        var (large, small) = w.Rumble;
        GtaPadLive.Text = $"Stick {p.LeftX,6:+0.00;-0.00; 0.00}  Gas {p.RightTrigger,4:0%}  Brake {p.LeftTrigger,4:0%}" +
            (p.Buttons.Count > 0 ? "  " + string.Join(" ", p.Buttons).ToUpperInvariant() : "") +
            (m.Valid ? $"\nSideways {m.LocalAccel.X / 9.81f,5:+0.00;-0.00; 0.00} g  Rumble {large,3}/{small,3}" : $"\nRumble {large,3}/{small,3}");
    }

    private void GtaWheel_Changed(object sender, RoutedEventArgs e)
    {
        if (ffbLoading) return;
        state.Settings.GtaWheelEnabled = GtaWheelBox.IsChecked == true;
        state.Settings.Save();
    }

    private void FfbEnabled_Changed(object sender, RoutedEventArgs e)
    {
        if (ffbLoading) return;
        bool on = FfbEnabledBox.IsChecked == true;
        if (FfbForGta) state.Settings.GtaFfbEnabled = on;
        else state.Settings.FfbEnabled = on;
        state.Settings.Save();
    }

    private void FfbInvert_Changed(object sender, RoutedEventArgs e)
    {
        if (ffbLoading) return;
        state.Settings.GtaFfbInvert = FfbInvertBox.IsChecked == true;
        state.Settings.Save();
    }

    private void FfbTest_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is string dir && int.TryParse(dir, out int d)) gtaWheel?.Test(d);
    }

    private void FfbWheelBox_DropDownOpened(object? sender, EventArgs e) => LoadFfbWheels();

    private void FfbWheelBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (ffbLoading || FfbWheelBox.SelectedItem is not FfbWheel w) return;
        state.Settings.FfbWheel = w.Instance.ToString();
        state.Settings.Save();
    }

    private void FfbSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (sender is not Slider slider || FindName(slider.Name.Replace("Slider", "Text")) is not TextBlock text) return;
        int v = (int)slider.Value;
        text.Text = $"{v}%";
        if (ffbLoading) return;
        var s = state.Settings;
        bool gta = FfbForGta;
        switch (slider.Name)
        {
            case nameof(FfbStrengthSlider): if (gta) s.GtaFfbStrength = v; else s.FfbStrength = v; break;
            case nameof(FfbConstantSlider): if (gta) s.GtaFfbCornering = v; else s.FfbConstant = v; break;
            case nameof(FfbVibrationSlider): if (gta) s.GtaFfbVibration = v; else s.FfbVibration = v; break;
            case nameof(FfbSpringSlider): if (gta) s.GtaFfbSpring = v; else s.FfbSpring = v; break;
            case nameof(FfbDamperSlider): if (gta) s.GtaFfbDamper = v; else s.FfbDamper = v; break;
        }
        s.Save();
    }
}
