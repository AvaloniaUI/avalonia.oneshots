using System.Collections.Generic;
using Avalonia.Media;
using Lumenscope.Models;

namespace Lumenscope.Controls;

/// <summary>
/// Line icons drawn on a 24-unit grid, stroked rather than filled, so they never depend on a font having the glyph.
/// </summary>
public static class Icons
{
    static readonly Dictionary<string, Geometry> s_cache = new();

    public static Geometry Get(string name)
    {
        if (s_cache.TryGetValue(name, out var g)) return g;
        g = Geometry.Parse(Data(name));
        s_cache[name] = g;
        return g;
    }

    public static Geometry Journal(JournalKind k) => Get(k switch
    {
        JournalKind.Region => "region",
        JournalKind.Capture => "capture",
        JournalKind.Observation => "observation",
        _ => "bookmark"
    });

    public static Geometry Tool(CanvasTool t) => Get(t.ToString().ToLowerInvariant());

    static string Data(string name) => name switch
    {
        "pan" => "M8 13V5.5a1.5 1.5 0 0 1 3 0V11 M11 10V4a1.5 1.5 0 0 1 3 0v6 M14 10V5.5a1.5 1.5 0 0 1 3 0V12 M17 9.5a1.5 1.5 0 0 1 3 0V15a6 6 0 0 1-6 6h-1.5a6 6 0 0 1-4.6-2.2L4.6 14.9a1.6 1.6 0 0 1 2.4-2.1L8 14",
        "select" => "M5 3l13 8-6 1.5 3.5 6.5-2.5 1.3L9.5 14 5 18z",
        "freehand" => "M3 17c3-6 5-9 7-8s-1 6 1 7 4-6 6-6 1 5 4 5",
        "polygon" => "M5 8l6-5 8 4-2 10-10 3z M5 8h0 M11 3h0",
        "ellipse" => "M12 5c5 0 9 3.1 9 7s-4 7-9 7-9-3.1-9-7 4-7 9-7z",
        "distance" => "M3 17L17 3l4 4L7 21z M7 13l2 2 M10 10l2 2 M13 7l2 2",
        "area" => "M4 4h16v16H4z M4 9h16 M9 4v16",
        "point" => "M12 21s-6-6.2-6-11a6 6 0 0 1 12 0c0 4.8-6 11-6 11z M12 12.5a2.5 2.5 0 1 0 0-5 2.5 2.5 0 0 0 0 5z",
        "text" => "M5 6V4h14v2 M12 4v16 M9 20h6",
        "inspect" => "M12 3v4 M12 17v4 M3 12h4 M17 12h4 M12 8a4 4 0 1 0 0 8 4 4 0 0 0 0-8z",
        "region" => "M12 3l9 9-9 9-9-9z",
        "capture" => "M4 8h3l2-3h6l2 3h3v11H4z M12 17a4 4 0 1 0 0-8 4 4 0 0 0 0 8z",
        "observation" => "M4 20h4L19 9l-4-4L4 16z M13 7l4 4",
        "bookmark" => "M6 3h12v18l-6-4-6 4z",
        "eye" => "M2 12s3.6-7 10-7 10 7 10 7-3.6 7-10 7S2 12 2 12z M12 15a3 3 0 1 0 0-6 3 3 0 0 0 0 6z",
        "eyeoff" => "M3 3l18 18 M10.6 6.1A9.6 9.6 0 0 1 12 6c6.4 0 10 6 10 6a17 17 0 0 1-2.6 3.3 M6.6 6.7C3.7 8.6 2 12 2 12s3.6 7 10 7a9.3 9.3 0 0 0 4.4-1.1 M9.9 9.9a3 3 0 0 0 4.2 4.2",
        "trash" => "M4 7h16 M9 7V4h6v3 M6 7l1 13h10l1-13 M10 11v6 M14 11v6",
        "rotate" => "M20 12a8 8 0 1 1-2.3-5.7 M20 4v5h-5",
        "rotateleft" => "M4 12a8 8 0 1 0 2.3-5.7 M4 4v5h5",
        "home" => "M3 11l9-7 9 7 M5 10v10h14V10 M10 20v-6h4v6",
        "fullscreen" => "M4 9V4h5 M15 4h5v5 M20 15v5h-5 M9 20H4v-5",
        "exitfullscreen" => "M9 4v5H4 M20 9h-5V4 M15 20v-5h5 M4 15h5v5",
        "focus" => "M12 3a9 9 0 1 0 0 18 9 9 0 0 0 0-18z M12 8a4 4 0 1 0 0 8 4 4 0 0 0 0-8z M12 3v3 M12 18v3 M3 12h3 M18 12h3",
        "prev" => "M15 5l-7 7 7 7",
        "next" => "M9 5l7 7-7 7",
        "up" => "M5 15l7-7 7 7",
        "down" => "M5 9l7 7 7-7",
        "plus" => "M12 5v14 M5 12h14",
        "minus" => "M5 12h14",
        "close" => "M6 6l12 12 M18 6L6 18",
        "layers" => "M12 3l9 5-9 5-9-5z M3 13l9 5 9-5",
        "chart" => "M4 20V4 M4 20h16 M8 16v-5 M12 16V8 M16 16v-3",
        "download" => "M12 4v11 M7 10l5 5 5-5 M5 20h14",
        "flask" => "M9 3h6 M10 3v6L4.5 18.5A1.7 1.7 0 0 0 6 21h12a1.7 1.7 0 0 0 1.5-2.5L14 9V3 M7 15h10",
        "collection" => "M3 6h18v4H3z M5 10v9h14v-9 M10 14h4",
        "microscope" => "M6 21h12 M8 18h8 M10 4l3-1 3 7-3 1z M11.5 10.5L9 14a5 5 0 0 0 7 4 M14 7.5a6 6 0 0 1 3 7.5",
        "compare" => "M3 4h18v16H3z M12 4v16",
        "report" => "M6 3h9l4 4v14H6z M14 3v5h5 M9 12h7 M9 16h7",
        "tour" => "M12 3a9 9 0 1 0 0 18 9 9 0 0 0 0-18z M15.5 8.5l-2 5-5 2 2-5z",
        "info" => "M12 3a9 9 0 1 0 0 18 9 9 0 0 0 0-18z M12 11v6 M12 7.5v.5",
        "grid4" => "M3 3h8v8H3z M13 3h8v8h-8z M3 13h8v8H3z M13 13h8v8h-8z",
        "split" => "M3 4h18v16H3z M12 2v20 M9 12l-2 0 M15 12h2",
        "link" => "M10 14a4 4 0 0 0 5.7 0l3-3a4 4 0 0 0-5.7-5.7l-1 1 M14 10a4 4 0 0 0-5.7 0l-3 3a4 4 0 0 0 5.7 5.7l1-1",
        "compass" => "M12 2v4 M12 18v4 M12 8l2.5 6h-5z",
        "play" => "M7 4l13 8-13 8z",
        "panel" => "M3 4h18v16H3z M15 4v16",
        "sparkle" => "M12 3l1.8 5.2L19 10l-5.2 1.8L12 17l-1.8-5.2L5 10l5.2-1.8z",
        _ => "M4 4h16v16H4z"
    };
}
