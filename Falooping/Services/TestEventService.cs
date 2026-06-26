using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Falooping.Data;
using Falooping.Processing;

namespace Falooping.Services;

public class TestEventService
{
    private readonly string _filePath;
    private readonly SocketEventProcessor _processor;

    public TestEventService(string filePath, GameData gameData, Configuration config, IDictionary<string, ActiveSpawnInfo> activeSpawns)
    {
        _filePath = filePath;
        _processor = new SocketEventProcessor(config, gameData, activeSpawns);
    }

    public async Task RunAsync(CancellationToken ct)
    {
        var lines = await File.ReadAllLinesAsync(_filePath, ct);

        foreach (var raw in lines)
        {
            if (ct.IsCancellationRequested)
                break;

            var line = raw.Trim();
            if (line.Length == 0 || line[0] == '#')
                continue;

            try
            {
                var json = JsonDocument.Parse(line);
                _processor.ProcessEvent(json.RootElement);
            }
            catch (JsonException ex)
            {
                Notification.Log(NotificationType.ConnectError, $"Test event parse error: {ex.Message}");
            }

            await Task.Delay(200, ct);
        }

        Notification.Trace(TraceType.StateReceived, "Test events completed");
    }
}
