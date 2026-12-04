using System;
using System.Collections.ObjectModel;
using System.Linq;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using TrailCrew.Localization;
using TrailCrew.Models;
using TrailCrew.Services;
using TrailCrew.Theme;

namespace TrailCrew.ViewModels;

/// <summary>Group chat over the real-time channel.</summary>
public partial class ChatViewModel : ViewModelBase
{
    private readonly IClubCloud _cloud;
    private readonly SyncTracker _sync;
    private ClubData? _data;
    private string? _typingMemberId;
    private bool _isActive;

    public ChatViewModel(IClubCloud cloud, SyncTracker sync)
    {
        _cloud = cloud;
        _sync = sync;
    }

    public ObservableCollection<ChannelVm> Channels { get; } = [];

    public ObservableCollection<MessageVm> Messages { get; } = [];

    [ObservableProperty]
    public partial ChannelVm? Selected { get; set; }

    [ObservableProperty]
    public partial string Draft { get; set; } = "";

    [ObservableProperty]
    public partial bool IsTyping { get; set; }

    public string TypingText => _typingMemberId is { } id && _data is not null
        ? Loc.F("TypingFmt", _data.Member(id).Name.Split(' ')[0])
        : "";

    public int TotalUnread => Channels.Sum(c => c.Unread);

    /// <summary>Raised when the message list grows, so the view can scroll to the newest message.</summary>
    public event Action? MessagesChanged;

    public event Action? UnreadChanged;

    /// <summary>True while the chat section is on screen; messages arriving then are read at once.</summary>
    public bool IsActive
    {
        get => _isActive;
        set
        {
            _isActive = value;
            if (value && Selected is not null)
            {
                Selected.Unread = 0;
                UnreadChanged?.Invoke();
                MessagesChanged?.Invoke();
            }
        }
    }

    public void Load(ClubData data)
    {
        _data = data;
        foreach (var channel in data.Channels)
            Channels.Add(new ChannelVm(channel, this));

        // Leave something unread in the side channels so the badges have work to do.
        Channels[1].Unread = 1;
        Channels[2].Unread = 2;
        SelectChannel(Channels[0]);
        UnreadChanged?.Invoke();
    }

    public void OnMessageAdded(ChatMessage message)
    {
        if (_data is null) return;
        var mine = message.AuthorId == _data.Me.Id;

        if (message.ChannelId == Selected?.Id)
        {
            Messages.Add(new MessageVm(message, _data));
            MessagesChanged?.Invoke();
            if (IsActive || mine) return;
        }

        if (mine) return;
        var channel = Channels.FirstOrDefault(c => c.Id == message.ChannelId);
        if (channel is null) return;
        channel.Unread++;
        UnreadChanged?.Invoke();
    }

    public void OnMessageUpdated(ChatMessage message) =>
        Messages.FirstOrDefault(m => m.Id == message.Id)?.RefreshAll();

    public void OnTyping(string channelId, string? memberId)
    {
        if (channelId != Selected?.Id) return;
        _typingMemberId = memberId;
        IsTyping = memberId is not null;
        OnPropertyChanged(nameof(TypingText));
    }

    public void Refresh()
    {
        foreach (var message in Messages) message.RefreshAll();
        OnPropertyChanged(nameof(TypingText));
    }

    internal void SelectChannel(ChannelVm channel)
    {
        if (_data is null) return;
        if (Selected is not null) Selected.IsSelected = false;
        Selected = channel;
        channel.IsSelected = true;
        channel.Unread = 0;
        OnTyping(channel.Id, null);

        Messages.Clear();
        foreach (var message in _data.Messages.Where(m => m.ChannelId == channel.Id).OrderBy(m => m.SentAt))
            Messages.Add(new MessageVm(message, _data));

        UnreadChanged?.Invoke();
        MessagesChanged?.Invoke();
    }

    [RelayCommand]
    private void Send()
    {
        var text = Draft.Trim();
        if (text.Length == 0 || Selected is null) return;
        Draft = "";
        _ = _sync.Run(_cloud.SendMessageAsync(Selected.Id, text));
    }
}

public partial class ChannelVm : ViewModelBase
{
    private readonly ChatViewModel _owner;

    public ChannelVm(ChatChannel channel, ChatViewModel owner)
    {
        Id = channel.Id;
        Name = "# " + channel.Name;
        _owner = owner;
    }

    public string Id { get; }
    public string Name { get; }

    [ObservableProperty]
    public partial bool IsSelected { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasUnread))]
    public partial int Unread { get; set; }

    public bool HasUnread => Unread > 0;

    [RelayCommand]
    private void Select() => _owner.SelectChannel(this);
}

public class MessageVm : ViewModelBase
{
    private readonly ChatMessage _message;
    private readonly ClubData _data;

    public MessageVm(ChatMessage message, ClubData data)
    {
        _message = message;
        _data = data;
        var author = message.AuthorId is null ? null : data.Member(message.AuthorId);
        AuthorName = author?.Name ?? "";
        Initials = author?.Initials ?? "";
        AvatarBrush = Palette.Avatar(author?.ColorIndex ?? 0);
    }

    public string Id => _message.Id;
    public string AuthorName { get; }
    public string Initials { get; }
    public IBrush AvatarBrush { get; }

    public bool IsSystem => _message.AuthorId is null;
    public bool IsMine => _message.AuthorId == _data.Me.Id;
    public bool IsOther => !IsSystem && !IsMine;

    public string TimeText => Loc.Time(_message.SentAt);
    public string StateText => $"{Loc.T(_message.Pending ? "Sending" : "Delivered")} · {TimeText}";

    public string Text => _message.SystemKey is { } key
        ? Loc.F(key, _message.SystemArgs.Select(a => (object)(a.StartsWith('@') ? Loc.T(a[1..]) : a)).ToArray())
        : _message.Text;
}
