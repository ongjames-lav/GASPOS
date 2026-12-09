using System.Security.Claims;
using IlawAtbp.Api.Data;
using IlawAtbp.Api.Security;
using Microsoft.EntityFrameworkCore;

namespace IlawAtbp.Api.Endpoints;

/// <summary>
/// Stock transfers between branches, and (separate-businesses mode) between businesses. The sender builds a draft and sends it (the stock
/// leaves its shelf at once), marks it out for delivery, and the receiving branch confirms what arrived (the stock joins its shelf).
/// Both sides see every status change. Between businesses each database keeps its own copy of the transfer and the server keeps the two in
/// step; products are matched by SKU. An internal document only: it is not an invoice or a BIR receipt.
/// </summary>
public static class TransferEndpoints
{
    internal sealed record TransferLineInput(int ProductId, string? Options, int Quantity);
    internal sealed record TransferSaveRequest(int ToBranchId, string? Reference, string? Notes, IReadOnlyList<TransferLineInput>? Lines, string? ToBusiness = null);
    internal sealed record TransferReceiveLine(int LineId, int Received, string? Reason);
    internal sealed record TransferReceiveRequest(IReadOnlyList<TransferReceiveLine>? Lines);
    internal sealed record TransferCancelRequest(string? Reason);

    internal sealed record TransferRowDto(int Id, string Number, string From, string To, int? FromBranchId, int? ToBranchId, string Status, int Lines, int Units,
        DateTime CreatedAt, DateTime? SentAt, DateTime? DispatchedAt, DateTime? ReceivedAt, string Direction, int AgeDays, string? Business = null, string? BusinessCode = null, int? BusinessBranchId = null);

    internal sealed record TransferLineDto(int Id, int ProductId, string Sku, string Name, string Options, string Label, int Sent, int? Received, string? Reason);

    internal sealed record TransferDetailDto(TransferRowDto Row, string? Reference, string? Notes, string CreatedBy, string? SentBy, string? DispatchedBy, string? ReceivedBy,
        string? CancelReason, IReadOnlyList<TransferLineDto> Lines, bool CanEdit, bool CanSend, bool CanDispatch, bool CanReceive, bool CanCancel);

    internal sealed record TransferStockChoice(string Variant, string Label, int Quantity);
    internal sealed record TransferProductChoice(int Id, string Sku, string Name, string Category, IReadOnlyList<TransferStockChoice> Stock);

    internal sealed record Counterpart(string Code, string Name, int BranchId, string BranchName);
    internal sealed record BranchChoice(int Id, string Name);
    internal sealed record BusinessChoice(string Code, string Name, IReadOnlyList<BranchChoice> Branches);

    static bool Moving(TransferStatus s) => s is TransferStatus.Sent or TransferStatus.OutForDelivery;

    /// <summary>Drafts, and cancelled drafts, belong to the sending branch alone.</summary>
    static bool Visible(StockTransfer t, int branchId) =>
        t.FromBranchId == branchId || (t.ToBranchId == branchId && t.Status != TransferStatus.Draft && !(t.Status == TransferStatus.Cancelled && t.SentAt is null));

    static IQueryable<StockTransfer> WithAll(AppDb db) =>
        db.StockTransfers.Include(t => t.From).Include(t => t.To).Include(t => t.Lines).ThenInclude(l => l.Product)
            .Include(t => t.CreatedBy).Include(t => t.SentBy).Include(t => t.DispatchedBy).Include(t => t.ReceivedBy);

    /// <summary>The other business's side, as a person reads it: "Business › Branch".</summary>
    static string Elsewhere(StockTransfer t) => $"{t.CounterpartyName} › {t.CounterpartyBranch}";

    static TransferRowDto ToRow(StockTransfer t, int branchId, DateTime now) => new(
        t.Id, t.Number, t.From?.Name ?? Elsewhere(t), t.To?.Name ?? Elsewhere(t), t.FromBranchId, t.ToBranchId, t.Status.ToString(), t.Lines.Count, t.Lines.Sum(l => l.SentQty),
        t.CreatedAt, t.SentAt, t.DispatchedAt, t.ReceivedAt, t.FromBranchId == branchId ? "out" : "in", (int)(now - (t.SentAt ?? t.CreatedAt)).TotalDays,
        t.Counterparty is null ? null : t.CounterpartyName, t.Counterparty, t.CounterpartyBranchId);

    static TransferDetailDto ToDetail(StockTransfer t, int branchId, bool canSend, bool canReceive, DateTime now)
    {
        var mine = t.FromBranchId == branchId;
        // Between businesses the people on the other side are not associates here, so their name was kept as text.
        var theirs = t.Counterparty is not null && !mine ? t.CounterpartyUser : null;
        var receiver = t.ReceivedBy?.Name ?? (t.Counterparty is not null && mine && t.Status == TransferStatus.Received ? t.CounterpartyUser : null);
        return new TransferDetailDto(ToRow(t, branchId, now), t.Reference, t.Notes, t.CreatedBy?.Name ?? theirs ?? "", t.SentBy?.Name ?? (t.SentAt is null ? null : theirs),
            t.DispatchedBy?.Name ?? (t.DispatchedAt is null ? null : theirs), receiver, t.CancelReason,
            t.Lines.OrderBy(l => l.Id).Select(l => new TransferLineDto(l.Id, l.ProductId, l.Product?.Sku ?? "", l.Product?.Name ?? l.Name, l.Options,
                string.Join(" • ", Catalogue.Decode(l.Options).Select(c => c.Value)), l.SentQty, l.ReceivedQty, l.Reason)).ToList(),
            mine && canSend && t.Status == TransferStatus.Draft, mine && canSend && t.Status == TransferStatus.Draft,
            mine && canSend && t.Status == TransferStatus.Sent, !mine && canReceive && t.Status == TransferStatus.OutForDelivery,
            mine && canSend && (t.Status == TransferStatus.Draft || Moving(t.Status)));
    }

