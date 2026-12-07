using System;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Lumenscope.Engine;

namespace Lumenscope.ViewModels;

public enum CompareMode { Two, Four, Split }

public sealed partial class ComparePane : ObservableObject
{
    public ComparePane(int index, Specimen s, StainKind kind)
    {
        Index = index;
        Viewport = new Viewport(s);
        SelectedStain = StainOption.All.First(o => o.Kind == kind);
        Viewport.Profile.Set(kind);
    }

    public int Index { get; }
    public Viewport Viewport { get; }
    public StainOption[] StainOptions => StainOption.All;
    [ObservableProperty] public partial StainOption SelectedStain { get; set; }
    public string Caption => $"{(char)('A' + Index)} · {SelectedStain.Label}";

    partial void OnSelectedStainChanged(StainOption value)
    {
        if (value == null) return;
        Viewport.Profile.TransitionTo(value.Kind);
        OnPropertyChanged(nameof(Caption));
    }
}

/// <summary>Side-by-side viewing of one section under different stains, with optional camera sync.</summary>
public sealed partial class CompareViewModel : ViewModelBase
{
    bool _propagating;

    public CompareViewModel()
    {
        var s = SpecimenCatalogue.All[0];
        Panes = new[]
        {
            new ComparePane(0, s, StainKind.HE), new ComparePane(1, s, StainKind.Trichrome),
            new ComparePane(2, s, StainKind.Pas), new ComparePane(3, s, StainKind.Ihc)
        };
        foreach (var p in Panes)
        {
            var pane = p;
            p.Viewport.Changed += c => { if (c is ViewportChange.Camera or ViewportChange.Focus) Propagate(pane.Viewport); };
        }
    }

    public ComparePane[] Panes { get; }
    public ComparePane A => Panes[0];
    public ComparePane B => Panes[1];
    public ComparePane C => Panes[2];
    public ComparePane D => Panes[3];

    [ObservableProperty] public partial CompareMode Mode { get; set; } = CompareMode.Split;
    [ObservableProperty] public partial bool SyncMagnification { get; set; } = true;
    [ObservableProperty] public partial bool SyncPan { get; set; } = true;
    [ObservableProperty] public partial bool SyncRotation { get; set; } = true;
    [ObservableProperty] public partial double SplitFraction { get; set; } = 0.5;

    public bool IsTwo => Mode == CompareMode.Two;
    public bool IsFour => Mode == CompareMode.Four;
    public bool IsSplit => Mode == CompareMode.Split;
    public bool ShowSecondRow => Mode == CompareMode.Four;
    public bool ShowSecondColumn => Mode != CompareMode.Split;
    /// <summary>In split mode pane A draws its right-hand side with pane B's stain.</summary>
    public StainProfile? SplitProfile => IsSplit ? B.Viewport.Profile : null;

    partial void OnModeChanged(CompareMode value)
    {
        OnPropertyChanged(nameof(IsTwo)); OnPropertyChanged(nameof(IsFour)); OnPropertyChanged(nameof(IsSplit));
        OnPropertyChanged(nameof(ShowSecondRow)); OnPropertyChanged(nameof(ShowSecondColumn));
        OnPropertyChanged(nameof(SplitProfile));
    }

    [RelayCommand] void SetMode(string mode) => Mode = Enum.Parse<CompareMode>(mode);

    public Specimen Specimen => A.Viewport.Specimen;

    /// <summary>Shows a slide in every pane, starting from the given camera.</summary>
    public void Load(Specimen s, Viewport from)
    {
        foreach (var p in Panes)
        {
            p.Viewport.Specimen = s;
            p.Viewport.Set(from.CenterX, from.CenterY, from.UmPerPx, from.Rotation);
            p.Viewport.SetFocus(from.Focus);
        }
        OnPropertyChanged(nameof(Specimen));
    }

    void Propagate(Viewport src)
    {
        if (_propagating) return;
        _propagating = true;
        try
        {
            foreach (var p in Panes)
            {
                var vp = p.Viewport;
                if (vp == src) continue;
                vp.Set(SyncPan ? src.CenterX : vp.CenterX, SyncPan ? src.CenterY : vp.CenterY,
                    SyncMagnification ? src.UmPerPx : vp.UmPerPx, SyncRotation ? src.Rotation : vp.Rotation);
                vp.SetFocus(src.Focus);
            }
        }
        finally { _propagating = false; }
    }

    [RelayCommand]
    void Align()
    {
        bool p = SyncPan, m = SyncMagnification, r = SyncRotation;
        SyncPan = SyncMagnification = SyncRotation = true;
        Propagate(A.Viewport);
        SyncPan = p; SyncMagnification = m; SyncRotation = r;
    }
}
