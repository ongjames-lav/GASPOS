using System.Net.Http.Json;
using System.Text.Json;

namespace GasPos.Pts2Connector;

public sealed class ConnectorPump(QueueStore queue, ConnectorSettings settings, IHttpClientFactory clients, ILogger<ConnectorPump> logger)
    : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                var item = await queue.FirstReadyAsync(stoppingToken);
                if (item is null)
                {
                    await Task.Delay(TimeSpan.FromSeconds(2), stoppingToken);
                    continue;
                }

                using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(settings.CentralApi, "/api/fuel/connector/v1/events"))
                {
                    Content = JsonContent.Create(item.Event),
                };
                request.Headers.Add("X-Controller-Code", settings.ControllerCode);
                request.Headers.Add("X-Station-Key", settings.StationKey);
                using var response = await clients.CreateClient("central").SendAsync(request, stoppingToken);
                if (!response.IsSuccessStatusCode)
                {
                    var body = await response.Content.ReadAsStringAsync(stoppingToken);
                    throw new HttpRequestException($"Central API returned {(int)response.StatusCode}: {body}");
                }

                using var document = JsonDocument.Parse(await response.Content.ReadAsStreamAsync(stoppingToken));
                if (!document.RootElement.TryGetProperty("accepted", out var accepted) || !accepted.GetBoolean())
                    throw new HttpRequestException("Central API did not acknowledge the event.");
                await queue.AcknowledgeAsync(item.Event.EventKey, stoppingToken);
                logger.LogInformation("Central API acknowledged controller event {EventKey}; {Count} remain queued.",
                    item.Event.EventKey, await queue.CountAsync(stoppingToken));
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception exception)
            {
                logger.LogWarning(exception, "PTS-2 event delivery failed; local queue will retry.");
                try
                {
                    var current = await queue.FirstReadyAsync(stoppingToken);
                    if (current is not null) await queue.RetryAsync(current.Event.EventKey, exception.Message, stoppingToken);
                    await Task.Delay(TimeSpan.FromSeconds(2), stoppingToken);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            }
        }
    }
}

public sealed record ConnectorSettings(Uri CentralApi, string ControllerCode, string StationKey, string AdapterKey, string LocalUrl, string QueuePath)
{
    public static ConnectorSettings FromEnvironment()
    {
        var apiText = Environment.GetEnvironmentVariable("GASPOS_CENTRAL_API") ?? throw new InvalidOperationException("Set GASPOS_CENTRAL_API.");
        var api = new Uri(apiText, UriKind.Absolute);
        if (api.Scheme != Uri.UriSchemeHttps && !api.IsLoopback)
            throw new InvalidOperationException("Central API must use HTTPS outside localhost development.");
        var code = Environment.GetEnvironmentVariable("GASPOS_CONTROLLER_CODE") ?? throw new InvalidOperationException("Set GASPOS_CONTROLLER_CODE.");
        var key = Environment.GetEnvironmentVariable("GASPOS_STATION_KEY") ?? throw new InvalidOperationException("Set GASPOS_STATION_KEY in the station's protected environment.");
        var adapterKey = Environment.GetEnvironmentVariable("GASPOS_LOCAL_ADAPTER_KEY") ?? throw new InvalidOperationException("Set GASPOS_LOCAL_ADAPTER_KEY for the local PTS-2 SDK adapter.");
        if (key.Length < 32 || adapterKey.Length < 32) throw new InvalidOperationException("Station and adapter keys must contain at least 32 characters.");
        var url = Environment.GetEnvironmentVariable("GASPOS_CONNECTOR_URL") ?? "http://127.0.0.1:5190";
        var queuePath = Environment.GetEnvironmentVariable("GASPOS_CONNECTOR_QUEUE") ?? Path.Combine(AppContext.BaseDirectory, "data", "events.json");
        return new ConnectorSettings(api, code, key, adapterKey, url, queuePath);
    }
}
