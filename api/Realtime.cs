using System.Collections.Concurrent;
using System.Threading.Channels;
using IlawAtbp.Api.Data;
using IlawAtbp.Api.Endpoints;

namespace IlawAtbp.Api;

/// <summary>
/// Fan-out for the two things a live screen cares about: the counter queue at a branch,
/// and a single order that its associate is watching. Every listener holds one open
/// response stream; a dispatch, tender, void or cancel writes a line to the streams that
/// asked for it, and the client re-reads state it already knows how to render.
///
/// Deliberately in-process: one API, one showroom. If this is ever scaled out, this class
/// becomes a backplane (Redis pub/sub, SQL Service Broker) rather than a list in memory —
/// the endpoints and the browser never need to know.
/// </summary>
public sealed class QueueSignals
{
    /// <summary>One line on the wire: the SSE event name and its data.</summary>
    public readonly record struct Signal(string Event, string Data);

    public sealed record Subscription(int BranchId, int? AssociateId, bool Counter, Guid Id, ChannelReader<Signal> Events, bool Stockroom = false, bool Transfers = false, bool Sessions = false, string TenantKey = "");

    // Keyed by business and branch: every business has its own branch 1.
    readonly ConcurrentDictionary<(string Tenant, int Branch), ConcurrentDictionary<Guid, (Subscription Owner, Channel<Signal> Channel)>> branches = new();

    /// <summary>
    /// Opens a listener. <paramref name="counter"/> streams hear about the whole branch
    /// queue; the others hear only about orders belonging to <paramref name="associateId"/>.
    /// </summary>
    public Subscription Subscribe(int branchId, int? associateId, bool counter, bool stockroom = false, bool transfers = false, bool sessions = false, string? tenant = null)
    {
        var id = Guid.NewGuid();
        var channel = Channel.CreateUnbounded<Signal>(new UnboundedChannelOptions
        {
            SingleReader = true,
            SingleWriter = false,
        });

        var key = tenant ?? Tenant.Current;
        var subscription = new Subscription(branchId, associateId, counter, id, channel.Reader, stockroom, transfers, sessions, key);
        branches.GetOrAdd((key, branchId), _ => new()).TryAdd(id, (subscription, channel));

        return subscription;
    }

    public void Unsubscribe(Subscription subscription)
    {
        if (branches.TryGetValue((subscription.TenantKey, subscription.BranchId), out var subscribers)
            && subscribers.TryRemove(subscription.Id, out var entry))
        {
            entry.Channel.Writer.TryComplete();
        }
    }

    /// <summary>Tells the Sessions page of this business that someone signed in or out.</summary>
    public void SessionsChanged()
    {
        FanOut(0, (subscription) => subscription.Sessions, new Signal("sessions", ""));
    }

    /// <summary>Tells every till at the branch to re-read the queue. Never throws, never blocks.</summary>
    public void QueueChanged(int branchId, string reason)
    {
        FanOut(branchId, (subscription) => subscription.Counter, new Signal("queue", reason));
    }

    /// <summary>Tells every stock room screen at the branch to re-read what is to prepare: a new order, a pick, a void, stock that arrived.</summary>
    public void StockroomChanged(int branchId, string reason)
    {
        FanOut(branchId, (subscription) => subscription.Stockroom, new Signal("stockroom", reason));
    }

    /// <summary>Tells both branches of a stock transfer that its status changed: a sent, out-for-delivery, received or cancelled transfer.</summary>
    public void TransferChanged(int fromBranchId, int toBranchId, string reason)
    {
        FanOut(fromBranchId, (subscription) => subscription.Transfers, new Signal("transfer", reason));
        if (toBranchId != fromBranchId) FanOut(toBranchId, (subscription) => subscription.Transfers, new Signal("transfer", reason));
    }

    /// <summary>Tells the associate who owns the order that it moved — paid, voided, reopened.</summary>
    public void OrderChanged(int branchId, int associateId, string number)
    {
        FanOut(branchId, (subscription) => subscription.AssociateId == associateId, new Signal("order", number));
    }

