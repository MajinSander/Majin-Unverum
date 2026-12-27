using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media.Imaging;
using SparkingUnverum.UI;

namespace SparkingUnverum
{
    public partial class MainWindow : Window
    {
        private static readonly Uri DefaultPreview = new("pack://application:,,,/MajinUnverum;component/Assets/preview.png");
        private FileSystemWatcher ModsWatcher;
        private readonly FlowDocument defaultFlow = new();
        private readonly ObservableCollection<string> LauncherOptions = new() { Loc.T("Main.LaunchExe"), Loc.T("Main.LaunchSteam") };
        private bool busy;
        private readonly bool checkAppUpdate;

        public MainWindow(bool checkAppUpdate = true)
        {
            this.checkAppUpdate = checkAppUpdate;
            InitializeComponent();
            Global.logger = new Logger(ConsoleWindow);
            Global.logger.WriteLine(Loc.T("Log.Launched", App.Version), LoggerType.Info);
            foreach (var message in Global.StartupMessages)
                Global.logger.WriteLine(Loc.T(message.Key, message.Args), message.Type);
            Global.StartupMessages.Clear();
            NexusDownloader.OpenSettings = () => Dispatcher.BeginInvoke(() => Settings_Click(null, null));
            NexusPanel.Installed = Refresh;

            // Last saved window settings
            if (Global.config.Height != null && Global.config.Height >= MinHeight)
                Height = (double)Global.config.Height;
            if (Global.config.Width != null && Global.config.Width >= MinWidth)
                Width = (double)Global.config.Width;
            if (Global.config.Maximized)
                WindowState = WindowState.Maximized;
            if (Global.config.TopGridHeight != null)
                MainGrid.RowDefinitions[1].Height = new GridLength((double)Global.config.TopGridHeight, GridUnitType.Star);
            if (Global.config.BottomGridHeight != null)
                MainGrid.RowDefinitions[3].Height = new GridLength((double)Global.config.BottomGridHeight, GridUnitType.Star);
            if (Global.config.LeftGridWidth != null)
                MiddleGrid.ColumnDefinitions[0].Width = new GridLength((double)Global.config.LeftGridWidth, GridUnitType.Star);
            if (Global.config.RightGridWidth != null)
                MiddleGrid.ColumnDefinitions[2].Width = new GridLength((double)Global.config.RightGridWidth, GridUnitType.Star);

            LoadoutsBox.ItemsSource = Global.LoadoutItems;
            LoadoutsBox.SelectedItem = Global.Game.CurrentLoadout;

            Directory.CreateDirectory(Global.ModsPath);
            ModsWatcher = new FileSystemWatcher(Global.ModsPath);
            ModsWatcher.Created += OnModified;
            ModsWatcher.Deleted += OnModified;
            ModsWatcher.Renamed += OnModified;
            RefreshAll();
            Refresh();
            ModsWatcher.EnableRaisingEvents = true;
            // The mods as they are now are the first step of the history of this session
            ModHistory.Start();

            defaultFlow.Blocks.Add(ConvertToFlowParagraph(Loc.T("Main.DefaultDescription")));
            ShowMetadata(null);

            CategoriesPanel.Closed += OnCategoriesClosed;
            CategoriesPanel.EnabledChanged += UpdateStatsText;
            RosterPanel.Closed += OnCategoriesClosed;
            RosterPanel.EnabledChanged += UpdateStatsText;
            RosterPanel.ShowInList += ShowModInList;
            RosterPanel.SearchStore += SearchStore;
            searchTimer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(150) };
            searchTimer.Tick += (s, e) =>
            {
                searchTimer.Stop();
                ApplyModFilter();
            };
            BuildCategoryFilter();

            ZsJsonCheckbox.IsChecked = Global.config.HideZeroSparkJsons;
            ColorZCheckbox.IsChecked = Global.config.HideColorZ;
            HideInstalledCheckbox.IsChecked = Global.config.HideInstalled;
            NSFWCheckbox.IsChecked = Global.config.IncludeNsfw;
            FilterBox.ItemsSource = FilterNames;
            // Like the mods page of the game on GameBanana: featured mods change only when GameBanana picks one,
            // with them first the store looked stuck for days
            FilterBox.SelectedIndex = Math.Clamp(Global.config.StoreSort ?? (int)FeedFilter.NewAndUpdated, 0, FilterNames.Count - 1);
        }

        private async void WindowLoaded(object sender, RoutedEventArgs e)
        {
            LauncherOptionsBox.ItemsSource = LauncherOptions;
            LauncherOptionsBox.SelectedIndex = Math.Clamp(Global.Game.LauncherOptionIndex, 0, LauncherOptions.Count - 1);

            if (!Setup.IsComplete)
            {
                // Try to find the game by ourselves the first time
                var exe = Setup.FindGame();
                if (exe != null)
                {
                    Global.logger.WriteLine(Loc.T("Setup.Found", exe), LoggerType.Info);
                    Setup.Apply(exe);
                }
                else
                    Global.logger.WriteLine(Loc.T("Setup.ClickSetup"), LoggerType.Warning);
            }
            else
                Setup.InstallBypass(GamePaths.Current);
            OnFirstOpen();
            OfferClassicImport();
            var backups = await Task.Run(BackupCleaner.TotalSize);
            if (backups > 500L * 1024 * 1024)
                Global.logger.WriteLine(Loc.T("Backups.Hint", StringConverters.FormatSize(backups)), LoggerType.Info);
            var groups = ModMerger.Find(false);
            if (groups.Count > 0)
                Global.logger.WriteLine(Loc.T("Merge.Hint", groups.Count, string.Join(", ", groups.Select(g => g.Title))), LoggerType.Info);

            // First Majin Unverum itself, then the mods, so their questions don't overlap
            if (checkAppUpdate && Global.config.CheckAppUpdates && await AutoUpdater.CheckForUpdate(true))
            {
                Close();
                return;
            }
            if (Global.config.CheckModUpdatesOnStart)
                await CheckModUpdates();
        }

        // Messages from other launches of Majin Unverum, like 1-click install links
        public async void HandleExternalMessage(string message)
        {
            if (WindowState == WindowState.Minimized)
                WindowState = WindowState.Normal;
            Activate();
            if (message == SingleInstance.ActivateMessage)
                return;
            // A .majin list opened from the Explorer
            if (message.StartsWith(App.ImportArgument + " ", StringComparison.Ordinal))
            {
                OpenImport(message[(App.ImportArgument.Length + 1)..]);
                return;
            }
            Global.logger.WriteLine(Loc.T("Download.OneClick"), LoggerType.Info);
            // "Mod Manager Download" on nexusmods.com
            var folder = NexusApi.IsNxm(message) ? await new NexusDownloader().FromNxm(message) : await new ModDownloader().ProtocolDownload(message);
            if (folder != null)
                Refresh();
        }

        // Enables or disables everything that can change the mods while something is running
        public void SetBusy(bool value)
        {
            busy = value;
            ModGrid.IsEnabled = !value;
            ConfigButton.IsEnabled = !value;
            LaunchButton.IsEnabled = !value;
            OpenModsButton.IsEnabled = !value;
            UpdateButton.IsEnabled = !value;
            EditLoadoutsButton.IsEnabled = !value;
            LoadoutsBox.IsEnabled = !value;
            LauncherOptionsBox.IsEnabled = !value;
            ModGridSearchButton.IsEnabled = !value;
            SettingsButton.IsEnabled = !value;
            ShareButton.IsEnabled = !value;
            HistoryButton.IsEnabled = !value;
            CategoriesTab.IsEnabled = !value;
            CategoriesPanel.IsEnabled = !value;
            RosterTab.IsEnabled = !value;
            RosterPanel.IsEnabled = !value;
        }

        // Looks for mod updates and shows them all in one window
        private async Task CheckModUpdates()
        {
            Global.logger.WriteLine(Loc.T("Update.Checking"), LoggerType.Info);
            SetBusy(true);
            UpdateCheckResult result;
            var nexus = new List<NexusUpdates.Pending>();
            try
            {
                result = await ModUpdater.CheckForUpdates();
                try
                {
                    var (pending, unavailable) = await NexusUpdates.Check();
                    nexus = pending;
                    ModUpdater.AddStates(pending.Select(p => p.Name), unavailable);
                    if (pending.Count > 0)
                        Global.logger.WriteLine(Loc.T("Nexus.UpdatesFound", pending.Count, string.Join(", ", pending.Select(p => p.Name))), LoggerType.Info);
                    if (unavailable.Count > 0)
                        Global.logger.WriteLine(Loc.T("Nexus.UnavailableList", unavailable.Count, string.Join(", ", unavailable)), LoggerType.Info);
                }
                catch (Exception e)
                {
                    Global.logger.WriteLine(Loc.T("Nexus.FetchError", e.Message), LoggerType.Warning);
                }
            }
            finally
            {
                SetBusy(false);
                Refresh();
                ModGrid.Items.Refresh();
                ApplyModFilter(true);
            }
            if (nexus.Count > 0)
                await OfferNexusUpdates(nexus);
            if (result.Pending.Count == 0)
                return;
            var window = new UpdatesWindow(result.Pending) { Owner = this };
            window.ShowDialog();
            if (window.Choice == UpdatesChoice.Skip)
                ModUpdater.Skip(window.Selected);
            else if (window.Choice == UpdatesChoice.Update && !GameIsRunning("Game.ActionUpdate"))
            {
                SetBusy(true);
                try
                {
                    var installed = await ModUpdater.Apply(window.Selected);
                    Global.logger.WriteLine(Loc.T("Update.Installed", installed, window.Selected.Count), LoggerType.Info);
                }
                finally
                {
                    SetBusy(false);
                }
            }
            Refresh();
            ModGrid.Items.Refresh();
            ApplyModFilter(true);
        }

