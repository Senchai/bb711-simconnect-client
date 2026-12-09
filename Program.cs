using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Windows.Forms;
using BB711SimConnectBridge.Services;

namespace BB711SimConnectBridge;

internal static class Program
{
    private const int DefaultPort = 7117;
    private static readonly string LogPath = Path.Combine(
        AppContext.BaseDirectory,
        "BB711SimConnectBridge.log"
    );
    private static readonly object LogLock = new();

    [STAThread]
    private static void Main(string[] args)
    {
        using var singleInstanceMutex = new Mutex(
            true,
            @"Local\BB711SimConnectBridge_SingleInstance",
            out var isFirstInstance
        );

        if (!isFirstInstance)
        {
            // Already running (e.g. started manually + launched again via MSFS exe.xml)
            return;
        }

        ResetLog();

        AppDomain.CurrentDomain.UnhandledException += (_, eventArgs) =>
        {
            LogLine($"[BB711 Bridge] Fatal unhandled error: {eventArgs.ExceptionObject}");
        };

        var port = DefaultPort;
        var autoExitOnSimQuit = true;
        for (var i = 0; i < args.Length; i++)
        {
            if (args[i] == "--port" && i + 1 < args.Length && int.TryParse(args[i + 1], out var parsedPort))
                port = parsedPort;
            else if (args[i] == "--no-auto-exit")
                autoExitOnSimQuit = false;
        }

        try
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            using var appContext = new BridgeTrayContext(port, autoExitOnSimQuit);
            Application.Run(appContext);
        }
        catch (Exception ex)
        {
            LogLine($"[BB711 Bridge] Startup error: {ex}");
            Environment.ExitCode = 1;
        }
    }

    internal static void ResetLog()
    {
        try
        {
            File.WriteAllText(LogPath, string.Empty);
        }
        catch
        {
            // Ignore log reset errors
        }
    }

    internal static void LogLine(string message)
    {
        var line = $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {message}";
        Console.WriteLine(line);
        try
        {
            lock (LogLock)
            {
                File.AppendAllText(LogPath, line + Environment.NewLine);
            }
        }
        catch
        {
            // Ignore file logging errors
        }
    }

    internal static string GetLogPath() => LogPath;
}

internal sealed class BridgeTrayContext : ApplicationContext
{
    private static readonly string[] MsfsProcessNames =
    {
        "FlightSimulator2024",
        "FlightSimulator"
    };

    private readonly SimConnectFacilityClient _simClient;
    private readonly HttpListener _listener;
    private readonly CancellationTokenSource _cts;
    private readonly NotifyIcon _notifyIcon;
    private readonly ToolStripMenuItem _statusItem;
    private readonly System.Windows.Forms.Timer _statusTimer;
    private readonly Control _uiInvoker;
    private readonly Icon _waitingIcon;
    private readonly Icon _connectedIcon;
    private readonly int _port;
    private readonly bool _autoExitOnSimQuit;
    private readonly Task _httpTask;
    private bool _lastConnectedState;
    private bool _msfsObservedRunning;
    private int _consecutiveMsfsMissingTicks;
    private bool _shuttingDown;
    private bool _disposed;