    /// <summary>Tells the counter and the associate who owns the order that the stock room has picked all of it: it is ready.</summary>
    public void OrderReady(int branchId, int associateId, string number)
    {
        FanOut(branchId, (subscription) => subscription.Counter || subscription.AssociateId == associateId, new Signal("ready", number));
    }

    /// <summary>Tells every till at the branch which ticket is now open for tender.</summary>
    public void TillSelectionChanged(int branchId, string? orderNumber)
    {
        FanOut(branchId, (subscription) => subscription.Counter, new Signal("till-selection", orderNumber ?? ""));
    }

    /// <summary>Tells a branch of another business that one of its transfers changed (a transfer between businesses).</summary>
    public void TransferChangedAt(string tenantKey, int branchId, string reason)
    {
        FanOut(tenantKey, branchId, (subscription) => subscription.Transfers, new Signal("transfer", reason));
    }

    void FanOut(int branchId, Func<Subscription, bool> audience, Signal signal) => FanOut(Tenant.Current, branchId, audience, signal);

    void FanOut(string tenantKey, int branchId, Func<Subscription, bool> audience, Signal signal)
    {
        if (!branches.TryGetValue((tenantKey, branchId), out var subscribers))
            return;

        foreach (var (subscription, channel) in subscribers.Values)
        {
            if (audience(subscription))
                channel.Writer.TryWrite(signal);
        }
    }

    /// <summary>
    /// Holds the response open and writes one SSE frame per signal, with a keep-alive every
    /// twenty seconds so proxies and sleeping radios do not treat an idle stream as dead.
    /// Returns when the client goes away.
    /// </summary>
    public static async Task StreamAsync(HttpContext http, Subscription subscription, CancellationToken ct)
    {
        var employee = http.User.AssociateId();
        var checkAfter = DateTimeOffset.UtcNow;
        http.Response.ContentType = "text/event-stream";
        http.Response.Headers.CacheControl = "no-cache";
        http.Response.Headers["X-Accel-Buffering"] = "no";

        try
        {
            // Reconnect inside two seconds rather than the browser's five-second default:
            // a restart or a sleeping tablet should cost a blink, not a wait.
            await http.Response.WriteAsync("retry: 2000\n: stream open\n\n", ct);
            await http.Response.Body.FlushAsync(ct);

            // One wait on the channel, re-used until it completes — a heartbeat must not
            // leave a fresh waiter behind every twenty seconds.
            var waiting = subscription.Events.WaitToReadAsync(ct).AsTask();
            using var heartbeat = new PeriodicTimer(TimeSpan.FromSeconds(20));
            var beat = heartbeat.WaitForNextTickAsync(ct).AsTask();

            while (!ct.IsCancellationRequested)
            {
                var ready = await Task.WhenAny(waiting, beat);
                if (employee is { } id && DateTimeOffset.UtcNow >= checkAfter)
                {
                    if (!await Licenses.AllowsAsync(http.RequestServices.GetRequiredService<AppDb>(), id, ct)) break;
                    checkAfter = DateTimeOffset.UtcNow.AddSeconds(20);
                }
                if (ready == waiting)
                {
                    if (!await waiting) break;

                    while (subscription.Events.TryRead(out var signal))
                        await http.Response.WriteAsync($"event: {signal.Event}\ndata: {signal.Data}\n\n", ct);

                    waiting = subscription.Events.WaitToReadAsync(ct).AsTask();
                }
                else
                {
                    await http.Response.WriteAsync(": keep-alive\n\n", ct);
                    beat = heartbeat.WaitForNextTickAsync(ct).AsTask();
                }

                await http.Response.Body.FlushAsync(ct);
            }
        }
        catch (OperationCanceledException)
        {
            // The tablet was closed, reloaded or signed out; nothing to report.
        }
    }
}
