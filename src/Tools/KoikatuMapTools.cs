using System.ComponentModel;
using System.Text.Json;
using KoikatuMCP.Services;
using KKStudioSocket.Models.Requests;
using ModelContextProtocol.Server;

namespace KoikatuMCP.Tools;

[McpServerToolType]
public static class KoikatuMapTools
{
    [McpServerTool, Description("List the Studio backdrop maps installed in this game (id + name, from Studio.Info.dicMapLoadInfo), the currently applied map (currentNo/currentName; currentNo = -1 means no map is loaded) and sceneInfoMap, sceneInfoMap, isLoading and hasMapRoot. Map ids are local to this running game and change when map mods change.")]
    public static Task<string> ListMaps(WebSocketService webSocketService) =>
        Send(webSocketService, new StudioMapCommand
        {
            type = "map",
            command = "list"
        }, 10000);

    [McpServerTool, Description("Change the Studio backdrop map. no = an id from list_maps, or -1 to remove the current map. (Map ids are whatever the install defines: e.g. on this rig 0 is a real Bedroom map; the no-map state is -1.) Runs Studio's AddMapCoroutine (same path as the map list UI) and waits for it to finish; the call returns no (applied map), previousNo, name, applied, hasMapRoot, sceneInfoMap, elapsedMs and warnings. Busy with STUDIO_BUSY while other Studio operations run; MAP_NOT_FOUND for unknown ids.")]
    public static Task<string> SetMap(
        WebSocketService webSocketService,
        [Description("Map id from list_maps, or -1 to remove the current map")] int no,
        [Description("Hide the Studio UI while the map loads (default true, same as the native map list)")] bool close = true,
        [Description("Optional: refuse to change if the scene revision differs from this value")] int? expectedSceneRevision = null) =>
        Send(webSocketService, new StudioMapCommand
        {
            type = "map",
            command = "set",
            no = no,
            close = close,
            expectedSceneRevision = expectedSceneRevision
        }, 180000);

    private static async Task<string> Send(WebSocketService service, StudioMapCommand request, int timeoutMs)
    {
        try
        {
            return await service.SendRequestAsync<StudioMapCommand, string>(request, timeoutMs)
                ?? JsonSerializer.Serialize(new { type = "error", message = "Empty map response." });
        }
        catch (Exception ex)
        {
            return JsonSerializer.Serialize(new { type = "error", message = ex.Message });
        }
    }
}
