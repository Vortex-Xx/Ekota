using System.Collections.Concurrent;
using Ekota.Core.Contracts;
using Microsoft.AspNetCore.SignalR;

namespace Ekota.Api.Services;

/// <summary>SignalR hub at <see cref="LiveEvents.HubPath"/>. Server-to-client only.</summary>
public sealed class LiveHub : Hub;

/// <summary>Pushes the three frozen live events to the dashboard and the phone simulator.</summary>
public sealed class LiveFeed(IHubContext<LiveHub> hub)
{
    public Task BucketUpdatedAsync(BucketView view) => hub.Clients.All.SendAsync(LiveEvents.BucketUpdated, view);
    public Task CaseOpenedAsync(CaseView view) => hub.Clients.All.SendAsync(LiveEvents.CaseOpened, view);
    public Task OutboundAsync(OutboundView view) => hub.Clients.All.SendAsync(LiveEvents.Outbound, view);
}

/// <summary>
/// The last few hundred outgoing messages, for the demo view. Deliberately in memory, not a database
/// table: a persisted (recipient, "Ref 7Q2K") log would link phones to buckets before they open.
/// </summary>
public sealed class OutboxLog
{
    private const int Capacity = 300;
    private readonly ConcurrentQueue<OutboundView> _items = new();

    public void Add(OutboundView view)
    {
        _items.Enqueue(view);
        while (_items.Count > Capacity && _items.TryDequeue(out _)) { }
    }

    public IReadOnlyList<OutboundView> Recent(int max = 100) =>
        _items.Reverse().Take(max).ToList();

    public IReadOnlyList<OutboundView> For(string to, DateTimeOffset since) =>
        _items.Where(v => v.To == to && v.CreatedAt >= since).ToList();

    public void Clear() => _items.Clear();
}
