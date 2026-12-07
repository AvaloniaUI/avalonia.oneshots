using System;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using Etalon.ViewModels;

namespace Etalon.Views;

public partial class ReportView : UserControl
{
    public ReportView() => InitializeComponent();

    private MainViewModel? Vm => DataContext as MainViewModel;

    private async Task SaveAsync(string name, string ext, string label, Func<Stream, Task> write)
    {
        var vm = Vm;
        var top = TopLevel.GetTopLevel(this);
        if (vm == null || top == null) return;
        try
        {
            var file = await top.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                Title = "Save " + label,
                SuggestedFileName = name,
                DefaultExtension = ext,
                FileTypeChoices = [new FilePickerFileType(label) { Patterns = ["*." + ext] }]
            });
            if (file == null) { vm.ExportStatus = "Export cancelled."; return; }
            await using var stream = await file.OpenWriteAsync();
            await write(stream);
            vm.ExportStatus = $"Saved {file.Name}.";
        }
        catch (Exception ex)
        {
            vm.ExportStatus = "Export failed: " + ex.Message;
        }
    }

    private async void OnExportPng(object? sender, RoutedEventArgs e)
    {
        var vm = Vm;
        if (vm == null) return;
        var size = Page.Bounds.Size;
        if (size.Width < 1) return;
        const double scale = 2;
        using var bmp = new RenderTargetBitmap(new PixelSize((int)(size.Width * scale), (int)(size.Height * scale)), new Vector(96 * scale, 96 * scale));
        bmp.Render(Page);
        await SaveAsync(vm.CertificateNumber + ".png", "png", "PNG image", s => { bmp.Save(s, PngBitmapEncoderOptions.Default); return Task.CompletedTask; });
    }

    private async void OnExportHtml(object? sender, RoutedEventArgs e)
    {
        var vm = Vm;
        if (vm == null) return;
        var html = vm.BuildHtml();
        await SaveAsync(vm.CertificateNumber + ".html", "html", "HTML report", s => s.WriteAsync(Encoding.UTF8.GetBytes(html)).AsTask());
    }

    private async void OnExportCsv(object? sender, RoutedEventArgs e)
    {
        var vm = Vm;
        if (vm == null) return;
        var csv = vm.BuildCsv();
        await SaveAsync(vm.CertificateNumber + ".csv", "csv", "CSV data", s => s.WriteAsync(Encoding.UTF8.GetBytes(csv)).AsTask());
    }
}