        // Updates of mods from Nexus Mods: Premium downloads them now, free accounts get the page of each file
        private async Task OfferNexusUpdates(List<NexusUpdates.Pending> pending)
        {
            var lines = string.Join("\n", pending.Select(p => $"• {p.Name}: {p.File.Name} {p.File.Version}".TrimEnd()));
            if (MessageBox.Show(Loc.T("Nexus.UpdatesAsk", lines), "Majin Unverum", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes
                || GameIsRunning("Game.ActionUpdate"))
                return;
            SetBusy(true);
            try
            {
                foreach (var update in pending)
                    await new NexusDownloader().Download(update.Mod.Id, update.File.Id, true);
            }
            finally
            {
                SetBusy(false);
            }
        }

        private void OnModified(object sender, FileSystemEventArgs e)
        {
            Dispatcher.InvokeAsync(() =>
            {
                Refresh();
                Global.UpdateConfig();
            });
        }

        // Syncs the current loadout with the folders inside Mods
        private void Refresh()
        {
            if (!Dispatcher.CheckAccess())
            {
                Dispatcher.Invoke(Refresh);
                return;
            }
            SyncLoadout(Global.ModList, true);
            ModGrid.ItemsSource = Global.ModList;
            UpdateStats();
            if (CategoriesPanel.IsOpen)
                _ = CategoriesPanel.Reload();
            if (RosterPanel.IsOpen)
                _ = RosterPanel.Reload();
        }

        private void RefreshAll()
        {
            foreach (var loadout in Global.Game.Loadouts)
                SyncLoadout(loadout.Value, false);
        }

        private static void SyncLoadout(ObservableCollection<Mod> list, bool log)
        {
            var folders = Directory.GetDirectories(Global.ModsPath).Select(Path.GetFileName).ToList();
            // Add new folders found in Mods
            foreach (var folder in folders)
                if (!list.Any(x => x.name == folder))
                {
                    list.Add(new Mod { name = folder, enabled = false });
                    if (log)
                        Global.logger.WriteLine(Loc.T("Log.ModAdded", folder), LoggerType.Info);
                }
            foreach (var mod in list.ToList())
            {
                // Remove deleted folders
                if (!folders.Contains(mod.name))
                {
                    list.Remove(mod);
                    if (log)
                        Global.logger.WriteLine(Loc.T("Log.ModRemoved", mod.name), LoggerType.Info);
                    continue;
                }
                // Update paks found, new ones start enabled
                mod.paks ??= new();
                foreach (var file in Directory.GetFiles(Path.Combine(Global.ModsPath, mod.name), "*.pak", SearchOption.AllDirectories))
                    if (!mod.paks.ContainsKey(file))
                        mod.paks.Add(file, true);
                foreach (var pak in mod.paks.Keys.ToList())
                    if (!File.Exists(pak))
                        mod.paks.Remove(pak);
            }
        }

        private async void UpdateStats()
        {
            await ModInfo.Scan();
            UpdateStatsText();
            foreach (var mod in Global.ModList)
                mod.InfoChanged();
            // The unlinked filter depends on what was just read
            ApplyModFilter(ModFilterBox.SelectedIndex == (int)ModFilter.Unlinked);
        }

        // Counters only, nothing that redraws the list (checkboxes call it while rows are being created)
        private void UpdateStatsText()
        {
            Stats.Text = Loc.T("Main.Stats", Global.ModList.Count, Global.ModList.Count(x => x.enabled), StringConverters.FormatSize(ModInfo.Total), App.Version);
        }

        private enum ModFilter
        {
            All,
            Enabled,
            Disabled,
            Updates,
            Unavailable,
            Unlinked
        }

        // Shows only some mods: a filter of the list, a folder of the organizer and the text being typed.
        // The order can't be changed by dragging while something is filtered
        private object appliedFilter;
        private object appliedList;
        private string appliedSearch;
        private readonly System.Windows.Threading.DispatcherTimer searchTimer;
        // Only when something changed: refreshing the view recreates the rows
        private void ApplyModFilter(bool force = false)
        {
            var list = ModGrid?.ItemsSource;
            if (list == null || ModFilterBox == null || ModGrid_SearchBar == null)
                return;
            var selected = ModFilterBox.SelectedItem;
            var search = ModGrid_SearchBar.Text;
            if (!force && ReferenceEquals(selected, appliedFilter) && ReferenceEquals(appliedList, list) && search == appliedSearch)
                return;
            appliedFilter = selected;
            appliedList = list;
            appliedSearch = search;
            var folder = (selected as ComboBoxItem)?.Tag as ModCategory;
            var filter = folder != null ? ModFilter.All : (ModFilter)Math.Clamp(ModFilterBox.SelectedIndex, 0, FixedFilters - 1);
            var query = ModSearch.Parse(search);
            var unfiltered = folder == null && filter == ModFilter.All && query.Count == 0;
            ModGrid.Items.Filter = unfiltered ? null : item => item is Mod mod
                && (folder == null || folder.Mods.Contains(mod.name))
                && filter switch
                {
                    ModFilter.Enabled => mod.enabled,
                    ModFilter.Disabled => !mod.enabled,
                    ModFilter.Updates => mod.State == ModState.UpdateAvailable,
                    ModFilter.Unavailable => mod.State == ModState.Unavailable,
                    ModFilter.Unlinked => !ModInfo.IsLinked(mod.name),
                    _ => true
                }
                && ModSearch.Matches(ModSearch.Normalize(mod.name), query);
            GongSolutions.Wpf.DragDrop.DragDrop.SetIsDragSource(ModGrid, unfiltered);
            GongSolutions.Wpf.DragDrop.DragDrop.SetIsDropTarget(ModGrid, unfiltered);
        }

        // The filter list ends with the folders of the organizer
        private const int FixedFilters = 6;
        private void BuildCategoryFilter()
        {
            var selectedName = ((ModFilterBox.SelectedItem as ComboBoxItem)?.Tag as ModCategory)?.Name;
            while (ModFilterBox.Items.Count > FixedFilters)
                ModFilterBox.Items.RemoveAt(FixedFilters);
            var folders = Categories.Sorted(true).Concat(Categories.Sorted(false)).ToList();
            if (folders.Count > 0)
                ModFilterBox.Items.Add(new ComboBoxItem { Content = Loc.T("Main.FilterFolders"), IsEnabled = false, FontStyle = FontStyles.Italic });
            foreach (var folder in folders)
            {
                var item = new ComboBoxItem { Content = folder.Name, Tag = folder };
                ModFilterBox.Items.Add(item);
                if (folder.Name == selectedName)
                    item.IsSelected = true;
            }
            if (ModFilterBox.SelectedItem == null)
                ModFilterBox.SelectedIndex = 0;
        }

        private void CategoriesTab_Click(object sender, RoutedEventArgs e)
        {
            if (busy)
                return;
            RosterPanel.Close();
            CategoriesPanel.Open();
        }

        private void RosterTab_Click(object sender, RoutedEventArgs e)
        {
            if (busy)
                return;
            CategoriesPanel.Close();
            RosterPanel.Open();
        }

        private void FovTab_Click(object sender, RoutedEventArgs e)
        {
            var paths = GamePaths.Current;
            if (busy || paths == null)
                return;
            new FovWindow(paths).ShowDialog();
        }

        private void UpscalerTab_Click(object sender, RoutedEventArgs e)
        {
            var paths = GamePaths.Current;
            if (busy || paths == null)
                return;
            new UpscalerWindow(paths).ShowDialog();
        }

        // A mod chosen in the roster, found in the list with nothing hiding it
        private void ShowModInList(string name)
        {
            RosterPanel.Close();
            var mod = Global.ModList.FirstOrDefault(m => m.name == name);
            if (mod == null)
                return;
            ModGrid_SearchBar.Clear();
            ModFilterBox.SelectedIndex = 0;
            ApplyModFilter(true);
            ModGrid.SelectedItems.Clear();
            ModGrid.SelectedItem = mod;
            ModGrid.ScrollIntoView(mod);
            ModGrid.Focus();
        }

        // ---------- History of the mods ----------

        private void History_Click(object sender, RoutedEventArgs e)
        {
            if (busy)
                return;
            new HistoryWindow { Owner = this, Restored = AfterRestore }.ShowDialog();
        }

        private void AfterRestore()
        {
            ModGrid.Items.Refresh();
            ApplyModFilter(true);
            UpdateStatsText();
            if (CategoriesPanel.IsOpen)
                _ = CategoriesPanel.Reload();
            if (RosterPanel.IsOpen)
                _ = RosterPanel.Reload();
        }

        private void OnCategoriesClosed()
        {
            BuildCategoryFilter();
            ModGrid.Items.Refresh();
            ApplyModFilter(true);
            UpdateStatsText();
            ModGrid.Focus();
        }

        private void ModGrid_SearchBar_TextChanged(object sender, TextChangedEventArgs e)
        {
            searchTimer?.Stop();
            searchTimer?.Start();
        }

        private void ModFilterBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (IsLoaded)
                ApplyModFilter(true);
        }

        // Files of the mods are in use while the game runs
        private bool GameIsRunning(string actionKey)
        {
            if (!GameProcess.IsRunning())
                return false;
            MessageBox.Show(Loc.T("Game.Running", Loc.T(actionKey)), "Majin Unverum", MessageBoxButton.OK, MessageBoxImage.Information);
            return true;
        }

        public void EnableMod(string name)
        {
            Refresh();
            var mod = Global.ModList.FirstOrDefault(x => x.name == name);
            if (mod == null)
                return;
            mod.enabled = true;
            ModGrid.Items.Refresh();
            Global.UpdateConfig();
            UpdateStats();
        }

        // Events for Enabled checkboxes
        private void OnChecked(object sender, RoutedEventArgs e)
        {
            if ((e.OriginalSource as CheckBox)?.DataContext is Mod mod)
            {
                mod.enabled = true;
                Global.UpdateConfig();
                UpdateStatsText();
            }
        }
        private void OnUnchecked(object sender, RoutedEventArgs e)
        {
            if ((e.OriginalSource as CheckBox)?.DataContext is Mod mod)
            {
                mod.enabled = false;
                Global.UpdateConfig();
                UpdateStatsText();
            }
        }
        // Triggered when priority is switched on drag and drop
        private void ModGrid_LoadingRow(object sender, DataGridRowEventArgs e)
        {
            Global.UpdateConfig();
        }

