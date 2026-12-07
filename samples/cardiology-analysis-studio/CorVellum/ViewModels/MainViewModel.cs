using CorVellum.Model;

namespace CorVellum.ViewModels;

public sealed class MainViewModel : ViewModelBase
{
    public Recording Recording { get; private set; } = new(Examination.Library[0], Preset.Examples[0]);
    public List<Observation> Journal { get; } = [];
    public double Position { get; set; }
    public double Playhead { get; set; } = 2.02;
    public bool Playing { get; set; } = true;
    public string Page { get; set; } = "Electrocardiogram";
    public MainViewModel()
    {
        var r = Recording;
        var f = r.Measure("QT", r.Nearest(2));
        Journal.Add(new(r.Exam, r.Settings, f.A, f.B, 1, 1, "Resting reference beat", "Measurement", "QT"));
        Journal.Add(new(r.Exam, r.Settings, 29412, 29415, 1.7, 1, "Ambulatory review marker", "Bookmark"));
        Journal.Add(new(r.Exam, r.Settings, 53428, 53431, 1, 7, "Afternoon rhythm sample", "Bookmark"));
    }
    public void Load(Examination exam, Preset settings)
    {
        Recording = new(exam, settings);
        OnPropertyChanged(nameof(Recording));
    }
}

