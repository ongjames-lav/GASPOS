using System.Security.Claims;
using IlawAtbp.Api.Data;
using IlawAtbp.Api.Endpoints;
using Microsoft.EntityFrameworkCore;

namespace IlawAtbp.Api;

/// <summary>The things a role can be allowed to do. A role is a name and a set of these keys.</summary>
public static class Perm
{
    public const string RegisterUse = "register.use";
    public const string CounterUse = "counter.use";
    public const string TillManage = "till.manage";
    public const string OrdersCreate = "orders.create";
    public const string DiscountsAny = "discounts.any";
    public const string CatalogueView = "catalogue.view";
    public const string ProductsManage = "products.manage";
    public const string CustomersUse = "customers.use";
    public const string OrdersView = "orders.view";
    public const string MyDayView = "myday.view";
    public const string ReturnsUse = "returns.use";
    public const string ReturnsApprove = "returns.approve";
    public const string AuditView = "audit.view";
    public const string DashboardView = "dashboard.view";
    public const string DrUse = "dr.use";
    public const string DrManage = "dr.manage";
    public const string TransferSend = "transfer.send";
    public const string TransferReceive = "transfer.receive";
    public const string StockPick = "stock.pick";
    public const string AdvanceManage = "advance.manage";
    public const string FloorplanManage = "floorplan.manage";
    public const string SettingsManage = "settings.manage";
    public const string StaffManage = "staff.manage";
    public const string RolesManage = "roles.manage";
    public const string ShowroomUse = "showroom.use";
    public const string PromotionsManage = "promotions.manage";
    public const string AdminView = "admin.view";
    public const string BranchesManage = "branches.manage";
    public const string PricingManage = "pricing.manage";
    public const string PricingManageOwn = "pricing.manage.own";
    public const string StockLevelsManage = "stocklevels.manage";
    public const string PromotionsManageAll = "promotions.manage.all";
    public const string ReportsAllBranches = "reports.allbranches";
    public const string InvoiceBranchManage = "invoice.branch.manage";
    public const string TenantsManage = "tenants.manage";
    public const string SessionsView = "sessions.view";
    public const string LoginAnywhere = "login.anywhere";
    public const string FuelInventoryManage = "fuel.inventory.manage";
    public const string FuelReconciliationApprove = "fuel.reconciliation.approve";
    public const string FuelControllerManage = "fuel.controller.manage";

    /// <summary><c>PageOnly</c>: the permission shows or hides a page; the data behind it is not otherwise guarded.</summary>
    public sealed record Def(string Key, string Section, string Label, bool PageOnly = false);

