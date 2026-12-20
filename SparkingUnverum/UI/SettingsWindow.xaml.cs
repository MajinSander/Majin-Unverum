using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace SparkingUnverum.UI
{
    public partial class SettingsWindow : Window
    {
        public bool ImportedMods { get; private set; }
        // Set by the main window, merges a group of folders
        public Func<DuplicateGroup, System.Threading.Tasks.Task<bool>> Merge { get; set; }
        public bool CheckAppUpdate { get; private set; }
        private bool loading = true;

        public SettingsWindow()
        {
            InitializeComponent();
            WindowHelper.CenterOnMain(this);
            LanguageBox.SelectedItem = LanguageBox.Items.OfType<ComboBoxItem>().FirstOrDefault(x => (string)x.Tag == Loc.Language);
            AppUpdatesCheckbox.IsChecked = Global.config.CheckAppUpdates;
            ModUpdatesCheckbox.IsChecked = Global.config.CheckModUpdatesOnStart;
            AboutText.Text = Loc.T("Settings.AboutText", App.Version);
            CreditsFovText.Text = Loc.T("Settings.CreditsFov", SparkingFov.ModName, SparkingFov.Author);
            ShowNexusAccount();
            NexusHandlerCheckbox.IsChecked = RegistryConfig.NxmIsOurs();
            loading = false;
        }

        private void Save()
        {
            Global.config.CheckAppUpdates = AppUpdatesCheckbox.IsChecked == true;
            Global.config.CheckModUpdatesOnStart = ModUpdatesCheckbox.IsChecked == true;
            Global.UpdateConfig();
        }

        private void LanguageBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (loading || LanguageBox.SelectedItem is not ComboBoxItem item)
                return;
            var language = (string)item.Tag;
            if (language == Loc.Language)
                return;
            Global.config.Language = language;
            Save();
            // The new language is shown in the question already
            Loc.Init(language);
            if (MessageBox.Show(Loc.T("Settings.RestartForLanguage"), "Majin Unverum", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
                App.Restart();
        }

        private void CheckUpdate_Click(object sender, RoutedEventArgs e)
        {
            CheckAppUpdate = true;
            Close();
        }

        private void Import_Click(object sender, RoutedEventArgs e)
        {
            if (ClassicImport.Run(this))
                ImportedMods = true;
        }

        private void Merge_Click(object sender, RoutedEventArgs e)
        {
            var window = new MergeWindow(Merge) { Owner = this };
            window.ShowDialog();
            if (window.Changed)
                ImportedMods = true;
        }

        private void Backups_Click(object sender, RoutedEventArgs e)
        {
            new BackupsWindow { Owner = this }.ShowDialog();
        }

        private async void RemoveMods_Click(object sender, RoutedEventArgs e)
        {
            if (GameProcess.IsRunning())
            {
                MessageBox.Show(Loc.T("Game.Running", Loc.T("Game.ActionRemove")), "Majin Unverum", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            var paths = GamePaths.Current;
            if (paths == null)
            {
                MessageBox.Show(Loc.T("Setup.ClickSetup"), "Majin Unverum", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            if (MessageBox.Show(Loc.T("Settings.RemoveModsConfirm"), "Majin Unverum", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
                return;
            IsEnabled = false;
            var movies = Path.Combine(paths.Content, "Movies");
            var splash = Path.Combine(paths.Content, "Splash");
            var sound = Directory.Exists(Path.Combine(paths.Content, "Sound")) ? Path.Combine(paths.Content, "Sound") : Path.Combine(paths.Content, "CriWareData");
            var ok = await System.Threading.Tasks.Task.Run(() => ModLoader.Restart(paths, movies, splash, sound));
            IsEnabled = true;
            MessageBox.Show(ok ? Loc.T("Settings.RemoveModsDone") : Loc.T("Build.Failed"), "Majin Unverum", MessageBoxButton.OK,
                ok ? MessageBoxImage.Information : MessageBoxImage.Warning);
        }

        private void RegisterLinks_Click(object sender, RoutedEventArgs e)
        {
            var ok = RegistryConfig.InstallGBHandler();
            MessageBox.Show(ok ? Loc.T("Settings.RegisterLinksDone") : Loc.T("Settings.RegisterLinksError"), "Majin Unverum", MessageBoxButton.OK,
                ok ? MessageBoxImage.Information : MessageBoxImage.Warning);
        }

        // ---------- Nexus Mods ----------

        private void ShowNexusAccount()
        {
            if (!NexusApi.HasKey)
                NexusAccountText.Text = Loc.T("Settings.NexusNoKey");
            else
                NexusAccountText.Text = Loc.T(Global.config.NexusPremium ? "Settings.NexusPremium" : "Settings.NexusFree", Global.config.NexusUser ?? "?");
        }

        private async void NexusCheck_Click(object sender, RoutedEventArgs e)
        {
            var key = NexusKeyBox.Password.Trim();
            if (key.Length == 0)
                key = NexusApi.ApiKey;
            if (string.IsNullOrEmpty(key))
            {
                MessageBox.Show(Loc.T("Settings.NexusPaste"), "Majin Unverum", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            IsEnabled = false;
            NexusAccountText.Text = Loc.T("Settings.NexusChecking");
            try
            {
                var account = await NexusApi.Validate(key);
                NexusApi.ApiKey = key;
                Global.config.NexusUser = account.Name;
                Global.config.NexusPremium = account.Premium;
                Global.UpdateConfig();
                NexusKeyBox.Clear();
                ShowNexusAccount();
                Global.logger.WriteLine(NexusAccountText.Text, LoggerType.Info);
            }
            catch (Exception ex)
            {
                NexusAccountText.Text = ex.Message;
            }
            finally
            {
                IsEnabled = true;
            }
        }

        private void NexusForget_Click(object sender, RoutedEventArgs e)
        {
            NexusApi.ApiKey = null;
            Global.config.NexusUser = null;
            Global.config.NexusPremium = false;
            Global.UpdateConfig();
            NexusKeyBox.Clear();
            ShowNexusAccount();
        }

        private void NexusKeyPage_Click(object sender, RoutedEventArgs e) => NexusDownloader.OpenUrl(NexusApi.ApiKeyPage);

        private void NexusHandler_Click(object sender, RoutedEventArgs e)
        {
            if (NexusHandlerCheckbox.IsChecked == true)
            {
                var previous = RegistryConfig.NxmCommand();
                if (previous != null && !RegistryConfig.NxmIsOurs()
                    && MessageBox.Show(Loc.T("Settings.NexusHandlerTaken", previous), "Majin Unverum", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
                {
                    NexusHandlerCheckbox.IsChecked = false;
                    return;
                }
                if (!NexusDownloader.EnableHandler())
                {
                    NexusHandlerCheckbox.IsChecked = false;
                    MessageBox.Show(Loc.T("Settings.RegisterLinksError"), "Majin Unverum", MessageBoxButton.OK, MessageBoxImage.Warning);
                }
            }
            else
                NexusDownloader.DisableHandler();
            NexusHandlerCheckbox.IsChecked = RegistryConfig.NxmIsOurs();
        }

        private static void Open(string path)
        {
            try
            {
                if (Directory.Exists(path) || File.Exists(path))
                    Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
                else
                    MessageBox.Show(Loc.T("Settings.NotFound", path), "Majin Unverum", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                Global.logger.WriteLine(ex.Message, LoggerType.Error);
            }
        }
        private void OpenMods_Click(object sender, RoutedEventArgs e) => Open(Global.ModsPath);
        private void OpenGame_Click(object sender, RoutedEventArgs e) => Open(GamePaths.Current?.Root ?? string.Empty);
        private void OpenBackups_Click(object sender, RoutedEventArgs e) => Open(Global.BackupsPath);
        private void OpenLog_Click(object sender, RoutedEventArgs e) => Open(Path.Combine(Global.assemblyLocation, "MajinUnverum.log"));
        private void Repo_Click(object sender, RoutedEventArgs e) => Process.Start(new ProcessStartInfo(SparkingGame.RepositoryUrl) { UseShellExecute = true });

        private void Close_Click(object sender, RoutedEventArgs e) => Close();

        protected override void OnClosed(EventArgs e)
        {
            Save();
            base.OnClosed(e);
        }
    }
}
