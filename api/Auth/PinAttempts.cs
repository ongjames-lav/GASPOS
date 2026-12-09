using System.Collections.Concurrent;

namespace IlawAtbp.Api;

public readonly record struct AttemptOutcome(int Remaining, TimeSpan? LockedFor);

/// <summary>
/// Tracks failed PIN entries per branch and device so the sign-in screen can show a real
/// "attempts remaining" count and lock the keypad briefly.
///
/// In-process only: a second API instance would keep its own counts. That is acceptable
/// for a single-showroom dev baseline, and the login rate limiter is the backstop.
/// </summary>
public sealed class PinAttempts
{
    public static string Key(int branchId, string device) => $"{Tenant.Current}|{branchId}:{device}";

    /// <summary>The branch-wide bound's key: branch ids repeat between businesses, so the business is part of it.</summary>
    static string Branch(int branchId) => $"{Tenant.Current}|{branchId}";

    public const int MaxAttempts = 5;
    static readonly TimeSpan Lockout = TimeSpan.FromMinutes(2);

    readonly ConcurrentDictionary<string, State> _state = new();

    sealed class State
    {
        public int Count;
        public DateTime? LockedUntilUtc;
    }

    /// <summary>Returns the lockout in force, or null when the terminal may try again.</summary>
    public TimeSpan? LockedFor(string key, DateTime nowUtc)
    {
        if (!_state.TryGetValue(key, out var state) || state.LockedUntilUtc is not { } until)
            return null;

        if (until <= nowUtc)
            return null;

        return until - nowUtc;
    }

    public AttemptOutcome RegisterFailure(string key, DateTime nowUtc)
    {
        var state = _state.GetOrAdd(key, _ => new State());

        lock (state)
        {
            // A lapsed lockout starts a fresh count.
            if (state.LockedUntilUtc is { } until && until <= nowUtc)
            {
                state.Count = 0;
                state.LockedUntilUtc = null;
            }

            state.Count++;

            if (state.Count >= MaxAttempts)
            {
                state.LockedUntilUtc = nowUtc + Lockout;
                return new AttemptOutcome(0, Lockout);
            }

            return new AttemptOutcome(MaxAttempts - state.Count, null);
        }
    }

    // Branch-wide bound: the device id is client-chosen, so rotating it must not mint fresh attempts.
    public const int BranchMaxFailures = 20;
    static readonly TimeSpan BranchWindow = TimeSpan.FromMinutes(10);
    readonly Dictionary<string, List<DateTime>> _branchFailures = new();
    readonly Dictionary<string, DateTime> _branchLocked = new();

    /// <summary>Lockout in force for this device or, failing that, the whole branch (the longer wins).</summary>
    public TimeSpan? LockedFor(int branchId, string device, DateTime nowUtc)
    {
        var d = LockedFor(Key(branchId, device), nowUtc);
        TimeSpan? b = null;
        lock (_branchFailures)
            if (_branchLocked.TryGetValue(Branch(branchId), out var until) && until > nowUtc)
                b = until - nowUtc;
        return d is { } dd && (b is not { } bb || dd > bb) ? dd : b;
    }

    /// <summary>Counts a bad PIN against the device and the branch (20 in 10 minutes locks the branch for 2).</summary>
    public AttemptOutcome RegisterFailure(int branchId, string device, DateTime nowUtc)
    {
        var outcome = RegisterFailure(Key(branchId, device), nowUtc);
        lock (_branchFailures)
        {
            if (!_branchFailures.TryGetValue(Branch(branchId), out var list))
                _branchFailures[Branch(branchId)] = list = new();
            list.RemoveAll(t => t <= nowUtc - BranchWindow);
            list.Add(nowUtc);
            if (list.Count >= BranchMaxFailures)
            {
                _branchLocked[Branch(branchId)] = nowUtc + Lockout;
                list.Clear();
                return new AttemptOutcome(0, Lockout);
            }
        }
        return outcome;
    }

    /// <summary>A success clears only the device; it must not wipe the branch window.</summary>
    public void Reset(int branchId, string device) => Reset(Key(branchId, device));

    public void Reset(string key) => _state.TryRemove(key, out _);
}