    public static readonly IReadOnlyList<Def> All =
    [
        new(RegisterUse, "Selling", "Register: ring up a sale and take payment"),
        new(CounterUse, "Selling", "Counter: the payment queue, taking payment, voiding a ticket"),
        new(TillManage, "Selling", "Till: open and close, add or remove cash, X and Z readings"),
        new(OrdersCreate, "Selling", "Orders and quotes: build them and send them to the counter"),
        new(DiscountsAny, "Selling", "Give a client any discount (without it: none, or their group's)"),
        new(CatalogueView, "Catalogue", "Catalogue: browse and compare products", PageOnly: true),
        new(ProductsManage, "Catalogue", "Products: add, edit, retire, count stock, import and export"),
        new(PromotionsManage, "Catalogue", "Promotions: sales, bundles, buy-X-get-Y and coupons"),
        new(CustomersUse, "Clients and orders", "Clients: view, add and edit clients"),
        new(OrdersView, "Clients and orders", "Orders: the page of my orders", PageOnly: true),
        new(MyDayView, "Clients and orders", "My day: today's sales summary"),
        new(ReturnsUse, "Returns", "Returns: raise a return"),
        new(ReturnsApprove, "Returns", "Returns: approve one with their PIN"),
        new(StockPick, "Stock room", "Stock room: see the orders to prepare and mark items picked"),
        new(AdvanceManage, "Stock room", "Advance orders: the back-office list of orders still owed, filling them from stock"),
        new(FloorplanManage, "Stock room", "Stock room: build the floor plan and its locations"),
        new(AuditView, "Reports", "Reports: sales, BIR, X and Z readings, stock and the audit trail"),
        new(DrUse, "Selling", "Delivery receipts: issue a DR (F10 at the Register)"),
        new(TransferSend, "Stock room", "Stock transfers: build, send, mark out for delivery and cancel transfers to another branch"),
        new(TransferReceive, "Stock room", "Stock transfers: receive a transfer sent to this branch"),
        new(DrManage, "Selling", "Delivery receipts: the Deliveries list, cancelling a DR and the internal readings"),
        new(DashboardView, "Reports", "Dashboard: today at a glance for the branch (sales, queues, tills, stock, what needs a decision)"),
        new(SettingsManage, "Settings and people", "Settings: business details, tax rates, customer groups, logo"),
        new(StaffManage, "Settings and people", "Staff: accounts, passwords and PINs"),
        new(RolesManage, "Settings and people", "Roles and permissions: this page"),
        new(ShowroomUse, "Showroom", "Hand the tablet to a client"),
        new(AdminView, "Head office", "Head office: the admin area"),
        new(BranchesManage, "Head office", "Branches: add, edit and close branches"),
        new(PricingManage, "Head office", "Prices: set any branch's price"),
        new(PricingManageOwn, "Head office", "Prices: set this branch's own price"),
        new(StockLevelsManage, "Head office", "Minimum and maximum stock for any branch"),
        new(PromotionsManageAll, "Head office", "Promotions: manage any branch's promotions"),
        new(ReportsAllBranches, "Head office", "Reports: see every branch, or compare them"),
        new(InvoiceBranchManage, "Head office", "Invoice: set a branch's own footer wording"),
        new(TenantsManage, "Head office", "Businesses: add a branch as its own business (separate database) and set up its profile"),
        new(SessionsView, "Head office", "Sessions: see who is signed in now"),
        new(LoginAnywhere, "Head office", "Sign in from anywhere (others can only sign in inside their branch's map area, when one is set)"),
        new(FuelInventoryManage, "Fuel operations", "Fuel inventory: tanks, suppliers, receipts, measurements and stock movements"),
        new(FuelReconciliationApprove, "Fuel operations", "Approve fuel shift variances, manual fallback and fuel exceptions"),
        new(FuelControllerManage, "Fuel operations", "Configure station controller access and equipment mappings"),
    ];

    public static readonly IReadOnlySet<string> Keys = All.Select(d => d.Key).ToHashSet();

    /// <summary>A built-in role: today's behaviour is its starting set; <c>Locked</c> keys can never be taken away.</summary>
    public sealed record SystemRole(string Key, AssociateRole Enum, int Sort, string[] Permissions, string[] Locked);

    static readonly string[] Floor =
        [CatalogueView, CustomersUse, OrdersCreate, OrdersView, MyDayView, ReturnsUse, ShowroomUse];

    /// <summary>What Admin gets of the head-office set; the branch-own price permission stays off.</summary>
    static readonly string[] HeadOffice = [AdminView, BranchesManage, PricingManage, StockLevelsManage, PromotionsManageAll, ReportsAllBranches, InvoiceBranchManage, TenantsManage, SessionsView, LoginAnywhere];

    static readonly string[] CounterSet = [.. Floor, RegisterUse, CounterUse, TillManage, ReturnsApprove];

    public static readonly IReadOnlyList<SystemRole> SystemRoles =
    [
        new("Associate", AssociateRole.Associate, 1, Floor, []),
        new("Cashier", AssociateRole.Cashier, 2, [.. CounterSet, DrUse], []),
        new("Manager", AssociateRole.Manager, 3, [.. CounterSet, ProductsManage, PromotionsManage, AuditView, DiscountsAny, StockPick, AdvanceManage, DashboardView, DrUse, DrManage, TransferSend, TransferReceive, FloorplanManage, FuelInventoryManage, FuelReconciliationApprove], []),
        new("Admin", AssociateRole.Admin, 4, [.. Floor, ProductsManage, FloorplanManage,PromotionsManage, SettingsManage, StaffManage, RolesManage, DiscountsAny, DashboardView, AuditView, FuelInventoryManage, FuelReconciliationApprove, FuelControllerManage, .. HeadOffice], [StaffManage, RolesManage]),
        new("SuperAdmin", AssociateRole.SuperAdmin, 5, [.. Keys], [.. Keys]),
    ];
}

