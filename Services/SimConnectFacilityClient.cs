using System.Runtime.InteropServices;
using BB711SimConnectBridge.Models;
using Microsoft.FlightSimulator.SimConnect;

namespace BB711SimConnectBridge.Services;

public sealed class SimConnectFacilityClient : IDisposable
{
    private const int ConnectRetryDelayMs = 3000;
    private const int PostOpenSettleMs = 2000;
    private const int IdleWaitTimeoutMs = 1000;

    private sealed class PendingFacilityRequest
    {
        public string Icao { get; }
        public uint RequestId { get; }
        public TaskCompletionSource<CollectedAirportFacility> Tcs { get; }
        public CollectedAirportFacility Collection { get; }

        public PendingFacilityRequest(
            string icao,
            uint requestId,
            TaskCompletionSource<CollectedAirportFacility> tcs)
        {
            Icao = icao;
            RequestId = requestId;
            Tcs = tcs;
            Collection = new CollectedAirportFacility { Icao = icao };
        }
    }

    private readonly SemaphoreSlim _requestLock = new(1, 1);
    private readonly object _queueLock = new();
    private readonly AutoResetEvent _wakePumpEvent = new(false);
    private readonly AutoResetEvent _simConnectEvent = new(false);
    private readonly Action<string> _log;

    private SimConnect? _simConnect;
    private Thread? _pumpThread;
    private volatile bool _disposed;
    private volatile bool _isConnected;

    private long _openTimestampUtcTicks;
    private long _connectAttemptUtcTicks;
    private int _nextRequestId = 100;
    private PendingFacilityRequest? _queuedRequest;
    private PendingFacilityRequest? _activeRequest;

    public bool IsConnected => _isConnected && !_disposed;
    public event Action? SimQuit;
    public event Action? SimConnectionLost;

    public SimConnectFacilityClient(Action<string>? log = null)
    {
        _log = log ?? Console.WriteLine;
    }

    public void Start()
    {
        if (_pumpThread != null)
            return;

        _pumpThread = new Thread(PumpLoop)
        {
            IsBackground = true,
            Name = "SimConnectPump"
        };
        _pumpThread.Start();
    }

    public async Task<CalculatedAirportExitsResponse?> GetAirportExitsAsync(
        string icao,
        CancellationToken cancellationToken = default)
    {
        var normalized = (icao ?? "").Trim().ToUpperInvariant();
        if (normalized.Length != 4 || _disposed || !_isConnected)
            return null;

        await _requestLock.WaitAsync(cancellationToken);
        TaskCompletionSource<CollectedAirportFacility>? tcs = null;

        try
        {
            if (_disposed || !_isConnected)
                return null;

            tcs = new TaskCompletionSource<CollectedAirportFacility>(
                TaskCreationOptions.RunContinuationsAsynchronously);

            var requestId = unchecked((uint)Interlocked.Increment(ref _nextRequestId));
            if (requestId == 0)
                requestId = unchecked((uint)Interlocked.Increment(ref _nextRequestId));

            var request = new PendingFacilityRequest(normalized, requestId, tcs);

            lock (_queueLock)
            {
                if (_disposed || !_isConnected)
                    return null;

                _queuedRequest = request;
            }

            _wakePumpEvent.Set();

            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeoutCts.CancelAfter(TimeSpan.FromSeconds(5));
            using var reg = timeoutCts.Token.Register(() => tcs.TrySetCanceled());

            var facility = await tcs.Task;
            return RunwayExitCalculator.Calculate(facility);
        }
        catch (OperationCanceledException)
        {
            return null;
        }
        catch (Exception ex)
        {
            _log($"[SimConnect] Error fetching {normalized}: {ex.Message}");
            return null;
        }
        finally
        {
            if (tcs != null)
            {
                lock (_queueLock)
                {
                    if (ReferenceEquals(_queuedRequest?.Tcs, tcs))
                        _queuedRequest = null;
                    if (ReferenceEquals(_activeRequest?.Tcs, tcs))
                        _activeRequest = null;
                }
            }

            try
            {
                _requestLock.Release();
            }
            catch (ObjectDisposedException)
            {
                // Ignore if client is shutting down
            }
        }
    }

