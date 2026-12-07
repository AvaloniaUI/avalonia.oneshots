using System;
using System.IO;
using System.Buffers.Binary;
using System.Threading.Tasks;
using Avalonia.Media;
using Avalonia.Platform;
using Sonarada.Learning;

namespace Sonarada.Desktop;

internal static class DesktopAudio
{
    private static readonly MediaPlayer Player = new();
    private static Task? initialization;
    private static int request;
    public static void Connect()
    {
        LocalJournal.Play = async (key, fraction, rate) =>
        {
            int id = ++request;
            initialization ??= Player.InitializeAsync(); await initialization;
            if (id != request) return;
            using var source = AssetLoader.Open(new Uri($"avares://Sonarada/Assets/Audio/{key}.wav"));
            using var copy = new MemoryStream(); source.CopyTo(copy); byte[] wav = copy.ToArray();
            // Adjust the PCM header for slowed playback and trim at the requested sample.
            for (int p = 12; p + 8 < wav.Length;)
            {
                var size = BinaryPrimitives.ReadInt32LittleEndian(wav.AsSpan(p + 4));
                if (wav.AsSpan(p, 4).SequenceEqual("fmt "u8))
                {
                    var hz = (int)(BinaryPrimitives.ReadInt32LittleEndian(wav.AsSpan(p + 12)) * rate);
                    BinaryPrimitives.WriteInt32LittleEndian(wav.AsSpan(p + 12), hz);
                    BinaryPrimitives.WriteInt32LittleEndian(wav.AsSpan(p + 16), hz * 2);
                }
                if (wav.AsSpan(p, 4).SequenceEqual("data"u8))
                {
                    int skip = 2 * (int)(size / 2 * fraction); Array.Copy(wav, p + 8 + skip, wav, p + 8, size - skip);
                    Array.Resize(ref wav, wav.Length - skip); BinaryPrimitives.WriteInt32LittleEndian(wav.AsSpan(p + 4), size - skip);
                    BinaryPrimitives.WriteInt32LittleEndian(wav.AsSpan(4), wav.Length - 8); break;
                }
                p += 8 + size + (size & 1);
            }
            await Player.SetSourceAsync(new StreamSource(new MemoryStream(wav))); await Player.PrepareAsync();
            if (id == request) await Player.PlayAsync();
        };
        LocalJournal.Stop = async () => { request++; if (initialization?.IsCompletedSuccessfully == true) await Player.StopAsync(); };
    }
}
