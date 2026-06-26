using System.Collections.Generic;

namespace Falooping.Data;

public sealed record Region(string Id);

public sealed record Expansion(string Id, IReadOnlyDictionary<string, string> Name, int Version);

public sealed record DataCenter(string Id, string Name, string Region, bool? Inactive = null);

public sealed record World(string Id, string Name, string DataCenterId, bool? Inactive = null);

public sealed record MapData(int PixelSize, int OffsetX, int OffsetY, int SizeFactor);

public sealed record MobPoint(int Id, int X, int Y);

public sealed record Zone(
    string Id,
    IReadOnlyDictionary<string, string> Name,
    string ExpansionId,
    string TerritoryId,
    MapData Map,
    IReadOnlyList<MobPoint> MobPoints
);

public sealed record TimingValues(double? Min, double? Cap, double? Excess, double? Avg);

public sealed record SpawnTiming(TimingValues? Normal, TimingValues? Maintenance);

public sealed record Phase(
    IReadOnlyDictionary<string, string>? Name,
    IReadOnlyList<int> ZonePoiIds,
    int? TimeLimit,
    string? MobId = null
);

public sealed record SpawnWindowInfo(SpawnTiming? Timing, IReadOnlyList<Phase> Phases);

public sealed record ZoneGame(uint Id);

public sealed record Mob(
    string Id,
    IReadOnlyDictionary<string, string> Name,
    string Rank,
    string ExpansionId,
    IReadOnlyList<string> ZoneIds,
    IReadOnlyList<SpawnWindowInfo> Windows
);
