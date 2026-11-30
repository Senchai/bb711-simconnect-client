using BB711SimConnectBridge.Models;

namespace BB711SimConnectBridge.Services;

public sealed record RunwayExitDistance(string Name, int DistanceMeters);

public sealed record CalculatedRunwayLda(
    string DesignationLeft,
    string DesignationRight,
    int LengthMeters,
    int WidthMeters,
    IReadOnlyList<RunwayExitDistance> ExitsLeft,
    IReadOnlyList<RunwayExitDistance> ExitsRight,
    string LdaLeftFormatted,
    string LdaRightFormatted
);

public sealed record CalculatedAirportExitsResponse(
    bool Success,
    string Source,
    string Icao,
    int RunwayCount,
    int TaxiPointCount,
    int TaxiPathCount,
    IReadOnlyList<CalculatedRunwayLda> Runways
);

public static class RunwayExitCalculator
{
    private const double EarthRadiusMeters = 6_378_137.0;

    // MSFS TaxiPath Type values (BGL / SimConnect):
    // 0 = NONE, 1 = TAXI, 2 = RUNWAY, 3 = PARKING, 4 = PATH, 5 = CLOSED, 6 = VEHICLE
    private const int TaxiPathTypeTaxi = 1;
    private const int TaxiPathTypeRunway = 2;
    private const int TaxiPathTypePath = 4;

    public static CalculatedAirportExitsResponse Calculate(CollectedAirportFacility facility)
    {
        var refLatRad = facility.Airport.Latitude * Math.PI / 180.0;
        var cosLat = Math.Cos(refLatRad);

        // Precompute adjacency list of taxi paths per taxi point index
        var pathsByPoint = new Dictionary<int, List<SimTaxiPathStruct>>();
        foreach (var path in facility.TaxiPaths)
        {
            if (path.Start >= 0 && path.Start < facility.TaxiPoints.Count)
            {
                if (!pathsByPoint.TryGetValue(path.Start, out var list))
                {
                    list = new List<SimTaxiPathStruct>();
                    pathsByPoint[path.Start] = list;
                }
                list.Add(path);
            }

            if (path.End >= 0 && path.End < facility.TaxiPoints.Count)
            {
                if (!pathsByPoint.TryGetValue(path.End, out var list))
                {
                    list = new List<SimTaxiPathStruct>();
                    pathsByPoint[path.End] = list;
                }
                list.Add(path);
            }
        }

        var calculatedRunways = new List<CalculatedRunwayLda>();

        foreach (var rwy in facility.Runways)
        {
            var leftDesig = FormatDesignator(rwy.PrimaryNumber, rwy.PrimaryDesignator);
            var rightDesig = FormatDesignator(rwy.SecondaryNumber, rwy.SecondaryDesignator);

            // Runway center in local tangent meters relative to airport reference point
            var dLatRad = (rwy.Latitude - facility.Airport.Latitude) * Math.PI / 180.0;
            var dLonRad = (rwy.Longitude - facility.Airport.Longitude) * Math.PI / 180.0;
            var rwyCenterNorth = dLatRad * EarthRadiusMeters;
            var rwyCenterEast = dLonRad * EarthRadiusMeters * cosLat;

            var hdgRad = rwy.Heading * Math.PI / 180.0;
            var dirEast = Math.Sin(hdgRad);
            var dirNorth = Math.Cos(hdgRad);
            var halfLength = rwy.Length / 2.0;
            var halfWidth = rwy.Width / 2.0;

            // Identify taxi point indices lying along this runway
            var runwayPointIndices = new HashSet<int>();

            for (var i = 0; i < facility.TaxiPoints.Count; i++)
            {
                var pt = facility.TaxiPoints[i];
                var relEast = pt.BiasX - rwyCenterEast;
                var relNorth = pt.BiasZ - rwyCenterNorth;

                var along = relEast * dirEast + relNorth * dirNorth;
                var cross = Math.Abs(-relEast * dirNorth + relNorth * dirEast);

                if (Math.Abs(along) <= halfLength + 25.0 && cross <= halfWidth + 12.0)
                {
                    runwayPointIndices.Add(i);
                }
            }

            // Also include endpoints of TAXI_PATH segments explicitly tagged with this runway
            foreach (var path in facility.TaxiPaths)
            {
                if (path.Type == TaxiPathTypeRunway &&
                    (MatchesRunwayEnd(path.RunwayNumber, path.RunwayDesignator, rwy.PrimaryNumber, rwy.PrimaryDesignator) ||
                     MatchesRunwayEnd(path.RunwayNumber, path.RunwayDesignator, rwy.SecondaryNumber, rwy.SecondaryDesignator)))
                {
                    if (path.Start >= 0 && path.Start < facility.TaxiPoints.Count)
                        runwayPointIndices.Add(path.Start);
                    if (path.End >= 0 && path.End < facility.TaxiPoints.Count)
                        runwayPointIndices.Add(path.End);
                }
            }

            // Find named taxiway exits connected to the runway points
            var leftCandidates = new Dictionary<string, List<double>>(StringComparer.OrdinalIgnoreCase);
            var rightCandidates = new Dictionary<string, List<double>>(StringComparer.OrdinalIgnoreCase);

            foreach (var rwyPtIdx in runwayPointIndices)
            {
                if (!pathsByPoint.TryGetValue(rwyPtIdx, out var connectedPaths))
                    continue;

                var rwyPt = facility.TaxiPoints[rwyPtIdx];
                var relEast = rwyPt.BiasX - rwyCenterEast;
                var relNorth = rwyPt.BiasZ - rwyCenterNorth;
                var alongFromCenter = relEast * dirEast + relNorth * dirNorth;

                // Distance from primary end (left) and secondary end (right)
                var distFromLeftEnd = alongFromCenter + halfLength;
                var distFromRightEnd = halfLength - alongFromCenter;

                foreach (var path in connectedPaths)
                {
                    if (path.Type != TaxiPathTypeTaxi && path.Type != TaxiPathTypePath)
                        continue;

                    var otherIdx = path.Start == rwyPtIdx ? path.End : path.Start;
                    if (otherIdx < 0 || otherIdx >= facility.TaxiPoints.Count)
                        continue;

                    // We only treat segments leaving the runway corridor (or bridging to a named taxiway)
                    var taxiName = ResolveTaxiName(facility.TaxiNames, path.NameIndex);
                    if (string.IsNullOrWhiteSpace(taxiName))
                    {
                        taxiName = FindAdjacentTaxiName(otherIdx, rwyPtIdx, pathsByPoint, facility.TaxiNames);
                    }

                    if (string.IsNullOrWhiteSpace(taxiName))
                        continue;

                    // Ignore points right at the threshold / runway start (< 150m)
                    if (distFromLeftEnd >= 150.0 && distFromLeftEnd <= rwy.Length + 30.0)
                    {
                        AddCandidate(leftCandidates, taxiName, distFromLeftEnd);
                    }

                    if (distFromRightEnd >= 150.0 && distFromRightEnd <= rwy.Length + 30.0)
                    {
                        AddCandidate(rightCandidates, taxiName, distFromRightEnd);
                    }
                }
            }

            var exitsLeft = BuildSortedExits(leftCandidates);
            var exitsRight = BuildSortedExits(rightCandidates);

            calculatedRunways.Add(new CalculatedRunwayLda(
                DesignationLeft: leftDesig,
                DesignationRight: rightDesig,
                LengthMeters: (int)Math.Round(rwy.Length),
                WidthMeters: (int)Math.Round(rwy.Width),
                ExitsLeft: exitsLeft,
                ExitsRight: exitsRight,
                LdaLeftFormatted: FormatExitList(exitsLeft),
                LdaRightFormatted: FormatExitList(exitsRight)
            ));
        }

        return new CalculatedAirportExitsResponse(
            Success: true,
            Source: "simconnect",
            Icao: facility.Icao,
            RunwayCount: facility.Runways.Count,
            TaxiPointCount: facility.TaxiPoints.Count,
            TaxiPathCount: facility.TaxiPaths.Count,
            Runways: calculatedRunways
        );
    }