    private bool TryConnectOnPumpThread()
    {
        if (_simConnect != null)
            return true;

        if (!MsfsProcessMonitor.IsMsfsProcessRunning())
            return false;

        try
        {
            // Use WaitHandle-driven SimConnect notification (no Win32 HWND needed, zero busy polling)
            var sim = new SimConnect("BB711SimConnectBridge", IntPtr.Zero, 0, _simConnectEvent, 0);
            sim.OnRecvOpen += OnRecvOpen;
            sim.OnRecvQuit += OnRecvQuit;
            sim.OnRecvException += OnRecvException;
            sim.OnRecvFacilityData += OnRecvFacilityData;
            sim.OnRecvFacilityDataEnd += OnRecvFacilityDataEnd;
            _simConnect = sim;
            _isConnected = false; // Becomes true strictly inside OnRecvOpen after definitions register
            Interlocked.Exchange(ref _connectAttemptUtcTicks, DateTime.UtcNow.Ticks);
            _log("[SimConnect] Pipe opened — waiting for OnRecvOpen handshake...");
            return true;
        }
        catch (COMException)
        {
            return false;
        }
        catch (Exception ex)
        {
            _log($"[SimConnect] Connect error: {ex.Message}");
            return false;
        }
    }

    private static void RegisterDefinitions(SimConnect sim)
    {
        sim.AddToFacilityDefinition(FacilityDefineId.AirportLayout, "OPEN AIRPORT");
        sim.AddToFacilityDefinition(FacilityDefineId.AirportLayout, "LATITUDE");
        sim.AddToFacilityDefinition(FacilityDefineId.AirportLayout, "LONGITUDE");
        sim.AddToFacilityDefinition(FacilityDefineId.AirportLayout, "ALTITUDE");

        sim.AddToFacilityDefinition(FacilityDefineId.AirportLayout, "OPEN RUNWAY");
        sim.AddToFacilityDefinition(FacilityDefineId.AirportLayout, "LATITUDE");
        sim.AddToFacilityDefinition(FacilityDefineId.AirportLayout, "LONGITUDE");
        sim.AddToFacilityDefinition(FacilityDefineId.AirportLayout, "ALTITUDE");
        sim.AddToFacilityDefinition(FacilityDefineId.AirportLayout, "HEADING");
        sim.AddToFacilityDefinition(FacilityDefineId.AirportLayout, "LENGTH");
        sim.AddToFacilityDefinition(FacilityDefineId.AirportLayout, "WIDTH");
        sim.AddToFacilityDefinition(FacilityDefineId.AirportLayout, "PRIMARY_NUMBER");
        sim.AddToFacilityDefinition(FacilityDefineId.AirportLayout, "PRIMARY_DESIGNATOR");
        sim.AddToFacilityDefinition(FacilityDefineId.AirportLayout, "SECONDARY_NUMBER");
        sim.AddToFacilityDefinition(FacilityDefineId.AirportLayout, "SECONDARY_DESIGNATOR");
        sim.AddToFacilityDefinition(FacilityDefineId.AirportLayout, "CLOSE RUNWAY");

        sim.AddToFacilityDefinition(FacilityDefineId.AirportLayout, "OPEN TAXI_POINT");
        sim.AddToFacilityDefinition(FacilityDefineId.AirportLayout, "TYPE");
        sim.AddToFacilityDefinition(FacilityDefineId.AirportLayout, "ORIENTATION");
        sim.AddToFacilityDefinition(FacilityDefineId.AirportLayout, "BIAS_X");
        sim.AddToFacilityDefinition(FacilityDefineId.AirportLayout, "BIAS_Z");
        sim.AddToFacilityDefinition(FacilityDefineId.AirportLayout, "CLOSE TAXI_POINT");

        sim.AddToFacilityDefinition(FacilityDefineId.AirportLayout, "OPEN TAXI_PATH");
        sim.AddToFacilityDefinition(FacilityDefineId.AirportLayout, "TYPE");
        sim.AddToFacilityDefinition(FacilityDefineId.AirportLayout, "WIDTH");
        sim.AddToFacilityDefinition(FacilityDefineId.AirportLayout, "START");
        sim.AddToFacilityDefinition(FacilityDefineId.AirportLayout, "END");
        sim.AddToFacilityDefinition(FacilityDefineId.AirportLayout, "NAME_INDEX");
        sim.AddToFacilityDefinition(FacilityDefineId.AirportLayout, "RUNWAY_NUMBER");
        sim.AddToFacilityDefinition(FacilityDefineId.AirportLayout, "RUNWAY_DESIGNATOR");
        sim.AddToFacilityDefinition(FacilityDefineId.AirportLayout, "CLOSE TAXI_PATH");

        sim.AddToFacilityDefinition(FacilityDefineId.AirportLayout, "OPEN TAXI_NAME");
        sim.AddToFacilityDefinition(FacilityDefineId.AirportLayout, "NAME");
        sim.AddToFacilityDefinition(FacilityDefineId.AirportLayout, "CLOSE TAXI_NAME");

        sim.AddToFacilityDefinition(FacilityDefineId.AirportLayout, "CLOSE AIRPORT");

        sim.RegisterFacilityDataDefineStruct<SimAirportStruct>(SIMCONNECT_FACILITY_DATA_TYPE.AIRPORT);
        sim.RegisterFacilityDataDefineStruct<SimRunwayStruct>(SIMCONNECT_FACILITY_DATA_TYPE.RUNWAY);
        sim.RegisterFacilityDataDefineStruct<SimTaxiPointStruct>(SIMCONNECT_FACILITY_DATA_TYPE.TAXI_POINT);
        sim.RegisterFacilityDataDefineStruct<SimTaxiPathStruct>(SIMCONNECT_FACILITY_DATA_TYPE.TAXI_PATH);
        sim.RegisterFacilityDataDefineStruct<SimTaxiNameStruct>(SIMCONNECT_FACILITY_DATA_TYPE.TAXI_NAME);
    }

