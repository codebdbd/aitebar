using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using AiteBar.IptvPlayer;
using Control = System.Windows.Controls.Control;

namespace AiteBar;

public partial class AppSettingsWindow
{
    private readonly CancellationTokenSource _listOperations = new();
    private readonly Dictionary<SettingsListKind, Action> _listUndo = [];
    private readonly Dictionary<string, string> _sourceChecks = new(StringComparer.Ordinal);
    private readonly List<string> _aiDisplayOrder = [];
    private bool _savingListDraft;
    private SettingsListKind CurrentList => (SettingsListKind)Math.Max(0, SettingsListPicker.SelectedIndex);

    private void InitializeSettingsListDrafts()
    {
        _aiDisplayOrder.AddRange(_settings.AiConnectionDisplayOrder);
        Closed += (_, _) => _listOperations.Cancel();
        Closing += (_, args) => args.Cancel |= _savingListDraft;
    }

    private void SaveSettingsListDrafts(AppSettings settings)
    {
        settings.AiConnectionDisplayOrder = [.. _aiDisplayOrder];
    }

    private static string ListLabel(SettingsListKind kind) => LocalizationService.Get(kind switch
    {
        SettingsListKind.Ai => "SettingsLists_Ai",
        _ => "SettingsLists_Iptv"
    });

    private void RefreshSettingsListPicker()
    {
        SettingsListKind selected = CurrentList;
        SettingsListPicker.ItemsSource = Enum.GetValues<SettingsListKind>().Select(ListLabel).ToArray();
        SettingsListPicker.SelectedIndex = (int)selected;
    }