    public BridgeTrayContext(int port, bool autoExitOnSimQuit)
    {
        _port = port;
        _autoExitOnSimQuit = autoExitOnSimQuit;
        _cts = new CancellationTokenSource();
        _simClient = new SimConnectFacilityClient(Program.LogLine);
        _listener = new HttpListener();

        // Hidden control guarantees a valid WinForms handle for cross-thread UI invokes
        _uiInvoker = new Control();
        _ = _uiInvoker.Handle;

        _waitingIcon = CreateTrayIcon(Color.FromArgb(255, 25, 71));     // BB711 Red (Waiting)
        _connectedIcon = CreateTrayIcon(Color.FromArgb(46, 204, 113));  // Green (Connected)

        _statusItem = new ToolStripMenuItem($"Status: Waiting for MSFS (:{_port})")
        {
            Enabled = false
        };

        var openLogItem = new ToolStripMenuItem("Open Log", null, (_, _) => OpenLogFile());
        var exitItem = new ToolStripMenuItem("Exit", null, (_, _) => RequestShutdown());

        var menu = new ContextMenuStrip();
        menu.Items.Add(_statusItem);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(openLogItem);
        menu.Items.Add(exitItem);

        _notifyIcon = new NotifyIcon
        {
            Icon = _waitingIcon,
            Text = TruncateTrayText($"BB711 SimConnect Bridge (Waiting :{_port})"),
            ContextMenuStrip = menu,
            Visible = true
        };

        // Arm CTD watchdog immediately if MSFS is already running (e.g. launched via exe.xml)
        _msfsObservedRunning = IsMsfsProcessRunning();

        if (_autoExitOnSimQuit)
        {
            _simClient.SimQuit += () =>
            {
                Program.LogLine("[BB711 Bridge] MSFS closed (OnRecvQuit) — shutting down bridge.");
                BeginShutdownOnUiThread();
            };

            _simClient.SimConnectionLost += () =>
            {
                if (!IsMsfsProcessRunning())
                {
                    Program.LogLine("[BB711 Bridge] SimConnect connection lost and MSFS exited (CTD) — shutting down bridge.");
                    BeginShutdownOnUiThread();
                }
            };
        }

        _simClient.Start();

        var prefix = $"http://127.0.0.1:{_port}/";
        _listener.Prefixes.Add(prefix);
        _listener.Start();

        Program.LogLine($"[BB711 Bridge] Listening on {prefix} (autoExitOnSimQuit={_autoExitOnSimQuit}, msfsRunningAtStart={_msfsObservedRunning})");

        _httpTask = Task.Run(() => RunHttpLoopAsync());

        _statusTimer = new System.Windows.Forms.Timer { Interval = 1500 };
        _statusTimer.Tick += (_, _) => UpdateTrayStatus();
        _statusTimer.Start();
        UpdateTrayStatus();
    }

    private void UpdateTrayStatus()
    {
        if (_shuttingDown)
            return;

        var msfsRunning = IsMsfsProcessRunning();
        var connected = _simClient.IsConnected;

        if (msfsRunning || connected)
        {
            _msfsObservedRunning = true;
            _consecutiveMsfsMissingTicks = 0;
        }
        else if (_autoExitOnSimQuit && _msfsObservedRunning)
        {
            _consecutiveMsfsMissingTicks++;
            if (_consecutiveMsfsMissingTicks >= 2)
            {
                Program.LogLine("[BB711 Bridge] MSFS process no longer running (closed or CTD) — shutting down bridge.");
                RequestShutdown();
                return;
            }
        }

        if (connected == _lastConnectedState && _notifyIcon.Icon != null)
            return;

        _lastConnectedState = connected;
        if (connected)
        {
            _notifyIcon.Icon = _connectedIcon;
            _notifyIcon.Text = TruncateTrayText($"BB711 SimConnect Bridge (Connected :{_port})");
            _statusItem.Text = $"Status: Connected to MSFS (:{_port})";
        }
        else
        {
            _notifyIcon.Icon = _waitingIcon;
            _notifyIcon.Text = TruncateTrayText($"BB711 SimConnect Bridge (Waiting :{_port})");
            _statusItem.Text = $"Status: Waiting for MSFS (:{_port})";
        }
    }

    private static bool IsMsfsProcessRunning()
    {
        foreach (var name in MsfsProcessNames)
        {
            Process[]? processes = null;
            try
            {
                processes = Process.GetProcessesByName(name);
                foreach (var proc in processes)
                {
                    try
                    {
                        if (!proc.HasExited)
                            return true;
                    }
                    catch (Win32Exception)
                    {
                        // Elevated MSFS process still exists even if HasExited is access-denied
                        return true;
                    }
                    catch
                    {
                        // Process exited between enumeration and HasExited check
                    }
                }
            }
            catch
            {
                // Ignore enumeration errors
            }
            finally
            {
                if (processes != null)
                {
                    foreach (var proc in processes)
                    {
                        try { proc.Dispose(); } catch { }
                    }
                }
            }
        }

        return false;
    }

    private void OpenLogFile()
    {
        try
        {
            var path = Program.GetLogPath();
            if (File.Exists(path))
            {
                Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
            }
        }
        catch (Exception ex)
        {
            Program.LogLine($"[BB711 Bridge] Failed to open log: {ex.Message}");
        }
    }