    private void PumpLoop()
    {
        var waitHandles = new WaitHandle[] { _wakePumpEvent, _simConnectEvent };

        try
        {
            while (!_disposed)
            {
                if (_simConnect == null)
                {
                    if (!TryConnectOnPumpThread())
                    {
                        CancelPendingRequests();
                        WaitPumpWakeSignal(ConnectRetryDelayMs);
                        continue;
                    }
                }

                // Reset stale pipe if MSFS never answered Open within 10 seconds (e.g. during boot)
                if (!_isConnected)
                {
                    var attemptElapsedMs =
                        (DateTime.UtcNow.Ticks - Interlocked.Read(ref _connectAttemptUtcTicks))
                        / TimeSpan.TicksPerMillisecond;
                    if (attemptElapsedMs > 10000)
                    {
                        _log("[SimConnect] OnRecvOpen handshake timed out — retrying.");
                        DisconnectOnPumpThread(notifyLost: false);
                        WaitPumpWakeSignal(ConnectRetryDelayMs);
                        continue;
                    }
                }

                // Dispatch pending HTTP facility request strictly on SimConnectPump after Open + settle
                PendingFacilityRequest? nextRequest = null;
                if (_isConnected)
                {
                    var sinceOpenMs =
                        (DateTime.UtcNow.Ticks - Interlocked.Read(ref _openTimestampUtcTicks))
                        / TimeSpan.TicksPerMillisecond;
                    if (sinceOpenMs >= PostOpenSettleMs)
                    {
                        lock (_queueLock)
                        {
                            if (_queuedRequest != null)
                            {
                                nextRequest = _queuedRequest;
                                _queuedRequest = null;
                                _activeRequest = nextRequest;
                            }
                        }
                    }
                }

                if (nextRequest != null && _simConnect != null)
                {
                    try
                    {
                        _log($"[SimConnect] RequestFacilityData {nextRequest.Icao} (id={nextRequest.RequestId})");
                        _simConnect.RequestFacilityData(
                            FacilityDefineId.AirportLayout,
                            (FacilityRequestId)nextRequest.RequestId,
                            nextRequest.Icao,
                            ""
                        );
                    }
                    catch (Exception ex)
                    {
                        _log($"[SimConnect] RequestFacilityData error ({nextRequest.Icao}): {ex.Message}");
                        nextRequest.Tcs.TrySetException(ex);
                        DisconnectOnPumpThread(notifyLost: true);
                        WaitPumpWakeSignal(ConnectRetryDelayMs);
                        continue;
                    }
                }

                try
                {
                    _simConnect?.ReceiveMessage();
                }
                catch (Exception ex)
                {
                    _log($"[SimConnect] ReceiveMessage error: {ex.Message}");
                    DisconnectOnPumpThread(notifyLost: true);
                    WaitPumpWakeSignal(ConnectRetryDelayMs);
                    continue;
                }

                WaitAnySignal(waitHandles, IdleWaitTimeoutMs);
            }
        }
        finally
        {
            DisconnectOnPumpThread(notifyLost: false);
        }
    }

    private void WaitPumpWakeSignal(int millisecondsTimeout)
    {
        if (_disposed)
            return;

        try
        {
            _wakePumpEvent.WaitOne(millisecondsTimeout);
        }
        catch (ObjectDisposedException)
        {
            // Ignore during shutdown
        }
    }

    private void WaitAnySignal(WaitHandle[] handles, int millisecondsTimeout)
    {
        if (_disposed)
            return;

        try
        {
            WaitHandle.WaitAny(handles, millisecondsTimeout);
        }
        catch (ObjectDisposedException)
        {
            // Ignore during shutdown
        }
    }

