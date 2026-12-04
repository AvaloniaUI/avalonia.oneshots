using System;
using ColdStorageMonitor.Models;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace ColdStorageMonitor.ViewModels;

/// <summary>One alert in the feed. Priority can escalate while the alert is active.</summary>
public partial class AlertViewModel : ViewModelBase
{
    private readonly Action<AlertViewModel> _changed;
    private readonly Action<string> _viewZone;

    public AlertViewModel(
        string key,
        AlertCategory category,
        string source,
        string? zoneId,
        DateTime raisedAt,
        Action<AlertViewModel> changed,
        Action<string> viewZone)
    {
        Key = key;
        Category = category;
        Source = source;
        ZoneId = zoneId;
        RaisedAt = raisedAt;
        _changed = changed;
        _viewZone = viewZone;
    }

    public string Key { get; }
    public AlertCategory Category { get; }
    public string Source { get; }
    public string? ZoneId { get; }
    public DateTime RaisedAt { get; }

    public string CategoryText => Category.ToString().ToUpperInvariant();
    public string RaisedText => $"Raised {Format.Clock(RaisedAt)}";
    public bool HasZone => ZoneId is not null;

    /// <summary>When the condition last dropped below the current priority; used to debounce clearing.</summary>
    public DateTime? LowerSince { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PriorityText))]
    public partial Priority Priority { get; set; }

    [ObservableProperty]
    public partial string Title { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string Detail { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string AgeText { get; set; } = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanAcknowledge), nameof(StateText))]
    public partial bool IsAcknowledged { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanAcknowledge), nameof(StateText), nameof(IsActive))]
    public partial bool IsCleared { get; set; }

    public bool IsActive => !IsCleared;

    public bool CanAcknowledge => !IsAcknowledged && !IsCleared;

    public string PriorityText => Priority.ToString();

    public string StateText => IsCleared ? "CLEARED" : IsAcknowledged ? "ACKNOWLEDGED" : "ACTIVE";

    [RelayCommand]
    private void Acknowledge()
    {
        if (CanAcknowledge)
        {
            IsAcknowledged = true;
            _changed(this);
        }
    }

    [RelayCommand]
    private void ViewZone()
    {
        if (ZoneId is not null)
        {
            _viewZone(ZoneId);
        }
    }
}

public partial class BatchViewModel : ViewModelBase
{
    public BatchViewModel(BatchSpec spec, string zoneName)
    {
        Lot = spec.Lot;
        Product = spec.Product;
        ZoneId = spec.ZoneId;
        ExpiresAt = spec.ExpiresAt;
        LocationText = $"{spec.ZoneId} · {zoneName} · {spec.Pallets} pallets";
        ExpiresAtText = spec.ExpiresAt.ToString("ddd d MMM, HH:mm", System.Globalization.CultureInfo.InvariantCulture);
    }

    public string Lot { get; }
    public string Product { get; }
    public string ZoneId { get; }
    public DateTime ExpiresAt { get; }
    public string LocationText { get; }
    public string ExpiresAtText { get; }

    [ObservableProperty]
    public partial Priority Priority { get; set; }

    [ObservableProperty]
    public partial string StatusText { get; set; } = "OK";

    [ObservableProperty]
    public partial string RemainingText { get; set; } = string.Empty;

    public void Update(DateTime now)
    {
        var remaining = ExpiresAt - now;
        Priority = OperatingRules.ClassifyExpiry(remaining);
        StatusText = Priority switch
        {
            Priority.P1 => "EXPIRED",
            Priority.P2 => "UNDER 24 H",
            Priority.P3 => "UNDER 72 H",
            _ => "IN DATE",
        };
        RemainingText = remaining <= TimeSpan.Zero
            ? $"Expired {Format.Duration(remaining)} ago"
            : $"Expires in {Format.Duration(remaining)}";
    }
}
