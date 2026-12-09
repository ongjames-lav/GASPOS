using IlawAtbp.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace IlawAtbp.Api;

/// <summary>
/// Loyalty points. A customer earns one point per <see cref="BusinessSettings.SpendPerPoint"/> paid in money (not in
/// points), and spends them as a tender worth <see cref="BusinessSettings.PointValue"/> each. The balance is the sum of
/// <see cref="PointsEntry"/> rows.
/// </summary>
public static class Points
{
    /// <summary>Whole points only: ₱250 at ₱100 a point earns 2.</summary>
    public static int Earned(decimal paidInMoney, decimal spendPerPoint) =>
        spendPerPoint <= 0m || paidInMoney <= 0m ? 0 : (int)Math.Floor(paidInMoney / spendPerPoint);

    /// <summary>The points an amount costs, or null when it is not a whole number of points.</summary>
    public static int? ForAmount(decimal amount, decimal pointValue)
    {
        if (pointValue <= 0m) return null;
        var points = amount / pointValue;
        return points == Math.Floor(points) ? (int)points : null;
    }

    /// <summary>
    /// The points a return moves: it takes back the share of what the sale earned, and gives back the share of
    /// the points it was paid with when the refund goes to the original method. Negative = taken from the customer.
    /// </summary>
    public static int OnReturn(int earned, int paidWithPoints, decimal refundShare, bool refundToOriginal)
    {
        var share = Math.Clamp(refundShare, 0m, 1m);
        var takeBack = (int)Math.Round(earned * share, MidpointRounding.AwayFromZero);
        var giveBack = refundToOriginal ? (int)Math.Round(paidWithPoints * share, MidpointRounding.AwayFromZero) : 0;
        return giveBack - takeBack;
    }

    public static async Task<int> BalanceAsync(AppDb db, int customerId, CancellationToken ct) =>
        await db.PointsEntries.Where(e => e.CustomerId == customerId).SumAsync(e => (int?)e.Points, ct) ?? 0;
}
