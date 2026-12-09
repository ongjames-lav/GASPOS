using IlawAtbp.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace IlawAtbp.Api;

/// <summary>
/// The running VOID and CANCEL numbers the BIR e-journal and reports list (RMO 24-2023), per branch and 9 digits like the
/// invoice number. A number goes to a ticket the moment it is voided or cancelled and never twice.
/// </summary>
public static class BirNumbers
{
    /// <summary>A ticket cancelled at the counter after it was sent (kind "void"), or a draft/held order/quote cancelled before that ("cancel").</summary>
    public static async Task AssignAsync(AppDb db, Order order, string kind, CancellationToken ct)
    {
        if (kind == "void" ? order.VoidNo is not null : order.CancelNo is not null) return;

        var branch = await db.Branches.SingleAsync(b => b.Id == order.BranchId, ct);
        var key = $"{kind}:{branch.Id}";
        // The counter row first, so taking a number never has to save the order half-way (same as Invoices.IssueAsync).
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"IF NOT EXISTS (SELECT 1 FROM Counters WHERE [Key] = {key}) INSERT INTO Counters ([Key], [Value]) VALUES ({key}, 0)", ct);

        var (number, wrapped) = InvoiceNumber.Resolve(await db.NextValueAsync(key, ct));
        if (wrapped)
        {
            await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE Counters SET [Value] = 1 WHERE [Key] = {key}", ct);
            if (kind == "void") branch.VoidReset++; else branch.CancelReset++;
        }

        if (kind == "void") (order.VoidNo, order.VoidReset) = (number, branch.VoidReset);
        else (order.CancelNo, order.CancelReset) = (number, branch.CancelReset);
    }
}