    private void BeginShutdownOnUiThread()
    {
        if (_shuttingDown)
            return;

        try
        {
            if (_uiInvoker.IsHandleCreated && !_uiInvoker.IsDisposed)
            {
                _uiInvoker.BeginInvoke(RequestShutdown);
                return;
            }
        }
        catch
        {
            // Fall back to direct shutdown if UI handle is unavailable
        }

        RequestShutdown();
    }

    private void RequestShutdown()
    {
        if (_shuttingDown)
            return;

        _shuttingDown = true;
        _statusTimer.Stop();
        _notifyIcon.Visible = false;

        _cts.Cancel();
        try { _listener.Stop(); } catch { }
        try { _simClient.Dispose(); } catch { }

        ExitThread();
    }

    private async Task RunHttpLoopAsync()
    {
        var jsonOptions = new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            WriteIndented = true
        };

        while (!_cts.IsCancellationRequested)
        {
            HttpListenerContext context;
            try
            {
                context = await _listener.GetContextAsync();
            }
            catch (HttpListenerException)
            {
                break;
            }
            catch (ObjectDisposedException)
            {
                break;
            }

            _ = Task.Run(async () =>
            {
                var req = context.Request;
                var res = context.Response;

                try
                {
                    res.Headers.Add("Access-Control-Allow-Origin", "*");
                    res.Headers.Add("Access-Control-Allow-Methods", "GET, OPTIONS");
                    res.Headers.Add("Access-Control-Allow-Headers", "Content-Type, Accept");

                    if (req.HttpMethod == "OPTIONS")
                    {
                        res.StatusCode = 204;
                        return;
                    }

                    var path = req.Url?.AbsolutePath.TrimEnd('/').ToLowerInvariant() ?? "";

                    if (path == "/health")
                    {
                        await WriteJsonAsync(res, 200, new
                        {
                            ok = true,
                            simConnected = _simClient.IsConnected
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

                        if (!_simClient.IsConnected)
                        {
                            await WriteJsonAsync(res, 503, new
                            {
                                success = false,
                                error = "MSFS SimConnect is not connected."
                            }, jsonOptions);
                            return;
                        }

                        var result = await _simClient.GetAirportExitsAsync(icao, _cts.Token);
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
                    try
                    {
                        await WriteJsonAsync(res, 500, new { success = false, error = ex.Message }, jsonOptions);
                    }
                    catch
                    {
                        // Ignore response write errors on client disconnect
                    }
                }
                finally
                {
                    try { res.Close(); } catch { }
                }
            });
        }
    }

    private static async Task WriteJsonAsync(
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
    }

    private static string TruncateTrayText(string text)
        => text.Length <= 63 ? text : text[..63];

    private static Icon CreateTrayIcon(Color accentColor)
    {
        try
        {
            using var bitmap = new Bitmap(32, 32);
            using var g = Graphics.FromImage(bitmap);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Color.Transparent);

            using var bgBrush = new SolidBrush(Color.FromArgb(20, 30, 49));
            using var borderPen = new Pen(Color.FromArgb(82, 105, 135), 2f);
            g.FillEllipse(bgBrush, 1, 1, 29, 29);
            g.DrawEllipse(borderPen, 1, 1, 29, 29);

            // Runway bar + status dot
            using var rwyBrush = new SolidBrush(Color.White);
            g.FillRectangle(rwyBrush, 13, 7, 6, 18);

            using var dotBrush = new SolidBrush(accentColor);
            g.FillEllipse(dotBrush, 20, 20, 10, 10);

            return Icon.FromHandle(bitmap.GetHicon());
        }
        catch
        {
            return (Icon)SystemIcons.Application.Clone();
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && !_disposed)
        {
            _disposed = true;
            _shuttingDown = true;

            try { _statusTimer.Stop(); } catch { }
            try { _statusTimer.Dispose(); } catch { }
            try { _notifyIcon.Visible = false; } catch { }
            try { _notifyIcon.Dispose(); } catch { }
            try { _waitingIcon.Dispose(); } catch { }
            try { _connectedIcon.Dispose(); } catch { }
            try { _uiInvoker.Dispose(); } catch { }
            try { _cts.Cancel(); } catch { }
            try { _listener.Close(); } catch { }
            try { _simClient.Dispose(); } catch { }
            try { _cts.Dispose(); } catch { }
            _ = _httpTask;
        }
        base.Dispose(disposing);
    }
}
