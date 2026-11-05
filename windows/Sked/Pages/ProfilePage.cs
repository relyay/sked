using System.Reflection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Sked.Core;
using Windows.System;
using static Sked.Core.Strings;

namespace Sked.Pages;

/// <summary>
/// Profile: the user card, which expands into "Edit profile" (name, group,
/// subgroup, reset) like a Settings expander, then data and about. The page is
/// built once and updated in place so typing in the name field survives
/// background refreshes.
/// </summary>
internal sealed partial class ProfilePage : StatePage
{
    public static string Version =>
        Assembly.GetExecutingAssembly().GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion.Split('+')[0] ?? "";

    private readonly PersonPicture _avatar = new() { Width = 56, Height = 56 };
    private readonly TextBlock _cardName = Ui.Text("", "BodyStrongTextBlockStyle");
    private readonly TextBlock _cardSubtitle = Ui.Text("", "SecondaryCaptionStyle");
    private readonly TextBox _name = new() { Header = T("profile.fullName"), Description = T("onboarding.nameFooter") };
    private readonly ContentControl _groupHolder = new() { HorizontalContentAlignment = HorizontalAlignment.Stretch };
    private readonly RadioButtons _subgroup;
    private readonly StackPanel _data = new() { Spacing = 4 };
    private bool _rendering;
    private bool _picking;

    public ProfilePage()
    {
        var (scroll, content) = Ui.ScrollPage();
        content.Spacing = 4;
        content.Children.Add(Ui.PageTitle(T("tab.profile")));

        // The user card: initials, name, "group · course" and the subgroup.
        var header = new Grid { ColumnSpacing = 16, Padding = new Thickness(0, 12, 0, 12) };
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        header.Children.Add(_avatar);
        var text = Ui.VStack(2, _cardName, _cardSubtitle);
        text.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(text, 1);
        header.Children.Add(text);

        _name.LostFocus += (_, _) => SaveName();
        _name.KeyDown += (_, e) =>
        {
            if (e.Key == VirtualKey.Enter) SaveName();
        };
        Unloaded += (_, _) => SaveName();

        _subgroup = Ui.SubgroupPicker(Subgroup.Unspecified, subgroup =>
        {
            if (!_rendering && State.Profile is Profile current && current.Subgroup != subgroup) State.Save(current with { Subgroup = subgroup });
        });

        var reset = new Button { Content = T("profile.reset"), Style = Ui.Style("DestructiveButtonStyle"), Margin = new Thickness(0, 8, 0, 0) };
        reset.Click += async (_, _) => await ConfirmResetAsync();

        var editor = Ui.VStack(16,
            _name,
            Ui.VStack(4, Ui.Text(T("profile.group")), _groupHolder),
            Ui.VStack(4, _subgroup, Ui.Text(T("subgroup.footer"), "SecondaryCaptionStyle")),
            reset);
        editor.Padding = new Thickness(56 + 16, 4, 0, 4);

        var card = new Expander
        {
            Header = header,
            Content = editor,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
        };
        ToolTipService.SetToolTip(header, T("profile.edit"));
        AutomationProperties.SetName(card, T("profile.edit"));
        content.Children.Add(card);

        content.Children.Add(Ui.SectionHeader(T("profile.data")));
        content.Children.Add(_data);

        content.Children.Add(Ui.SectionHeader(T("profile.about")));
        content.Children.Add(Ui.PropertyRow(T("profile.version"), Version));
        Content = scroll;
    }

    protected override void Render()
    {
        if (State.Profile is not Profile profile) return;
        _rendering = true;

        _avatar.DisplayName = Format.AvatarName(profile.FullName);
        _cardName.Text = profile.FullName;
        var subtitle = $"{profile.Group} · {Tf("course.label", profile.Course.ToString())}";
        if (profile.Subgroup != Subgroup.Unspecified) subtitle += "\n" + Format.SubgroupName(profile.Subgroup);
        _cardSubtitle.Text = subtitle;

        // Don't overwrite what the user is typing.
        if (_name.FocusState == FocusState.Unfocused && _name.Text != profile.FullName) _name.Text = profile.FullName;
        _groupHolder.Content = Ui.NavigationRow(profile.Group, Tf("course.label", profile.Course.ToString()), PickGroup);
        _subgroup.SelectedIndex = profile.Subgroup switch { Subgroup.First => 0, Subgroup.Second => 1, _ => 2 };

        _data.Children.Clear();
        var updated = State.FetchedAt is DateTimeOffset at ? Format.DateTime(at) : T("profile.never");
        _data.Children.Add(Ui.PropertyRow(T("profile.dataUpdated"), updated));
        if (State.Response is ScheduleResponse schedule && Moscow.ParseTimestamp(schedule.ParsedAt) is DateTimeOffset parsed)
            _data.Children.Add(Ui.PropertyRow(T("profile.serverParsed"), Format.DateTime(parsed)));
        if (State.Stale is ApiError error)
            _data.Children.Add(Ui.Card(Ui.Text(Format.ErrorTitle(error), "CriticalTextStyle"), "RowCardStyle"));
        var refresh = new Button { Content = T("profile.refreshNow"), IsEnabled = !State.IsRefreshing, Margin = new Thickness(0, 8, 0, 0) };
        refresh.Click += (_, _) => _ = State.RefreshAsync();
        _data.Children.Add(refresh);

        _rendering = false;
    }

    /// <summary>An empty name is not saved; the previous one stays.</summary>
    private void SaveName()
    {
        var text = _name.Text.Trim();
        if (State.Profile is Profile current && text.Length > 0 && text != current.FullName) State.Save(current with { FullName = text });
    }

    private async void PickGroup()
    {
        if (_picking) return;
        _picking = true;
        var info = await GroupPicker.PickAsync(XamlRoot, State.LoadGroupsAsync, State.Profile?.Group);
        _picking = false;
        if (info is not null && State.Profile is Profile current && current.Group != info.Name)
            State.Save(current with { Group = info.Name, Course = info.Course });
    }

    private async Task ConfirmResetAsync()
    {
        var dialog = new ContentDialog
        {
            XamlRoot = XamlRoot,
            Style = Ui.Style("DefaultContentDialogStyle"),
            Title = T("profile.resetConfirm"),
            Content = T("profile.resetMessage"),
            PrimaryButtonText = T("profile.reset"),
            CloseButtonText = T("action.cancel"),
            DefaultButton = ContentDialogButton.Close,
        };
        if (await Ui.ShowDialogAsync(dialog) == ContentDialogResult.Primary) State.Reset();
    }
}
