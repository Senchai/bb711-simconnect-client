using System.Runtime.InteropServices;

namespace BB711SimConnectBridge.Models;

public enum FacilityDefineId : uint
{
    AirportLayout = 1,
}

public enum FacilityRequestId : uint
{
    AirportLayout = 100,
}

[StructLayout(LayoutKind.Sequential, CharSet = CharSet.Ansi, Pack = 1)]
public struct SimAirportStruct
{
    public double Latitude;
    public double Longitude;
    public double Altitude;
}

[StructLayout(LayoutKind.Sequential, CharSet = CharSet.Ansi, Pack = 1)]
public struct SimRunwayStruct
{
    public double Latitude;
    public double Longitude;
    public double Altitude;
    public float Heading;
    public float Length;
    public float Width;
    public int PrimaryNumber;
    public int PrimaryDesignator;
    public int SecondaryNumber;
    public int SecondaryDesignator;
}

[StructLayout(LayoutKind.Sequential, CharSet = CharSet.Ansi, Pack = 1)]
public struct SimTaxiPointStruct
{
    public int Type;
    public int Orientation;
    public float BiasX;
    public float BiasZ;
}

[StructLayout(LayoutKind.Sequential, CharSet = CharSet.Ansi, Pack = 1)]
public struct SimTaxiPathStruct
{
    public int Type;
    public float Width;
    public int Start;
    public int End;
    public int NameIndex;
    public int RunwayNumber;
    public int RunwayDesignator;
}

[StructLayout(LayoutKind.Sequential, CharSet = CharSet.Ansi, Pack = 1)]
public struct SimTaxiNameStruct
{
    [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
    public string Name;
}

public sealed class CollectedAirportFacility
{
    public string Icao { get; init; } = "";
    public SimAirportStruct Airport { get; set; }
    public List<SimRunwayStruct> Runways { get; } = new();
    public List<SimTaxiPointStruct> TaxiPoints { get; } = new();
    public List<SimTaxiPathStruct> TaxiPaths { get; } = new();
    public List<string> TaxiNames { get; } = new();
}
