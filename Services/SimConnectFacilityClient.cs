using System.Runtime.InteropServices;
using BB711SimConnectBridge.Models;
using Microsoft.FlightSimulator.SimConnect;

namespace BB711SimConnectBridge.Services;

public sealed class SimConnectFacilityClient : IDisposable
{
    private const int WmUserSimConnect = 0x0402;
    private readonly SemaphoreSlim _requestLock = new(1, 1);
    private readonly object _connLock = new();

    private SimConnect? _simConnect;
    private Thread? _pumpThread;
    private volatile bool _disposed;

    private TaskCompletionSource<CollectedAirportFacility>? _activeTcs;
    private CollectedAirportFacility? _activeCollection;

    public bool IsConnected => _simConnect != null;
    public event Action? SimQuit;

    public void Start()
    {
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
        if (normalized.Length != 4)
            return null;

        await _requestLock.WaitAsync(cancellationToken);
        try
        {
            var sim = EnsureConnected();
            if (sim == null)
                return null;

            var tcs = new TaskCompletionSource<CollectedAirportFacility>(
                TaskCreationOptions.RunContinuationsAsynchronously);

            _activeCollection = new CollectedAirportFacility { Icao = normalized };
            _activeTcs = tcs;

            sim.RequestFacilityData(
                FacilityDefineId.AirportLayout,
                FacilityRequestId.AirportLayout,
                normalized,
                ""
            );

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
            Console.WriteLine($"[SimConnect] Error fetching {normalized}: {ex.Message}");
            Disconnect();
            return null;
        }
        finally
        {
            _activeTcs = null;
            _activeCollection = null;
            _requestLock.Release();
        }
    }

    private SimConnect? EnsureConnected()
    {
        lock (_connLock)
        {
            if (_simConnect != null)
                return _simConnect;

            try
            {
                var sim = new SimConnect("BB711SimConnectBridge", IntPtr.Zero, WmUserSimConnect, null, 0);
                RegisterDefinitions(sim);
                sim.OnRecvOpen += OnRecvOpen;
                sim.OnRecvQuit += OnRecvQuit;
                sim.OnRecvException += OnRecvException;
                sim.OnRecvFacilityData += OnRecvFacilityData;
                sim.OnRecvFacilityDataEnd += OnRecvFacilityDataEnd;
                _simConnect = sim;
                Console.WriteLine("[SimConnect] Connected to MSFS.");
                return _simConnect;
            }
            catch (COMException)
            {
                return null;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[SimConnect] Connect error: {ex.Message}");
                return null;
            }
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
        while (!_disposed)
        {
            var sim = EnsureConnected();
            if (sim != null)
            {
                try
                {
                    sim.ReceiveMessage();
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"[SimConnect] ReceiveMessage error: {ex.Message}");
                    Disconnect();
                }
                Thread.Sleep(20);
            }
            else
            {
                Thread.Sleep(2000);
            }
        }
    }

    private void OnRecvOpen(SimConnect sender, SIMCONNECT_RECV_OPEN data)
    {
        Console.WriteLine($"[SimConnect] Open: {data.szApplicationName}");
    }

    private void OnRecvQuit(SimConnect sender, SIMCONNECT_RECV data)
    {
        Console.WriteLine("[SimConnect] MSFS closed.");
        Disconnect();
        SimQuit?.Invoke();
    }

    private void OnRecvException(SimConnect sender, SIMCONNECT_RECV_EXCEPTION data)
    {
        Console.WriteLine($"[SimConnect] Exception {data.dwException} (SendID={data.dwSendID}, Index={data.dwIndex})");
    }

    private void OnRecvFacilityData(SimConnect sender, SIMCONNECT_RECV_FACILITY_DATA data)
    {
        var collection = _activeCollection;
        if (collection == null || data.UserRequestId != (uint)FacilityRequestId.AirportLayout)
            return;

        if (data.Data is not { Length: > 0 })
            return;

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
        var collection = _activeCollection;
        var tcs = _activeTcs;
        if (collection != null && tcs != null && data.RequestId == (uint)FacilityRequestId.AirportLayout)
        {
            tcs.TrySetResult(collection);
        }
    }

    private void Disconnect()
    {
        lock (_connLock)
        {
            if (_simConnect != null)
            {
                try { _simConnect.Dispose(); } catch { }
                _simConnect = null;
            }
        }
    }

    public void Dispose()
    {
        _disposed = true;
        Disconnect();
        _requestLock.Dispose();
    }
}
