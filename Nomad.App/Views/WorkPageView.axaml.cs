using Avalonia;
using Avalonia.Controls;
using Avalonia.VisualTree;
using Nomad.App.ViewModels;
using Avalonia.Input;
using Avalonia.Interactivity;
using Nomad.App.Controls;

namespace Nomad.App.Views;

/// <summary>
/// The pull requests and issues page (see <see cref="ViewModels.WorkPageViewModel"/>).
/// </summary>
public partial class WorkPageView : UserControl
{
    /// <summary>
    /// Builds the page from its XAML.
    /// </summary>
    public WorkPageView()
    {
        InitializeComponent();
        AddHandler(PointerPressedEvent, OnPressed, RoutingStrategies.Tunnel, handledEventsToo: true);
    }

    /// <summary>
    /// Return to selection without losing a draft when the editor has focus.
    /// </summary>
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled || e.Key != Key.Escape || DataContext is not ViewModels.WorkPageViewModel { EditingBatch: true } page) return;

        page.ToggleEditorCommand.Execute(null);
        e.Handled = true;
    }

    /// <summary>
    /// Notes whether Ctrl is held before a button's click runs: Fix, Review and Merge start in a new worktree then.
    /// </summary>
    private void OnPressed(object? sender, PointerPressedEventArgs e)
    {
        if (DataContext is not WorkPageViewModel page) return;

        page.CtrlClick = e.KeyModifiers.HasFlag(KeyModifiers.Control);
        if (page.EditingBatch || e.Source is not Visual source || e.GetCurrentPoint(this).Properties.PointerUpdateKind != PointerUpdateKind.LeftButtonPressed)
            return;

        var button = source as Button ?? source.FindAncestorOfType<Button>();
        if (button is not null && !button.Classes.Contains("issuecheck")) return;

        var border = source.GetSelfAndVisualAncestors().OfType<Border>().FirstOrDefault(b => b.Classes.Contains("workrow"));
        if (border?.DataContext is not WorkRowViewModel { IsIssue: true, IsLeaving: false } row) return;

        if (button is not null)
        {
            CheckSweep<WorkRowViewModel>.Begin(button, e, row, r => r.IsChecked, page.ToggleIssueCommand.Execute);
            return;
        }

        e.Handled = true;
        page.ToggleIssueCommand.Execute(row);
    }

    /// <summary>
    /// Eases the reordered list into place while keeping it interactive.
    /// </summary>
    private void OnSortChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (DataContext is ViewModels.WorkPageViewModel { HasGroups: true }) Glide.Play(WorkGroups, new Avalonia.Vector(0, 5), 180);
    }

    /// <summary>
    /// A repository's card or a row that comes in fades in and rises into place.
    /// </summary>
    private void OnContainerPrepared(object? sender, ContainerPreparedEventArgs e) => Entrance.Play(e.Container);
}
