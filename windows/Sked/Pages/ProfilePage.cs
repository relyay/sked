using System.Reflection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Sked.Core;
using static Sked.Core.Strings;

namespace Sked.Pages;

/// <summary>Profile: user card, data and about; editing is a pushed sub-screen.</summary>
internal sealed class ProfilePage(Navigator nav) : StatePage
{
    public static string Version =>
        Assembly.GetExecutingAssembly().GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion.Split('+')[0] ?? "";

    protected override void Render()
    {
        if (State.Profile is not Profile profile) return;
        var (scroll, content) = Ui.ScrollPage();
        content.Spacing = 4;
        content.Children.Add(Ui.PageTitle(T("tab.profile")));

        // The user card: initials, name, "group · course" and the subgroup.
        var subtitle = $"{profile.Group} · {Tf("course.label", profile.Course.ToString())}";
        if (profile.Subgroup != Subgroup.Unspecified) subtitle += "\n" + Format.SubgroupName(profile.Subgroup);
        var avatar = new PersonPicture { DisplayName = Format.AvatarName(profile.FullName), Width = 56, Height = 56 };
        var card = Ui.NavigationRow(profile.FullName, subtitle, () => nav.Push(new EditProfilePage(nav)), avatar);
        card.MinHeight = 88;
        ToolTipService.SetToolTip(card, T("profile.edit"));
        content.Children.Add(card);

        content.Children.Add(Ui.SectionHeader(T("profile.data")));
        var updated = State.FetchedAt is DateTimeOffset at ? Format.DateTime(at) : T("profile.never");
        content.Children.Add(Ui.PropertyRow(T("profile.dataUpdated"), updated));
        if (State.Response is ScheduleResponse schedule && Moscow.ParseTimestamp(schedule.ParsedAt) is DateTimeOffset parsed)
            content.Children.Add(Ui.PropertyRow(T("profile.serverParsed"), Format.DateTime(parsed)));
        if (State.Stale is ApiError error)
            content.Children.Add(Ui.Card(Ui.Text(Format.ErrorTitle(error), "CriticalTextStyle"), "RowCardStyle"));
        var refresh = new Button
        {
            Content = T("profile.refreshNow"),
            IsEnabled = !State.IsRefreshing,
            Margin = new Thickness(0, 8, 0, 0),
        };
        refresh.Click += (_, _) => _ = State.RefreshAsync();
        content.Children.Add(refresh);

        content.Children.Add(Ui.SectionHeader(T("profile.about")));
        content.Children.Add(Ui.PropertyRow(T("profile.version"), Version));
        Content = scroll;
    }
}