    private void SettingsListPicker_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (SettingsListPicker.SelectedIndex < 0 || IptvListBody is null) return;
        SettingsListKind selected = CurrentList;
        AiListBody.Visibility = VisibleWhen(selected == SettingsListKind.Ai);
        AiListOptions.Visibility = AiListBody.Visibility;
        IptvListBody.Visibility = VisibleWhen(selected == SettingsListKind.Iptv);
        IptvListOptions.Visibility = IptvListBody.Visibility;
        UpdateListUndo();
    }

    private static Visibility VisibleWhen(bool visible) => visible ? Visibility.Visible : Visibility.Collapsed;

    private void AddSettingsListEntry_Click(object sender, RoutedEventArgs e)
    {
        switch (CurrentList)
        {
            case SettingsListKind.Ai: BtnAiAddConnection_Click(sender, e); break;
            case SettingsListKind.Iptv: BtnAddIptvPlaylist_Click(sender, e); break;
        }
    }

    private Grid BuildSettingsListRow(string name, string details, bool? enabled, Action<bool>? toggle,
        int index, int count, Action<int> move, Func<Task> check, Action edit, Action remove)
    {
        var row = new Grid { Margin = new Thickness(0, 4, 0, 4), MinHeight = 44 };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var surface = new Border { CornerRadius = new CornerRadius(6), BorderThickness = new Thickness(1) };
        surface.SetResourceReference(Border.BackgroundProperty, "SettingsListRowBackground");
        Grid.SetColumnSpan(surface, 3);
        row.Children.Add(surface);
        if (enabled.HasValue)
        {
            var control = new CheckBox
            {
                IsChecked = enabled,
                Style = (Style)FindResource("ModernSwitchStyle"),
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(10, 0, 2, 0)
            };
            AutomationProperties.SetName(control, $"{Locale("SettingsLists_Enabled")} · {name}");
            control.Click += (_, _) => toggle?.Invoke(control.IsChecked == true);
            row.Children.Add(control);
        }
        var info = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 8, 0) };
        info.Children.Add(new TextBlock { Text = name, ToolTip = name, TextTrimming = TextTrimming.CharacterEllipsis, Style = (Style)FindResource("ModernSettingTitleStyle") });
        info.Children.Add(new TextBlock { Text = details, ToolTip = details, TextTrimming = TextTrimming.CharacterEllipsis, Style = (Style)FindResource("ModernSettingDescriptionStyle") });
        Grid.SetColumn(info, 1);
        row.Children.Add(info);

        var actions = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) };
        actions.Children.Add(Icon("M 4,10 L 8,6 12,10", "SettingsLists_Up", () => move(-1), index > 0));
        actions.Children.Add(Icon("M 4,6 L 8,10 12,6", "SettingsLists_Down", () => move(1), index + 1 < count));
        Button checkButton = Icon("M 8,2 A 6,6 0 1 0 8,14 A 6,6 0 1 0 8,2 M 5.3,8 L 7.3,10 10.8,6.6", "AiSettings_Test", () => { });
        checkButton.Click += async (_, _) =>
        {
            checkButton.IsEnabled = false;
            try { await check(); }
            catch (OperationCanceledException) when (_listOperations.IsCancellationRequested) { }
            catch (Exception) { if (!_listOperations.IsCancellationRequested) ShowListMessage("SettingsLists_CheckFailed"); }
            finally { checkButton.IsEnabled = true; }
        };
        actions.Children.Add(checkButton);
        actions.Children.Add(Icon("M 2.5,13.5 L 3.5,10 11.3,2.2 Q 12,1.5 12.7,2.2 L 13.8,3.3 Q 14.5,4 13.8,4.7 L 6,12.5 Z M 10,3.5 L 12.5,6", "SettingsLists_Edit", edit));
        actions.Children.Add(Icon("M 2.5,4.5 H 13.5 M 6,4.5 V 2.5 H 10 V 4.5 M 4,4.5 L 4.8,13.5 H 11.2 L 12,4.5 M 6.7,7 V 11 M 9.3,7 V 11", "Common_Delete", remove, danger: true));
        Grid.SetColumn(actions, 2);
        row.Children.Add(actions);
        return row;

        Button Icon(string geometry, string key, Action action, bool available = true, bool danger = false)
        {
            string label = Locale(key);
            var icon = new System.Windows.Shapes.Path
            {
                Data = Geometry.Parse(geometry), StrokeThickness = 1.15,
                StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, StrokeLineJoin = PenLineJoin.Round
            };
            var canvas = new Canvas { Width = 16, Height = 16, IsHitTestVisible = false };
            canvas.Children.Add(icon);
            var button = new Button
            {
                Content = canvas, Style = (Style)FindResource("IconButtonStyle"), ToolTip = label,
                IsEnabled = available, Margin = new Thickness(2, 0, 2, 0),
                BorderBrush = new SolidColorBrush(System.Windows.Media.Color.FromRgb(64, 64, 68))
            };
            if (danger) icon.Stroke = new SolidColorBrush(System.Windows.Media.Color.FromRgb(231, 153, 153));
            else icon.SetBinding(System.Windows.Shapes.Shape.StrokeProperty, new System.Windows.Data.Binding(nameof(Foreground)) { Source = button });
            button.Click += (_, _) => action();
            AutomationProperties.SetName(button, label);
            return button;
        }
    }

    private void UpdateListUndo() => UndoListRemoval.Visibility = VisibleWhen(_listUndo.ContainsKey(CurrentList));

    private void RegisterListUndo(SettingsListKind kind, Action undo)
    {
        _listUndo[kind] = undo;
        UpdateListUndo();
    }

    private void UndoListRemoval_Click(object sender, RoutedEventArgs e)
    {
        if (_listUndo.Remove(CurrentList, out Action? undo)) undo();
        UpdateListUndo();
    }

    private static void MoveListItem<T>(List<T> entries, int index, int delta)
    {
        int next = index + delta;
        if (next < 0 || next >= entries.Count) return;
        (entries[index], entries[next]) = (entries[next], entries[index]);
    }

    private List<T> OrderList<T>(IEnumerable<T> entries, IReadOnlyList<string> ids, Func<T, string> getId)
    {
        var ranks = ids.Distinct(StringComparer.Ordinal).Select((id, index) => (id, index))
            .ToDictionary(pair => pair.id, pair => pair.index, StringComparer.Ordinal);
        return entries.OrderBy(entry => ranks.GetValueOrDefault(getId(entry), int.MaxValue)).ToList();
    }

    private sealed record ListField(string Label, string Value = "", bool Secret = false, bool Multiline = false, IReadOnlyList<string>? Options = null);
    private sealed class SettingsListDialog : DarkWindow
    {
        public SettingsListDialog()
        {
            SetResourceReference(BackgroundProperty, "WindowBackground");
            SetResourceReference(ForegroundProperty, "PrimaryText");
        }
    }

    private string[]? ShowListEditor(string title, params ListField[] fields) => ShowListEditor(this, title, fields);

    private static string[]? ShowListEditor(Window owner, string title, params ListField[] fields)
    {
        var dialog = new SettingsListDialog { Owner = owner, Title = title, Width = 500, SizeToContent = SizeToContent.Height, WindowStartupLocation = WindowStartupLocation.CenterOwner, ResizeMode = ResizeMode.NoResize };
        var content = new StackPanel { Margin = new Thickness(18) };
        var inputs = new List<Func<string>>();
        foreach (ListField field in fields)
        {
            string label = Locale(field.Label);
            content.Children.Add(new TextBlock { Text = label, Margin = new Thickness(0, 0, 0, 4) });
            Control control;
            if (field.Options is not null)
            {
                var picker = new ComboBox { ItemsSource = field.Options, SelectedItem = field.Value, MinHeight = 32 };
                if (picker.SelectedIndex < 0 && field.Options.Count == 1) picker.SelectedIndex = 0;
                control = picker;
                inputs.Add(() => picker.SelectedItem as string ?? "");
            }
            else if (field.Secret)
            {
                var password = new PasswordBox { MinHeight = 32, Password = field.Value };
                control = password;
                inputs.Add(() => password.Password);
            }
            else
            {
                var box = new TextBox { Text = field.Value, AcceptsReturn = field.Multiline, TextWrapping = field.Multiline ? TextWrapping.Wrap : TextWrapping.NoWrap, Height = double.NaN, MinHeight = field.Multiline ? 100 : 32, MaxHeight = field.Multiline ? 160 : 32 };
                if (field.Multiline) box.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
                if (field.Multiline) box.VerticalContentAlignment = VerticalAlignment.Stretch;
                control = box;
                inputs.Add(() => box.Text);
            }
            AutomationProperties.SetName(control, label);
            control.Margin = new Thickness(0, 0, 0, 10);
            content.Children.Add(control);
        }
        var actions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = System.Windows.HorizontalAlignment.Right };
        var cancel = new Button { IsCancel = true, Content = Locale("Common_Cancel"), MinWidth = 90, Margin = new Thickness(0, 0, 8, 0) };
        var apply = new Button { IsDefault = true, Content = Locale("Common_Save"), MinWidth = 90 };
        apply.Click += (_, _) => dialog.DialogResult = true;
        actions.Children.Add(cancel);
        actions.Children.Add(apply);
        content.Children.Add(actions);
        dialog.Content = content;
        return dialog.ShowDialog() == true ? inputs.Select(read => read()).ToArray() : null;
    }

    private static string Cell(string[] values, int index) => index < values.Length ? values[index].Trim() : "";
    private static bool ReadEnabled(string value, bool fallback = true) => bool.TryParse(value, out bool parsed) ? parsed : fallback;
    private static string Locale(string key) => LocalizationService.Get(key);
    private void ShowListMessage(string key) => new DarkDialog(Locale(key)) { Owner = this }.ShowDialog();
}