    private static void AddCandidate(Dictionary<string, List<double>> dict, string name, double distance)
    {
        var key = name.Trim().ToUpperInvariant();
        if (!dict.TryGetValue(key, out var list))
        {
            list = new List<double>();
            dict[key] = list;
        }
        list.Add(distance);
    }

    private static List<RunwayExitDistance> BuildSortedExits(Dictionary<string, List<double>> candidates)
    {
        return candidates
            .Select(kvp =>
            {
                // Average if multiple nodes share the same exit name on the runway edge, rounded to 5m
                var avg = kvp.Value.Average();
                var rounded = (int)(Math.Round(avg / 5.0) * 5);
                return new RunwayExitDistance(kvp.Key, rounded);
            })
            .OrderBy(x => x.DistanceMeters)
            .ThenBy(x => x.Name, StringComparer.Ordinal)
            .ToList();
    }

    private static string FormatExitList(IReadOnlyList<RunwayExitDistance> exits)
    {
        if (exits.Count == 0)
            return "";
        return string.Join(", ", exits.Select(e => $"{e.Name} {e.DistanceMeters}m"));
    }

    private static string? FindAdjacentTaxiName(
        int pointIdx,
        int excludePointIdx,
        Dictionary<int, List<SimTaxiPathStruct>> pathsByPoint,
        IReadOnlyList<string> taxiNames)
    {
        if (!pathsByPoint.TryGetValue(pointIdx, out var nextPaths))
            return null;

        foreach (var p in nextPaths)
        {
            if (p.Start == excludePointIdx || p.End == excludePointIdx)
                continue;
            if (p.Type != TaxiPathTypeTaxi && p.Type != TaxiPathTypePath)
                continue;

            var name = ResolveTaxiName(taxiNames, p.NameIndex);
            if (!string.IsNullOrWhiteSpace(name))
                return name;
        }

        return null;
    }

    private static string? ResolveTaxiName(IReadOnlyList<string> taxiNames, int nameIndex)
    {
        if (nameIndex <= 0 || nameIndex >= taxiNames.Count)
            return null;
        var raw = taxiNames[nameIndex]?.Trim();
        return string.IsNullOrWhiteSpace(raw) ? null : raw;
    }

    private static bool MatchesRunwayEnd(int pathNum, int pathDesig, int rwyNum, int rwyDesig) =>
        pathNum > 0 && pathNum == rwyNum && pathDesig == rwyDesig;

    private static string FormatDesignator(int number, int designator)
    {
        if (number <= 0 || number > 36)
            return "";

        var suffix = designator switch
        {
            1 => "L",
            2 => "R",
            3 => "C",
            5 => "A",
            6 => "B",
            _ => ""
        };
        return $"{number:D2}{suffix}";
    }
}
