using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace Falooping.Data;

public sealed class GameData
{
    public IReadOnlyList<Region> Regions { get; }
    public IReadOnlyDictionary<string, Expansion> Expansions { get; }
    public IReadOnlyDictionary<string, DataCenter> DataCenters { get; }
    public IReadOnlyDictionary<string, World> Worlds { get; }
    public IReadOnlyDictionary<string, Zone> Zones { get; }
    public IReadOnlyDictionary<string, ZoneGame> ZonesGame { get; }
    public IReadOnlyDictionary<string, Mob> Mobs { get; }

    public IReadOnlyDictionary<string, (DataCenter DataCenter, string Region)> WorldByName { get; }
    public IReadOnlyDictionary<string, IReadOnlyList<Mob>> MobsByZone { get; }
    public IReadOnlyDictionary<int, MobPoint> PointsById { get; }
    public IReadOnlyDictionary<(string ZoneId, string MobId, int PhaseNum), int[]> PhasePoiLookup { get; }

    public GameData(string dataDirectory)
    {
        var regions = ParseRegions(Path.Combine(dataDirectory, "regions.json"));
        var expansions = ParseExpansions(Path.Combine(dataDirectory, "expansions.json"));
        var dataCenters = ParseDataCenters(Path.Combine(dataDirectory, "datacenters.json"));
        var worlds = ParseWorlds(Path.Combine(dataDirectory, "worlds.json"));
        var zones = ParseZones(Path.Combine(dataDirectory, "zones.json"));
        var zonesGame = ParseZonesGame(Path.Combine(dataDirectory, "game.json"));
        var mobs = ParseMobs(Path.Combine(dataDirectory, "mobs.json"));

        Regions = regions;
        Expansions = expansions;
        DataCenters = dataCenters;
        Worlds = worlds;
        Zones = zones;
        ZonesGame = zonesGame;
        Mobs = mobs;

        WorldByName = BuildWorldIndex(worlds, dataCenters);
        MobsByZone = BuildMobsByZoneIndex(mobs);
        PointsById = BuildPointIndex(zones);
        PhasePoiLookup = BuildPhasePoiLookup(mobs);
    }

    private static List<Region> ParseRegions(string path)
    {
        var json = File.ReadAllText(path);
        var arr = JsonSerializer.Deserialize<string[]>(json);
        return arr?.Select(r => new Region(r)).ToList() ?? [];
    }

    private static Dictionary<string, Expansion> ParseExpansions(string path)
    {
        var json = File.ReadAllText(path);
        using var doc = JsonDocument.Parse(json);
        var result = new Dictionary<string, Expansion>();

        foreach (var entry in doc.RootElement.EnumerateObject())
        {
            var el = entry.Value;
            result[entry.Name] = new Expansion(
                Id: el.GetProperty("id").GetString()!,
                Name: ParseNames(el.GetProperty("name")),
                Version: el.GetProperty("version").GetInt32()
            );
        }

        return result;
    }

    private static Dictionary<string, DataCenter> ParseDataCenters(string path)
    {
        var json = File.ReadAllText(path);
        using var doc = JsonDocument.Parse(json);
        var result = new Dictionary<string, DataCenter>();

        foreach (var entry in doc.RootElement.EnumerateObject())
        {
            var el = entry.Value;
            result[entry.Name] = new DataCenter(
                Id: el.GetProperty("id").GetString()!,
                Name: el.GetProperty("name").GetString()!,
                Region: el.GetProperty("region").GetString()!,
                Inactive: el.TryGetProperty("inactive", out var ia) ? ia.GetBoolean() : null
            );
        }

        return result;
    }

    private static Dictionary<string, World> ParseWorlds(string path)
    {
        var json = File.ReadAllText(path);
        using var doc = JsonDocument.Parse(json);
        var result = new Dictionary<string, World>();

        foreach (var entry in doc.RootElement.EnumerateObject())
        {
            var el = entry.Value;
            result[entry.Name] = new World(
                Id: el.GetProperty("id").GetString()!,
                Name: el.GetProperty("name").GetString()!,
                DataCenterId: el.GetProperty("dataCenterId").GetString()!,
                Inactive: el.TryGetProperty("inactive", out var ia) ? ia.GetBoolean() : null
            );
        }

        return result;
    }

