using System;
using System.IO;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Platform.Storage;

namespace FerroDue;

public static class RecipeStorage
{
    public static Func<string?>? ReadBrowser { get; set; }
    public static Action<string>? WriteBrowser { get; set; }
    public static async Task<string?> Read(TopLevel top)
    {
        if (ReadBrowser != null) return ReadBrowser();
        var dir = await Folder(top, false);
        if (dir == null || await dir.GetFileAsync("recipes.json") is not IStorageFile file) return null;
        using var reader = new StreamReader(await file.OpenReadAsync());
        return await reader.ReadToEndAsync();
    }
    public static async Task Write(TopLevel top, string content)
    {
        if (WriteBrowser != null) { WriteBrowser(content); return; }
        var dir = await Folder(top, true) ?? throw new IOException("Recipe storage is unavailable.");
        var file = await dir.CreateFileAsync("recipes.json") ?? throw new IOException("Cannot save recipe book.");
        await using var stream = await file.OpenWriteAsync();
        stream.SetLength(0);
        await using var writer = new StreamWriter(stream);
        await writer.WriteAsync(content);
    }
    private static async Task<IStorageFolder?> Folder(TopLevel top, bool create)
    {
        var path = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var parent = await top.StorageProvider.TryGetFolderFromPathAsync(new Uri(path));
        if (parent == null) return null;
        return await parent.GetFolderAsync("FerroDue") as IStorageFolder
            ?? (create ? await parent.CreateFolderAsync("FerroDue") : null);
    }
}
