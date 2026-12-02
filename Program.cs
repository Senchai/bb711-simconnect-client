using System.Net;
using System.Text;
using System.Text.Json;
using BB711SimConnectBridge.Services;

AppDomain.CurrentDomain.UnhandledException += (_, args) =>
{
    Console.Error.WriteLine("[BB711 Bridge] Fatal unhandled error:");
    Console.Error.WriteLine(args.ExceptionObject);
};

try
{
    await RunBridgeAsync(args);
}
catch (Exception ex)
{
    Console.Error.WriteLine("[BB711 Bridge] Startup error:");
    Console.Error.WriteLine(ex.ToString());
    if (!Console.IsInputRedirected)
    {
        Console.WriteLine();
        Console.WriteLine("Press any key to exit...");
        Console.ReadKey(true);
    }
    Environment.ExitCode = 1;
}

static async Task RunBridgeAsync(string[] args)
{
    const int DefaultPort = 7117;

    var port = DefaultPort;
    for (var i = 0; i < args.Length - 1; i++)
    {
        if (args[i] == "--port" && int.TryParse(args[i + 1], out var parsedPort))
            port = parsedPort;
    }

    using var simClient = new SimConnectFacilityClient();
    simClient.Start();

    using var listener = new HttpListener();
    var prefix = $"http://127.0.0.1:{port}/";
    listener.Prefixes.Add(prefix);
    listener.Start();

    // String to show user the port we listen to
    Console.WriteLine($"[BB711 Bridge] Listening on {prefix}");
    //Console.WriteLine($"[BB711 Bridge] Example: {prefix}api/airport?icao=EDDF");

    var jsonOptions = new JsonSerializerOptions
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true
    };

    using var cts = new CancellationTokenSource();
    Console.CancelKeyPress += (_, e) =>
    {
        e.Cancel = true;
        cts.Cancel();
        listener.Stop();
    };

    while (!cts.IsCancellationRequested)
    {
        HttpListenerContext context;
        try
        {
            context = await listener.GetContextAsync();
        }
        catch (HttpListenerException)
        {
            break;
        }

        _ = Task.Run(async () =>
        {
            var req = context.Request;
            var res = context.Response;

            res.Headers.Add("Access-Control-Allow-Origin", "*");
            res.Headers.Add("Access-Control-Allow-Methods", "GET, OPTIONS");
            res.Headers.Add("Access-Control-Allow-Headers", "Content-Type, Accept");

            if (req.HttpMethod == "OPTIONS")
            {
                res.StatusCode = 204;
                res.Close();
                return;
            }

            try
            {
                var path = req.Url?.AbsolutePath.TrimEnd('/').ToLowerInvariant() ?? "";

                if (path == "/health")
                {
                    await WriteJsonAsync(res, 200, new
                    {
                        ok = true,
                        simConnected = simClient.IsConnected
                    }, jsonOptions);
                    return;
                }

                if (path == "/api/airport")
                {
                    var icao = (req.QueryString["icao"] ?? "").Trim().ToUpperInvariant();
                    if (icao.Length != 4)
                    {
                        await WriteJsonAsync(res, 400, new
                        {
                            success = false,
                            error = "Invalid ICAO parameter. Expected 4 characters."
                        }, jsonOptions);
                        return;
                    }

                    if (!simClient.IsConnected)
                    {
                        await WriteJsonAsync(res, 503, new
                        {
                            success = false,
                            error = "MSFS SimConnect is not connected."
                        }, jsonOptions);
                        return;
                    }

                    var result = await simClient.GetAirportExitsAsync(icao, cts.Token);
                    if (result == null)
                    {
                        await WriteJsonAsync(res, 404, new
                        {
                            success = false,
                            error = $"No facility data returned for {icao}."
                        }, jsonOptions);
                        return;
                    }

                    await WriteJsonAsync(res, 200, result, jsonOptions);
                    return;
                }

                await WriteJsonAsync(res, 404, new { success = false, error = "Not found" }, jsonOptions);
            }
            catch (Exception ex)
            {
                await WriteJsonAsync(res, 500, new { success = false, error = ex.Message }, jsonOptions);
            }
        });
    }
}

static async Task WriteJsonAsync(
    HttpListenerResponse res,
    int statusCode,
    object payload,
    JsonSerializerOptions options)
{
    var json = JsonSerializer.Serialize(payload, options);
    var bytes = Encoding.UTF8.GetBytes(json);
    res.StatusCode = statusCode;
    res.ContentType = "application/json; charset=utf-8";
    res.ContentLength64 = bytes.Length;
    await res.OutputStream.WriteAsync(bytes);
    res.Close();
}