    private void OnRecvOpen(SimConnect sender, SIMCONNECT_RECV_OPEN data)
    {
        try
        {
            RegisterDefinitions(sender);
            Interlocked.Exchange(ref _openTimestampUtcTicks, DateTime.UtcNow.Ticks);
            _isConnected = true;
            _log($"[SimConnect] Open: {data.szApplicationName} (definitions registered)");
        }
        catch (Exception ex)
        {
            _log($"[SimConnect] Failed to register facility definitions on Open: {ex.Message}");
            DisconnectOnPumpThread(notifyLost: false);
        }
    }

    private void OnRecvQuit(SimConnect sender, SIMCONNECT_RECV data)
    {
        _log("[SimConnect] MSFS closed (OnRecvQuit).");
        DisconnectOnPumpThread(notifyLost: false);
        SimQuit?.Invoke();
    }

    private void OnRecvException(SimConnect sender, SIMCONNECT_RECV_EXCEPTION data)
    {
        _log($"[SimConnect] Exception {data.dwException} (SendID={data.dwSendID}, Index={data.dwIndex})");
    }

    private void OnRecvFacilityData(SimConnect sender, SIMCONNECT_RECV_FACILITY_DATA data)
    {
        PendingFacilityRequest? active;
        lock (_queueLock)
        {
            active = _activeRequest;
        }

        if (active == null || data.UserRequestId != active.RequestId)
            return;

        if (data.Data is not { Length: > 0 })
            return;

        var collection = active.Collection;

        switch (data.Type)
        {
            case (uint)SIMCONNECT_FACILITY_DATA_TYPE.AIRPORT:
                if (data.Data[0] is SimAirportStruct airport)
                    collection.Airport = airport;
                break;

            case (uint)SIMCONNECT_FACILITY_DATA_TYPE.RUNWAY:
                foreach (var item in data.Data)
                    if (item is SimRunwayStruct rwy)
                        collection.Runways.Add(rwy);
                break;

            case (uint)SIMCONNECT_FACILITY_DATA_TYPE.TAXI_POINT:
                foreach (var item in data.Data)
                    if (item is SimTaxiPointStruct pt)
                        collection.TaxiPoints.Add(pt);
                break;

            case (uint)SIMCONNECT_FACILITY_DATA_TYPE.TAXI_PATH:
                foreach (var item in data.Data)
                    if (item is SimTaxiPathStruct path)
                        collection.TaxiPaths.Add(path);
                break;

            case (uint)SIMCONNECT_FACILITY_DATA_TYPE.TAXI_NAME:
                foreach (var item in data.Data)
                    if (item is SimTaxiNameStruct name)
                        collection.TaxiNames.Add(name.Name ?? "");
                break;
        }
    }

    private void OnRecvFacilityDataEnd(SimConnect sender, SIMCONNECT_RECV_FACILITY_DATA_END data)
    {
        PendingFacilityRequest? active;
        lock (_queueLock)
        {
            active = _activeRequest;
            if (active != null && data.RequestId == active.RequestId)
                _activeRequest = null;
        }

        if (active != null && data.RequestId == active.RequestId)
        {
            active.Tcs.TrySetResult(active.Collection);
        }
    }

    private void CancelPendingRequests()
    {
        PendingFacilityRequest? queued;
        PendingFacilityRequest? active;
        lock (_queueLock)
        {
            queued = _queuedRequest;
            active = _activeRequest;
            _queuedRequest = null;
            _activeRequest = null;
        }

        queued?.Tcs.TrySetCanceled();
        active?.Tcs.TrySetCanceled();
    }

    private void DisconnectOnPumpThread(bool notifyLost)
    {
        var wasConnected = _isConnected || _simConnect != null;
        _isConnected = false;
        CancelPendingRequests();

        if (_simConnect != null)
        {
            try { _simConnect.Dispose(); } catch { }
            _simConnect = null;
        }

        if (notifyLost && wasConnected && !_disposed)
        {
            SimConnectionLost?.Invoke();
        }
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        _isConnected = false;
        CancelPendingRequests();

        try { _wakePumpEvent.Set(); } catch { }

        if (_pumpThread != null && _pumpThread.IsAlive && Thread.CurrentThread != _pumpThread)
        {
            _pumpThread.Join(1500);
        }

        try { _wakePumpEvent.Dispose(); } catch { }
        try { _simConnectEvent.Dispose(); } catch { }
        try { _requestLock.Dispose(); } catch { }
    }
}
