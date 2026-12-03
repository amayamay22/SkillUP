using System.ComponentModel;
using Avalonia.Animation;
using Avalonia.Controls;
using SkillUp.ViewModels;

namespace SkillUp.Views;

public partial class MainWindow : Window
{
    private static readonly TimeSpan NormalTransition = TimeSpan.FromMilliseconds(250);

    public MainWindow()
    {
        InitializeComponent();
        DataContextChanged += OnDataContextChanged;
    }

    private void OnDataContextChanged(object? sender, EventArgs e)
    {
        if (DataContext is INotifyPropertyChanged npc)
        {
            npc.PropertyChanged += OnVmPropertyChanged;
            ApplySidebar();
            ApplyMotion();
        }
    }

    private void OnVmPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(MainViewModel.ShowSidebar))
            ApplySidebar();
        else if (e.PropertyName is nameof(MainViewModel.ReduceMotion))
            ApplyMotion();
    }

    /// <summary>Колонки сайдбара (240,* / 0,*) — не XAML-биндинг, выставляем в коде.</summary>
    private void ApplySidebar()
    {
        var show = (DataContext as MainViewModel)?.ShowSidebar ?? true;
        RootGrid.ColumnDefinitions = new ColumnDefinitions(show ? "240,*" : "0,*");
    }

    /// <summary>Длительность перехода между страницами (0 если ReduceMotion).</summary>
    private void ApplyMotion()
    {
        var reduce = (DataContext as MainViewModel)?.ReduceMotion ?? false;
        PageControl.PageTransition = reduce ? null : new PageSlide(NormalTransition);
    }
}
