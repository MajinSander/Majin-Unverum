using System;
using System.Diagnostics;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace SparkingUnverum.UI
{
    // Settings of fakekey2k's Upscaler (DLSS / FSR) and the game values it follows: resolution scale and frame limit
    public partial class UpscalerWindow : Window
    {
        private readonly GamePaths paths;
        private readonly bool installed;
        private UpscalerSettings.GameValues game;
        private bool loading = true;
        private bool snapping;

        public UpscalerWindow(GamePaths paths)
        {
            InitializeComponent();
            WindowHelper.CenterOnMain(this);
            this.paths = paths;
            CreditRun.Text = Loc.T("Upscaler.CreditLink", UpscalerSettings.ModName);
            ScaleSlider.Minimum = UpscalerSettings.MinScale;
            ScaleSlider.Maximum = UpscalerSettings.MaxScale;
            foreach (var limit in UpscalerSettings.FrameLimits)
                FrameLimitBox.Items.Add(new ComboBoxItem { Content = LimitText(limit), Tag = limit });

            installed = UpscalerSettings.IsInstalled(paths);
            Show(UpscalerSettings.Read(paths));
            ShowGame(UpscalerSettings.ReadGame());
            ShowFpsCap();
            ShowState();
            loading = false;
            Refresh();
        }

        private static string LimitText(int limit) => limit == 0 ? Loc.T("Upscaler.NoLimit") : Loc.T("Upscaler.Fps", limit);

        public int Scale => (int)Math.Round(ScaleSlider.Value);

        private void ShowState()
        {
            var running = GameProcess.IsRunning();
            if (installed)
                StatusText.Text = Loc.T("Upscaler.StateInstalled", UpscalerSettings.InstalledName(paths) ?? UpscalerSettings.ModName);
            else
                StatusText.Text = Loc.T("Upscaler.StateMissing");
            DownloadButton.Visibility = installed ? Visibility.Collapsed : Visibility.Visible;
            SettingsPanel.Visibility = installed ? Visibility.Visible : Visibility.Collapsed;
            SaveButton.IsEnabled = !running;
            RecommendedButton.IsEnabled = installed;
            SaveText.Text = running ? Loc.T("Upscaler.GameRunning")
                : !UpscalerSettings.HasGameSettings ? Loc.T("Upscaler.NoGameSettings")
                : Loc.T("Upscaler.SaveHint");
        }

        private void Show(UpscalerSettings.Values values)
        {
            EnabledCheck.IsChecked = values.Enabled;
            TechniqueBox.SelectedIndex = values.Upscaler;
            PresetBox.SelectedIndex = Array.IndexOf(UpscalerSettings.RenderPresets, values.RenderPreset) is var p && p >= 0 ? p : 0;
            FsrBox.SelectedIndex = Array.IndexOf(UpscalerSettings.FsrVersions, values.FsrVersion) is var f && f >= 0 ? f : 0;
            Int8Check.IsChecked = values.Fsr4ForceInt8;
            MotionBox.SelectedIndex = values.MotionVectors;
            FrameGenCheck.IsChecked = values.FrameGen;
            BackendBox.SelectedIndex = values.FrameGenBackend;
        }

        public UpscalerSettings.Values Values => new()
        {
            Enabled = EnabledCheck.IsChecked == true,
            Upscaler = TechniqueBox.SelectedIndex == 1 ? 1 : 0,
            RenderPreset = UpscalerSettings.RenderPresets[Math.Max(PresetBox.SelectedIndex, 0)],
            FsrVersion = UpscalerSettings.FsrVersions[Math.Max(FsrBox.SelectedIndex, 0)],
            Fsr4ForceInt8 = Int8Check.IsChecked == true,
            MotionVectors = Math.Max(MotionBox.SelectedIndex, 0),
            FrameGen = FrameGenCheck.IsChecked == true,
            FrameGenBackend = BackendBox.SelectedIndex == 1 ? 1 : 0
        };

        private void ShowGame(UpscalerSettings.GameValues values)
        {
            game = values;
            ScaleSlider.Value = values.Scale;
            SelectLimit(values.FrameLimit);
            AntiAliasingText.Visibility = values.AntiAliasing >= 0 && values.AntiAliasing < 2 ? Visibility.Visible : Visibility.Collapsed;
        }

        // A limit the list doesn't have (written by hand or by the game) is shown as it is
        private void SelectLimit(int limit)
        {
            var item = FrameLimitBox.Items.OfType<ComboBoxItem>().FirstOrDefault(i => (int)i.Tag == limit);
            if (item == null)
            {
                item = new ComboBoxItem { Content = LimitText(limit), Tag = limit };
                FrameLimitBox.Items.Insert(FrameLimitBox.Items.Count - 1, item);
            }
            FrameLimitBox.SelectedItem = item;
        }

        public int FrameLimit => FrameLimitBox.SelectedItem is ComboBoxItem { Tag: int limit } ? limit : 60;

        private void ShowFpsCap()
        {
            var (cap, unlocking, locking) = UpscalerSettings.CheckFpsCap(paths);
            FpsCapText.Text = cap switch
            {
                UpscalerSettings.FpsCap.Unlocked => Loc.T("Upscaler.FpsUnlocked", string.Join(", ", unlocking)),
                UpscalerSettings.FpsCap.Locked => Loc.T("Upscaler.FpsLocked", string.Join(", ", locking)),
                UpscalerSettings.FpsCap.Mixed => Loc.T("Upscaler.FpsMixed", string.Join(", ", unlocking), string.Join(", ", locking)),
                _ => Loc.T("Upscaler.FpsUnknown")
            };
            FpsCapLinkPanel.Visibility = cap == UpscalerSettings.FpsCap.Unlocked ? Visibility.Collapsed : Visibility.Visible;
        }

        // What depends on other choices: DLSS or FSR options, the Frame Generation backend, the render size
        private void Refresh()
        {
            if (loading || ScaleText == null)
                return;
            var fsr = TechniqueBox.SelectedIndex == 1;
            DlssPanel.Visibility = fsr ? Visibility.Collapsed : Visibility.Visible;
            FsrPanel.Visibility = fsr ? Visibility.Visible : Visibility.Collapsed;
            BackendPanel.IsEnabled = FrameGenCheck.IsChecked == true;

            var scale = Scale;
            ScaleText.Text = $"{scale} %";
            var mode = UpscalerSettings.Mode(scale);
            var modeText = Loc.T("Upscaler.Mode" + mode);
            if (game.Width > 0 && game.Height > 0)
            {
                var (w, h) = UpscalerSettings.RenderSize(game.Width, game.Height, scale);
                RenderText.Text = EnabledCheck.IsChecked != true ? Loc.T("Upscaler.RenderOff", w, h, game.Width, game.Height)
                    : Loc.T(fsr ? "Upscaler.RenderFsr" : "Upscaler.RenderDlss", w, h, game.Width, game.Height, modeText);
            }
            else
                RenderText.Text = EnabledCheck.IsChecked != true ? "" : Loc.T(fsr ? "Upscaler.RenderFsrNoSize" : "Upscaler.RenderDlssNoSize", modeText);
        }

        private void Option_Changed(object sender, RoutedEventArgs e) => Refresh();

        private void ScaleSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            // Dragging is pulled to the DLSS modes, the arrow keys still move one by one
            if (!snapping)
            {
                snapping = true;
                ScaleSlider.Value = Mouse.LeftButton == MouseButtonState.Pressed ? UpscalerSettings.Snap(e.NewValue) : Math.Round(e.NewValue);
                snapping = false;
            }
            Refresh();
        }

        private void ScalePreset_Click(object sender, RoutedEventArgs e) => ScaleSlider.Value = int.Parse((string)((Button)sender).Tag);

        // DLSS on at Quality with NVIDIA's own model; the frame limit is left as it is
        private void Recommended_Click(object sender, RoutedEventArgs e)
        {
            Show(new UpscalerSettings.Values { Enabled = true, Upscaler = TechniqueBox.SelectedIndex == 1 ? 1 : 0, FrameGen = FrameGenCheck.IsChecked == true });
            ScaleSlider.Value = UpscalerSettings.QualityScale;
            Refresh();
        }

        private void Save_Click(object sender, RoutedEventArgs e)
        {
            if (GameProcess.IsRunning())
            {
                ShowState();
                return;
            }
            try
            {
                if (installed)
                    UpscalerSettings.Write(paths, Values);
                if (UpscalerSettings.HasGameSettings)
                    UpscalerSettings.WriteGame(installed ? Scale : game.Scale, FrameLimit);
                var values = Values;
                Global.logger.WriteLine(Loc.T("Upscaler.Saved", values.Upscaler == 1 ? "FSR" : "DLSS", values.Enabled ? Scale + " %" : "-", LimitText(FrameLimit)), LoggerType.Info);
                SaveText.Text = UpscalerSettings.HasGameSettings ? Loc.T("Upscaler.SavedNext") : Loc.T("Upscaler.SavedNoGame");
            }
            catch (Exception ex)
            {
                Global.logger.WriteLine(Loc.T("Upscaler.Error", ex.Message), LoggerType.Error);
                SaveText.Text = Loc.T("Upscaler.Error", ex.Message);
            }
        }

        private void ModPage_Click(object sender, RoutedEventArgs e) => Open(UpscalerSettings.ModUrl);

        private void UnlockFps_Click(object sender, RoutedEventArgs e) => Open(UpscalerSettings.UnlockFpsUrl);

        private static void Open(string url) => Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });

        private void Close_Click(object sender, RoutedEventArgs e) => Close();
    }
}
