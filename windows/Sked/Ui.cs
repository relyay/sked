using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Sked.Core;
using static Sked.Core.Strings;

namespace Sked;

/// <summary>Small Fluent building blocks shared by the pages.</summary>
internal static class Ui
{
    public static Style Style(string key) => (Style)Application.Current.Resources[key];

    public static TextBlock Text(string text, string style = "BodyTextBlockStyle") => new()
    {
        Text = text,
        Style = Style(style),
        TextWrapping = TextWrapping.WrapWholeWords,
        IsTextSelectionEnabled = false,
    };

    /// <summary>Page content: scrollable, centred and width-limited like Settings.</summary>
    public static (ScrollViewer Scroll, StackPanel Content) ScrollPage()
    {
        var content = new StackPanel
        {
            Spacing = 12,
            MaxWidth = 720,
            Padding = new Thickness(24, 16, 24, 32),
            HorizontalAlignment = HorizontalAlignment.Stretch,
        };
        // ScrollContentPresenter does not centre a MaxWidth child; a Grid does.
        var scroll = new ScrollViewer
        {
            Content = new Grid { Children = { content } },
            HorizontalScrollMode = ScrollMode.Disabled,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
        };
        return (scroll, content);
    }

    public static TextBlock PageTitle(string text)
    {
        var title = Text(text, "TitleTextBlockStyle");
        title.Margin = new Thickness(0, 8, 0, 8);
        return title;
    }

    public static TextBlock SectionHeader(string text) => Text(text, "SectionHeaderStyle");

    public static Border Card(UIElement child, string style = "CardStyle") => new() { Style = Style(style), Child = child };

    public static StackPanel VStack(double spacing = 4, params UIElement[] children)
    {
        var panel = new StackPanel { Spacing = spacing };
        foreach (var c in children) panel.Children.Add(c);
        return panel;
    }

    /// <summary>The pair number in a tinted circle.</summary>
    public static Grid PairBadge(Lesson lesson, bool compact)
    {
        var size = compact ? 32 : 40;
        var badge = new Grid { MinWidth = size, Height = size, VerticalAlignment = VerticalAlignment.Center };
        badge.Children.Add(new Border { Style = Style("PairBadgeFillStyle"), CornerRadius = new CornerRadius(size / 2.0) });
        var label = new TextBlock { Text = lesson.PairLabel, Style = Style("PairBadgeTextStyle") };
        if (!compact) label.FontSize = 16;
        badge.Children.Add(label);
        return badge;
    }

    /// <summary>Badge on the left, a stack of lines on the right.</summary>
    public static Grid BadgeRow(UIElement badge, UIElement body, double spacing = 16)
    {
        var grid = new Grid { ColumnSpacing = spacing };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.Children.Add(badge);
        Grid.SetColumn((FrameworkElement)body, 1);
        grid.Children.Add(body);
        return grid;
    }

    /// <summary>One lesson in the day list: subject, then time, then place.</summary>
    public static Border LessonRow(Lesson lesson)
    {
        var body = VStack(2, Text(lesson.Subject, "BodyStrongTextBlockStyle"));
        ((FrameworkElement)body).VerticalAlignment = VerticalAlignment.Center;
        foreach (var line in new[] { Format.TimeRange(lesson), Format.Place(lesson), lesson.Note ?? "" })
            if (line.Length > 0) body.Children.Add(Text(line, "SecondaryTextStyle"));
        var card = Card(BadgeRow(PairBadge(lesson, compact: false), body), "RowCardStyle");
        ToolTipService.SetToolTip(card, Format.PairNumber(lesson));
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(card,
            string.Join(", ", new[] { Format.PairNumber(lesson), lesson.Subject, Format.TimeRange(lesson), Format.Place(lesson), lesson.Note ?? "" }.Where(s => s.Length > 0)));
        return card;
    }

    /// <summary>"Занятия начинаются с …" and lunch breaks: the only lines with icons.</summary>
    public static StackPanel? DayNotes(string? startsAt, IReadOnlyList<Note> lunches)
    {
        if (startsAt is null && lunches.Count == 0) return null;
        var notes = new StackPanel { Spacing = 4 };
        if (startsAt is not null) notes.Children.Add(NoteLine("", Tf("home.startsAt", startsAt))); // Clock
        foreach (var lunch in lunches) notes.Children.Add(NoteLine("", Format.Lunch(lunch))); // Cafe
        return notes;
    }

    private static Grid NoteLine(string glyph, string text)
    {
        // Icon and text centred on the same line; a StackPanel would top-align them.
        var line = new Grid { ColumnSpacing = 8 };
        line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        line.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        line.Children.Add(new FontIcon
        {
            Glyph = glyph,
            FontSize = 16,
            VerticalAlignment = VerticalAlignment.Center,
            Foreground = (Microsoft.UI.Xaml.Media.Brush)Application.Current.Resources["TextFillColorSecondaryBrush"],
        });
        var label = Text(text, "SecondaryTextStyle");
        label.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(label, 1);
        line.Children.Add(label);
        return line;
    }

