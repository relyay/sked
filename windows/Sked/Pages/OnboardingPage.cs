using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Sked.Core;
using static Sked.Core.Strings;

namespace Sked.Pages;

/// <summary>First launch: full name → group → subgroup on a single page.</summary>
internal sealed class OnboardingPage : UserControl
{
    private static AppState State => App.State;

    private readonly Navigator _nav;
    private readonly ProfileDraft _draft = new();
    private List<GroupInfo>? _groups;
    private ApiError? _groupsError;

    private readonly TextBox _name = new() { Header = T("profile.fullName") };
    private readonly ContentControl _groupHolder = new() { HorizontalContentAlignment = HorizontalAlignment.Stretch };
    private readonly Button _save;

    public OnboardingPage(Navigator nav)
    {
        _nav = nav;
        HorizontalContentAlignment = HorizontalAlignment.Stretch;
        VerticalContentAlignment = VerticalAlignment.Stretch;

        var (scroll, content) = Ui.ScrollPage();
        content.MaxWidth = 560;
        content.Spacing = 16;
        content.Children.Add(Ui.PageTitle(T("onboarding.title")));

        _name.Description = T("onboarding.nameFooter");
        AutomationProperties.SetAutomationId(_name, "onboarding.name");
        _name.TextChanged += (_, _) =>
        {
            _draft.FullName = _name.Text;
            _name.Description = T("onboarding.nameFooter");
        };
        content.Children.Add(_name);

        content.Children.Add(Ui.VStack(4, Ui.Text(T("profile.group")), _groupHolder));

        content.Children.Add(Ui.VStack(4,
            Ui.SubgroupPicker(Subgroup.Unspecified, s => _draft.Subgroup = s),
            Ui.Text(T("subgroup.footer"), "SecondaryCaptionStyle")));

        _save = new Button
        {
            Content = T("onboarding.save"),
            Style = Ui.Style("AccentButtonStyle"),
            IsEnabled = false,
            HorizontalAlignment = HorizontalAlignment.Left,
            Margin = new Thickness(0, 8, 0, 0),
        };
        AutomationProperties.SetAutomationId(_save, "onboarding.save");
        _save.Click += (_, _) => Save();
        content.Children.Add(_save);

        Content = scroll;
        _ = LoadGroupsAsync();
    }

    private async Task LoadGroupsAsync()
    {
        _groups = null;
        _groupsError = null;
        RenderGroup();
        (_groups, _groupsError) = await State.LoadGroupsAsync();
        RenderGroup();
    }

    /// <summary>The group row for loading / failed / loaded states.</summary>
    private void RenderGroup()
    {
        _save.IsEnabled = _draft.Group is not null && _groups is not null;
        if (_groupsError is ApiError error)
        {
            var retry = new Button { Content = T("action.retry"), Margin = new Thickness(0, 8, 0, 0) };
            AutomationProperties.SetAutomationId(retry, "retry");
            retry.Click += (_, _) => _ = LoadGroupsAsync();
            _groupHolder.Content = Ui.Card(Ui.VStack(4,
                Ui.Text(Format.ErrorTitle(error), "BodyStrongTextBlockStyle"),
                Ui.Text(Format.ErrorRecovery(error), "SecondaryTextStyle"),
                retry));
        }
        else if (_groups is not List<GroupInfo> groups)
        {
            _groupHolder.Content = new ProgressRing { IsActive = true, Width = 24, Height = 24, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 8, 0, 8) };
        }
        else
        {
            var row = Ui.NavigationRow(_draft.Group ?? T("onboarding.choose"), null, () =>
                _nav.Push(new GroupPickerPage(() => Task.FromResult<(List<GroupInfo>?, ApiError?)>((groups, null)), _draft.Group, info =>
                {
                    _draft.Group = info.Name;
                    _nav.Pop();
                    RenderGroup();
                })));
            AutomationProperties.SetAutomationId(row, "onboarding.group");
            _groupHolder.Content = row;
        }
    }

    private void Save()
    {
        if (_groups is null) return;
        var (profile, problem) = _draft.Validate(_groups);
        switch (problem)
        {
            case null:
                State.Save(profile!);
                break;
            case DraftProblem.EmptyName:
                _name.Description = Ui.Text(T("onboarding.nameRequired"), "CriticalTextStyle");
                _name.Focus(FocusState.Programmatic);
                break;
            default:
                _draft.Group = null;
                RenderGroup();
                break;
        }
    }
}
