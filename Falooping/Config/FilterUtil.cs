using System;
using Falooping.Data;

namespace Falooping.Config;

public static class FilterUtil
{
    public static bool ShouldDisplay(string mobId, string worldId, GameData gameData, Configuration config)
    {
        if (!gameData.Mobs.TryGetValue(mobId, out var mob))
            return false;

        var scope = FilterScope.Datacenter;

        switch (mob.Rank)
        {
            case "S":
                if (config.ExpansionFilters.TryGetValue(mob.ExpansionId, out var s))
                    scope = s;
                break;
            case "SS":
                if (config.SsFilters.TryGetValue(mob.ExpansionId, out var ss))
                    scope = ss;
                break;
            case "F":
                if (config.FateFilters.TryGetValue(mobId, out var f))
                    scope = f;
                break;
        }

        if (scope == FilterScope.None)
            return false;

        if (!gameData.Worlds.TryGetValue(worldId, out var world))
            return false;

        return scope switch
        {
            FilterScope.World => string.Equals(
                world.Name, Plugin.HomeWorld,
                StringComparison.OrdinalIgnoreCase),

            FilterScope.Datacenter => string.Equals(
                world.DataCenterId, Plugin.HomeDatacenter,
                StringComparison.OrdinalIgnoreCase),

            FilterScope.Region => gameData.DataCenters.TryGetValue(world.DataCenterId, out var dc2)
                && string.Equals(dc2.Region, Plugin.HomeRegion, StringComparison.OrdinalIgnoreCase),

            _ => false,
        };
    }
}
