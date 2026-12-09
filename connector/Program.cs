using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using GasPos.Pts2Connector;

if (args.Contains("--simulate", StringComparer.OrdinalIgnoreCase))
{
    await Simulator.RunAsync();
    return;
}

if (args.Contains("--help", StringComparer.OrdinalIgnoreCase) || args.Contains("-h", StringComparer.OrdinalIgnoreCase))
{
    Console.WriteLine("PTS-2 station connector\n  --simulate   create sample events in an isolated local queue; never sends them\n  --help       show this text\n\nRun mode requires GASPOS_CENTRAL_API, GASPOS_CONTROLLER_CODE, GASPOS_STATION_KEY, GASPOS_LOCAL_ADAPTER_KEY.");
    return;
}

var settings = ConnectorSettings.FromEnvironment();
var adapter = new Pts2AdapterV1();
var queue = new QueueStore(settings.QueuePath);
var builder = WebApplication.CreateBuilder(args);
builder.WebHost.UseUrls(settings.LocalUrl);
builder.Services.AddSingleton(settings);
builder.Services.AddSingleton(adapter);
builder.Services.AddSingleton(queue);
builder.Services.AddHttpClient("central", client => client.Timeout = TimeSpan.FromSeconds(15));
builder.Services.AddHostedService<ConnectorPump>();
var app = builder.Build();
app.MapGet("/health", async (QueueStore store, CancellationToken ct) => Results.Ok(new
{
    status = "running",
    adapterVersion = Pts2AdapterV1.Version,
    pendingEvents = await store.CountAsync(ct),
}));
app.MapPost("/v1/events", async (HttpRequest request, NormalizedEvent input, ConnectorSettings config,
    Pts2AdapterV1 pts2Adapter, QueueStore store, CancellationToken ct) =>
{
    var supplied = request.Headers["X-Adapter-Key"].ToString();
    if (!FixedTimeEquals(supplied, config.AdapterKey)) return Results.Unauthorized();
    try
    {
        var added = await store.EnqueueAsync(input, pts2Adapter, ct);
        return Results.Accepted(value: new { accepted = true, duplicate = !added, adapterVersion = Pts2AdapterV1.Version,
            queued = await store.CountAsync(ct) });
    }
    catch (ArgumentException exception) { return Results.BadRequest(new { error = exception.Message }); }
    catch (InvalidOperationException exception) { return Results.Problem(exception.Message, statusCode: 507); }
});
app.Run();

static bool FixedTimeEquals(string value, string expected)
{
    var left = Encoding.UTF8.GetBytes(value);
    var right = Encoding.UTF8.GetBytes(expected);
    return left.Length == right.Length && CryptographicOperations.FixedTimeEquals(left, right);
}
