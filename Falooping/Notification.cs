using System;
using System.Collections.Generic;

namespace Falooping;

public enum TraceType
{
    AuthStatus,
    StateReceived,
    EventReceived,
    SpawnLocation
}

public enum NotificationType
{
    ConnectionRetrying,
    AuthenticationFailed,
    TokenRefreshFailed,
    LoginFailed,
    Disconnected,
    Reconnected,
    ConnectError
}

public enum ReportAction
{
    Spawn,
    Death,
    UndoSpawn,
    SpawnLocation,
    SpawnRelease
}

public record SpawnReport(
    string MobId,
    string WorldId,
    ReportAction Action,
    string? ZoneId = null,
    string? ZoneId2 = null,
    int ZoneInstance = 0,
    int PhaseNum = 0,
    string? Timestamp = null,
    IReadOnlyList<int>? ZonePoiIds = null,
    int? ZonePoiId = null
);

public record ActiveSpawnInfo(
    string MobName,
    string WorldDisplayName,
    string Rank,
    string? ZoneKey,
    IReadOnlyList<int>? ZonePoiIds,
    int? ZonePoiId,
    DateTime SpawnedAt
);

public static class Notification
{
    public static void Trace(TraceType type, string message)
    {
        Plugin.Log.Verbose("{type}: {message}", type, message);
    }

    public static void Log(NotificationType type, string message)
    {
        Plugin.Log.Warning("{type}: {message}", type, message);
        Plugin.PrintChat($"{type}: {message}");
    }

    public static void NotifyReport(ReportAction action, SpawnReport report)
    {
#pragma warning disable CS8604
        var poiStr = report.ZonePoiIds is { Count: > 0 }
            ? string.Join(",", report.ZonePoiIds)
            : report.ZonePoiId?.ToString();
        Plugin.Log.Information(
            "[{Action}] Mob={MobId} World={WorldId} Zone={ZoneId} Zone2={ZoneId2} Instance={ZoneInstance} Phase={PhaseNum} Time={Timestamp} PoiIds={PoiIds}",
            action,
            report.MobId,
            report.WorldId,
            report.ZoneId ?? "",
            report.ZoneId2 ?? "",
            report.ZoneInstance,
            report.PhaseNum,
            report.Timestamp ?? "",
            poiStr ?? "");
#pragma warning restore CS8604
    }
}
