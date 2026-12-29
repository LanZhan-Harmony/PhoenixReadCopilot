using System.Collections.Specialized;
using System.ComponentModel;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using PhoenixReadCopilot.ViewModels.View;

namespace PhoenixReadCopilot.Controls.Audiobook;

internal sealed partial class AudiobookSideHeader : UserControl
{
    private AudiobookPageViewModel? _attachedVm;
    private bool _isSyncing;

    public AudiobookPageViewModel? ViewModel
    {
        get => (AudiobookPageViewModel?)GetValue(ViewModelProperty);
        set => SetValue(ViewModelProperty, value);
    }

    public static readonly DependencyProperty ViewModelProperty = DependencyProperty.Register(
        nameof(ViewModel),
        typeof(AudiobookPageViewModel),
        typeof(AudiobookSideHeader),
        new PropertyMetadata(null, (d, e) =>
            ((AudiobookSideHeader)d).AttachViewModel(e.NewValue as AudiobookPageViewModel)
        )
    );

    public AudiobookSideHeader()
    {
        InitializeComponent();
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        AttachViewModel(ViewModel);
        RebuildItems();
    }

    private void OnUnloaded(object sender, RoutedEventArgs e) => DetachViewModel();

    private void AttachViewModel(AudiobookPageViewModel? vm)
    {
        if (ReferenceEquals(_attachedVm, vm))
        {
            return;
        }

        DetachViewModel();
        _attachedVm = vm;
        if (_attachedVm is not null)
        {
            _attachedVm.PropertyChanged += OnVmPropertyChanged;
            _attachedVm.Sections.CollectionChanged += OnSectionsCollectionChanged;
            RebuildItems();
        }
    }

    private void DetachViewModel()
    {
        if (_attachedVm is null)
        {
            return;
        }

        _attachedVm.PropertyChanged -= OnVmPropertyChanged;
        _attachedVm.Sections.CollectionChanged -= OnSectionsCollectionChanged;
        _attachedVm = null;
    }

    private void OnVmPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(AudiobookPageViewModel.SelectedSection))
        {
            SyncSelectionFromVm();
        }
    }

    private void OnSectionsCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e) =>
        RebuildItems();

    private void RebuildItems()
    {
        if (_attachedVm is null)
        {
            return;
        }

        _isSyncing = true;
        try
        {
            Selector.Items.Clear();
            foreach (AudiobookSectionViewModelBase sec in _attachedVm.Sections)
            {
                Selector.Items.Add(new SelectorBarItem { Text = sec.Title, Tag = sec });
            }

            SyncSelectionFromVm();
        }
        finally
        {
            _isSyncing = false;
        }
    }

    private void SyncSelectionFromVm()
    {
        if (_attachedVm?.SelectedSection is not { } selected)
        {
            return;
        }

        _isSyncing = true;
        try
        {
            foreach (SelectorBarItem item in Selector.Items)
            {
                if (ReferenceEquals(item.Tag, selected))
                {
                    Selector.SelectedItem = item;
                    break;
                }
            }
        }
        finally
        {
            _isSyncing = false;
        }
    }

    private void OnSelectorChanged(SelectorBar sender, SelectorBarSelectionChangedEventArgs args)
    {
        if (_isSyncing || _attachedVm is null)
        {
            return;
        }

        if (sender.SelectedItem?.Tag is AudiobookSectionViewModelBase section)
        {
            _attachedVm.SelectedSection = section;
        }
    }
}
