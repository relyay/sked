using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Sked.Core;
using static Sked.Core.Strings;

namespace Sked.Pages;

/// <summary>
/// Searchable list of all groups, sectioned by course, in a dialog; shared by
/// onboarding and the profile editor. Loads the list itself (spinner, error
/// with Retry).
/// </summary>
internal static class GroupPicker
{
    public static async Task<GroupInfo?> PickAsync(
        XamlRoot root, Func<Task<(List<GroupInfo>? Groups, ApiError? Error)>> load, string? selection)
    {
        GroupInfo? picked = null;
        var search = new AutoSuggestBox { PlaceholderText = T("group.search"), QueryIcon = new SymbolIcon(Symbol.Find) };
        var list = new StackPanel { Spacing = 4, Padding = new Thickness(0, 0, 12, 0) };
        var body = new ContentControl
        {
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            VerticalContentAlignment = VerticalAlignment.Stretch,
            Height = 420,
            Width = 460,
        };
        var scroll = new ScrollViewer { Content = list, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        var dialog = new ContentDialog
        {
            XamlRoot = root,
            Style = Ui.Style("DefaultContentDialogStyle"),
            Title = T("profile.group"),
            Content = body,
            CloseButtonText = T("action.cancel"),
            DefaultButton = ContentDialogButton.Close,
        };
        List<GroupInfo> groups = [];

        void Render()
        {
            list.Children.Clear();
            var query = search.Text.Trim();
            var filtered = groups.Where(g => g.Name.Contains(query, StringComparison.CurrentCultureIgnoreCase)).ToList();
            if (filtered.Count == 0) list.Children.Add(Ui.SectionHeader(T("group.notFound")));
            foreach (var course in filtered.Select(g => g.Course).Distinct().Order())
            {
                list.Children.Add(Ui.SectionHeader(course > 0 ? Tf("course.label", course.ToString()) : T("course.other")));
                foreach (var info in filtered.Where(g => g.Course == course))
                {
                    var row = Ui.ListRow(info.Name, info.Name == selection, () =>
                    {
                        picked = info;
                        dialog.Hide();
                    });
                    list.Children.Add(row);
                }
            }
        }

        async Task LoadAsync()
        {
            body.Content = Ui.Loading();
            var (result, error) = await load();
            if (result is null)
            {
                var e = error ?? new ApiError.BadResponse();
                body.Content = Ui.Message(Format.ErrorTitle(e), Format.ErrorRecovery(e), () => _ = LoadAsync());
                return;
            }
            groups = result;
            Render();
            var panel = new Grid { RowSpacing = 12 };
            panel.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            panel.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            panel.Children.Add(search);
            Grid.SetRow(scroll, 1);
            panel.Children.Add(scroll);
            body.Content = panel;
            search.Focus(FocusState.Programmatic);
        }

        search.TextChanged += (_, _) => Render();
        _ = LoadAsync();
        await Ui.ShowDialogAsync(dialog);
        return picked;
    }
}
