// SPDX-License-Identifier: MPL-2.0
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace OpenNotch.Widgets;

public partial class ShelfClipboardView : UserControl
{
    private Point _dragStartPoint;
    private ShelfCardViewModel? _dragCandidate;

    public ShelfClipboardView()
    {
        InitializeComponent();
    }

    public ShelfClipboardView(ShelfClipboardViewModel viewModel) : this()
    {
        DataContext = viewModel ?? throw new ArgumentNullException(nameof(viewModel));
    }

    private void ShelfDropContainer_DragOver(object sender, DragEventArgs e)
    {
        if (e.Data.GetDataPresent(DataFormats.FileDrop))
        {
            e.Effects = DragDropEffects.Copy;
            if (DataContext is ShelfClipboardViewModel vm)
            {
                vm.IsDragOverShelf = true;
            }
        }
        else
        {
            e.Effects = DragDropEffects.None;
        }

        e.Handled = true;
    }

    private void ShelfDropContainer_DragLeave(object sender, DragEventArgs e)
    {
        if (DataContext is ShelfClipboardViewModel vm)
        {
            vm.IsDragOverShelf = false;
        }
    }

    private void ShelfDropContainer_Drop(object sender, DragEventArgs e)
    {
        if (DataContext is ShelfClipboardViewModel vm)
        {
            vm.IsDragOverShelf = false;
            if (e.Data.GetDataPresent(DataFormats.FileDrop) &&
                e.Data.GetData(DataFormats.FileDrop) is string[] files &&
                files.Length > 0)
            {
                _ = vm.AddDroppedFilesAsync(files);
            }
        }

        e.Handled = true;
    }

    private void ShelfCard_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        // Do not hijack clicks on card action buttons.
        if (IsInsideButton(e.OriginalSource as DependencyObject))
        {
            _dragCandidate = null;
            return;
        }

        _dragStartPoint = e.GetPosition(this);
        _dragCandidate = (sender as FrameworkElement)?.DataContext as ShelfCardViewModel;
    }

    private void ShelfCard_PreviewMouseMove(object sender, MouseEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed || _dragCandidate is null)
        {
            return;
        }

        Point currentPos = e.GetPosition(this);
        Vector delta = currentPos - _dragStartPoint;
        if (Math.Abs(delta.X) < SystemParameters.MinimumHorizontalDragDistance &&
            Math.Abs(delta.Y) < SystemParameters.MinimumVerticalDragDistance)
        {
            return;
        }

        ShelfCardViewModel item = _dragCandidate;
        _dragCandidate = null;

        if (string.IsNullOrWhiteSpace(item.FilePath) ||
            (!File.Exists(item.FilePath) && !Directory.Exists(item.FilePath)))
        {
            return;
        }

        // Native FileDrop drag-out supporting Move | Copy | Link so Windows Explorer moves files on the same drive
        // instead of duplicating them (hold Ctrl to copy). If moved, remove the item from the Shelf automatically.
        var dataObject = new DataObject(DataFormats.FileDrop, new[] { item.FilePath });
        DragDropEffects result = DragDrop.DoDragDrop(
            (DependencyObject)sender,
            dataObject,
            DragDropEffects.Move | DragDropEffects.Copy | DragDropEffects.Link);

        bool movedAway = result.HasFlag(DragDropEffects.Move) ||
                         (!File.Exists(item.FilePath) && !Directory.Exists(item.FilePath));
        if (movedAway && DataContext is ShelfClipboardViewModel vm)
        {
            vm.RemoveShelfItemCommand.Execute(item);
        }
    }

    private static bool IsInsideButton(DependencyObject? source)
    {
        DependencyObject? current = source;
        while (current is not null)
        {
            if (current is ButtonBase)
            {
                return true;
            }

            current = VisualTreeHelper.GetParent(current);
        }

        return false;
    }
}
