using System;
using System.ComponentModel;
using Avalonia.Animation;
using Avalonia.Controls;
using Avalonia.Input;
using SkillUp.ViewModels;

namespace SkillUp.Views;

public partial class ShellView : UserControl
{
    private static readonly TimeSpan NormalTransition = TimeSpan.FromMilliseconds(320);

    public ShellView()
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

    private void ApplySidebar()
    {
        var show = (DataContext as MainViewModel)?.ShowSidebar ?? true;
        RootGrid.ColumnDefinitions = new ColumnDefinitions(show ? "264,*" : "0,*");
    }

    private void ApplyMotion()
    {
        var reduce = (DataContext as MainViewModel)?.ReduceMotion ?? false;
        if (reduce)
        {
            PageControl.PageTransition = null;
            return;
        }

        PageControl.PageTransition = new CompositePageTransition
        {
            PageTransitions =
            {
                new PageSlide(NormalTransition),
                new CrossFade(TimeSpan.FromMilliseconds(240)),
            },
        };
    }

    private void GoProfile(object? sender, PointerReleasedEventArgs e)
        => (DataContext as MainViewModel)?.OpenProfileCommand.Execute(null);
}
