using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Sked.Core;
using Windows.System;
using static Sked.Core.Strings;

namespace Sked.Pages;

/// <summary>"Edit profile": name, group, subgroup and resetting the profile.</summary>
internal sealed class EditProfilePage : UserControl
{
    private static AppState State => App.State;

    private readonly Navigator _nav;
    private readonly TextBox _name;
    private readonly ContentControl _groupHolder = new() { HorizontalContentAlignment = HorizontalAlignment.Stretch };

    public EditProfilePage(Navigator nav)
    {
        _nav = nav;
        var profile = State.Profile!;
        HorizontalContentAlignment = HorizontalAlignment.Stretch;
        VerticalContentAlignment = VerticalAlignment.Stretch;

        var (scroll, content) = Ui.ScrollPage();
        content.MaxWidth = 560;
        content.Spacing = 16;
        content.Children.Add(Ui.PageTitle(T("profile.edit")));

        // An empty name is not saved; the previous one stays. Saved on Enter,
        // on leaving the field and on leaving the screen.
        _name = new TextBox { Header = T("profile.fullName"), Text = profile.FullName, Description = T("onboarding.nameFooter") };
        _name.LostFocus += (_, _) => SaveName();
        _name.KeyDown += (_, e) =>
        {
            if (e.Key == VirtualKey.Enter) SaveName();
        };
        Unloaded += (_, _) => SaveName();
        content.Children.Add(_name);

        content.Children.Add(Ui.VStack(4, Ui.Text(T("profile.group")), _groupHolder));
        RenderGroup();

        content.Children.Add(Ui.VStack(4,
            Ui.SubgroupPicker(profile.Subgroup, subgroup =>
            {
                if (State.Profile is Profile current && current.Subgroup != subgroup) State.Save(current with { Subgroup = subgroup });
            }),
            Ui.Text(T("subgroup.footer"), "SecondaryCaptionStyle")));

        var reset = new Button { Content = T("profile.reset"), Style = Ui.Style("DestructiveButtonStyle"), Margin = new Thickness(0, 16, 0, 0) };
        reset.Click += async (_, _) => await ConfirmResetAsync();
        content.Children.Add(reset);

        Content = scroll;
    }

    private void SaveName()
    {
        var text = _name.Text.Trim();
        if (State.Profile is Profile current && text.Length > 0 && text != current.FullName) State.Save(current with { FullName = text });
    }

    private void RenderGroup()
    {
        if (State.Profile is not Profile profile) return;
        _groupHolder.Content = Ui.NavigationRow(profile.Group, Tf("course.label", profile.Course.ToString()), () =>
            _nav.Push(new GroupPickerPage(State.LoadGroupsAsync, State.Profile?.Group, info =>
            {
                if (State.Profile is Profile current)
                    State.Save(current with { Group = info.Name, Course = info.Course });
                _nav.Pop();
                RenderGroup();
            })));
    }

    private bool _confirming;

    private async Task ConfirmResetAsync()
    {
        // Only one ContentDialog may be open at a time.
        if (_confirming) return;
        _confirming = true;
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
        var result = await dialog.ShowAsync();
        _confirming = false;
        if (result == ContentDialogResult.Primary) State.Reset();
    }
}
