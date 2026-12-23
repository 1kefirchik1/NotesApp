using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace NotesApp.Ui.Views;

/// <summary>Маленькое окно с одной строкой ввода. Собирается в коде, без отдельной разметки.</summary>
public sealed class InputWindow : Window
{
    private readonly TextBox _box = new() { Margin = new Thickness(0, 6, 0, 12) };

    public InputWindow(string title, string label, string initial)
    {
        Title = title;
        Width = 360;
        SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        if (Application.Current.TryFindResource("ThemedWindow") is Style style) Style = style;

        _box.Text = initial;
        _box.MaxLength = 60;
        _box.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter) DialogResult = true;
        };

        var ok = new Button { Content = "OK", IsDefault = true, MinWidth = 80 };
        ok.Click += (_, _) => DialogResult = true;
        var cancel = new Button { Content = "Отмена", IsCancel = true, MinWidth = 80 };
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        buttons.Children.Add(ok);
        buttons.Children.Add(cancel);

        var panel = new StackPanel { Margin = new Thickness(14) };
        panel.Children.Add(new TextBlock { Text = label });
        panel.Children.Add(_box);
        panel.Children.Add(buttons);
        Content = panel;
        Loaded += (_, _) =>
        {
            _box.Focus();
            _box.SelectAll();
        };
    }

    public string Value => _box.Text;
}