    static IResult Bad(string text, int status = StatusCodes.Status400BadRequest) => Results.Problem(text, statusCode: status);

    /// <summary>Checks and tidies the lines of a draft: products exist, quantities are whole and positive, duplicates are added together.</summary>
    static async Task<(List<StockTransferLine>? Lines, IResult? Error)> BuildLines(AppDb db, IReadOnlyList<TransferLineInput>? input, CancellationToken ct)
    {
        if (input is null || input.Count == 0) return (null, Bad("Add at least one item to transfer."));
        if (input.Any(l => l.Quantity is < 1 or > 100_000)) return (null, Bad("Each quantity must be between 1 and 100,000."));

        var merged = input.GroupBy(l => (l.ProductId, Options: l.Options?.Trim() ?? "")).Select(g => (g.Key.ProductId, g.Key.Options, Quantity: g.Sum(l => l.Quantity))).ToList();
        var ids = merged.Select(m => m.ProductId).Distinct().ToList();
        var products = await db.Products.AsNoTracking().Where(p => ids.Contains(p.Id) && p.IsActive).ToDictionaryAsync(p => p.Id, ct);
        if (merged.Any(m => !products.ContainsKey(m.ProductId))) return (null, Bad("One of the products is unknown or no longer sold."));

        return (merged.Select(m => new StockTransferLine
        {
            ProductId = m.ProductId, Options = m.Options, SentQty = m.Quantity, Name = Catalogue.NameWith(products[m.ProductId].Name, m.Options),
        }).ToList(), null);
    }

    // ---------------------------------------------------------------- between businesses

    /// <summary>Opens another open business's database, explicitly (never as one of its users). Null with an answer when it cannot be used.</summary>
    static async Task<(AppDb? Db, TenantInfo? Tenant, IResult? Error)> OpenOther(TenantRegistry registry, string? code, CancellationToken ct)
    {
        if (!registry.Multi || string.IsNullOrWhiteSpace(code) || string.Equals(code, Tenant.Current, StringComparison.OrdinalIgnoreCase))
            return (null, null, Bad("Choose another business to send to."));
        var tenant = await registry.FindAsync(code.Trim(), ct);
        if (tenant is null || !tenant.IsActive) return (null, null, Bad("That business is not open."));
        try
        {
            await registry.EnsureReadyAsync(tenant, ct);
            return (registry.Open(tenant), tenant, null);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return (null, null, Bad("That business could not be reached just now. Try again in a moment.", StatusCodes.Status503ServiceUnavailable));
        }
    }

    static async Task<string> BusinessNameAsync(AppDb db, string fallback, CancellationToken ct)
    {
        var name = (await BusinessSettings.Load(db, ct)).BusinessName;
        return string.IsNullOrWhiteSpace(name) ? fallback : name;
    }

    /// <summary>The business and branch a draft goes to, checked in that business's own database.</summary>
    static async Task<(Counterpart? Party, IResult? Error)> ResolveAsync(TransferSaveRequest req, TenantRegistry registry, CancellationToken ct)
    {
        var (other, tenant, error) = await OpenOther(registry, req.ToBusiness, ct);
        if (error is not null) return (null, error);
        await using var theirs = other!;
        var branch = await theirs.Branches.AsNoTracking().Where(b => b.Id == req.ToBranchId && b.IsActive).Select(b => new { b.Id, b.Name }).FirstOrDefaultAsync(ct);
        if (branch is null) return (null, Bad("Choose the branch the stock goes to."));
        return (new Counterpart(tenant!.Code, await BusinessNameAsync(theirs, tenant.Name, ct), branch.Id, branch.Name), null);
    }

    /// <summary>Writes what the receiving business counted onto the sending business's row.</summary>
    static void ApplyReceived(StockTransfer sender, StockTransfer received, string? receiverName)
    {
        sender.Status = TransferStatus.Received;
        sender.ReceivedAt = received.ReceivedAt;
        sender.CounterpartyUser = receiverName;
        foreach (var (mine, theirs) in sender.Lines.OrderBy(l => l.Id).Zip(received.Lines.OrderBy(l => l.Id)))
        {
            mine.ReceivedQty = theirs.ReceivedQty;
            mine.Reason = theirs.Reason;
        }
    }