/// <summary>Reads what the signed-in person's role allows. One light query per check, so a changed role takes effect at once.</summary>
public static class Authz
{
    /// <summary>The permissions of a role.</summary>
    public static Task<List<string>> OfRoleAsync(AppDb db, int roleId, CancellationToken ct) =>
        db.RolePermissions.AsNoTracking().Where(p => p.RoleId == roleId).Select(p => p.Permission).ToListAsync(ct);

    public static Task<bool> HasAnyAsync(AppDb db, int roleId, string[] anyOf, CancellationToken ct) =>
        db.RolePermissions.AsNoTracking().AnyAsync(p => p.RoleId == roleId && anyOf.Contains(p.Permission), ct);

    /// <summary>The active signed-in associate, if their role has at least one of <paramref name="anyOf"/>; otherwise the answer to send.</summary>
    public static async Task<(Associate? Me, IResult? Error)> RequireAsync(
        AppDb db, ClaimsPrincipal user, CancellationToken ct, params string[] anyOf)
    {
        if (user.AssociateId() is not { } id) return (null, Results.Unauthorized());
        var me = await db.Associates.AsNoTracking().SingleOrDefaultAsync(a => a.Id == id && a.IsActive, ct);
        if (me is null) return (null, Results.Unauthorized());
        if (!await HasAnyAsync(db, me.RoleId, anyOf, ct))
            return (null, Results.Problem("Your role does not allow this.", statusCode: StatusCodes.Status403Forbidden));
        return (me, null);
    }

    /// <summary>Null when allowed; the refusal when not (for handlers that only need the verdict).</summary>
    public static async Task<IResult?> DenyAsync(AppDb db, ClaimsPrincipal user, CancellationToken ct, params string[] anyOf) =>
        (await RequireAsync(db, user, ct, anyOf)).Error;

    public static async Task<bool> HasAsync(AppDb db, ClaimsPrincipal user, string permission, CancellationToken ct) =>
        user.AssociateId() is { } id
        && await db.Associates.AsNoTracking().Where(a => a.Id == id && a.IsActive)
            .AnyAsync(a => a.RoleDef!.Permissions.Any(p => p.Permission == permission), ct);

    /// <summary>Every write to a group of endpoints (anything but GET/HEAD/OPTIONS) needs one of these permissions.</summary>
    public static TBuilder RequireForWrites<TBuilder>(this TBuilder builder, params string[] anyOf) where TBuilder : IEndpointConventionBuilder =>
        builder.AddEndpointFilter(async (EndpointFilterInvocationContext context, EndpointFilterDelegate next) =>
        {
            var http = context.HttpContext;
            if (HttpMethods.IsGet(http.Request.Method) || HttpMethods.IsHead(http.Request.Method) || HttpMethods.IsOptions(http.Request.Method))
                return await next(context);
            var db = http.RequestServices.GetRequiredService<AppDb>();
            return await DenyAsync(db, http.User, http.RequestAborted, anyOf) is { } deny ? deny : await next(context);
        });

    /// <summary>
    /// Creates the built-in roles with today's permissions when they are missing. A role that exists is never
    /// touched, so edits survive restarts. Returns the built-in roles' ids by key.
    /// </summary>
    public static async Task<Dictionary<string, int>> EnsureSystemRolesAsync(AppDb db, CancellationToken ct = default)
    {
        var existing = await db.Roles.Where(r => r.SystemKey != null).ToDictionaryAsync(r => r.SystemKey!, r => r.Id, ct);
        foreach (var def in Perm.SystemRoles.Where(d => !existing.ContainsKey(d.Key)))
        {
            var role = new RoleDef { Name = def.Key, SystemKey = def.Key, Sort = def.Sort };
            foreach (var key in def.Permissions) role.Permissions.Add(new RolePermission { Permission = key });
            db.Roles.Add(role);
            await db.SaveChangesAsync(ct);
            existing[def.Key] = role.Id;
        }
        return existing;
    }
}
