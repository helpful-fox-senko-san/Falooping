using System.Text.Json;

namespace Falooping.Processing;

public class AppDataProcessor
{
    public void ProcessAppData(JsonElement data)
    {
        Notification.Trace(TraceType.StateReceived, $"data len = {data.ToString().Length}");
    }
}