    public static ProgressRing Loading() => new()
    {
        IsActive = true,
        Width = 40,
        Height = 40,
        HorizontalAlignment = HorizontalAlignment.Center,
        VerticalAlignment = VerticalAlignment.Center,
    };

    /// <summary>Centred title, recovery hint and an optional Retry (no icon).</summary>
    public static StackPanel Message(string title, string message, Action? retry = null)
    {
        var panel = new StackPanel
        {
            Spacing = 8,
            MaxWidth = 480,
            Padding = new Thickness(24),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        };
        var t = Text(title, "SubtitleTextBlockStyle");
        t.TextAlignment = TextAlignment.Center;
        panel.Children.Add(t);
        var m = Text(message, "SecondaryTextStyle");
        m.TextAlignment = TextAlignment.Center;
        panel.Children.Add(m);
        if (retry is not null)
        {
            var button = new Button
            {
                Content = T("action.retry"),
                Style = Style("AccentButtonStyle"),
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 8, 0, 0),
            };
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetAutomationId(button, "retry");
            button.Click += (_, _) => retry();
            panel.Children.Add(button);
        }
        return panel;
    }

    /// <summary>A clickable card row: title, value and a chevron.</summary>
    public static Button NavigationRow(string title, string? value, Action onClick, UIElement? prefix = null)
    {
        var grid = new Grid { ColumnSpacing = 16 };
        // Without a prefix the first column is zero-width, so drop its spacing too.
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = prefix is null ? new GridLength(0) : GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        if (prefix is not null) grid.Children.Add(prefix);
        else grid.Margin = new Thickness(-16, 0, 0, 0);
        var text = VStack(2, Text(title, "BodyTextBlockStyle"));
        text.VerticalAlignment = VerticalAlignment.Center;
        if (value is not null) text.Children.Add(Text(value, "SecondaryCaptionStyle"));
        Grid.SetColumn(text, 1);
        grid.Children.Add(text);
        var chevron = new FontIcon { Glyph = "", FontSize = 12, VerticalAlignment = VerticalAlignment.Center };
        Grid.SetColumn(chevron, 2);
        grid.Children.Add(chevron);
        var button = new Button { Content = grid, Style = Style("RowButtonStyle") };
        button.Click += (_, _) => onClick();
        return button;
    }

    /// <summary>A selectable list row: text and, when selected, a checkmark.</summary>
    public static Button ListRow(string text, bool selected, Action onClick)
    {
        var grid = new Grid { ColumnSpacing = 16 };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.Children.Add(new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center });
        if (selected)
        {
            var check = new FontIcon { Glyph = "\uE73E", FontSize = 14, VerticalAlignment = VerticalAlignment.Center };
            Grid.SetColumn(check, 1);
            grid.Children.Add(check);
        }
        var button = new Button { Content = grid, Style = Style("RowButtonStyle"), MinHeight = 44, Padding = new Thickness(16, 8, 16, 8) };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(button, text);
        button.Click += (_, _) => onClick();
        return button;
    }

    private static bool _dialogOpen;

    /// <summary>Shows a dialog unless one is already open (WinUI allows only one).</summary>
    public static async Task<ContentDialogResult?> ShowDialogAsync(ContentDialog dialog)
    {
        if (_dialogOpen) return null;
        _dialogOpen = true;
        try { return await dialog.ShowAsync(); }
        finally { _dialogOpen = false; }
    }

    /// <summary>A read-only row: title on the left, value on the right.</summary>
    public static Border PropertyRow(string title, string value)
    {
        var grid = new Grid { ColumnSpacing = 16, VerticalAlignment = VerticalAlignment.Center };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var t = Text(title);
        t.VerticalAlignment = VerticalAlignment.Center;
        grid.Children.Add(t);
        var v = Text(value, "SecondaryTextStyle");
        v.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(v, 1);
        grid.Children.Add(v);
        return Card(grid, "RowCardStyle");
    }

    /// <summary>Segmented 1 / 2 / Не указана.</summary>
    public static RadioButtons SubgroupPicker(Subgroup selection, Action<Subgroup> onChange)
    {
        var buttons = new RadioButtons { MaxColumns = 3, Header = T("profile.subgroup") };
        buttons.Items.Add("1");
        buttons.Items.Add("2");
        buttons.Items.Add(T("subgroup.unspecified"));
        buttons.SelectedIndex = selection switch { Subgroup.First => 0, Subgroup.Second => 1, _ => 2 };
        buttons.SelectionChanged += (_, _) => onChange(buttons.SelectedIndex switch
        {
            0 => Subgroup.First,
            1 => Subgroup.Second,
            _ => Subgroup.Unspecified,
        });
        return buttons;
    }

    /// <summary>Rebuilds the panel while keeping the scroll position, so the minute
    /// tick and background refreshes don't jump the list back to the top.</summary>
    public static void RebuildKeepingScroll(ScrollViewer scroll, Panel content, Action<Panel> build)
    {
        var offset = scroll.VerticalOffset;
        content.Children.Clear();
        build(content);
        scroll.UpdateLayout();
        scroll.ChangeView(null, offset, null, disableAnimation: true);
    }
}
