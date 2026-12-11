using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Dalamud.Game.Text.SeStringHandling;
using Falooping.Config;
using Falooping.Data;

namespace Falooping.Processing;

public class SocketEventProcessor
{
    private readonly Configuration _config;
    private readonly GameData _gameData;
    private readonly IDictionary<string, ActiveSpawnInfo> _activeSpawns;

    public SocketEventProcessor(Configuration config, GameData gameData, IDictionary<string, ActiveSpawnInfo> activeSpawns)
    {
        _config = config;
        _gameData = gameData;
        _activeSpawns = activeSpawns;
    }

    public void ProcessEvent(JsonElement data)
    {
        Notification.Trace(TraceType.EventReceived, data.ToString());

        if (!data.TryGetProperty("type", out var typeProp))
            return;

        var type = typeProp.GetString();
        if (type != "mob")
            return;

        if (!data.TryGetProperty("subType", out var subTypeProp))
            return;

        var subType = subTypeProp.GetString();
        if (subType != "report")
            return;

        if (!data.TryGetProperty("data", out var inner))
            return;

        if (!inner.TryGetProperty("action", out var actionProp))
            return;

        var action = actionProp.GetString();
        if (action == null)
            return;

        switch (action)
        {
            case "spawn":
                HandleSpawn(inner);
                break;
            case "death":
                HandleDeath(inner);
                break;
            case "death_undo":
            case "spawn_false":
                HandleUndo(inner, action);
                break;
            case "spawn_location":
                HandleSpawnLocation(inner);
                break;
            case "spawn_progress":
                HandleSpawnProgress(inner);
                break;
            case "spawn_release":
                HandleSpawnRelease(inner);
                break;
        }
    }

    private static string SpawnKey(string mobId, string worldId) => $"{mobId}|{worldId}";

    private bool ShouldNotify(string mobId, string worldId) =>
        FilterUtil.ShouldDisplay(mobId, worldId, _gameData, _config);

    private bool IsInHomeRegion(string worldId)
    {
        if (string.IsNullOrEmpty(Plugin.HomeDatacenter))
            return false;

        if (!_gameData.Worlds.TryGetValue(worldId, out var world))
            return false;

        if (string.Equals(world.DataCenterId, Plugin.HomeDatacenter, StringComparison.OrdinalIgnoreCase))
            return true;

        return !string.IsNullOrEmpty(Plugin.HomeRegion)
            && _gameData.DataCenters.TryGetValue(world.DataCenterId, out var dc)
            && string.Equals(dc.Region, Plugin.HomeRegion, StringComparison.OrdinalIgnoreCase);
    }

    private void HandleSpawn(JsonElement data)
    {
        var id = data.TryGetProperty("id", out var idEl) ? idEl : default;
        var payload = data.TryGetProperty("data", out var dataEl) ? dataEl : default;

        var mobId = id.TryGetProperty("mobId", out var m) ? m.GetString() ?? "" : "";
        var worldId = id.TryGetProperty("worldId", out var w) ? w.GetString() ?? "" : "";

        if (!IsInHomeRegion(worldId)) return;
        if (!_gameData.Mobs.ContainsKey(mobId)) return;
        var zoneId2 = payload.TryGetProperty("zoneId2", out var z2) ? z2.GetString() : null;

        var poiIds = payload.ValueKind != JsonValueKind.Undefined && payload.TryGetProperty("zonePoiIds", out var poiArr)
            ? poiArr.EnumerateArray().Select(p => p.GetInt32()).ToList()
            : null;

        var report = new SpawnReport(
            MobId: mobId,
            WorldId: worldId,
            Action: ReportAction.Spawn,
            ZoneId: id.TryGetProperty("zoneId", out var z) ? z.GetString() : null,
            ZoneId2: zoneId2,
            ZoneInstance: id.TryGetProperty("zoneInstance", out var zi) ? zi.GetInt32() : 0,
            PhaseNum: id.TryGetProperty("phaseNum", out var pn) ? pn.GetInt32() : 0,
            Timestamp: payload.TryGetProperty("timestamp", out var ts) ? ts.GetString() : null,
            ZonePoiIds: poiIds
        );

        var phaseNum = id.TryGetProperty("phaseNum", out var pn2) ? pn2.GetInt32() : 0;

        var zoneKey = report.ZoneId2 ?? report.ZoneId;
        var mobName = ResolveMobName(mobId);
        var worldName = ResolveWorldName(worldId);
        var rank = ResolveMobRank(mobId);

        _activeSpawns[SpawnKey(mobId, worldId)] = new ActiveSpawnInfo(
            MobName: mobName,
            WorldDisplayName: worldName,
            Rank: rank,
            ZoneKey: zoneKey,
            ZonePoiIds: poiIds,
            ZonePoiId: null,
            SpawnedAt: DateTime.UtcNow
        );

        Notification.NotifyReport(ReportAction.Spawn, report);
        LogResolvedInfo(report, poiIds, null);

        if (ShouldNotify(mobId, worldId))
            PrintChatSpawn(mobName, worldName, zoneKey, poiIds, null, phaseNum > 0 ? phaseNum : null);
    }