    private static Dictionary<string, Zone> ParseZones(string path)
    {
        var json = File.ReadAllText(path);
        using var doc = JsonDocument.Parse(json);
        var result = new Dictionary<string, Zone>();

        foreach (var entry in doc.RootElement.EnumerateObject())
        {
            var el = entry.Value;
            var map = el.GetProperty("map");

            result[entry.Name] = new Zone(
                Id: el.GetProperty("id").GetString()!,
                Name: ParseNames(el.GetProperty("name")),
                ExpansionId: el.GetProperty("expansionId").GetString()!,
                TerritoryId: el.GetProperty("territoryId").GetString()!,
                Map: new MapData(
                    PixelSize: map.GetProperty("pixelSize").GetInt32(),
                    OffsetX: map.GetProperty("offset").GetProperty("x").GetInt32(),
                    OffsetY: map.GetProperty("offset").GetProperty("y").GetInt32(),
                    SizeFactor: map.GetProperty("sizeFactor").GetInt32()
                ),
                MobPoints: ParseMobPoints(el.GetProperty("pois"))
            );
        }

        return result;
    }

    private static Dictionary<string, ZoneGame> ParseZonesGame(string path)
    {
        var json = File.ReadAllText(path);
        using var doc = JsonDocument.Parse(json);
        var result = new Dictionary<string, ZoneGame>();

        var zones = doc.RootElement.GetProperty("zones");

        foreach (var entry in zones.EnumerateObject())
        {
            result[entry.Name] = new ZoneGame(
                Id: entry.Value.GetProperty("id").GetUInt32()
            );
        }

        return result;
    }

    private static List<MobPoint> ParseMobPoints(JsonElement pois)
    {
        var result = new List<MobPoint>();

        foreach (var poi in pois.EnumerateArray())
        {
            if (!poi.TryGetProperty("type", out var typeProp))
                continue;

            if (typeProp.GetString() != "mob")
                continue;

            var location = poi.GetProperty("location").GetString()!;
            var parts = location.Split(',');
            var x = int.Parse(parts[0]);
            var y = int.Parse(parts[1]);

            result.Add(new MobPoint(
                Id: poi.GetProperty("id").GetInt32(),
                X: x,
                Y: y
            ));
        }

        return result;
    }

    private static Dictionary<string, Mob> ParseMobs(string path)
    {
        var json = File.ReadAllText(path);
        using var doc = JsonDocument.Parse(json);
        var result = new Dictionary<string, Mob>();

        foreach (var entry in doc.RootElement.EnumerateObject())
        {
            var el = entry.Value;
            var rank = el.GetProperty("rank").GetString()!;

            if (rank is not ("S" or "SS" or "F"))
                continue;

            var windows = new List<SpawnWindowInfo>();
            foreach (var win in el.GetProperty("windows").EnumerateArray())
            {
                windows.Add(ParseSpawnWindow(win));
            }

            result[entry.Name] = new Mob(
                Id: el.GetProperty("id").GetString()!,
                Name: ParseNames(el.GetProperty("name")),
                Rank: rank,
                ExpansionId: el.GetProperty("expansionId").GetString()!,
                ZoneIds: el.GetProperty("zoneIds").EnumerateArray().Select(z => z.GetString()!).ToList(),
                Windows: windows
            );
        }

        return result;
    }

