using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media.Imaging;

namespace SparkingUnverum.UI
{
    // A mod of Nexus Mods as a card of the Nexus tab
    public class NexusCard
    {
        public NexusMod Mod { get; init; }
        public string InstalledFolder { get; init; }
        public bool IsInstalled => InstalledFolder != null;
        public BitmapImage Image
        {
            get
            {
                var uri = Mod.Thumbnail ?? Mod.Picture;
                if (uri == null)
                    return null;
                try
                {
                    var image = new BitmapImage();
                    image.BeginInit();
                    image.UriSource = uri;
                    image.DecodePixelWidth = 400;
                    image.CacheOption = BitmapCacheOption.OnLoad;
                    image.EndInit();
                    return image;
                }
                catch
                {
                    return null;
                }
            }
        }
        public string Byline => string.Join(" · ", new[]
        {
            Mod.Author,
            Loc.T("Nexus.Downloads", StringConverters.FormatNumber((int)Math.Min(int.MaxValue, Mod.Downloads))),
            Mod.Updated is DateTime updated ? StringConverters.FormatTimeAgo(DateTime.UtcNow - updated) : null
        }.Where(x => !string.IsNullOrEmpty(x)));
        public string DownloadText => IsInstalled ? Loc.T("Nexus.Reinstall") : Loc.T("Browser.Download");
    }

    public partial class NexusBrowser : UserControl
    {
        private int page = 1;
        private int total;
        private bool loaded;
        private bool loading;
        private bool ready;
        // Set by the main window: refreshes the mod list after an install
        public Action Installed;

        public NexusBrowser()
        {
            InitializeComponent();
        }

        // First time the tab is shown
        public void Open()
        {
            if (!ready)
            {
                SortBox.SelectedIndex = Math.Clamp(Global.config?.NexusSort ?? 0, 0, 3);
                AdultCheckbox.IsChecked = Global.config?.NexusAdult == true;
                ready = true;
            }
            ShowAccount();
            if (!loaded)
                _ = Load();
        }

        private void ShowAccount()
        {
            AccountText.Text = !NexusApi.HasKey ? Loc.T("Nexus.AccountNone")
                : Loc.T(Global.config.NexusPremium ? "Nexus.AccountPremium" : "Nexus.AccountFree", Global.config.NexusUser ?? "?");
        }

        private NexusSort Sort => (NexusSort)Math.Max(0, SortBox.SelectedIndex);

        private async Task Load()
        {
            if (loading)
                return;
            loading = true;
            Loading.Visibility = Visibility.Visible;
            ErrorPanel.Visibility = Visibility.Collapsed;
            Feed.ItemsSource = null;
            try
            {
                var (mods, count) = await NexusApi.Browse(Sort, SearchBox.Text, page, AdultCheckbox.IsChecked == true);
                total = count;
                var installed = await Task.Run(InstalledMods);
                Feed.ItemsSource = mods.Select(m => new NexusCard { Mod = m, InstalledFolder = installed.GetValueOrDefault(m.Id) }).ToList();
                loaded = true;
                if (mods.Count == 0)
                {
                    Message.Text = Loc.T("Nexus.NothingFound");
                    ErrorPanel.Visibility = Visibility.Visible;
                }
            }
            catch (Exception e)
            {
                Message.Text = Loc.T("Nexus.FetchError", e.Message);
                ErrorPanel.Visibility = Visibility.Visible;
            }
            finally
            {
                loading = false;
                Loading.Visibility = Visibility.Collapsed;
                var pages = Math.Max(1, (int)Math.Ceiling(total / (double)NexusApi.PerPage));
                PageText.Text = $"{page} / {pages}";
                PageLeft.IsEnabled = page > 1;
                PageRight.IsEnabled = page < pages;
            }
        }

        // Nexus mod id -> folder of the installed mods that came from Nexus
        private static Dictionary<long, string> InstalledMods()
        {
            var result = new Dictionary<long, string>();
            if (!System.IO.Directory.Exists(Global.ModsPath))
                return result;
            foreach (var dir in System.IO.Directory.GetDirectories(Global.ModsPath))
            {
                var metadata = ModDownloader.ReadMetadata(dir);
                if (metadata?.homepage != null && NexusApi.TryParseModUrl(metadata.homepage.ToString(), out var id))
                    result[id] = System.IO.Path.GetFileName(dir);
            }
            return result;
        }

        private void Reload(bool firstPage = true)
        {
            if (firstPage)
                page = 1;
            _ = Load();
        }

        private void SortBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (!ready)
                return;
            Global.config.NexusSort = SortBox.SelectedIndex;
            Global.UpdateConfig();
            Reload();
        }

        private void Adult_Click(object sender, RoutedEventArgs e)
        {
            Global.config.NexusAdult = AdultCheckbox.IsChecked == true;
            Global.UpdateConfig();
            Reload();
        }

        private void SearchBox_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter)
                Reload();
        }

        private void Search_Click(object sender, RoutedEventArgs e) => Reload();
        private void Retry_Click(object sender, RoutedEventArgs e) => Reload(false);

        private void PageLeft_Click(object sender, RoutedEventArgs e)
        {
            if (page > 1)
            {
                page--;
                Reload(false);
            }
        }

        private void PageRight_Click(object sender, RoutedEventArgs e)
        {
            page++;
            Reload(false);
        }

        private void Site_Click(object sender, MouseButtonEventArgs e) => NexusDownloader.OpenUrl(NexusApi.SiteUrl + "/mods/");

        private static NexusCard CardOf(object sender) => (sender as FrameworkElement)?.DataContext as NexusCard;

        private void Card_Open(object sender, RoutedEventArgs e)
        {
            if (CardOf(sender) is { } card)
                NexusDownloader.OpenUrl(card.Mod.Page.ToString());
        }

        private async void Card_Download(object sender, RoutedEventArgs e)
        {
            if (CardOf(sender) is not { } card)
                return;
            IsEnabled = false;
            try
            {
                var folder = await new NexusDownloader().Download(card.Mod.Id);
                if (folder != null)
                {
                    Installed?.Invoke();
                    Reload(false);
                }
            }
            finally
            {
                IsEnabled = true;
                ShowAccount();
            }
        }

        private void Cards_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            if (sender is UniformGrid grid)
                grid.Columns = Math.Max(1, (int)(e.NewSize.Width / 300));
        }
    }
}