    private void HandleSpawnRelease(JsonElement data)
    {
        var id = data.TryGetProperty("id", out var idEl) ? idEl : default;
        var payload = data.TryGetProperty("data", out var dataEl) ? dataEl : default;

        var mobId = id.TryGetProperty("mobId", out var m) ? m.GetString() ?? "" : "";
        var worldId = id.TryGetProperty("worldId", out var w) ? w.GetString() ?? "" : "";

        if (!IsInHomeRegion(worldId)) return;
        if (!_gameData.Mobs.ContainsKey(mobId)) return;

        var key = SpawnKey(mobId, worldId);
        if (!_activeSpawns.TryGetValue(key, out var existing))
            return;

        var spawnedAt = DateTime.UtcNow;
        if (payload.ValueKind != JsonValueKind.Undefined
            && payload.TryGetProperty("timestamp", out var ts)
            && ts.ValueKind == JsonValueKind.Number)
            spawnedAt = DateTimeOffset.FromUnixTimeMilliseconds(ts.GetInt64()).UtcDateTime;

        _activeSpawns[key] = existing with { SpawnedAt = spawnedAt };
    }

    private void HandleDeath(JsonElement data)
    {
        var id = data.TryGetProperty("id", out var idEl) ? idEl : default;
        var payload = data.TryGetProperty("data", out var dataEl) ? dataEl : default;

        string? startedAt = payload.TryGetProperty("startedAt", out var sa) ? sa.GetString() : null;

        var mobId = id.TryGetProperty("mobId", out var m) ? m.GetString() ?? "" : "";
        var worldId = id.TryGetProperty("worldId", out var w) ? w.GetString() ?? "" : "";
        if (!IsInHomeRegion(worldId)) return;
        if (!_gameData.Mobs.ContainsKey(mobId)) return;
        var phaseNum = id.TryGetProperty("phaseNum", out var pn) ? pn.GetInt32() : 0;

        var report = new SpawnReport(
            MobId: mobId,
            WorldId: worldId,
            Action: ReportAction.Death,
            ZoneId: id.TryGetProperty("zoneId", out var z) ? z.GetString() : null,
            ZoneInstance: id.TryGetProperty("zoneInstance", out var zi) ? zi.GetInt32() : 0,
            PhaseNum: phaseNum,
            Timestamp: startedAt
        );

        var key = SpawnKey(mobId, worldId);
        var wasTracked = _activeSpawns.Remove(key);

        Notification.NotifyReport(ReportAction.Death, report);
        if ((wasTracked || _config.ReportUntrackedDeaths) && ShouldNotify(mobId, worldId))
            PrintChatDeath(ResolveMobName(mobId), ResolveWorldName(worldId));
    }

    private void HandleSpawnProgress(JsonElement data)
    {
        var id = data.TryGetProperty("id", out var idEl) ? idEl : default;
        var payload = data.TryGetProperty("data", out var dataEl) ? dataEl : default;

        var mobId = id.TryGetProperty("mobId", out var m) ? m.GetString() ?? "" : "";
        var worldId = id.TryGetProperty("worldId", out var w) ? w.GetString() ?? "" : "";

        if (!IsInHomeRegion(worldId)) return;
        if (!_gameData.Mobs.ContainsKey(mobId)) return;

        var phaseNum = id.TryGetProperty("phaseNum", out var pn) ? pn.GetInt32() : 0;

        var report = new SpawnReport(
            MobId: mobId,
            WorldId: worldId,
            Action: ReportAction.Spawn,
            ZoneId: id.TryGetProperty("zoneId", out var z) ? z.GetString() : null,
            ZoneId2: null,
            ZoneInstance: 0,
            PhaseNum: phaseNum,
            Timestamp: payload.TryGetProperty("timestamp", out var ts) ? ts.GetString() : null
        );

        var zoneKey = report.ZoneId;
        var mobName = ResolveMobName(mobId);
        var worldName = ResolveWorldName(worldId);

        int[]? poiIds = null;
        if (zoneKey != null && phaseNum > 0 && _gameData.PhasePoiLookup.TryGetValue((zoneKey, mobId, phaseNum), out var lookedUp))
            poiIds = lookedUp;

        _activeSpawns[SpawnKey(mobId, worldId)] = new ActiveSpawnInfo(
            MobName: mobName,
            WorldDisplayName: worldName,
            Rank: ResolveMobRank(mobId),
            ZoneKey: zoneKey,
            ZonePoiIds: poiIds,
            ZonePoiId: null,
            SpawnedAt: DateTime.UtcNow
        );

        Notification.NotifyReport(ReportAction.Spawn, report);
        if (ShouldNotify(mobId, worldId))
            PrintChatSpawn(mobName, worldName, zoneKey, poiIds, null, phaseNum);
    }

