using Dalamud.Game.Text.SeStringHandling;
using Dalamud.Game.Text.SeStringHandling.Payloads;
using Lumina.Excel.Sheets;

namespace Falooping;

public static class MapFunctions
{
    private static (uint MapId, float OffX, float OffY, float Scale)? ResolveMap(uint zoneId)
    {
        if (Plugin.DataManager.GetExcelSheet<TerritoryType>().TryGetRow((uint)zoneId, out var territoryRow))
        {
            uint mapId = territoryRow.Map.RowId;
            if (Plugin.DataManager.GetExcelSheet<Map>().TryGetRow(mapId, out var mapRow))
            {
                float mapOffsetX = mapRow.OffsetX / -50.0f;
                float mapOffsetY = mapRow.OffsetY / -50.0f;
                float mapScale = mapRow.SizeFactor / 100.0f;
                return (mapId, mapOffsetX, mapOffsetY, mapScale);
            }
        }
        return null;
    }

    // Value range (0, 2048) to match Faloop!
    private static float ToMapOrd(float raw, float offset, float scale)
    {
        raw = raw * scale;
        return ((41.0f / scale) * (raw / 2048.0f)) + 1.0f - offset;
    }

    public static MapLinkPayload? MakePayload(uint territoryId, float mapX, float mapY)
    {
        var mapData = ResolveMap(territoryId);
        if (mapData == null)
            return null;
        var mapId = mapData.Value.MapId;
        var mapOffsetX = mapData.Value.OffX;
        var mapOffsetY = mapData.Value.OffY;
        var mapScale = mapData.Value.Scale;
        return new MapLinkPayload(
            territoryId, mapId, ToMapOrd(mapX, mapOffsetX, mapScale), ToMapOrd(mapY, mapOffsetY, mapScale)
        );
    }

    public static SeString MakeLink(uint territoryId, int mapX, int mapY)
    {
        var mapPayload = MakePayload(territoryId, mapX, mapY);
        if (mapPayload == null)
            return new SeStringBuilder().AddText("Invalid map link.").BuiltString;
        // Creating a payload just to turn it back in to a payload moment
        return SeString.CreateMapLink(territoryId, mapPayload.Map.RowId, mapPayload.RawX, mapPayload.RawY);
    }

    // Create a link to the center of zone, without coordinates displayed
    public static SeString MakeLinkNoCoords(uint territoryId, int mapX, int mapY)
    {
        var mapPayload = MakePayload(territoryId, mapX, mapY);
        if (mapPayload == null)
            return new SeStringBuilder().AddText("Invalid map link.").BuiltString;
        return new SeStringBuilder()
            .Add(mapPayload)
            .AddUiForeground(500)
            .AddUiGlow(501)
            .AddText($"{(char)Dalamud.Game.Text.SeIconChar.LinkMarker}")
            .AddUiGlowOff()
            .AddUiForegroundOff()
            .AddText(mapPayload.PlaceName)
            .Add(RawPayload.LinkTerminator)
            .BuiltString;
    }
}