        private async void Setup_Click(object sender, RoutedEventArgs e)
        {
            if (Setup.IsComplete && MessageBox.Show(Loc.T("Setup.Again", Global.Game.Launcher), "Majin Unverum", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.No)
                return;
            SetBusy(true);
            await Task.Run(Setup.Run);
            SetBusy(false);
        }

        private bool installingModLoader;
        private bool installingSongLoader;
        private async void Launch_Click(object sender, RoutedEventArgs e)
        {
            if (!Setup.IsComplete)
            {
                Global.logger.WriteLine(Loc.T("Setup.ClickSetup"), LoggerType.Warning);
                return;
            }
            if (GameProcess.IsRunning())
            {
                MessageBox.Show(Loc.T("Game.RunningPlay"), "Majin Unverum", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            SetBusy(true);
            Refresh();
            var paths = GamePaths.Current;
            // Mods placed in ~mods by hand
            if (Directory.Exists(paths.TildeMods))
            {
                var manual = Directory.GetDirectories(paths.TildeMods).Where(x => !ModLoader.PriorityFolder.IsMatch(Path.GetFileName(x))).ToList();
                if (manual.Count > 0 && MessageBox.Show(Loc.T("Build.ManualModsFound", paths.TildeMods), "Majin Unverum",
                    MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
                {
                    foreach (var folder in manual)
                        ArchiveHelper.CopyDirectory(folder, Path.Combine(Global.ModsPath, Path.GetFileName(folder)));
                    Refresh();
                }
            }
            Global.logger.WriteLine(Loc.T("Build.Building"), LoggerType.Info);
            var mods = Global.ModList.Where(x => x.enabled).Reverse().ToList();
            var result = await Task.Run(() => Build(paths, mods));
            SetBusy(false);
            if (result == null || !result.Success)
            {
                Global.logger.WriteLine(Loc.T("Build.Failed"), LoggerType.Error);
                return;
            }
            if (result.Conflicts > 0)
                Global.logger.WriteLine(Loc.T("Build.ConflictSummary", result.Conflicts), LoggerType.Warning);
            if (result.MissingModLoader && !installingModLoader)
            {
                if (MessageBox.Show(Loc.T("Build.InstallModLoader"), "Majin Unverum", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
                {
                    installingModLoader = true;
                    try
                    {
                        var folder = await new ModDownloader().DownloadById("Mod", SparkingGame.ModLoaderGameBananaId);
                        if (folder != null)
                        {
                            EnableMod(folder);
                            // Build again with the mod loader
                            Launch_Click(sender, e);
                        }
                    }
                    finally
                    {
                        installingModLoader = false;
                    }
                    return;
                }
            }
            if (result.MissingSongLoader && !installingSongLoader)
            {
                if (MessageBox.Show(Loc.T("Build.InstallSongLoader", result.SongPacks), "Majin Unverum", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
                {
                    installingSongLoader = true;
                    try
                    {
                        var folder = await new ModDownloader().DownloadById("Mod", SparkingGame.SongLoaderGameBananaId);
                        if (folder != null)
                        {
                            EnableMod(folder);
                            // Build again with the song loader
                            Launch_Click(sender, e);
                        }
                    }
                    finally
                    {
                        installingSongLoader = false;
                    }
                    return;
                }
            }
            LaunchGame();
        }

        private static BuildResult Build(GamePaths paths, List<Mod> mods)
        {
            // Folders replaced by loose file mods
            string splash = null, movies = null, sound = null;
            if (Directory.Exists(Path.Combine(paths.Content, "Splash")))
                splash = Path.Combine(paths.Content, "Splash");
            if (Directory.Exists(Path.Combine(paths.Content, "Movies")))
                movies = Path.Combine(paths.Content, "Movies");
            if (Directory.Exists(Path.Combine(paths.Content, "Sound")))
                sound = Path.Combine(paths.Content, "Sound");
            else if (Directory.Exists(Path.Combine(paths.Content, "CriWareData")))
                sound = Path.Combine(paths.Content, "CriWareData");
            Setup.InstallBypass(paths);
            // Only what changed since the last time is written to the game
            return ModLoader.Build(paths, mods, movies, splash, sound);
        }

        private void LaunchGame()
        {
            var steam = LauncherOptionsBox.SelectedIndex == 1;
            var target = steam ? $"steam://rungameid/{SparkingGame.SteamAppId}" : Global.Game.Launcher;
            try
            {
                Global.logger.WriteLine(Loc.T("Main.Launching", target), LoggerType.Info);
                Process.Start(new ProcessStartInfo(target)
                {
                    WorkingDirectory = Path.GetDirectoryName(Global.Game.Launcher),
                    UseShellExecute = true
                });
            }
            catch (Exception ex)
            {
                Global.logger.WriteLine(Loc.T("Main.LaunchError", target, ex.Message), LoggerType.Error);
            }
        }

        private static void OpenUrl(string url)
        {
            try
            {
                Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
            }
            catch (Exception ex)
            {
                Global.logger.WriteLine(Loc.T("Main.OpenError", url, ex.Message), LoggerType.Error);
            }
        }

        private void GameBanana_Click(object sender, RoutedEventArgs e) => OpenUrl($"https://gamebanana.com/mods/games/{SparkingGame.GameBananaId}");

        // ---------- Sharing the list of mods ----------

        private void Share_Click(object sender, RoutedEventArgs e)
        {
            var share = new ShareWindow { Owner = this };
            share.ShowDialog();
            if (share.OpenImport)
                OpenImport(null);
        }

        public void OpenImport(string file)
        {
            if (busy)
                return;
            new ImportListWindow(AddLoadout, file) { Owner = this }.ShowDialog();
        }

        // A loadout made from a friend's list, shown right away
        private void AddLoadout(string name, ObservableCollection<Mod> loadout)
        {
            Global.Game.Loadouts[name] = loadout;
            Global.LoadoutItems.Add(name);
            LoadoutsBox.SelectedItem = name;
            ShowMetadata(null);
            Global.UpdateConfig();
        }

        private void ReShade_Click(object sender, RoutedEventArgs e)
        {
            var paths = GamePaths.Current;
            if (busy)
                return;
            if (paths == null)
            {
                MessageBox.Show(Loc.T("ReShade.NoGame"), Loc.T("ReShade.Title"), MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            new ReShadeWindow(paths) { Owner = this }.ShowDialog();
        }

        private void Settings_Click(object sender, RoutedEventArgs e)
        {
            var settings = new SettingsWindow { Owner = this, Merge = MergeGroup };
            settings.ShowDialog();
            if (settings.ImportedMods)
            {
                RefreshAll();
                Refresh();
            }
            if (settings.CheckAppUpdate)
                CheckAppUpdate();
        }

        // Merges the folders of a mod with several downloads into one entry
        public async Task<bool> MergeGroup(DuplicateGroup group)
        {
            if (GameIsRunning("Game.ActionMerge"))
                return false;
            ModsWatcher.EnableRaisingEvents = false;
            try
            {
                var name = await Task.Run(() => ModMerger.MergeFiles(group));
                ModMerger.MergeLoadouts(group, name);
                return true;
            }
            catch (Exception e)
            {
                Global.logger.WriteLine(Loc.T("Merge.Error", group.Title, e.Message), LoggerType.Error);
                MessageBox.Show(Loc.T("Merge.Error", group.Title, e.Message), "Majin Unverum", MessageBoxButton.OK, MessageBoxImage.Warning);
                return false;
            }
            finally
            {
                ModsWatcher.EnableRaisingEvents = true;
                RefreshAll();
                Refresh();
                ModGrid.Items.Refresh();
                Global.UpdateConfig();
            }
        }

        private async void CheckAppUpdate()
        {
            Global.logger.WriteLine(Loc.T("AppUpdate.Checking"), LoggerType.Info);
            if (await AutoUpdater.CheckForUpdate(false))
                Close();
        }

        private void ScrollToBottom(object sender, TextChangedEventArgs args)
        {
            ConsoleWindow.ScrollToEnd();
        }

        private void ModGrid_ContextMenuOpening(object sender, ContextMenuEventArgs e)
        {
            if (sender is FrameworkElement element && element.ContextMenu != null)
                element.ContextMenu.Visibility = ModGrid.SelectedItem == null ? Visibility.Collapsed : Visibility.Visible;
            // Seal or remove it, depending on what is selected
            var mods = SelectedMods();
            VerifyItem.Header = mods.Count > 0 && mods.All(m => m.Mark == CompatMark.Verified) ? Loc.T("Marks.Unverify") : Loc.T("Marks.Verify");
            var game = GameUpdateMarks.GameUpdate;
            var date = game == null ? Loc.T("Marks.GameUpdateUnknown") : GameUpdateMarks.FormatDate(game.Value);
            GameUpdateItem.Header = Loc.T("Marks.GameUpdate", Global.config.GameUpdateDate != null ? Loc.T("Marks.GameUpdateManual", date) : date);
        }

        // Marks after an update of the game (GameUpdateMarks.cs)
        private void RefreshMarks()
        {
            foreach (var mod in Global.ModList)
                mod.InfoChanged();
            Global.UpdateConfig();
        }

        private void VerifyItem_Click(object sender, RoutedEventArgs e)
        {
            var mods = SelectedMods();
            if (mods.Count == 0)
                return;
            var verify = !mods.All(m => m.Mark == CompatMark.Verified);
            foreach (var mod in mods)
                GameUpdateMarks.SetVerified(mod.name, verify);
            RefreshMarks();
        }

        private void ClearMarksItem_Click(object sender, RoutedEventArgs e)
        {
            if (MessageBox.Show(Loc.T("Marks.ClearConfirm"), Loc.T("Marks.ClearAll"), MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
                return;
            GameUpdateMarks.ClearAll();
            RefreshMarks();
            Global.logger.WriteLine(Loc.T("Marks.Cleared"), LoggerType.Info);
        }

        private void GameUpdateItem_Click(object sender, RoutedEventArgs e)
        {
            var current = GameUpdateMarks.GameUpdate;
            var example = GameUpdateMarks.FormatDate(DateTime.UtcNow);
            var prompt = new PromptWindow(Loc.T("Marks.GameUpdateTitle"), current == null ? string.Empty : GameUpdateMarks.FormatDate(current.Value),
                text => GameUpdateMarks.TryParseDate(text, out _) ? null : Loc.T("Marks.InvalidDate", example),
                Loc.T("Marks.GameUpdateLabel"), Loc.T("Marks.GameUpdateHint"), true) { Owner = this };
            if (prompt.ShowDialog() != true)
                return;
            GameUpdateMarks.TryParseDate(prompt.Result, out var date);
            // The same day Steam says keeps following Steam (and its exact time)
            if (date != null && GameUpdateMarks.Detected is DateTime detected && detected.ToLocalTime().Date == date.Value.ToLocalTime().Date)
                date = null;
            Global.config.GameUpdateDate = date;
            var shown = GameUpdateMarks.GameUpdate;
            Global.logger.WriteLine(Loc.T("Marks.GameUpdateSet", shown == null ? Loc.T("Marks.GameUpdateUnknown") : GameUpdateMarks.FormatDate(shown.Value)), LoggerType.Info);
            RefreshMarks();
        }

        private List<Mod> SelectedMods() => ModGrid.SelectedItems.OfType<Mod>().ToList();

        private async void DeleteItem_Click(object sender, RoutedEventArgs e)
        {
            var mods = SelectedMods();
            if (mods.Count == 0)
                return;
            var text = mods.Count == 1 ? Loc.T("Main.DeleteConfirm", mods[0].name) : Loc.T("Main.DeleteConfirmMany", mods.Count);
            if (MessageBox.Show(text, Loc.T("Main.DeleteTitle"), MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes)
                return;
            foreach (var mod in mods)
            {
                try
                {
                    // To the Windows recycle bin, so a mistake can be undone
                    await Task.Run(() => Microsoft.VisualBasic.FileIO.FileSystem.DeleteDirectory(Path.Combine(Global.ModsPath, mod.name),
                        Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs, Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin));
                    Global.logger.WriteLine(Loc.T("Main.Deleted", mod.name), LoggerType.Info);
                }
                catch (Exception ex)
                {
                    Global.logger.WriteLine(Loc.T("Main.DeleteError", mod.name, ex.Message), LoggerType.Error);
                }
            }
            ShowMetadata(null);
        }

        private void Window_Closing(object sender, CancelEventArgs e)
        {
            if (WindowState == WindowState.Maximized)
            {
                Global.config.Height = RestoreBounds.Height;
                Global.config.Width = RestoreBounds.Width;
                Global.config.Maximized = true;
            }
            else
            {
                Global.config.Height = Height;
                Global.config.Width = Width;
                Global.config.Maximized = false;
            }
            Global.config.TopGridHeight = MainGrid.RowDefinitions[1].Height.Value;
            Global.config.BottomGridHeight = MainGrid.RowDefinitions[3].Height.Value;
            Global.config.LeftGridWidth = MiddleGrid.ColumnDefinitions[0].Width.Value;
            Global.config.RightGridWidth = MiddleGrid.ColumnDefinitions[2].Width.Value;
            Global.config.HideZeroSparkJsons = ZsJsonCheckbox.IsChecked == true;
            Global.config.HideColorZ = ColorZCheckbox.IsChecked == true;
            Global.config.HideInstalled = HideInstalledCheckbox.IsChecked == true;
            Global.config.IncludeNsfw = NSFWCheckbox.IsChecked == true;
            Global.UpdateConfig();
            Application.Current.Shutdown();
        }

        private void OpenItem_Click(object sender, RoutedEventArgs e)
        {
            foreach (var mod in SelectedMods())
            {
                var folder = Path.Combine(Global.ModsPath, mod.name);
                if (Directory.Exists(folder))
                    OpenUrl(folder);
            }
        }
        private void OpenPageItem_Click(object sender, RoutedEventArgs e)
        {
            foreach (var mod in SelectedMods())
            {
                var metadata = ModDownloader.ReadMetadata(Path.Combine(Global.ModsPath, mod.name));
                if (metadata?.homepage != null)
                    OpenUrl(metadata.homepage.ToString());
                else
                    Global.logger.WriteLine(Loc.T("Main.NoPage", mod.name), LoggerType.Warning);
            }
        }
        private void EditItem_Click(object sender, RoutedEventArgs e)
        {
            // Stop refreshing while renaming folders
            ModsWatcher.EnableRaisingEvents = false;
            foreach (var mod in SelectedMods())
                new EditWindow(mod.name, true) { Owner = this }.ShowDialog();
            ModsWatcher.EnableRaisingEvents = true;
            Global.UpdateConfig();
            ModGrid.Items.Refresh();
        }
        private void ConfigurePaksItem_Click(object sender, RoutedEventArgs e)
        {
            foreach (var mod in SelectedMods())
            {
                new ConfigurePaksWindow(mod) { Owner = this }.ShowDialog();
                Global.UpdateConfig();
            }
        }
        private void FetchItem_Click(object sender, RoutedEventArgs e)
        {
            foreach (var mod in SelectedMods())
            {
                var fetch = new FetchWindow(mod) { Owner = this };
                fetch.ShowDialog();
                if (fetch.success)
                    ShowMetadata(mod.name);
            }
        }

        // Drag and drop files, folders or archives to create a mod
        private void Add_Enter(object sender, DragEventArgs e)
        {
            if (e.Data.GetDataPresent(DataFormats.FileDrop))
            {
                e.Handled = true;
                e.Effects = DragDropEffects.Copy;
                DropBox.Visibility = Visibility.Visible;
            }
        }
        private void Add_Leave(object sender, DragEventArgs e)
        {
            e.Handled = true;
            DropBox.Visibility = Visibility.Collapsed;
        }
        private async void Add_Drop(object sender, DragEventArgs e)
        {
            e.Handled = true;
            DropBox.Visibility = Visibility.Collapsed;
            if (e.Data.GetDataPresent(DataFormats.FileDrop))
            {
                var files = (string[])e.Data.GetData(DataFormats.FileDrop, false);
                // A list shared by a friend, not a mod
                var shared = files.FirstOrDefault(f => Path.GetExtension(f).Equals(ModListShare.Extension, StringComparison.OrdinalIgnoreCase) || ModListShare.IsPack(f));
                if (shared != null)
                    OpenImport(shared);
                else
                    await CreateMod(files);
            }
        }

        private static readonly string[] ArchiveExtensions = { ".zip", ".rar", ".7z" };
        private async Task CreateMod(string[] files)
        {
            var nameWindow = new EditWindow(files.Length == 1 ? NexusApi.NameOfDownload(files[0]) ?? Path.GetFileNameWithoutExtension(files[0]) : null, true, true) { Owner = this };
            nameWindow.ShowDialog();
            if (nameWindow.directory == null)
                return;
            var destination = nameWindow.directory;
            var existed = Directory.Exists(destination);
            try
            {
                await Task.Run(() =>
                {
                    Directory.CreateDirectory(destination);
                    foreach (var file in files)
                    {
                        if (Directory.Exists(file))
                            ArchiveHelper.CopyDirectory(file, Path.Combine(destination, Path.GetFileName(file)));
                        else if (ArchiveExtensions.Contains(Path.GetExtension(file).ToLowerInvariant()))
                            ArchiveHelper.Extract(file, destination);
                        else
                        {
                            File.Copy(file, Path.Combine(destination, Path.GetFileName(file)), true);
                            // Bring the utoc/ucas that go with a pak
                            if (Path.GetExtension(file).Equals(".pak", StringComparison.OrdinalIgnoreCase))
                                foreach (var extension in new[] { ".utoc", ".ucas", ".sig" })
                                {
                                    var companion = Path.ChangeExtension(file, extension);
                                    if (File.Exists(companion) && !files.Contains(companion))
                                        File.Copy(companion, Path.Combine(destination, Path.GetFileName(companion)), true);
                                }
                        }
                    }
                });
                // A ReShade, an upscaler or an archive with nothing to install is not kept as a mod
                var content = await Task.Run(() => ModInspector.Inspect(destination));
                var answer = existed ? InspectAnswer.Keep : ModInspectorDialog.Ask(content, Path.GetFileName(destination), this, true);
                if (answer != InspectAnswer.Keep)
                {
                    await Task.Run(() => Directory.Delete(destination, true));
                    Global.logger.WriteLine(Loc.T("Inspect.NotAdded", Path.GetFileName(destination)), LoggerType.Info);
                    Refresh();
                    if (answer == InspectAnswer.DiscardOpenReShade)
                        ReShade_Click(null, null);
                    return;
                }
                Global.logger.WriteLine(Loc.T("Main.ModCreated", Path.GetFileName(destination)), LoggerType.Info);
                // Downloaded by hand from nexusmods.com: its name says the mod, its size the file, so updates can be found
                if (!existed && files.Length == 1 && File.Exists(files[0]) && ModDownloader.ReadMetadata(destination)?.homepage == null)
                    await NexusDownloader.Link(destination, files[0]);
            }
            catch (Exception ex)
            {
                Global.logger.WriteLine(Loc.T("Main.ModCreateError", ex.Message), LoggerType.Error);
            }
            Refresh();
        }

        private async void ModsFolder_Click(object sender, RoutedEventArgs e)
        {
            var choices = new List<Choice>
            {
                new() { OptionText = Loc.T("AddMods.FromArchive"), OptionSubText = Loc.T("AddMods.FromArchiveSub"), Index = 0 },
                new() { OptionText = Loc.T("AddMods.FromPak"), OptionSubText = Loc.T("AddMods.FromPakSub"), Index = 1 },
                new() { OptionText = Loc.T("AddMods.Browse"), OptionSubText = Loc.T("AddMods.BrowseSub"), Index = 2 },
                new() { OptionText = Loc.T("AddMods.OpenFolder"), OptionSubText = Loc.T("AddMods.OpenFolderSub"), Index = 3 }
            };
            var choice = new ChoiceWindow(choices, Loc.T("Main.AddMods")) { Owner = this };
            choice.ShowDialog();
            switch (choice.choice)
            {
                case 0:
                    {
                        var dialog = new OpenFileDialog { Filter = $"{Loc.T("AddMods.ArchiveFilter")}|*.zip;*.rar;*.7z", Multiselect = false, Title = Loc.T("AddMods.FromArchive") };
                        if (dialog.ShowDialog() == true)
                            await CreateMod(new[] { dialog.FileName });
                        break;
                    }
                case 1:
                    {
                        var dialog = new OpenFileDialog { Filter = $"{Loc.T("AddMods.PakFilter")}|*.pak", Multiselect = true, Title = Loc.T("AddMods.FromPak") };
                        if (dialog.ShowDialog() == true)
                            await CreateMod(dialog.FileNames);
                        break;
                    }
                case 2:
                    ModBrowser.IsSelected = true;
                    break;
                case 3:
                    OpenUrl(Global.ModsPath);
                    break;
            }
        }

        private async void Update_Click(object sender, RoutedEventArgs e)
        {
            await CheckModUpdates();
        }

        private Paragraph ConvertToFlowParagraph(string text)
        {
            var regex = new Regex(@"(https?:\/\/[^\s\)]+)", RegexOptions.IgnoreCase);
            var matches = regex.Matches(text).Select(m => m.Value).ToList();
            var paragraph = new Paragraph();
            foreach (var segment in regex.Split(text))
            {
                if (matches.Contains(segment) && Uri.TryCreate(segment, UriKind.Absolute, out var uri))
                {
                    var hyperlink = new Hyperlink(new Run(segment)) { NavigateUri = uri };
                    hyperlink.RequestNavigate += (s, args) => OpenUrl(segment);
                    paragraph.Inlines.Add(hyperlink);
                }
                else
                    paragraph.Inlines.Add(new Run(segment));
            }
            return paragraph;
        }

        private static BitmapImage LoadImage(Uri uri)
        {
            try
            {
                var bitmap = new BitmapImage();
                bitmap.BeginInit();
                bitmap.UriSource = uri;
                bitmap.EndInit();
                return bitmap;
            }
            catch
            {
                return null;
            }
        }

        private void ShowMetadata(string mod)
        {
            var metadata = mod == null ? null : ModDownloader.ReadMetadata(Path.Combine(Global.ModsPath, mod));
            if (metadata == null)
            {
                DescriptionWindow.Document = defaultFlow;
                Preview.Source = LoadImage(DefaultPreview);
                PreviewBG.Source = null;
                return;
            }
            var descFlow = new FlowDocument();
            var para = new Paragraph();
            if (metadata.submitter != null)
            {
                para.Inlines.Add(Loc.T("Meta.Submitter"));
                if (metadata.avi != null && metadata.avi.ToString().Length > 0)
                {
                    para.Inlines.Add(new Image { Source = LoadImage(metadata.avi), Height = 35 });
                    para.Inlines.Add(" ");
                }
                if (metadata.upic != null && metadata.upic.ToString().Length > 0)
                    para.Inlines.Add(new Image { Source = LoadImage(metadata.upic), Height = 25 });
                else
                    para.Inlines.Add(metadata.submitter);
                descFlow.Blocks.Add(para);
            }
            if (metadata.preview != null)
            {
                var bitmap = LoadImage(metadata.preview);
                Preview.Source = bitmap;
                PreviewBG.Source = bitmap;
            }
            else
            {
                Preview.Source = LoadImage(DefaultPreview);
                PreviewBG.Source = null;
            }
            if (!string.IsNullOrEmpty(metadata.cat))
            {
                para = new Paragraph();
                para.Inlines.Add(Loc.T("Meta.Category"));
                if (metadata.caticon != null && metadata.caticon.ToString().Length > 0)
                    para.Inlines.Add(new Image { Source = LoadImage(metadata.caticon), Width = 20 });
                para.Inlines.Add($" {metadata.cat}");
                descFlow.Blocks.Add(para);
            }
            var text = "";
            if (!string.IsNullOrEmpty(metadata.description))
                text += $"{Loc.T("Meta.Description")}{metadata.description}\n\n";
            if (!string.IsNullOrEmpty(metadata.filedescription))
                text += $"{Loc.T("Meta.FileDescription")}{metadata.filedescription}\n\n";
            if (metadata.homepage != null && metadata.homepage.ToString().Length > 0)
                text += $"{Loc.T("Meta.HomePage")}{metadata.homepage}";
            descFlow.Blocks.Add(ConvertToFlowParagraph(text));
            DescriptionWindow.Document = descFlow;
            new TextRange(DescriptionWindow.Document.ContentStart, DescriptionWindow.Document.ContentEnd)
                .ApplyPropertyValue(Inline.BaselineAlignmentProperty, BaselineAlignment.Center);
        }
        private void ModGrid_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (ModGrid.SelectedItem is Mod row)
                ShowMetadata(row.name);
        }

        private void OnFirstOpen()
        {
            if (Global.Game.FirstOpen)
                return;
            var choices = new List<Choice>
            {
                new() { OptionText = Loc.T("Launch.ViaSteam"), OptionSubText = Loc.T("Launch.ViaSteamSub"), Index = 1 },
                new() { OptionText = Loc.T("Launch.ViaExe"), OptionSubText = Loc.T("Launch.ViaExeSub"), Index = 0 }
            };
            var choice = new ChoiceWindow(choices, Loc.T("Launch.Title")) { Owner = this };
            choice.ShowDialog();
            Global.Game.LauncherOptionIndex = choice.choice ?? 1;
            LauncherOptionsBox.SelectedIndex = Global.Game.LauncherOptionIndex;
            Global.Game.FirstOpen = true;
            Global.UpdateConfig();
            Global.logger.WriteLine(Loc.T("Launch.ChangeLater"), LoggerType.Info);
        }

        // First run: bring the mods from a classic Unverum install
        private void OfferClassicImport()
        {
            if (Global.config.ClassicImportOffered)
                return;
            Global.config.ClassicImportOffered = true;
            Global.UpdateConfig();
            if (Global.ModList.Count > 0)
                return;
            if (MessageBox.Show(Loc.T("Import.Offer"), "Majin Unverum", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes
                && ClassicImport.Run(this))
            {
                RefreshAll();
                Refresh();
            }
        }

        private void LauncherOptionsBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (!IsLoaded || LauncherOptionsBox.SelectedIndex < 0)
                return;
            Global.Game.LauncherOptionIndex = LauncherOptionsBox.SelectedIndex;
            Global.UpdateConfig();
        }

        private void LoadoutsBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (!IsLoaded || LoadoutsBox.SelectedItem == null)
                return;
            var game = Global.Game;
            game.CurrentLoadout = LoadoutsBox.SelectedItem.ToString();
            if (!game.Loadouts.ContainsKey(game.CurrentLoadout) || game.Loadouts[game.CurrentLoadout] == null)
                game.Loadouts[game.CurrentLoadout] = new();
            Global.ModList = game.Loadouts[game.CurrentLoadout];
            Refresh();
            Global.UpdateConfig();
            Global.logger.WriteLine(Loc.T("Loadout.Changed", LoadoutsBox.SelectedItem), LoggerType.Info);
        }

        private static ObservableCollection<Mod> CopyLoadout(IEnumerable<Mod> mods) =>
            new(mods.Select(m => new Mod { name = m.name, enabled = m.enabled, paks = m.paks == null ? null : new Dictionary<string, bool>(m.paks) }));

        private void EditLoadouts_Click(object sender, RoutedEventArgs e)
        {
            var game = Global.Game;
            var choices = new List<Choice>
            {
                new() { OptionText = Loc.T("Loadout.AddEnabled"), OptionSubText = Loc.T("Loadout.AddEnabledSub"), Index = 0 },
                new() { OptionText = Loc.T("Loadout.AddDisabled"), OptionSubText = Loc.T("Loadout.AddDisabledSub"), Index = 1 },
                new() { OptionText = Loc.T("Loadout.Copy"), OptionSubText = Loc.T("Loadout.CopySub"), Index = 2 },
                new() { OptionText = Loc.T("Loadout.Rename"), OptionSubText = Loc.T("Loadout.RenameSub"), Index = 3 },
                new() { OptionText = Loc.T("Loadout.Delete"), OptionSubText = Loc.T("Loadout.DeleteSub"), Index = 4 }
            };
            var choice = new ChoiceWindow(choices, Loc.T("Loadout.Title")) { Owner = this };
            choice.ShowDialog();
            switch (choice.choice)
            {
                case 0:
                case 1:
                    {
                        var window = new EditWindow(null, false) { Owner = this };
                        window.ShowDialog();
                        if (string.IsNullOrEmpty(window.loadout))
                            return;
                        var list = new ObservableCollection<Mod>();
                        game.Loadouts[window.loadout] = list;
                        SyncLoadout(list, false);
                        foreach (var mod in list.OrderBy(x => x.name, new NaturalSort()).ToList())
                        {
                            list.Remove(mod);
                            list.Add(mod);
                            mod.enabled = choice.choice == 0;
                        }
                        Global.LoadoutItems.Add(window.loadout);
                        LoadoutsBox.SelectedItem = window.loadout;
                        ShowMetadata(null);
                        break;
                    }
                case 2:
                    {
                        var name = $"{game.CurrentLoadout} - {Loc.T("Loadout.CopySuffix")}";
                        var counter = 2;
                        while (game.Loadouts.ContainsKey(name))
                            name = $"{game.CurrentLoadout} - {Loc.T("Loadout.CopySuffix")} {counter++}";
                        game.Loadouts[name] = CopyLoadout(Global.ModList);
                        Global.LoadoutItems.Insert(Global.LoadoutItems.IndexOf(game.CurrentLoadout) + 1, name);
                        LoadoutsBox.SelectedItem = name;
                        break;
                    }
                case 3:
                    {
                        var window = new EditWindow(game.CurrentLoadout, false) { Owner = this };
                        window.ShowDialog();
                        if (string.IsNullOrEmpty(window.loadout))
                            return;
                        var old = game.CurrentLoadout;
                        // Its history follows the new name
                        ModHistory.RenameLoadout(old, window.loadout);
                        game.Loadouts[window.loadout] = Global.ModList;
                        Global.LoadoutItems.Insert(Global.LoadoutItems.IndexOf(old), window.loadout);
                        Global.LoadoutItems.Remove(old);
                        game.Loadouts.Remove(old);
                        LoadoutsBox.SelectedItem = window.loadout;
                        break;
                    }
                case 4:
                    if (game.Loadouts.Count == 1)
                    {
                        Global.logger.WriteLine(Loc.T("Loadout.CantDeleteLast"), LoggerType.Error);
                        return;
                    }
                    if (MessageBox.Show(Loc.T("Loadout.DeleteConfirm", game.CurrentLoadout), "Majin Unverum", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
                        return;
                    var current = game.CurrentLoadout;
                    game.Loadouts.Remove(current);
                    ModHistory.RemoveLoadout(current);
                    Global.LoadoutItems.Remove(current);
                    LoadoutsBox.SelectedIndex = 0;
                    ShowMetadata(null);
                    break;
            }
            Global.UpdateConfig();
        }

        private void ModGrid_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Space && ModGrid.CurrentColumn != null && ModGrid.CurrentColumn.DisplayIndex != 0)
                foreach (var item in ModGrid.SelectedItems)
                    if (ModGrid.Columns[0].GetCellContent(item) is CheckBox checkbox)
                        checkbox.IsChecked = !checkbox.IsChecked;
        }

        private void Window_KeyDown(object sender, KeyEventArgs e)
        {
            if (IsLoaded && ModManager.IsSelected && ModGridSearchButton.IsEnabled && !CategoriesPanel.IsOpen && !RosterPanel.IsOpen && e.Key == Key.F
                && (e.KeyboardDevice.IsKeyDown(Key.LeftCtrl) || e.KeyboardDevice.IsKeyDown(Key.RightCtrl)))
                ModGrid_SearchBar.Focus();
        }

        private void ModGrid_SearchBar_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter)
                ModGridSearch();
        }
        private void ModGridSearch()
        {
            if (string.IsNullOrEmpty(ModGrid_SearchBar.Text) || !ModGridSearchButton.IsEnabled)
                return;
            var text = ModGrid_SearchBar.Text;
            ModGrid.SelectedItems.Clear();
            Mod first = null;
            foreach (var mod in Global.ModList.Where(x => x.name.Contains(text, StringComparison.InvariantCultureIgnoreCase)))
            {
                ModGrid.SelectedItems.Add(mod);
                first ??= mod;
            }
            if (first != null)
                ModGrid.ScrollIntoView(first);
            else
            {
                ShowMetadata(null);
                Global.logger.WriteLine(Loc.T("Main.NoSearchResults", text), LoggerType.Info);
            }
        }
        private void ModGridSearchButton_Click(object sender, RoutedEventArgs e) => ModGridSearch();
        private void Clear_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e) => ModGrid_SearchBar.Clear();

        private void SortAlphabeticallyAndGroupEnabled_Click(object sender, RoutedEventArgs e)
        {
            if (sender is not DataGridColumnHeader header || header.Column == null || busy)
                return;
            List<Mod> sorted;
            if (header.Column.DisplayIndex > 1)
                return;
            if (header.Column.DisplayIndex == 1)
            {
                if (MessageBox.Show(Loc.T("Main.SortConfirm"), "Majin Unverum", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
                    return;
                sorted = Global.ModList.OrderBy(x => x.name, new NaturalSort()).ToList();
            }
            else
            {
                if (MessageBox.Show(Loc.T("Main.GroupConfirm"), "Majin Unverum", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
                    return;
                sorted = Global.ModList.OrderByDescending(x => x.enabled).ToList();
            }
            Global.ModList.Clear();
            foreach (var mod in sorted)
                Global.ModList.Add(mod);
            Global.UpdateConfig();
            e.Handled = true;
        }

        // ===================== GameBanana browser =====================

        private static List<string> FilterNames => new()
        {
            Loc.T("Browser.SortNewAndUpdated"), Loc.T("Browser.SortFeatured"), Loc.T("Browser.SortNewest"), Loc.T("Browser.SortUpdated"),
            Loc.T("Browser.SortDownloads"), Loc.T("Browser.SortLikes"), Loc.T("Browser.SortFollowed")
        };
        private static GameBananaCategory AllCategory => new() { Name = Loc.T("Browser.All"), ID = null };
        private static GameBananaCategory NoCategory => new() { Name = "- - -", ID = null };

        private readonly Dictionary<TypeFilter, List<GameBananaCategory>> rootCategories = new();
        private readonly Dictionary<(TypeFilter, int), List<GameBananaCategory>> subCategories = new();
        private readonly Dictionary<string, (List<GameBananaRecord> Records, int TotalPages, DateTime Time)> feedCache = new();
        private readonly Dictionary<string, GameBananaSubmission> submissionCache = new();
        private bool browserInitialized;
        private bool filterSelect;
        // What came out after the previous visit is marked as new; this visit is written when the store first opens
        private DateTime? previousVisit;
        private bool visitRemembered;
        // A search asked from the roster before the store was ready
        private string pendingStoreSearch;
        private string search;
        private int page = 1;
        private int requestId;

        private TypeFilter CurrentType => (TypeFilter)Math.Max(0, TypeBox.SelectedIndex);
        private int PerPage => (PerPageBox.SelectedIndex + 1) * 10;

        private void OnManagerTabSelected(object sender, RoutedEventArgs e) { }

        private void OnNexusTabSelected(object sender, RoutedEventArgs e)
        {
            if (e.OriginalSource == NexusTab)
                NexusPanel.Open();
        }

        private void OnBrowserTabSelected(object sender, RoutedEventArgs e)
        {
            if (!browserInitialized)
                InitializeBrowser();
        }

        private async void InitializeBrowser()
        {
            ErrorPanel.Visibility = Visibility.Collapsed;
            LoadingBar.Visibility = Visibility.Visible;
            if (!await LoadCategories(CurrentType))
                return;
            browserInitialized = true;
            filterSelect = true;
            SetCategories();
            filterSelect = false;
            RememberVisit();
            if (pendingStoreSearch != null)
            {
                search = pendingStoreSearch;
                SearchBar.Text = search;
                pendingStoreSearch = null;
                page = 1;
            }
            RefreshFilter();
        }

        private void RememberVisit()
        {
            if (visitRemembered)
                return;
            visitRemembered = true;
            previousVisit = Global.config.StoreLastVisit is DateTime last
                ? (last.Kind == DateTimeKind.Local ? last.ToUniversalTime() : DateTime.SpecifyKind(last, DateTimeKind.Utc)) : null;
            Global.config.StoreLastVisit = DateTime.UtcNow;
            Global.UpdateConfig();
            if (previousVisit is DateTime since)
                Global.logger.WriteLine(Loc.T("Browser.SinceLastVisit", StringConverters.FormatTimeAgo(DateTime.UtcNow - since)), LoggerType.Info);
        }

        // From the roster: the store searching for a character
        public void SearchStore(string text)
        {
            RosterPanel.Close();
            CategoriesPanel.Close();
            if (browserInitialized)
            {
                SearchBar.Text = text;
                ModBrowser.IsSelected = true;
                Search();
            }
            else
            {
                pendingStoreSearch = text;
                ModBrowser.IsSelected = true;
            }
        }

        private async Task<bool> LoadCategories(TypeFilter type)
        {
            if (rootCategories.ContainsKey(type))
                return true;
            try
            {
                rootCategories[type] = await GameBananaApi.GetCategories(type);
                return true;
            }
            catch (Exception ex)
            {
                ShowBrowserError(ex);
                return false;
            }
        }

        private void SetCategories()
        {
            var roots = rootCategories.TryGetValue(CurrentType, out var list) ? list : new();
            CatBox.ItemsSource = roots.Count > 0 ? new[] { AllCategory }.Concat(roots).ToList() : new List<GameBananaCategory> { NoCategory };
            CatBox.SelectedIndex = 0;
            SubCatBox.ItemsSource = new List<GameBananaCategory> { NoCategory };
            SubCatBox.SelectedIndex = 0;
        }

        private async Task SetSubCategories()
        {
            var category = CatBox.SelectedItem as GameBananaCategory;
            List<GameBananaCategory> subs = null;
            if (category?.ID != null && category.ChildCount > 0)
            {
                var key = (CurrentType, (int)category.ID);
                if (!subCategories.TryGetValue(key, out subs))
                {
                    try
                    {
                        subs = await GameBananaApi.GetCategories(CurrentType, category.ID);
                        subCategories[key] = subs;
                    }
                    catch (Exception ex)
                    {
                        Global.logger.WriteLine(ex.Message, LoggerType.Error);
                    }
                }
            }
            filterSelect = true;
            SubCatBox.ItemsSource = subs != null && subs.Count > 0 ? new[] { AllCategory }.Concat(subs).ToList() : new List<GameBananaCategory> { NoCategory };
            SubCatBox.SelectedIndex = 0;
            filterSelect = false;
        }

        private void ShowBrowserError(Exception ex)
        {
            LoadingBar.Visibility = Visibility.Collapsed;
            FeedBox.Visibility = Visibility.Collapsed;
            ErrorPanel.Visibility = Visibility.Visible;
            BrowserRefreshButton.Visibility = Visibility.Visible;
            if (ex is HttpRequestException http)
            {
                var code = (int?)http.StatusCode;
                BrowserMessage.Text = code == null ? Loc.T("Browser.NoInternet")
                    : code >= 500 ? Loc.T("Browser.ServerDown") : Loc.T("Browser.Error", ex.Message);
            }
            else if (ex is TaskCanceledException)
                BrowserMessage.Text = Loc.T("Browser.Timeout");
            else if (ex is System.Text.Json.JsonException)
                BrowserMessage.Text = Loc.T("Browser.ParseError");
            else
                BrowserMessage.Text = Loc.T("Browser.Error", ex.Message);
        }

        private void SetBrowserControls(bool enabled)
        {
            foreach (var control in new Control[] { NSFWCheckbox, ZsJsonCheckbox, ColorZCheckbox, HideInstalledCheckbox, SearchBar, SearchButton, FilterBox, TypeBox,
                PageBox, PerPageBox, ClearCacheButton })
                control.IsEnabled = enabled;
            // Favorites and followed authors are mods of any category
            var followed = search == null && FilterBox.SelectedIndex == (int)FeedFilter.Followed;
            CatBox.IsEnabled = enabled && search == null && !followed;
            SubCatBox.IsEnabled = enabled && search == null && !followed;
            TypeBox.IsEnabled = enabled && !followed;
            FilterBox.IsEnabled = enabled && search == null;
            ZsJsonCheckbox.Visibility = CurrentType == TypeFilter.Mods ? Visibility.Visible : Visibility.Collapsed;
            ColorZCheckbox.Visibility = CurrentType == TypeFilter.Mods ? Visibility.Visible : Visibility.Collapsed;
        }

        private async void RefreshFilter()
        {
            var id = ++requestId;
            SetBrowserControls(false);
            PageLeft.IsEnabled = false;
            PageRight.IsEnabled = false;
            ErrorPanel.Visibility = Visibility.Collapsed;
            LoadingBar.Visibility = Visibility.Visible;
            FeedBox.Visibility = Visibility.Collapsed;
            Page.Text = Loc.T("Browser.Page", page);

            var filter = (FeedFilter)Math.Max(0, FilterBox.SelectedIndex);
            var followed = search == null && filter == FeedFilter.Followed;
            var type = followed ? TypeFilter.Mods : CurrentType;
            var category = (SubCatBox.SelectedItem as GameBananaCategory)?.ID ?? (CatBox.SelectedItem as GameBananaCategory)?.ID;
            var perPage = PerPage;
            var key = search != null ? $"search|{type}|{search}|{page}" : followed ? FollowedKey : $"feed|{type}|{filter}|{category}|{page}|{perPage}";
            List<GameBananaRecord> records;
            int totalPages;
            try
            {
                if (feedCache.TryGetValue(key, out var cached) && (DateTime.UtcNow - cached.Time).TotalMinutes < 15)
                {
                    records = cached.Records;
                    totalPages = cached.TotalPages;
                }
                else if (followed)
                {
                    records = await LoadFollowed();
                    totalPages = 1;
                    feedCache[key] = (records, totalPages, DateTime.UtcNow);
                }
                else
                {
                    var result = search != null ? await GameBananaApi.Search(type, search, page) : await GameBananaApi.GetFeed(type, filter, category, page, perPage);
                    records = result?.Records ?? new();
                    var count = result?.Metadata?.RecordCount ?? records.Count;
                    var size = search != null ? GameBananaApi.SearchPerPage : perPage;
                    totalPages = Math.Max(1, (int)Math.Ceiling(count / (double)size));
                    if (feedCache.Count > 30)
                        feedCache.Remove(feedCache.OrderBy(x => x.Value.Time).First().Key);
                    feedCache[key] = (records, totalPages, DateTime.UtcNow);
                }
            }
            catch (Exception ex)
            {
                if (id != requestId)
                    return;
                ShowBrowserError(ex);
                SetBrowserControls(true);
                return;
            }
            // A newer request was started while this one was loading
            if (id != requestId)
                return;

            var installed = await Task.Run(InstalledFolders);
            if (id != requestId)
                return;
            var favorites = new HashSet<string>(Global.config.FavoriteMods ?? new());
            foreach (var record in records)
            {
                var model = record.Model ?? "Mod";
                installed.TryGetValue((model, record.Id), out var folder);
                record.InstalledFolder = folder;
                record.IsInstalled = folder != null;
                record.HasModUpdate = folder != null && ModUpdater.GetState(folder) == ModState.UpdateAvailable;
                record.IsFavorite = favorites.Contains($"{model}:{record.Id}");
                record.IsNewSinceVisit = previousVisit is DateTime since && record.DateAdded > since;
                record.IsUpdatedSinceVisit = !record.IsNewSinceVisit && previousVisit is DateTime before && record.HasUpdates && record.DateUpdated > before;
            }
            var visible = ApplyLocalFilters(records, type);
            FeedBox.ItemsSource = visible;
            filterSelect = true;
            PageBox.ItemsSource = Enumerable.Range(1, totalPages).ToList();
            PageBox.SelectedItem = page;
            filterSelect = false;
            PageRight.IsEnabled = page < totalPages;
            PageLeft.IsEnabled = page > 1;
            LoadingBar.Visibility = Visibility.Collapsed;
            if (visible.Count > 0)
            {
                FeedBox.Visibility = Visibility.Visible;
                FeedBox.ScrollIntoView(visible[0]);
            }
            else
            {
                ErrorPanel.Visibility = Visibility.Visible;
                BrowserRefreshButton.Visibility = Visibility.Collapsed;
                BrowserMessage.Text = records.Count > 0 ? Loc.T("Browser.AllFiltered") : followed ? Loc.T("Browser.FollowedEmpty") : Loc.T("Browser.NoMods");
            }
            SetBrowserControls(true);
            await LoadRequirements(visible);
        }

        private const string FollowedKey = "followed";

        // Favorite mods and the newest ones of the followed authors, newest first
        private static async Task<List<GameBananaRecord>> LoadFollowed()
        {
            var records = new List<GameBananaRecord>();
            var favorites = (Global.config.FavoriteMods ?? new()).Select(f => f.Split(':'))
                .Where(p => p.Length == 2 && p[0] == "Mod" && long.TryParse(p[1], out _)).Select(p => long.Parse(p[1])).ToList();
            if (favorites.Count > 0)
                records.AddRange(await GameBananaApi.GetRecords(favorites));
            foreach (var author in Global.config.FollowedAuthors ?? new())
                records.AddRange((await GameBananaApi.GetAuthorFeed(author.Id, 12))?.Records ?? new());
            // Deleted favorites come back without a name
            return records.Where(r => !string.IsNullOrEmpty(r.Title)).GroupBy(r => r.Id).Select(g => g.First())
                .OrderByDescending(r => r.DateUpdated).ToList();
        }

        // What the mods of the page need, asked in one go once the page is shown; only extra information
        private static async Task LoadRequirements(List<GameBananaRecord> records)
        {
            var mods = records.Where(r => r.CanBeFavorite && r.Requirements == null).ToList();
            if (mods.Count == 0)
                return;
            try
            {
                var found = await GameBananaApi.GetRequirements(mods.Select(r => r.Id));
                var installed = (await Task.Run(InstalledFolders)).Keys.ToHashSet();
                foreach (var record in mods)
                    record.SetRequirements(found.TryGetValue(record.Id, out var list) ? list : new(), installed);
            }
            catch
            {
            }
        }

        // (model, id) -> folder of every installed mod that came from GameBanana, to mark them in the store
        private static Dictionary<(string, long), string> InstalledFolders()
        {
            var result = new Dictionary<(string, long), string>();
            if (!Directory.Exists(Global.ModsPath))
                return result;
            foreach (var folder in Directory.GetDirectories(Global.ModsPath))
            {
                var metadata = ModDownloader.ReadMetadata(folder);
                if (metadata?.homepage != null && GameBananaApi.TryParseProfileUrl(metadata.homepage.ToString(), out var model, out var id))
                    result.TryAdd((model, id), Path.GetFileName(folder));
            }
            return result;
        }

        private List<GameBananaRecord> ApplyLocalFilters(List<GameBananaRecord> records, TypeFilter type)
        {
            IEnumerable<GameBananaRecord> result = records;
            if (NSFWCheckbox.IsChecked != true)
                result = result.Where(x => !x.IsNsfw);
            if (type == TypeFilter.Mods && ZsJsonCheckbox.IsChecked == true)
                result = result.Where(x => x.Category?.ResolvedID != SparkingGame.ZeroSparkJsonCategory);
            if (type == TypeFilter.Mods && ColorZCheckbox.IsChecked == true)
                result = result.Where(x => !(x.Title?.Contains("ColorZ", StringComparison.InvariantCultureIgnoreCase) ?? false));
            // Installed mods with a newer version still show, they have something to offer
            if (HideInstalledCheckbox.IsChecked == true)
                result = result.Where(x => !x.IsInstalled || x.HasModUpdate);
            return result.ToList();
        }

        private void DecrementPage(object sender, RoutedEventArgs e)
        {
            if (page > 1)
                page--;
            RefreshFilter();
        }
        private void IncrementPage(object sender, RoutedEventArgs e)
        {
            page++;
            RefreshFilter();
        }
        private void BrowserRefresh(object sender, RoutedEventArgs e)
        {
            if (!browserInitialized)
                InitializeBrowser();
            else
                RefreshFilter();
        }
        private void ClearCache(object sender, RoutedEventArgs e)
        {
            feedCache.Clear();
            submissionCache.Clear();
            RefreshFilter();
        }

        private void FilterSelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (!IsLoaded || filterSelect)
                return;
            Global.config.StoreSort = FilterBox.SelectedIndex;
            if (!browserInitialized)
                return;
            page = 1;
            RefreshFilter();
        }
        private void PerPageSelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (!IsLoaded || filterSelect || !browserInitialized)
                return;
            page = 1;
            RefreshFilter();
        }
        private async void TypeFilterSelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (!IsLoaded || filterSelect || !browserInitialized)
                return;
            ClearSearch();
            SetBrowserControls(false);
            if (!await LoadCategories(CurrentType))
            {
                SetBrowserControls(true);
                return;
            }
            filterSelect = true;
            SetCategories();
            filterSelect = false;
            page = 1;
            RefreshFilter();
        }
        private async void MainFilterSelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (!IsLoaded || filterSelect || !browserInitialized)
                return;
            await SetSubCategories();
            page = 1;
            RefreshFilter();
        }
        private void SubFilterSelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (!IsLoaded || filterSelect || !browserInitialized)
                return;
            page = 1;
            RefreshFilter();
        }
        private void PageBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (!IsLoaded || filterSelect || PageBox.SelectedItem == null)
                return;
            page = (int)PageBox.SelectedItem;
            RefreshFilter();
        }
        // NSFW, ZeroSpark and ColorZ only filter what was already downloaded
        private void LocalFilter_Changed(object sender, RoutedEventArgs e)
        {
            if (!IsLoaded || filterSelect || !browserInitialized)
                return;
            RefreshFilter();
        }

        private void ClearSearch()
        {
            search = null;
            SearchBar.Clear();
        }
        private void Search()
        {
            if (!IsLoaded || !browserInitialized)
                return;
            search = string.IsNullOrWhiteSpace(SearchBar.Text) ? null : SearchBar.Text.Trim();
            page = 1;
            RefreshFilter();
        }
        private void SearchBar_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter)
                Search();
        }
        private void SearchButton_Click(object sender, RoutedEventArgs e) => Search();

        private void UniformGrid_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            var grid = sender as UniformGrid;
            grid.Columns = (int)grid.ActualWidth / 400 + 1;
        }
        private void OnResize(object sender, RoutedEventArgs e)
        {
            BigScreenshot.MaxHeight = Math.Max(200, ActualHeight - 240);
        }

        private async Task<GameBananaSubmission> GetSubmission(GameBananaRecord record)
        {
            var key = $"{record.Model}|{record.Id}";
            if (submissionCache.TryGetValue(key, out var cached))
                return cached;
            var submission = await GameBananaApi.GetSubmission(record.Model ?? "Mod", record.Id);
            submissionCache[key] = submission;
            return submission;
        }

        private async void Download_Click(object sender, RoutedEventArgs e)
        {
            if ((sender as FrameworkElement)?.DataContext is not GameBananaRecord record)
                return;
            var button = sender as Button;
            if (button != null)
                button.IsEnabled = false;
            try
            {
                if (record.HasModUpdate && record.InstalledFolder != null)
                {
                    await UpdateFromStore(record);
                    return;
                }
                var folder = await new ModDownloader().BrowserDownload(record);
                if (folder != null)
                {
                    Refresh();
                    record.IsInstalled = true;
                    FeedBox.Items.Refresh();
                }
            }
            finally
            {
                if (button != null)
                    button.IsEnabled = true;
            }
        }

        // The store button of an installed mod with a newer version: the same update as in the updates window
        private async Task UpdateFromStore(GameBananaRecord record)
        {
            if (GameIsRunning("Game.ActionUpdate"))
                return;
            var folder = Path.Combine(Global.ModsPath, record.InstalledFolder);
            GameBananaSubmission submission;
            try
            {
                submission = await GameBananaApi.GetSubmission(record.Model ?? "Mod", record.Id);
            }
            catch (Exception ex)
            {
                Global.logger.WriteLine(Loc.T("Download.FetchError", ex.Message), LoggerType.Error);
                return;
            }
            var metadata = ModDownloader.ReadMetadata(folder);
            if (metadata == null || !ModUpdater.HasUpdate(metadata, submission, out var newer))
            {
                Global.logger.WriteLine(Loc.T("Browser.AlreadyUpToDate", record.InstalledFolder), LoggerType.Info);
                record.HasModUpdate = false;
                return;
            }
            SetBusy(true);
            try
            {
                await ModUpdater.Apply(new[] { new PendingUpdate { Folder = folder, Metadata = metadata, Submission = submission, NewerFile = newer } });
            }
            finally
            {
                SetBusy(false);
            }
            record.HasModUpdate = ModUpdater.GetState(record.InstalledFolder) == ModState.UpdateAvailable;
            Refresh();
            ModGrid.Items.Refresh();
        }

        // ---------- Favorites and followed authors ----------

        private void Favorite_Click(object sender, RoutedEventArgs e)
        {
            if ((sender as FrameworkElement)?.DataContext is GameBananaRecord record)
                SetFavorite(record, !record.IsFavorite);
        }

        private void SetFavorite(GameBananaRecord record, bool favorite)
        {
            var key = $"{record.Model ?? "Mod"}:{record.Id}";
            Global.config.FavoriteMods ??= new();
            Global.config.FavoriteMods.Remove(key);
            if (favorite)
                Global.config.FavoriteMods.Add(key);
            Global.UpdateConfig();
            record.IsFavorite = favorite;
            feedCache.Remove(FollowedKey);
        }

        private void DescFavorite_Click(object sender, RoutedEventArgs e)
        {
            if (shownRecord == null)
                return;
            SetFavorite(shownRecord, !shownRecord.IsFavorite);
            UpdateDescButtons();
        }

        private void Follow_Click(object sender, RoutedEventArgs e)
        {
            var owner = shownSubmission?.Owner;
            if (owner == null || owner.Id == 0)
                return;
            var authors = Global.config.FollowedAuthors ??= new();
            var existing = authors.FirstOrDefault(a => a.Id == owner.Id);
            if (existing != null)
                authors.Remove(existing);
            else
            {
                authors.Add(new FollowedAuthor { Id = owner.Id, Name = owner.Name });
                Global.logger.WriteLine(Loc.T("Browser.FollowedLog", owner.Name), LoggerType.Info);
            }
            Global.UpdateConfig();
            feedCache.Remove(FollowedKey);
            UpdateDescButtons();
        }

        private void UpdateDescButtons()
        {
            if (shownRecord == null || shownSubmission == null)
            {
                FavoriteButton.Visibility = Visibility.Collapsed;
                FollowButton.Visibility = Visibility.Collapsed;
                return;
            }
            FavoriteButton.Visibility = shownRecord.CanBeFavorite ? Visibility.Visible : Visibility.Collapsed;
            FavoriteButton.Content = Loc.T(shownRecord.IsFavorite ? "Browser.FavoriteOn" : "Browser.FavoriteOff");
            var owner = shownSubmission.Owner;
            FollowButton.Visibility = owner != null && owner.Id != 0 ? Visibility.Visible : Visibility.Collapsed;
            var following = owner != null && (Global.config.FollowedAuthors ?? new()).Any(a => a.Id == owner.Id);
            FollowButton.Content = Loc.T(following ? "Browser.Following" : "Browser.Follow", owner?.Name);
        }

        // Each requirement with what Majin Unverum knows about it
        private static string RequirementLines(GameBananaSubmission submission)
        {
            var requirements = submission.Requirements;
            if (requirements.Count == 0)
                return string.Empty;
            var installed = InstalledFolders();
            var lines = requirements.Select(r => "• " + r.Name + " — " + (r.Automatic ? Loc.T("Requirements.Automatic")
                : r.OnGameBanana && installed.ContainsKey((r.Model, r.Id)) ? Loc.T("Requirements.Installed")
                : r.OnGameBanana ? Loc.T("Requirements.OnGameBanana")
                : Loc.T("Requirements.Outside", r.Url)));
            return "\n\n" + Loc.T("Requirements.Title") + "\n" + string.Join("\n", lines);
        }

        private GameBananaRecord shownRecord;
        private GameBananaSubmission shownSubmission;
        private int imageCounter;

        private async void DescDownload_Click(object sender, RoutedEventArgs e)
        {
            if (shownSubmission == null)
                return;
            var folder = await new ModDownloader().DownloadSubmission(shownSubmission);
            if (folder != null)
                Refresh();
        }
        private void AltDownload_Click(object sender, RoutedEventArgs e)
        {
            if (shownSubmission?.HasAltLinks == true)
                new AltLinkWindow(shownSubmission.AlternateFileSources, shownSubmission.Title, Global.ModsPath, shownSubmission.ProfileUrl) { Owner = this }.ShowDialog();
        }
        private void Homepage_Click(object sender, RoutedEventArgs e)
        {
            if (shownRecord?.Link != null)
                OpenUrl(shownRecord.Link.ToString());
        }

        private FlowDocument ConvertToFlowDocument(string text)
        {
            var document = new FlowDocument();
            document.Blocks.Add(ConvertToFlowParagraph(text));
            return document;
        }

        private async void MoreInfo_Click(object sender, RoutedEventArgs e)
        {
            if ((sender as FrameworkElement)?.DataContext is not GameBananaRecord record)
                return;
            shownRecord = record;
            shownSubmission = null;
            UpdateDescButtons();
            DescTitle.Text = record.Title;
            DescText.Document = new FlowDocument();
            DescLoading.Visibility = Visibility.Visible;
            ImagePanel.Visibility = Visibility.Collapsed;
            DownloadButton.Visibility = Visibility.Collapsed;
            AltButton.Visibility = Visibility.Collapsed;
            DescPanel.Visibility = Visibility.Visible;
            GameBananaSubmission submission;
            try
            {
                submission = await GetSubmission(record);
            }
            catch (Exception ex)
            {
                DescLoading.Visibility = Visibility.Collapsed;
                DescText.Document = ConvertToFlowDocument(Loc.T("Browser.Error", ex.Message));
                return;
            }
            // The user opened another mod meanwhile
            if (shownRecord != record)
                return;
            shownSubmission = submission;
            DescLoading.Visibility = Visibility.Collapsed;
            DownloadButton.Visibility = submission.HasFiles ? Visibility.Visible : Visibility.Collapsed;
            AltButton.Visibility = submission.HasAltLinks ? Visibility.Visible : Visibility.Collapsed;
            var header = Loc.T("Browser.InfoHeader", submission.Owner?.Name, submission.CategoryName, submission.Downloads.ToString("N0"), submission.Likes.ToString("N0"));
            DescText.Document = ConvertToFlowDocument($"{header}{RequirementLines(submission)}\n\n{submission.ConvertedText}");
            UpdateDescButtons();
            DescText.ScrollToHome();
            imageCounter = 0;
            ShowImage();
        }

        private void ShowImage()
        {
            var images = shownSubmission?.Images ?? new();
            if (images.Count == 0)
            {
                Grid.SetColumnSpan(DescText, 2);
                ImagePanel.Visibility = Visibility.Collapsed;
                return;
            }
            Grid.SetColumnSpan(DescText, 1);
            ImagePanel.Visibility = Visibility.Visible;
            imageCounter = (imageCounter + images.Count) % images.Count;
            var image = LoadImage(images[imageCounter].Url);
            Screenshot.Source = image;
            BigScreenshot.Source = image;
            CaptionText.Text = images[imageCounter].Caption;
            BigCaptionText.Text = images[imageCounter].Caption;
            var hasCaption = !string.IsNullOrEmpty(images[imageCounter].Caption);
            CaptionText.Visibility = hasCaption ? Visibility.Visible : Visibility.Collapsed;
            BigCaptionText.Visibility = hasCaption ? Visibility.Visible : Visibility.Collapsed;
            var several = images.Count > 1;
            ImageLeft.IsEnabled = several;
            ImageRight.IsEnabled = several;
            BigImageLeft.IsEnabled = several;
            BigImageRight.IsEnabled = several;
        }

        private void CloseDesc_Click(object sender, RoutedEventArgs e)
        {
            DescPanel.Visibility = Visibility.Collapsed;
            shownRecord = null;
        }
        private void CloseMedia_Click(object sender, RoutedEventArgs e) => MediaPanel.Visibility = Visibility.Collapsed;
        private void Image_Click(object sender, RoutedEventArgs e) => MediaPanel.Visibility = Visibility.Visible;
        private void ImageLeft_Click(object sender, RoutedEventArgs e)
        {
            imageCounter--;
            ShowImage();
        }
        private void ImageRight_Click(object sender, RoutedEventArgs e)
        {
            imageCounter++;
            ShowImage();
        }
    }
}