    private void HandleUndo(JsonElement data, string action)
    {
        var id = data.TryGetProperty("id", out var idEl) ? idEl : default;
        var payload = data.TryGetProperty("data", out var dataEl) ? dataEl : default;

        string? timestamp = null;
        if (payload.ValueKind != JsonValueKind.Undefined)
        {
            if (payload.TryGetProperty("timestamp", out var ts))
                timestamp = ts.GetString();
            else if (payload.TryGetProperty("startedAt", out var sa))
                timestamp = sa.GetString();
        }

        var mobId = id.TryGetProperty("mobId", out var m) ? m.GetString() ?? "" : "";
        var worldId = id.TryGetProperty("worldId", out var w) ? w.GetString() ?? "" : "";
        if (!IsInHomeRegion(worldId)) return;
        if (!_gameData.Mobs.ContainsKey(mobId)) return;

        var report = new SpawnReport(
            MobId: mobId,
            WorldId: worldId,
            Action: ReportAction.UndoSpawn,
            ZoneId: id.TryGetProperty("zoneId", out var z) ? z.GetString() : null,
            ZoneInstance: 0,
            PhaseNum: 0,
            Timestamp: timestamp
        );

        var wasTracked = _activeSpawns.Remove(SpawnKey(mobId, worldId));

        Notification.NotifyReport(ReportAction.UndoSpawn, report);
        if (wasTracked && ShouldNotify(mobId, worldId))
            Plugin.PrintChat($"{ResolveMobName(mobId)} did not spawn.", 12, ResolveWorldName(worldId));
    }

    private void HandleSpawnLocation(JsonElement data)
    {
        var id = data.TryGetProperty("id", out var idEl) ? idEl : default;
        var payload = data.TryGetProperty("data", out var dataEl) ? dataEl : default;

        var mobId = id.TryGetProperty("mobId", out var m) ? m.GetString() ?? "" : "";
        var worldId = id.TryGetProperty("worldId", out var w) ? w.GetString() ?? "" : "";

        if (!IsInHomeRegion(worldId)) return;
        if (!_gameData.Mobs.ContainsKey(mobId)) return;

        int? zonePoiId = payload.TryGetProperty("zonePoiId", out var pid) ? pid.GetInt32() : null;

        var report = new SpawnReport(
            MobId: mobId,
            WorldId: worldId,
            Action: ReportAction.SpawnLocation,
            ZoneId: null,
            ZoneId2: null,
            ZoneInstance: 0,
            PhaseNum: 0,
            Timestamp: null,
            ZonePoiId: zonePoiId
        );

        var key = SpawnKey(mobId, worldId);
        _activeSpawns.TryGetValue(key, out var existing);
        var mobName = ResolveMobName(mobId);
        var worldName = ResolveWorldName(worldId);
        var zoneKey = existing?.ZoneKey;

        _activeSpawns[key] = new ActiveSpawnInfo(
            MobName: mobName,
            WorldDisplayName: worldName,
            Rank: existing?.Rank ?? ResolveMobRank(mobId),
            ZoneKey: zoneKey,
            ZonePoiIds: null,
            ZonePoiId: zonePoiId,
            SpawnedAt: existing?.SpawnedAt ?? DateTime.UtcNow
        );

        Notification.NotifyReport(ReportAction.SpawnLocation, report);
        LogResolvedInfo(report, null, zonePoiId);
        if (ShouldNotify(mobId, worldId))
            PrintChatSpawn(mobName, worldName, zoneKey, null, zonePoiId);
    }

