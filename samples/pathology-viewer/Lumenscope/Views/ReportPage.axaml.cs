using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;

namespace Lumenscope.Views;

public partial class ReportPage : UserControl
{
    public ReportPage() => InitializeComponent();

    /// <summary>Renders the page at twice its layout size and saves it through the platform's save picker.</summary>
    async void OnExportClick(object? sender, RoutedEventArgs e)
    {
        var top = TopLevel.GetTopLevel(this);
        if (top == null) return;
        void Say(string text) { ExportStatus.Text = text; ExportStatus.IsVisible = true; }

        if (!top.StorageProvider.CanSave)
        {
            Say("This browser cannot save files from a page. Try a Chromium-based browser, or print the page from the desktop app.");
            return;
        }
        try
        {
            var size = ReportSheet.Bounds.Size;
            const double scale = 2;
            using var bmp = new RenderTargetBitmap(new PixelSize((int)Math.Ceiling(size.Width * scale), (int)Math.Ceiling(size.Height * scale)), new Vector(96 * scale, 96 * scale));
            bmp.Render(ReportSheet);

            var file = await top.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                Title = "Save report page",
                SuggestedFileName = "lumenscope-report.png",
                DefaultExtension = "png",
                FileTypeChoices = new[] { FilePickerFileTypes.ImagePng }
            });
            if (file == null) return;
            await using (var stream = await file.OpenWriteAsync())
                bmp.Save(stream, new PngBitmapEncoderOptions());
            Say($"Saved {file.Name}.");
        }
        catch (Exception ex)
        {
            Say("The page could not be saved: " + ex.Message);
        }
    }
}