    private static SpawnWindowInfo ParseSpawnWindow(JsonElement el)
    {
        SpawnTiming? timing = null;
        if (el.TryGetProperty("timing", out var timingEl))
        {
            TimingValues? normal = null;
            if (timingEl.TryGetProperty("normal", out var n))
                normal = ParseTimingValues(n);

            TimingValues? maintenance = null;
            if (timingEl.TryGetProperty("maintenance", out var m))
                maintenance = ParseTimingValues(m);

            timing = new SpawnTiming(normal, maintenance);
        }

        var phases = new List<Phase>();
        foreach (var phaseEl in el.GetProperty("phases").EnumerateArray())
        {
            IReadOnlyDictionary<string, string>? name = null;
            if (phaseEl.TryGetProperty("name", out var nameEl))
                name = ParseNames(nameEl);

            int? timeLimit = null;
            if (phaseEl.TryGetProperty("timeLimit", out var tl))
                timeLimit = tl.GetInt32();

            string? mobId = null;
            if (phaseEl.TryGetProperty("mobId", out var mobIdEl))
                mobId = mobIdEl.GetString();

            var zonePoiIds = phaseEl.GetProperty("zonePoiIds")
                .EnumerateArray()
                .Select(z => z.GetInt32())
                .ToList();

            phases.Add(new Phase(name, zonePoiIds, timeLimit, mobId));
        }

        return new SpawnWindowInfo(timing, phases);
    }

    private static TimingValues ParseTimingValues(JsonElement el)
    {
        return new TimingValues(
            Min: el.TryGetProperty("min", out var min) ? min.GetDouble() : null,
            Cap: el.TryGetProperty("cap", out var cap) ? cap.GetDouble() : null,
            Excess: el.TryGetProperty("excess", out var excess) ? excess.GetDouble() : null,
            Avg: el.TryGetProperty("avg", out var avg) ? avg.GetDouble() : null
        );
    }

    private static Dictionary<string, string> ParseNames(JsonElement el)
    {
        var result = new Dictionary<string, string>();
        foreach (var prop in el.EnumerateObject())
        {
            result[prop.Name] = prop.Value.GetString() ?? "";
        }

        return result;
    }

    private static IReadOnlyDictionary<string, (DataCenter, string)> BuildWorldIndex(
        IReadOnlyDictionary<string, World> worlds,
        IReadOnlyDictionary<string, DataCenter> dataCenters)
    {
        var index = new Dictionary<string, (DataCenter, string)>(StringComparer.OrdinalIgnoreCase);

        foreach (var (_, world) in worlds)
        {
            if (dataCenters.TryGetValue(world.DataCenterId, out var dc))
            {
                index[world.Name] = (dc, dc.Region);
            }
        }

        return index;
    }

    private static IReadOnlyDictionary<string, IReadOnlyList<Mob>> BuildMobsByZoneIndex(
        IReadOnlyDictionary<string, Mob> mobs)
    {
        var index = new Dictionary<string, List<Mob>>();

        foreach (var (_, mob) in mobs)
        {
            foreach (var zoneId in mob.ZoneIds)
            {
                if (!index.TryGetValue(zoneId, out var list))
                {
                    list = new List<Mob>();
                    index[zoneId] = list;
                }

                list.Add(mob);
            }
        }

        return index.ToDictionary(kvp => kvp.Key, kvp => (IReadOnlyList<Mob>)kvp.Value);
    }

    private static IReadOnlyDictionary<int, MobPoint> BuildPointIndex(
        IReadOnlyDictionary<string, Zone> zones)
    {
        var index = new Dictionary<int, MobPoint>();

        foreach (var (_, zone) in zones)
        {
            foreach (var point in zone.MobPoints)
            {
                index[point.Id] = point;
            }
        }

        return index;
    }

    private static IReadOnlyDictionary<(string ZoneId, string MobId, int PhaseNum), int[]> BuildPhasePoiLookup(
        IReadOnlyDictionary<string, Mob> mobs)
    {
        var lookup = new Dictionary<(string, string, int), int[]>();

        foreach (var (_, mob) in mobs)
        {
            foreach (var window in mob.Windows)
            {
                for (var i = 0; i < window.Phases.Count; i++)
                {
                    var phase = window.Phases[i];
                    if (phase.MobId == null)
                        continue;

                    foreach (var zoneId in mob.ZoneIds)
                    {
                        var key = (zoneId, phase.MobId, i);
                        lookup[key] = phase.ZonePoiIds.ToArray();
                    }
                }
            }
        }

        return lookup;
    }
}