    private void PrintChatSpawn(string mobName, string worldName, string? zoneKey, IReadOnlyList<int>? poiIds, int? poiId, int? phaseNum = null)
    {
        var phase = phaseNum.HasValue && phaseNum.Value > 0 ? $" (phase {phaseNum.Value})" : "";

        var singleId = poiIds is { Count: 1 } ? poiIds[0] : poiId;
        var sb = new SeStringBuilder();
        sb.AddText($"{mobName}{phase} ");

        SeString? link = null;
        if (singleId != null)
            link = BuildMapLink(zoneKey, singleId.Value);
        else if (poiIds is { Count: > 1 })
            link = BuildMapLink(zoneKey, -1);

        if (link != null)
        {
            sb.Append(link);
        }
        else
        {
            link = BuildMapLink(zoneKey, -1);
            if (link != null)
                sb.Append(link);
            else
                sb.AddText("(unknown zone)");
        }

        Plugin.PrintChat(sb.BuiltString, (ushort)((phaseNum != null) ? 26 : 42), worldName);
    }

    private static void PrintChatDeath(string mobName, string worldName)
    {
        Plugin.PrintChat($"{mobName} was killed.", 12, worldName);
    }

    private SeString? BuildMapLink(string? zoneKey, int poiId)
    {
        if (zoneKey == null)
            return null;

        if (!_gameData.ZonesGame.TryGetValue(zoneKey, out var zg))
            return null;

        // Special value to link the center of a map
        if (poiId == -1)
            return MapFunctions.MakeLinkNoCoords(zg.Id, 1024, 1024);

        if (!_gameData.PointsById.TryGetValue(poiId, out var point))
            return null;

        return MapFunctions.MakeLink(zg.Id, point.X, point.Y);
    }

    private string ResolveMobName(string mobId)
    {
        return _gameData.Mobs.TryGetValue(mobId, out var mob)
            ? mob.Name.GetValueOrDefault("en") ?? mobId
            : mobId;
    }

    private string ResolveWorldName(string worldId)
    {
        return _gameData.Worlds.TryGetValue(worldId, out var world)
            ? world.Name
            : worldId;
    }

    private string ResolveMobRank(string mobId)
    {
        return _gameData.Mobs.TryGetValue(mobId, out var mob)
            ? mob.Rank
            : "?";
    }

    private void LogResolvedInfo(SpawnReport report, IReadOnlyList<int>? poiIds, int? poiId)
    {
        var mobName = ResolveMobName(report.MobId);

        var zoneKey = report.ZoneId2 ?? report.ZoneId;
        string zoneName = "";
        string expansionName = "";
        uint? gameZoneId = null;
        if (zoneKey != null)
        {
            if (_gameData.Zones.TryGetValue(zoneKey, out var zone))
            {
                zoneName = zone.Name.GetValueOrDefault("en") ?? zone.Id;
                if (_gameData.Expansions.TryGetValue(zone.ExpansionId, out var exp))
                    expansionName = exp.Name.GetValueOrDefault("en") ?? zone.Id;
            }

            if (_gameData.ZonesGame.TryGetValue(zoneKey, out var zg))
                gameZoneId = zg.Id;
        }

        if (string.IsNullOrEmpty(expansionName) && _gameData.Mobs.TryGetValue(report.MobId, out var mob))
        {
            if (_gameData.Expansions.TryGetValue(mob.ExpansionId, out var exp))
                expansionName = exp.Name.GetValueOrDefault("en") ?? exp.Id;
        }

        var worldName = ResolveWorldName(report.WorldId);
        string dcName = "";
        string region = "";
        if (_gameData.Worlds.TryGetValue(report.WorldId, out var world))
        {
            if (_gameData.DataCenters.TryGetValue(world.DataCenterId, out var dc))
            {
                dcName = dc.Name;
                region = dc.Region;
            }
        }

        var coords = new List<string>();
        if (poiIds != null)
        {
            foreach (var pid in poiIds)
            {
                if (_gameData.PointsById.TryGetValue(pid, out var point))
                    coords.Add($"({pid}:{point.X},{point.Y})");
            }
        }

        if (poiId != null && _gameData.PointsById.TryGetValue(poiId.Value, out var point2))
            coords.Add($"({poiId}:{point2.X},{point2.Y})");

        var coordStr = coords.Count > 0 ? string.Join(" ", coords) : "none";
        var gameZoneStr = gameZoneId.HasValue ? gameZoneId.Value.ToString() : "";
        Notification.Trace(TraceType.SpawnLocation,
            $"Mob={mobName} World={worldName} DC={dcName} Region={region} " +
            $"Zone={zoneName} GameId={gameZoneStr} Expansion={expansionName} Points={coordStr}");
    }
}
