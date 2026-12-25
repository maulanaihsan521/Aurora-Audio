using System.Diagnostics;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using AuroraAudio.Core.Contracts;
using AuroraAudio.Core.Models;
using AuroraAudio.Views.Controls;
using Microsoft.Win32;

namespace AuroraAudio.App;

/// <summary>Themed modal dialogs + native file pickers behind IUserDialogService.</summary>
public sealed class WpfUserDialogService : IUserDialogService
{
    private static readonly CategoryOption[] Categories =
    {
        new("Music", "Musik"),
        new("Reference", "Referensi"),
        new("Movies", "Film"),
        new("Gaming", "Gaming")
    };

    private sealed record CategoryOption(string Code, string Label)
    {
        public override string ToString() => Label;
    }

    private static Window? ActiveOwner()
    {
        var app = Application.Current;
        if (app == null) return null;
        var active = app.Windows.OfType<Window>().FirstOrDefault(w => w.IsActive && w.IsLoaded);
        if (active != null) return active;
        return app.MainWindow is { IsLoaded: true } mw ? mw : null;
    }

    // ------------------------------------------------------------------ Confirm / Alert
    public bool Confirm(string title, string message)
    {
        bool result = false;
        var owner = ActiveOwner();
        var win = BuildWindow(title, owner, 440, out var body);
        var grid = new Grid();
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var header = new StackPanel { Orientation = Orientation.Horizontal };
        var icon = new IconControl { Kind = IconKind.QuestionCircle, Width = 22, Height = 22, VerticalAlignment = VerticalAlignment.Center, Foreground = Brush(win, "AccentBrush", Color.FromRgb(0x2F, 0x86, 0xFD)) };
        var titleText = new TextBlock { Text = title, FontSize = 17, FontWeight = FontWeights.SemiBold, Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        titleText.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimaryBrush");
        header.Children.Add(icon);
        header.Children.Add(titleText);
        grid.Children.Add(header);

        var msg = new TextBlock { Text = message, FontSize = 13, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 12, 0, 0), LineHeight = 20 };
        msg.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondaryBrush");
        Grid.SetRow(msg, 1);
        grid.Children.Add(msg);

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 20, 0, 0) };
        var cancel = MakeButton(win, "Batal", primary: false, () => { result = false; win.DialogResult = false; });
        var ok = MakeButton(win, "Lanjutkan", primary: true, () => { result = true; win.DialogResult = true; });
        cancel.Margin = new Thickness(0, 0, 10, 0);
        buttons.Children.Add(cancel);
        buttons.Children.Add(ok);
        Grid.SetRow(buttons, 2);
        grid.Children.Add(buttons);

        body.Children.Add(grid);
        ShowDialog(win);
        return result;
    }

    public void Alert(string title, string message)
    {
        var owner = ActiveOwner();
        var win = BuildWindow(title, owner, 420, out var body);
        var header = new StackPanel { Orientation = Orientation.Horizontal };
        var icon = new IconControl { Kind = IconKind.Info, Width = 22, Height = 22, VerticalAlignment = VerticalAlignment.Center, Foreground = Brush(win, "AccentBrush", Color.FromRgb(0x2F, 0x86, 0xFD)) };
        var titleText = new TextBlock { Text = title, FontSize = 17, FontWeight = FontWeights.SemiBold, Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        titleText.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimaryBrush");
        header.Children.Add(icon);
        header.Children.Add(titleText);
        var msg = new TextBlock { Text = message, FontSize = 13, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 12, 0, 18), LineHeight = 20 };
        msg.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondaryBrush");
        var ok = MakeButton(win, "Mengerti", primary: true, () => { win.DialogResult = true; });
        ok.HorizontalAlignment = HorizontalAlignment.Right;
        body.Children.Add(header);
        body.Children.Add(msg);
        body.Children.Add(ok);
        ShowDialog(win);
    }

    // ------------------------------------------------------------------ PromptText
    public string? PromptText(string title, string prompt, string initialValue = "", string? hint = null)
    {
        string? result = null;
        var owner = ActiveOwner();
        var win = BuildWindow(title, owner, 430, out var body);
        var titleText = new TextBlock { Text = title, FontSize = 17, FontWeight = FontWeights.SemiBold };
        titleText.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimaryBrush");
        var promptText = new TextBlock { Text = prompt, FontSize = 13, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 10) };
        promptText.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondaryBrush");
        var box = new TextBox { Text = initialValue, Style = StyleOf("AuroraTextBoxStyle"), Margin = new Thickness(0, 0, 0, 0) };
        box.KeyDown += (_, e) => { if (e.Key == Key.Enter) { result = box.Text; win.DialogResult = true; } };
        body.Children.Add(titleText);
        body.Children.Add(promptText);
        body.Children.Add(box);
        if (!string.IsNullOrWhiteSpace(hint))
        {
            var hintText = new TextBlock { Text = hint, FontSize = 11.5, Margin = new Thickness(0, 6, 0, 0), TextWrapping = TextWrapping.Wrap };
            hintText.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
            body.Children.Add(hintText);
        }
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 18, 0, 0) };
        var cancel = MakeButton(win, "Batal", false, () => { result = null; win.DialogResult = false; });
        var ok = MakeButton(win, "Lanjutkan", true, () => { result = box.Text; win.DialogResult = true; });
        cancel.Margin = new Thickness(0, 0, 10, 0);
        buttons.Children.Add(cancel);
        buttons.Children.Add(ok);
        body.Children.Add(buttons);

        win.Loaded += (_, _) => { box.Focus(); box.SelectAll(); };
        ShowDialog(win);
        return result;
    }

    // ------------------------------------------------------------------ PromptSavePreset
    public string? PromptSavePreset(string title, string initialName, out string category, out string description)
    {
        string? result = null;
        string outCategory = "Music";
        string outDescription = string.Empty;
        var owner = ActiveOwner();
        var win = BuildWindow(title, owner, 470, out var body);

        var titleText = new TextBlock { Text = title, FontSize = 17, FontWeight = FontWeights.SemiBold };
        titleText.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimaryBrush");
        var sub = new TextBlock { Text = "Preset kustom menyimpan seluruh konfigurasi DSP saat ini.", FontSize = 12.5, Margin = new Thickness(0, 5, 0, 14), TextWrapping = TextWrapping.Wrap };
        sub.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondaryBrush");
        body.Children.Add(titleText);
        body.Children.Add(sub);

        body.Children.Add(MakeFieldLabel("Nama Preset"));
        var nameBox = new TextBox { Text = initialName, Style = StyleOf("AuroraTextBoxStyle"), Margin = new Thickness(0, 0, 0, 12) };
        body.Children.Add(nameBox);

        body.Children.Add(MakeFieldLabel("Kategori"));
        var combo = new ComboBox { Style = StyleOf("AuroraComboBoxStyle"), ItemsSource = Categories, SelectedIndex = 0, Height = 44, Margin = new Thickness(0, 0, 0, 12) };
        body.Children.Add(combo);

        body.Children.Add(MakeFieldLabel("Deskripsi (opsional)"));
        var descBox = new TextBox { Style = StyleOf("AuroraTextBoxStyle"), Height = 44, Margin = new Thickness(0, 0, 0, 0) };
        body.Children.Add(descBox);

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 20, 0, 0) };
        var cancel = MakeButton(win, "Batal", false, () => { result = null; win.DialogResult = false; });
        var ok = MakeButton(win, "Simpan Preset", true, () =>
        {
            if (string.IsNullOrWhiteSpace(nameBox.Text))
            {
                nameBox.Focus();
                return;
            }
            result = nameBox.Text.Trim();
            outCategory = (combo.SelectedItem as CategoryOption)?.Code ?? "Music";
            outDescription = descBox.Text.Trim();
            win.DialogResult = true;
        });
        cancel.Margin = new Thickness(0, 0, 10, 0);
        buttons.Children.Add(cancel);
        buttons.Children.Add(ok);
        body.Children.Add(buttons);

        win.Loaded += (_, _) => { nameBox.Focus(); nameBox.SelectAll(); };
        ShowDialog(win);
        category = outCategory;
        description = outDescription;
        return result;
    }

    // ------------------------------------------------------------------ File dialogs
    public string? OpenJsonFile()
    {
        var dlg = new OpenFileDialog
        {
            Title = "Impor Preset Aurora Audio",
            Filter = "Preset JSON (*.json)|*.json|Semua file (*.*)|*.*",
            CheckFileExists = true,
            Multiselect = false
        };
        return dlg.ShowDialog(ActiveOwner()) == true ? dlg.FileName : null;
    }

    public string? SaveJsonFile(string suggestedName)
    {
        var dlg = new SaveFileDialog
        {
            Title = "Ekspor Preset Aurora Audio",
            Filter = "Preset JSON (*.json)|*.json",
            DefaultExt = ".json",
            AddExtension = true,
            FileName = suggestedName,
            OverwritePrompt = true
        };
        return dlg.ShowDialog(ActiveOwner()) == true ? dlg.FileName : null;
    }

    public string? SaveTextFile(string suggestedName, string filter)
    {
        var dlg = new SaveFileDialog
        {
            Title = "Ekspor Laporan",
            Filter = filter,
            DefaultExt = ".txt",
            AddExtension = true,
            FileName = suggestedName,
            OverwritePrompt = true
        };
        return dlg.ShowDialog(ActiveOwner()) == true ? dlg.FileName : null;
    }

    public void OpenFolder(string path)
    {
        if (!System.IO.Directory.Exists(path)) System.IO.Directory.CreateDirectory(path);
        Process.Start(new ProcessStartInfo("explorer.exe", $"\"{path}\"") { UseShellExecute = true });
    }

    // ------------------------------------------------------------------ Helpers
    private static Window BuildWindow(string title, Window? owner, double width, out StackPanel body)
    {
        var win = new Window
        {
            Title = title,
            Width = width,
            SizeToContent = SizeToContent.Height,
            WindowStyle = WindowStyle.None,
            AllowsTransparency = true,
            Background = Brushes.Transparent,
            ResizeMode = ResizeMode.NoResize,
            ShowInTaskbar = false,
            WindowStartupLocation = owner != null ? WindowStartupLocation.CenterOwner : WindowStartupLocation.CenterScreen,
            FontFamily = UiFonts.Inter
        };
        TextOptions.SetTextFormattingMode(win, TextFormattingMode.Display);
        if (owner != null) win.Owner = owner;

        var card = new Border
        {
            Margin = new Thickness(18),
            CornerRadius = new CornerRadius(20),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(24),
            Effect = new DropShadowEffect { BlurRadius = 30, ShadowDepth = 8, Direction = 270, Opacity = 0.28, Color = Color.FromRgb(0x1D, 0x3A, 0x6E) }
        };
        card.SetResourceReference(Border.BackgroundProperty, "CardBrush");
        card.SetResourceReference(Border.BorderBrushProperty, "CardBorderStrongBrush");

        body = new StackPanel();
        card.Child = body;
        card.MouseLeftButtonDown += (_, e) =>
        {
            if (e.ButtonState == MouseButtonState.Pressed)
            {
                try { win.DragMove(); } catch (InvalidOperationException) { }
            }
        };
        win.Content = card;
        return win;
    }

    private static void ShowDialog(Window win)
    {
        try
        {
            win.ShowDialog();
        }
        catch (InvalidOperationException)
        {
            // Owner / dialog state conflict: fall back to modeless modal-ish display.
            win.ShowDialog();
        }
    }

    private static TextBlock MakeFieldLabel(string text)
    {
        var tb = new TextBlock { Text = text, FontSize = 12, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 5) };
        tb.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondaryBrush");
        return tb;
    }

    private static Button MakeButton(Window win, string text, bool primary, Action onClick)
    {
        var btn = new Button
        {
            Content = text,
            Style = StyleOf(primary ? "PrimaryButtonStyle" : "SecondaryButtonStyle"),
            MinHeight = 42,
            MinWidth = 96,
            Height = 42,
            Padding = new Thickness(18, 0, 18, 0),
            FontSize = 13.5
        };
        btn.Click += (_, _) => onClick();
        return btn;
    }

    private static Style? StyleOf(string key) => Application.Current?.TryFindResource(key) as Style;

    private static Brush Brush(Window win, string key, Color fallback)
    {
        if (Application.Current?.TryFindResource(key) is Brush b) return b;
        return new SolidColorBrush(fallback);
    }
}
