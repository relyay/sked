using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Sked.Core;
using static Sked.Core.Strings;

namespace Sked.Pages;

/// <summary>
/// Searchable list of all groups, sectioned by course; shared by onboarding
/// and Edit profile. Loads the list itself (spinner, error with Retry).
/// </summary>
internal sealed class GroupPickerPage : UserControl
{
    private readonly Func<Task<(List<GroupInfo>? Groups, ApiError? Error)>> _load;
    private readonly string? _selection;
    private readonly Action<GroupInfo> _onPick;
    private readonly AutoSuggestBox _search = new()
    {
        PlaceholderText = T("group.search"),
        QueryIcon = new SymbolIcon(Symbol.Find),
    };
    private readonly StackPanel _list = new() { Spacing = 4 };
    private readonly ContentControl _body = new()
    {
        HorizontalContentAlignment = HorizontalAlignment.Stretch,
        VerticalContentAlignment = VerticalAlignment.Stretch,
    };
    private readonly ScrollViewer _scroll;
    private List<GroupInfo> _groups = [];

    public GroupPickerPage(Func<Task<(List<GroupInfo>? Groups, ApiError? Error)>> load, string? selection, Action<GroupInfo> onPick)
    {
        (_load, _selection, _onPick) = (load, selection, onPick);
        HorizontalContentAlignment = HorizontalAlignment.Stretch;
        VerticalContentAlignment = VerticalAlignment.Stretch;

        var (scroll, content) = Ui.ScrollPage();
        _scroll = scroll;
        content.Children.Add(Ui.PageTitle(T("profile.group")));
        content.Children.Add(_search);
        content.Children.Add(_list);
        _search.TextChanged += (_, _) => RenderList();

        Content = _body;
        _ = LoadAsync();
    }

    private async Task LoadAsync()
    {
        _body.Content = Ui.Loading();
        var (groups, error) = await _load();
        if (groups is null)
        {
            var e = error ?? new ApiError.BadResponse();
            _body.Content = Ui.Message(Format.ErrorTitle(e), Format.ErrorRecovery(e), () => _ = LoadAsync());
            return;
        }
        _groups = groups;
        RenderList();
        _body.Content = _scroll;
        _search.Focus(FocusState.Programmatic);
    }

    private void RenderList()
    {
        _list.Children.Clear();
        var query = _search.Text.Trim();
        var filtered = _groups.Where(g => g.Name.Contains(query, StringComparison.CurrentCultureIgnoreCase)).ToList();
        if (filtered.Count == 0)
        {
            _list.Children.Add(Ui.SectionHeader(T("group.notFound")));
            return;
        }
        foreach (var course in filtered.Select(g => g.Course).Distinct().Order())
        {
            _list.Children.Add(Ui.SectionHeader(course > 0 ? Tf("course.label", course.ToString()) : T("course.other")));
            foreach (var info in filtered.Where(g => g.Course == course))
                _list.Children.Add(Row(info));
        }
    }

    private Button Row(GroupInfo info)
    {
        var grid = new Grid { ColumnSpacing = 16 };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.Children.Add(new TextBlock { Text = info.Name, VerticalAlignment = VerticalAlignment.Center });
        if (info.Name == _selection)
        {
            var check = new FontIcon { Glyph = "", FontSize = 14, VerticalAlignment = VerticalAlignment.Center };
            Grid.SetColumn(check, 1);
            grid.Children.Add(check);
        }
        var button = new Button { Content = grid, Style = Ui.Style("RowButtonStyle"), MinHeight = 48 };
        button.Click += (_, _) => _onPick(info);
        return button;
    }
}