    /// <summary>
    /// A cross-business receive tells the sender's database straight away; if that database was out of reach the sender's row is still
    /// "in transit", so reading the transfers brings it in step from the receiver's copy. Never fails the read.
    /// </summary>
    static async Task ReconcileAsync(AppDb db, TenantRegistry registry, int branchId, CancellationToken ct)
    {
        try
        {
            var stale = await db.StockTransfers.Include(t => t.Lines)
                .Where(t => t.Counterparty != null && t.FromBranchId == branchId && (t.Status == TransferStatus.Sent || t.Status == TransferStatus.OutForDelivery))
                .Take(20).ToListAsync(ct);
            foreach (var group in stale.GroupBy(t => t.Counterparty!))
            {
                var (other, _, error) = await OpenOther(registry, group.Key, ct);
                if (error is not null) continue;
                await using var theirs = other!;
                foreach (var t in group)
                {
                    var copy = await theirs.StockTransfers.AsNoTracking().Include(x => x.Lines).Include(x => x.ReceivedBy)
                        .SingleOrDefaultAsync(x => x.Id == t.RemoteId && x.Number == t.Number, ct);
                    if (copy is { Status: TransferStatus.Received }) ApplyReceived(t, copy, copy.ReceivedBy?.Name);
                }
            }
            if (db.ChangeTracker.HasChanges()) await db.SaveChangesAsync(ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // The other business is unreachable; the next read tries again.
        }
    }

    public static void MapTransferEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/transfers");

        // The signed-in person, refused unless they may send or receive.
        static Task<(Associate? Me, IResult? Error)> Either(AppDb db, ClaimsPrincipal user, CancellationToken ct) =>
            Authz.RequireAsync(db, user, ct, Perm.TransferSend, Perm.TransferReceive);

        group.MapGet("", async (string? box, AppDb db, TenantRegistry registry, ClaimsPrincipal user, CancellationToken ct) =>
        {
            var (me, error) = await Either(db, user, ct);
            if (error is not null) return error;
            var branch = me!.BranchId;
            await ReconcileAsync(db, registry, branch, ct);

            var query = WithAll(db).AsNoTracking().Where(t => t.FromBranchId == branch || (t.ToBranchId == branch && t.Status != TransferStatus.Draft
                && !(t.Status == TransferStatus.Cancelled && t.SentAt == null)));
            if (box == "out") query = query.Where(t => t.FromBranchId == branch);
            else if (box == "in") query = query.Where(t => t.ToBranchId == branch);

            var rows = await query.OrderByDescending(t => t.CreatedAt).Take(200).ToListAsync(ct);
            var now = DateTime.UtcNow;
            return Results.Ok(rows.Select(t => ToRow(t, branch, now)).ToList());
        });

        // How many are on their way, for the side panel's badge.
        group.MapGet("/count", async (AppDb db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            var (me, error) = await Either(db, user, ct);
            if (error is not null) return error;
            var branch = me!.BranchId;
            return Results.Ok(new
            {
                incoming = await db.StockTransfers.CountAsync(t => t.ToBranchId == branch && (t.Status == TransferStatus.Sent || t.Status == TransferStatus.OutForDelivery), ct),
                outgoing = await db.StockTransfers.CountAsync(t => t.FromBranchId == branch && (t.Status == TransferStatus.Sent || t.Status == TransferStatus.OutForDelivery), ct),
            });
        });

        // The branches to send to, and the products with this branch's stock rows, for building a transfer.
        group.MapGet("/branches", async (AppDb db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            var (me, error) = await Authz.RequireAsync(db, user, ct, Perm.TransferSend);
            if (error is not null) return error;
            return Results.Ok(await db.Branches.AsNoTracking().Where(b => b.Id != me!.BranchId).OrderBy(b => b.Name).Select(b => new { b.Id, b.Name }).ToListAsync(ct));
        });

        // Separate-businesses mode: the other open businesses and their branches. Empty in single mode.
        group.MapGet("/businesses", async (AppDb db, TenantRegistry registry, ClaimsPrincipal user, CancellationToken ct) =>
        {
            var (_, error) = await Authz.RequireAsync(db, user, ct, Perm.TransferSend);
            if (error is not null) return error;
            var found = new List<BusinessChoice>();
            if (!registry.Multi) return Results.Ok(found);
            foreach (var tenant in await registry.AllAsync(ct))
            {
                if (!tenant.IsActive || string.Equals(tenant.Code, Tenant.Current, StringComparison.OrdinalIgnoreCase)) continue;
                try
                {
                    await registry.EnsureReadyAsync(tenant, ct);
                    await using var theirs = registry.Open(tenant);
                    var branches = await theirs.Branches.AsNoTracking().Where(b => b.IsActive).OrderBy(b => b.Name).Select(b => new BranchChoice(b.Id, b.Name)).ToListAsync(ct);
                    if (branches.Count > 0) found.Add(new BusinessChoice(tenant.Code, await BusinessNameAsync(theirs, tenant.Name, ct), branches));
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    // One business out of reach must not hide the others.
                }
            }
            return Results.Ok(found.OrderBy(b => b.Name).ToList());
        });

        group.MapGet("/stock", async (string? q, AppDb db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            var (me, error) = await Authz.RequireAsync(db, user, ct, Perm.TransferSend);
            if (error is not null) return error;
            var query = db.Products.AsNoTracking().Where(p => p.IsActive);
            foreach (var word in (q ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Take(4))
                query = query.Where(p => p.Name.Contains(word) || p.Sku.Contains(word) || p.Barcode.Contains(word) || p.Category.Contains(word));

            var products = await query.OrderBy(p => p.Name).Take(12)
                .Select(p => new { p.Id, p.Sku, p.Name, p.Category, Stock = p.Inventory.Where(i => i.BranchId == me!.BranchId).Select(i => new { i.Variant, i.Quantity }).ToList() })
                .ToListAsync(ct);
            return Results.Ok(products.Select(p => new TransferProductChoice(p.Id, p.Sku, p.Name, p.Category,
                p.Stock.OrderBy(s => s.Variant).Select(s => new TransferStockChoice(s.Variant, string.Join(" • ", Catalogue.Decode(s.Variant).Select(c => c.Value)), s.Quantity)).ToList())).ToList());
        });

        // The QR on a transfer slip carries its number: scanning (or typing) it opens that transfer, which cannot be mistyped into another.
        group.MapGet("/find", async (string number, AppDb db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            var (me, error) = await Either(db, user, ct);
            if (error is not null) return error;
            var wanted = number.Trim().ToUpperInvariant();
            var t = await db.StockTransfers.AsNoTracking().SingleOrDefaultAsync(x => x.Number == wanted, ct);
            return t is null || !Visible(t, me!.BranchId) ? Results.NotFound() : Results.Ok(new { t.Id, t.Number });
        });

        group.MapGet("/{id:int}", async (int id, AppDb db, TenantRegistry registry, ClaimsPrincipal user, CancellationToken ct) =>
        {
            var (me, error) = await Either(db, user, ct);
            if (error is not null) return error;
            await ReconcileAsync(db, registry, me!.BranchId, ct);
            var t = await WithAll(db).AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ct);
            if (t is null || !Visible(t, me!.BranchId)) return Results.NotFound();
            return Results.Ok(ToDetail(t, me.BranchId, await Authz.HasAsync(db, user, Perm.TransferSend, ct), await Authz.HasAsync(db, user, Perm.TransferReceive, ct), DateTime.UtcNow));
        });

        group.MapPost("", async (TransferSaveRequest req, AppDb db, TenantRegistry registry, QueueSignals signals, ClaimsPrincipal user, CancellationToken ct) =>
        {
            var (me, error) = await Authz.RequireAsync(db, user, ct, Perm.TransferSend);
            if (error is not null) return error;
            Counterpart? party = null;
            if (!string.IsNullOrWhiteSpace(req.ToBusiness))
            {
                var (resolved, problem0) = await ResolveAsync(req, registry, ct);
                if (problem0 is not null) return problem0;
                party = resolved;
            }
            else if (req.ToBranchId == me!.BranchId || !await db.Branches.AnyAsync(b => b.Id == req.ToBranchId, ct)) return Bad("Choose the branch the stock goes to.");
            if (req.Reference?.Trim().Length > 60 || req.Notes?.Trim().Length > 300) return Bad("The reference is at most 60 characters and the notes 300.");
            var (lines, problem) = await BuildLines(db, req.Lines, ct);
            if (problem is not null) return problem;

            var branch = await db.Branches.AsNoTracking().SingleAsync(b => b.Id == me!.BranchId, ct);
            // Between businesses the number comes from one counter per business and carries the business code, so it is unique in both databases.
            var key = party is null ? $"tr:{me!.BranchId}" : "trx";
            await db.Database.ExecuteSqlInterpolatedAsync($"IF NOT EXISTS (SELECT 1 FROM Counters WHERE [Key] = {key}) INSERT INTO Counters ([Key], [Value]) VALUES ({key}, 0)", ct);
            var no = (int)await db.NextValueAsync(key, ct);

            var transfer = new StockTransfer
            {
                No = no, Number = party is null ? $"TR-{branch.Code}-{no:D5}" : $"TX-{Tenant.Current.ToUpperInvariant()}-{no:D5}", FromBranchId = me!.BranchId,
                ToBranchId = party is null ? req.ToBranchId : null, Status = TransferStatus.Draft,
                Counterparty = party?.Code, CounterpartyName = party?.Name, CounterpartyBranch = party?.BranchName, CounterpartyBranchId = party?.BranchId,
                CreatedById = me.Id, CreatedAt = DateTime.UtcNow, Reference = string.IsNullOrWhiteSpace(req.Reference) ? null : req.Reference.Trim(),
                Notes = string.IsNullOrWhiteSpace(req.Notes) ? null : req.Notes.Trim(), Lines = lines!,
            };
            db.StockTransfers.Add(transfer);
            AuditLog.Add(db, user, "TransferCreated", "StockTransfer", transfer.Number, null, new { req.ToBranchId, business = party?.Code, lines = lines!.Count });
            await db.SaveChangesAsync(ct);
            return Results.Ok(new { transfer.Id, transfer.Number });
        });

        group.MapPut("/{id:int}", async (int id, TransferSaveRequest req, AppDb db, TenantRegistry registry, ClaimsPrincipal user, CancellationToken ct) =>
        {
            var (me, error) = await Authz.RequireAsync(db, user, ct, Perm.TransferSend);
            if (error is not null) return error;
            var t = await db.StockTransfers.Include(x => x.Lines).SingleOrDefaultAsync(x => x.Id == id && x.FromBranchId == me!.BranchId, ct);
            if (t is null) return Results.NotFound();
            if (t.Status != TransferStatus.Draft) return Bad("Only a draft can be changed.", StatusCodes.Status409Conflict);
            Counterpart? party = null;
            if (!string.IsNullOrWhiteSpace(req.ToBusiness))
            {
                var (resolved, problem0) = await ResolveAsync(req, registry, ct);
                if (problem0 is not null) return problem0;
                party = resolved;
                // A draft keeps the kind of number it was made with, so it cannot switch between a branch and a business.
                if (t.Counterparty is null) return Bad("Start a new transfer to send to another business.", StatusCodes.Status409Conflict);
            }
            else
            {
                if (t.Counterparty is not null) return Bad("Start a new transfer to send to a branch of this business.", StatusCodes.Status409Conflict);
                if (req.ToBranchId == me!.BranchId || !await db.Branches.AnyAsync(b => b.Id == req.ToBranchId, ct)) return Bad("Choose the branch the stock goes to.");
            }
            if (req.Reference?.Trim().Length > 60 || req.Notes?.Trim().Length > 300) return Bad("The reference is at most 60 characters and the notes 300.");
            var (lines, problem) = await BuildLines(db, req.Lines, ct);
            if (problem is not null) return problem;

            db.StockTransferLines.RemoveRange(t.Lines);
            t.Lines = lines!;
            if (party is null) t.ToBranchId = req.ToBranchId;
            else
            {
                t.Counterparty = party.Code;
                t.CounterpartyName = party.Name;
                t.CounterpartyBranch = party.BranchName;
                t.CounterpartyBranchId = party.BranchId;
            }
            t.Reference = string.IsNullOrWhiteSpace(req.Reference) ? null : req.Reference.Trim();
            t.Notes = string.IsNullOrWhiteSpace(req.Notes) ? null : req.Notes.Trim();
            AuditLog.Add(db, user, "TransferEdited", "StockTransfer", t.Number, null, new { req.ToBranchId, business = party?.Code, lines = lines!.Count });
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });

        // Send: the stock leaves this branch's shelf now, so it cannot be sold while it is on the road.
        group.MapPost("/{id:int}/send", async (int id, AppDb db, TenantRegistry registry, QueueSignals signals, ClaimsPrincipal user, CancellationToken ct) =>
        {
            var (me, error) = await Authz.RequireAsync(db, user, ct, Perm.TransferSend);
            if (error is not null) return error;
            var t = await db.StockTransfers.Include(x => x.Lines).ThenInclude(l => l.Product).SingleOrDefaultAsync(x => x.Id == id && x.FromBranchId == me!.BranchId, ct);
            if (t is null) return Results.NotFound();
            if (t.Status != TransferStatus.Draft) return Bad("This transfer was already sent.", StatusCodes.Status409Conflict);
            if (t.Lines.Count == 0) return Bad("Add at least one item to transfer.");
            var from = t.FromBranchId!.Value;

            // Free stock only: what open orders at this branch have already promised is not available.
            var asked = t.Lines.Select(l => new OrderLine { ProductId = l.ProductId, Options = l.Options, Quantity = l.SentQty }).ToList();
            var short_ = await OrderEndpoints.InsufficientStockAsync(db, from, null, asked, ct);
            if (short_.Count > 0)
                return Bad(string.Join(" ", short_.Select(s => $"{Catalogue.NameWith(s.ProductName, s.Options)}: only {s.Available} available.")), StatusCodes.Status409Conflict);

            var ids = t.Lines.Select(l => l.ProductId).Distinct().ToList();
            var fromRows = (await db.Inventory.Where(i => i.BranchId == from && ids.Contains(i.ProductId)).ToListAsync(ct)).ToLookup(i => i.ProductId);

            // Between businesses: check the other database first (it carries every SKU, the branch is open, its counting rule fits) and write its copy.
            AppDb? theirs = null;
            StockTransfer? copy = null;
            TenantInfo? tenant = null;
            try
            {
                if (t.Counterparty is not null)
                {
                    var (other, found, openError) = await OpenOther(registry, t.Counterparty, ct);
                    if (openError is not null) return openError;
                    theirs = other!;
                    tenant = found!;
                    if (!await theirs.Branches.AnyAsync(b => b.Id == t.CounterpartyBranchId && b.IsActive, ct)) return Bad($"{Elsewhere(t)} is not open any more. Choose another branch.", StatusCodes.Status409Conflict);

                    var skus = t.Lines.Select(l => l.Product!.Sku).Distinct().ToList();
                    var there = await theirs.Products.Where(p => skus.Contains(p.Sku) && p.IsActive).ToDictionaryAsync(p => p.Sku, StringComparer.OrdinalIgnoreCase, ct);
                    var missing = skus.Where(s => !there.ContainsKey(s)).ToList();
                    if (missing.Count > 0) return Bad($"{t.CounterpartyName} does not carry {string.Join(", ", missing)}. Ask head office to publish the catalogue to it first.", StatusCodes.Status409Conflict);

                    var theirIds = there.Values.Select(p => p.Id).ToList();
                    var theirRows = (await theirs.Inventory.AsNoTracking().Where(i => i.BranchId == t.CounterpartyBranchId && theirIds.Contains(i.ProductId)).ToListAsync(ct)).ToLookup(i => i.ProductId);
                    foreach (var line in t.Lines)
                        if (line.Options == "" && theirRows[there[line.Product!.Sku].Id].Any(r => r.Variant != ""))
                            return Bad($"{line.Name}: {t.CounterpartyName} counts this product per variant. Transfer a variant.", StatusCodes.Status409Conflict);

                    var myName = await BusinessNameAsync(db, Tenant.Current, ct);
                    copy = new StockTransfer
                    {
                        No = t.No, Number = t.Number, FromBranchId = null, ToBranchId = t.CounterpartyBranchId, Status = TransferStatus.Sent,
                        Counterparty = Tenant.Current, CounterpartyName = myName, CounterpartyBranch = (await db.Branches.AsNoTracking().SingleAsync(b => b.Id == from, ct)).Name,
                        CounterpartyBranchId = from, CounterpartyUser = me!.Name, RemoteId = t.Id, CreatedAt = t.CreatedAt, SentAt = DateTime.UtcNow,
                        Reference = t.Reference, Notes = t.Notes,
                        Lines = t.Lines.OrderBy(l => l.Id).Select(l => new StockTransferLine { ProductId = there[l.Product!.Sku].Id, Name = l.Name, Options = l.Options, SentQty = l.SentQty }).ToList(),
                    };
                    theirs.StockTransfers.Add(copy);
                    theirs.AuditEvents.Add(new AuditEvent { CreatedAt = DateTime.UtcNow, Action = "TransferSent", EntityType = "StockTransfer", EntityId = t.Number, Reason = $"From {myName}, sent by {me.Name}" });
                    await theirs.SaveChangesAsync(ct);
                }
                else
                {
                    var toRows = (await db.Inventory.AsNoTracking().Where(i => i.BranchId == t.ToBranchId && ids.Contains(i.ProductId)).ToListAsync(ct)).ToLookup(i => i.ProductId);
                    foreach (var line in t.Lines)
                        // A branch that counts the product per variant cannot take it as a whole.
                        if (line.Options == "" && toRows[line.ProductId].Any(r => r.Variant != ""))
                            return Bad($"{line.Name}: the other branch counts this product per variant. Transfer a variant.", StatusCodes.Status409Conflict);
                }

                foreach (var line in t.Lines)
                {
                    var (row, _, _) = Catalogue.StockRow(fromRows[line.ProductId], line.Options);
                    if (row is null || row.Quantity < line.SentQty)
                    {
                        if (copy is not null) await RemoveCopyAsync(theirs!, copy, ct);
                        return Bad($"{line.Name}: this branch does not hold {line.SentQty}.", StatusCodes.Status409Conflict);
                    }
                    row.Quantity -= line.SentQty;
                }

                t.Status = TransferStatus.Sent;
                t.SentAt = DateTime.UtcNow;
                t.SentById = me!.Id;
                t.RemoteId = copy?.Id;
                AuditLog.Add(db, user, "TransferSent", "StockTransfer", t.Number, null, new { to = t.ToBranchId, business = t.Counterparty, units = t.Lines.Sum(l => l.SentQty) });
                try
                {
                    await db.SaveChangesAsync(ct);
                }
                catch
                {
                    // Nothing was sent from here, so the other business must not be left holding a copy of it.
                    if (copy is not null) await RemoveCopyAsync(theirs!, copy, CancellationToken.None);
                    throw;
                }
            }
            finally
            {
                if (theirs is not null) await theirs.DisposeAsync();
            }

            signals.TransferChanged(from, t.ToBranchId ?? from, "sent");
            if (tenant is not null) signals.TransferChangedAt(tenant.Code, t.CounterpartyBranchId!.Value, "sent");
            return Results.NoContent();
        });

        group.MapPost("/{id:int}/dispatch", async (int id, AppDb db, TenantRegistry registry, QueueSignals signals, ClaimsPrincipal user, CancellationToken ct) =>
        {
            var (me, error) = await Authz.RequireAsync(db, user, ct, Perm.TransferSend);
            if (error is not null) return error;
            var t = await db.StockTransfers.SingleOrDefaultAsync(x => x.Id == id && x.FromBranchId == me!.BranchId, ct);
            if (t is null) return Results.NotFound();
            if (t.Status != TransferStatus.Sent) return Bad("Only a sent transfer can go out for delivery.", StatusCodes.Status409Conflict);

            if (t.Counterparty is not null)
            {
                var (other, tenant, openError) = await OpenOther(registry, t.Counterparty, ct);
                if (openError is not null) return openError;
                await using var theirs = other!;
                var copy = await theirs.StockTransfers.SingleOrDefaultAsync(x => x.Id == t.RemoteId && x.Number == t.Number, ct);
                if (copy is null) return Bad($"{t.CounterpartyName} has no copy of this transfer.", StatusCodes.Status409Conflict);
                copy.Status = TransferStatus.OutForDelivery;
                copy.DispatchedAt = DateTime.UtcNow;
                theirs.AuditEvents.Add(new AuditEvent { CreatedAt = DateTime.UtcNow, Action = "TransferOutForDelivery", EntityType = "StockTransfer", EntityId = t.Number, Reason = $"Sent out by {me!.Name}" });
                await theirs.SaveChangesAsync(ct);
                signals.TransferChangedAt(tenant!.Code, t.CounterpartyBranchId!.Value, "dispatched");
            }

            t.Status = TransferStatus.OutForDelivery;
            t.DispatchedAt = DateTime.UtcNow;
            t.DispatchedById = me!.Id;
            AuditLog.Add(db, user, "TransferOutForDelivery", "StockTransfer", t.Number, null, null);
            await db.SaveChangesAsync(ct);
            signals.TransferChanged(t.FromBranchId!.Value, t.ToBranchId ?? t.FromBranchId.Value, "dispatched");
            return Results.NoContent();
        });

        // Receive: what arrived joins this branch's shelf. A difference from what was sent needs a reason.
        group.MapPost("/{id:int}/receive", async (int id, TransferReceiveRequest? req, AppDb db, TenantRegistry registry, QueueSignals signals, ClaimsPrincipal user, CancellationToken ct) =>
        {
            var (me, error) = await Authz.RequireAsync(db, user, ct, Perm.TransferReceive);
            if (error is not null) return error;
            var t = await db.StockTransfers.Include(x => x.Lines).ThenInclude(l => l.Product).SingleOrDefaultAsync(x => x.Id == id && x.ToBranchId == me!.BranchId, ct);
            if (t is null || t.Status == TransferStatus.Draft) return Results.NotFound();
            if (t.Status != TransferStatus.OutForDelivery) return Bad(t.Status == TransferStatus.Received ? "Already received." : "It is not out for delivery yet.", StatusCodes.Status409Conflict);
            var to = t.ToBranchId!.Value;

            var told = (req?.Lines ?? []).ToDictionary(l => l.LineId);
            foreach (var line in t.Lines)
            {
                var received = told.TryGetValue(line.Id, out var l) ? l.Received : line.SentQty;
                var reason = told.TryGetValue(line.Id, out var r) ? r.Reason?.Trim() : null;
                if (received < 0 || received > line.SentQty) return Bad($"{line.Name}: received must be between 0 and {line.SentQty}.");
                if (received != line.SentQty && (string.IsNullOrWhiteSpace(reason) || reason.Length > 200))
                    return Bad($"{line.Name}: say why {received} arrived instead of {line.SentQty} (up to 200 characters).");
                line.ReceivedQty = received;
                line.Reason = received == line.SentQty ? null : reason;
            }

            var ids = t.Lines.Select(l => l.ProductId).Distinct().ToList();
            var rows = (await db.Inventory.Where(i => i.BranchId == to && ids.Contains(i.ProductId)).ToListAsync(ct)).ToLookup(i => i.ProductId);
            foreach (var line in t.Lines.Where(l => l.ReceivedQty > 0))
            {
                var (row, tracked, perVariant) = Catalogue.StockRow(rows[line.ProductId], line.Options);
                if (row is not null) row.Quantity += line.ReceivedQty!.Value;
                else if (perVariant && line.Options == "") return Bad($"{line.Name}: this branch counts the product per variant.", StatusCodes.Status409Conflict);
                else db.Inventory.Add(new Inventory { ProductId = line.ProductId, BranchId = to, Variant = line.Options, Quantity = line.ReceivedQty!.Value });
                _ = tracked;
            }

            t.Status = TransferStatus.Received;
            t.ReceivedAt = DateTime.UtcNow;
            t.ReceivedById = me!.Id;
            AuditLog.Add(db, user, "TransferReceived", "StockTransfer", t.Number, new { sent = t.Lines.Sum(l => l.SentQty) }, new { received = t.Lines.Sum(l => l.ReceivedQty) });
            await db.SaveChangesAsync(ct);
            await Backorders.FillAsync(db, signals, to, ct); // arriving stock goes to the advance orders waiting for it

            // Between businesses: tell the sender's database what was counted. If it cannot be reached the sender's row catches up when it is next read.
            if (t.Counterparty is not null)
            {
                try
                {
                    var (other, tenant, openError) = await OpenOther(registry, t.Counterparty, ct);
                    if (openError is null)
                    {
                        await using var theirs = other!;
                        var original = await theirs.StockTransfers.Include(x => x.Lines).SingleOrDefaultAsync(x => x.Id == t.RemoteId && x.Number == t.Number, ct);
                        if (original is not null && Moving(original.Status))
                        {
                            ApplyReceived(original, t, me.Name);
                            theirs.AuditEvents.Add(new AuditEvent { CreatedAt = DateTime.UtcNow, Action = "TransferReceived", EntityType = "StockTransfer", EntityId = t.Number, Reason = $"Received at {await BusinessNameAsync(db, Tenant.Current, ct)} by {me.Name}" });
                            await theirs.SaveChangesAsync(ct);
                            signals.TransferChangedAt(tenant!.Code, t.CounterpartyBranchId!.Value, "received");
                        }
                    }
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    // Brought in step by ReconcileAsync when the sender next reads its transfers.
                }
            }
            signals.TransferChanged(t.FromBranchId ?? to, to, "received");
            return Results.NoContent();
        });

        group.MapPost("/{id:int}/cancel", async (int id, TransferCancelRequest? req, AppDb db, TenantRegistry registry, QueueSignals signals, ClaimsPrincipal user, CancellationToken ct) =>
        {
            var (me, error) = await Authz.RequireAsync(db, user, ct, Perm.TransferSend);
            if (error is not null) return error;
            var t = await db.StockTransfers.Include(x => x.Lines).SingleOrDefaultAsync(x => x.Id == id && x.FromBranchId == me!.BranchId, ct);
            if (t is null) return Results.NotFound();
            if (t.Status is TransferStatus.Received or TransferStatus.Cancelled) return Bad($"This transfer is already {t.Status.ToString().ToLowerInvariant()}.", StatusCodes.Status409Conflict);
            var reason = req?.Reason?.Trim();
            if (Moving(t.Status) && (string.IsNullOrWhiteSpace(reason) || reason.Length > 200)) return Bad("Say why it is cancelled (up to 200 characters).");
            var from = t.FromBranchId!.Value;

            // Between businesses a moving transfer is cancelled in the other database first, and only while it has not been received there.
            if (Moving(t.Status) && t.Counterparty is not null)
            {
                var (other, tenant, openError) = await OpenOther(registry, t.Counterparty, ct);
                if (openError is not null) return openError;
                await using var theirs = other!;
                var copy = await theirs.StockTransfers.SingleOrDefaultAsync(x => x.Id == t.RemoteId && x.Number == t.Number, ct);
                if (copy is { Status: TransferStatus.Received }) return Bad($"{t.CounterpartyName} has already received it, so it cannot be cancelled.", StatusCodes.Status409Conflict);
                if (copy is not null)
                {
                    copy.Status = TransferStatus.Cancelled;
                    copy.CancelledAt = DateTime.UtcNow;
                    copy.CancelReason = reason;
                    theirs.AuditEvents.Add(new AuditEvent { CreatedAt = DateTime.UtcNow, Action = "TransferCancelled", EntityType = "StockTransfer", EntityId = t.Number, Reason = $"Cancelled by {me!.Name}: {reason}" });
                    await theirs.SaveChangesAsync(ct);
                    signals.TransferChangedAt(tenant!.Code, t.CounterpartyBranchId!.Value, "cancelled");
                }
            }

            if (Moving(t.Status))
            {
                var ids = t.Lines.Select(l => l.ProductId).Distinct().ToList();
                var rows = (await db.Inventory.Where(i => i.BranchId == from && ids.Contains(i.ProductId)).ToListAsync(ct)).ToLookup(i => i.ProductId);
                foreach (var line in t.Lines)
                {
                    var (row, _, _) = Catalogue.StockRow(rows[line.ProductId], line.Options);
                    if (row is not null) row.Quantity += line.SentQty;
                    else db.Inventory.Add(new Inventory { ProductId = line.ProductId, BranchId = from, Variant = line.Options, Quantity = line.SentQty });
                }
            }

            var wasMoving = Moving(t.Status);
            t.Status = TransferStatus.Cancelled;
            t.CancelledAt = DateTime.UtcNow;
            t.CancelledById = me!.Id;
            t.CancelReason = string.IsNullOrWhiteSpace(reason) ? null : reason;
            AuditLog.Add(db, user, "TransferCancelled", "StockTransfer", t.Number, null, new { reason });
            await db.SaveChangesAsync(ct);
            if (wasMoving) await Backorders.FillAsync(db, signals, from, ct);
            signals.TransferChanged(from, t.ToBranchId ?? from, "cancelled");
            return Results.NoContent();
        });

        // One held-open response per screen, like the counter's: every event is only a hint to read the list again.
        group.MapGet("/stream", async (AppDb db, ClaimsPrincipal user, QueueSignals signals, HttpContext http, CancellationToken ct) =>
        {
            var (me, error) = await Either(db, user, ct);
            if (error is not null) return error;

            var subscription = signals.Subscribe(me!.BranchId, associateId: null, counter: false, transfers: true);
            try
            {
                await QueueSignals.StreamAsync(http, subscription, ct);
            }
            finally
            {
                signals.Unsubscribe(subscription);
            }
            return Results.Empty;
        });
    }

    /// <summary>Takes back a copy written to another business when the send could not be finished here.</summary>
    static async Task RemoveCopyAsync(AppDb theirs, StockTransfer copy, CancellationToken ct)
    {
        try
        {
            theirs.ChangeTracker.Clear();
            await theirs.StockTransferLines.Where(l => l.TransferId == copy.Id).ExecuteDeleteAsync(ct);
            await theirs.StockTransfers.Where(x => x.Id == copy.Id).ExecuteDeleteAsync(ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Left behind it is a "Sent" copy with no sender; the next send of the same number would refuse, so this is logged by the caller's failure.
        }
    }
}
