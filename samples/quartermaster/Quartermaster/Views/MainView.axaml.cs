using System;
using System.IO;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Platform.Storage;
using Quartermaster.ViewModels;

namespace Quartermaster.Views;

public partial class MainView : UserControl
{
    public MainView()
    {
        InitializeComponent();
        Backdrop.PointerPressed += (_, _) => (DataContext as MainViewModel)?.CloseDossierCommand.Execute(null);
        KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape && DataContext is MainViewModel { Dossier: not null } vm)
            {
                vm.CloseDossierCommand.Execute(null);
                e.Handled = true;
            }
        };
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (DataContext is not MainViewModel vm) return;
        vm.Saver = SaveAsync;
        vm.Copier = CopyAsync;
    }

    /// <summary>Exports go through the storage provider, which is a save dialog on desktop and a download in the browser.</summary>
    async Task<string> SaveAsync(string name, string content)
    {
        var top = TopLevel.GetTopLevel(this);
        if (top == null || !top.StorageProvider.CanSave) return "unavailable";
        string ext = Path.GetExtension(name).TrimStart('.');
        var file = await top.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Export",
            SuggestedFileName = name,
            DefaultExtension = ext,
            FileTypeChoices = new[] { new FilePickerFileType(ext.ToUpperInvariant() + " file") { Patterns = new[] { "*." + ext } } },
        });
        if (file == null) return "cancelled";
        await using var stream = await file.OpenWriteAsync();
        await using var writer = new StreamWriter(stream);
        await writer.WriteAsync(content);
        return "saved";
    }

    async Task CopyAsync(string text)
    {
        var clipboard = TopLevel.GetTopLevel(this)?.Clipboard;
        if (clipboard != null) await clipboard.SetTextAsync(text);
    }
}
