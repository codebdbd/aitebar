using System.IO;
using System.Windows;
using System.Windows.Controls;
using AiteBar.IptvPlayer;

namespace AiteBar.Tests;

[Collection("WpfTestCollection")]
public sealed class SettingsListsWindowTests
{
    [Fact]
    public Task ImportSkipsExistingIptvSourceUntilExplicitUpdateAndKeepsItsIdAndEnabledState()
    {
        return QuickNoteWindowCloseTests.RunStaAsync(async () =>
        {
            string directory = Path.Combine(Path.GetTempPath(), "AiteBar-SettingsLists-" + Guid.NewGuid().ToString("N"));
            PathHelper.SetAppDataFolderOverride(directory);
            var original = new IptvPlaylistSource
            {
                Name = "Channels",
                Kind = IptvSourceKind.Url,
                Location = "https://example.org/playlist.m3u",
                IsEnabled = false
            };
            try
            {
                var service = new AppSettingsService
                {
                    Settings = new AppSettings
                    {
                        ClipboardManagerPersistHistory = false,
                        Iptv = new IptvSettings { Sources = [original] }
                    }
                };
                var mainWindow = new MainWindow(service);
                try
                {
                    var settings = new AppSettingsWindow(mainWindow, AppSettingsSection.Iptv);
                    try
                    {
                        settings.RaiseEvent(new RoutedEventArgs(FrameworkElement.LoadedEvent));
                        var picker = Assert.IsType<ComboBox>(settings.FindName("SettingsListPicker"));
                        Assert.Equal((int)SettingsListKind.Iptv, picker.SelectedIndex);
                        string[] values = ["New title", original.Location, "Url", "False"];
                        var existing = Assert.IsType<IptvPlaylistSource>(settings.FindImportTarget(SettingsListKind.Iptv, values));
                        Assert.True(settings.IsValidImport(SettingsListKind.Iptv, values, existing));
                        Assert.False(await settings.ImportListRowAsync(SettingsListKind.Iptv, values));
                        await settings.UpdateImportedRowAsync(SettingsListKind.Iptv, values, existing);
                        var updated = Assert.IsType<IptvPlaylistSource>(settings.FindImportTarget(SettingsListKind.Iptv, values));
                        Assert.Equal(original.Id, updated.Id);
                        Assert.Equal("New title", updated.Name);
                        Assert.False(updated.IsEnabled);
                        Assert.Equal(original.Id, Assert.Single(service.Settings.Iptv.Sources).Id);
                    }
                    finally { settings.Close(); }
                }
                finally { mainWindow.Close(); }
            }
            finally
            {
                PathHelper.ClearAppDataFolderOverride();
                if (Directory.Exists(directory)) Directory.Delete(directory, recursive: true);
            }
        });
    }

    [Fact]
    public Task PickerSwitchesBetweenAllFourListsAndPreservesTheIptvDeepLink()
    {
        return QuickNoteWindowCloseTests.RunStaAsync(() =>
        {
            string directory = Path.Combine(Path.GetTempPath(), "AiteBar-SettingsLists-" + Guid.NewGuid().ToString("N"));
            PathHelper.SetAppDataFolderOverride(directory);
            try
            {
                var service = new AppSettingsService
                {
                    Settings = new AppSettings
                    {
                        ClipboardManagerPersistHistory = false,
                        Iptv = new IptvSettings
                        {
                            Sources = [new() { Name = "Channels", Kind = IptvSourceKind.Url, Location = "https://example.org/playlist.m3u" }]
                        }
                    }
                };
                var mainWindow = new MainWindow(service);
                try
                {
                    var settings = new AppSettingsWindow(mainWindow, AppSettingsSection.Iptv);
                    try
                    {
                        settings.RaiseEvent(new RoutedEventArgs(FrameworkElement.LoadedEvent));
                        var picker = Assert.IsType<ComboBox>(settings.FindName("SettingsListPicker"));
                        Assert.Equal(2, picker.Items.Count);
                        Assert.Equal((int)SettingsListKind.Iptv, picker.SelectedIndex);
                        Assert.Equal(Visibility.Visible, Assert.IsType<StackPanel>(settings.FindName("IptvListBody")).Visibility);
                        picker.SelectedIndex = (int)SettingsListKind.Ai;
                        Assert.Equal(Visibility.Visible, Assert.IsType<StackPanel>(settings.FindName("AiListBody")).Visibility);
                        Assert.Equal(Visibility.Collapsed, Assert.IsType<StackPanel>(settings.FindName("IptvListBody")).Visibility);

                        var navigation = Assert.IsType<ListBox>(settings.FindName("SettingsNavigationList"));
                        var general = Assert.IsType<Border>(settings.FindName("GeneralSettingsSection"));
                        var resources = Assert.IsType<Border>(settings.FindName("AiProvidersSettingsSection"));
                        var about = Assert.IsType<Border>(settings.FindName("AboutSettingsSection"));
                        Assert.Equal(Visibility.Visible, resources.Visibility);
                        Assert.Equal(Visibility.Collapsed, about.Visibility);
                        navigation.SelectedIndex = 0;
                        Assert.Equal(Visibility.Visible, general.Visibility);
                        Assert.Equal(Visibility.Collapsed, resources.Visibility);
                        navigation.SelectedIndex = 4;
                        Assert.Equal((int)SettingsListKind.Ai, picker.SelectedIndex);
                        settings.NavigateToSection(AppSettingsSection.Iptv);
                        Assert.Equal((int)SettingsListKind.Iptv, picker.SelectedIndex);
                        settings.NavigateToSection(AppSettingsSection.About);
                        Assert.Equal(Visibility.Collapsed, resources.Visibility);
                        Assert.Equal(Visibility.Visible, about.Visibility);
                    }
                    finally
                    {
                        settings.Close();
                    }
                }
                finally
                {
                    mainWindow.Close();
                }
            }
            finally
            {
                PathHelper.ClearAppDataFolderOverride();
                if (Directory.Exists(directory)) Directory.Delete(directory, recursive: true);
            }
            return Task.CompletedTask;
        });
    }
}
