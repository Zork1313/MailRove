using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using MailRove.App.ViewModels;
using MailRove.Configuration;
using MailRove.Models;

namespace MailRove.App.Views;

public partial class SearchView : UserControl
{
    private bool _layoutApplied;

    public SearchView()
    {
        InitializeComponent();
        Loaded += OnLoaded;
    }

    private SearchViewModel? Vm => DataContext as SearchViewModel;

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (_layoutApplied || Vm is null) return;
        _layoutApplied = true;
        var s = Vm.Settings.Current;
        FiltersExpander.IsExpanded = s.FiltersExpanded;
        PreviewColumn.Width = new GridLength(Math.Clamp(s.PreviewWidth, 240, 1200));
        PreviewToggle.IsChecked = s.PreviewVisible;
        ApplyPreviewVisibility(s.PreviewVisible);

        // All'avvio di una ricerca il pannello filtri si comprime per lasciare spazio ai risultati
        // (il riepilogo dei filtri resta visibile nell'intestazione).
        Vm.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(SearchViewModel.IsSearching) && Vm.IsSearching)
                FiltersExpander.IsExpanded = false;
        };
    }

    public void SaveLayout(AppSettings settings)
    {
        settings.FiltersExpanded = FiltersExpander.IsExpanded;
        settings.PreviewVisible = PreviewToggle.IsChecked == true;
        if (PreviewToggle.IsChecked == true && PreviewColumn.ActualWidth > 0) settings.PreviewWidth = PreviewColumn.ActualWidth;
    }

    private void OnPreviewToggled(object sender, RoutedEventArgs e)
    {
        if (!_layoutApplied) return;
        ApplyPreviewVisibility(PreviewToggle.IsChecked == true);
    }

    private void ApplyPreviewVisibility(bool visible)
    {
        if (Vm is null) return;
        if (visible)
        {
            PreviewPanel.Visibility = Visibility.Visible;
            PreviewSplitter.Visibility = Visibility.Visible;
            SplitterColumn.Width = new GridLength(12);
            PreviewColumn.Width = new GridLength(Math.Clamp(Vm.Settings.Current.PreviewWidth, 240, 1200));
        }
        else
        {
            if (PreviewColumn.ActualWidth > 0) Vm.Settings.Current.PreviewWidth = PreviewColumn.ActualWidth;
            PreviewPanel.Visibility = Visibility.Collapsed;
            PreviewSplitter.Visibility = Visibility.Collapsed;
            SplitterColumn.Width = new GridLength(0);
            PreviewColumn.Width = new GridLength(0);
        }
        Vm.Settings.Current.PreviewVisible = visible;
    }

    private void OnSplitterDragCompleted(object sender, DragCompletedEventArgs e)
    {
        if (Vm is not null && PreviewColumn.ActualWidth > 0) Vm.Settings.Current.PreviewWidth = PreviewColumn.ActualWidth;
    }

    /// <summary>Ordinamento tipizzato (CustomSort) invece dell'ordinamento via reflection di WPF.</summary>
    private void OnSorting(object sender, DataGridSortingEventArgs e)
    {
        e.Handled = true;
        if (Vm is null || e.Column.SortMemberPath is not { Length: > 0 } member) return;
        var direction = e.Column.SortDirection == ListSortDirection.Ascending ? ListSortDirection.Descending : ListSortDirection.Ascending;
        foreach (var c in ResultsGrid.Columns) if (!ReferenceEquals(c, e.Column)) c.SortDirection = null;
        e.Column.SortDirection = direction;
        Vm.SortBy(member, direction);
    }

    private void OnSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        Vm?.SetSelection(ResultsGrid.SelectedItems.OfType<MailRecord>().ToList());
    }

    private void OnRowDoubleClick(object sender, MouseButtonEventArgs e)
    {
        // Solo doppio clic su una riga (non sull'intestazione o sulla barra di scorrimento).
        var source = e.OriginalSource as DependencyObject;
        while (source is not null and not DataGridRow)
            source = source is Visual or System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(source) : LogicalTreeHelper.GetParent(source);
        if (source is DataGridRow { Item: MailRecord record } && Vm?.OpenInOutlookCommand.CanExecute(record) == true)
            Vm.OpenInOutlookCommand.Execute(record);
    }
}
