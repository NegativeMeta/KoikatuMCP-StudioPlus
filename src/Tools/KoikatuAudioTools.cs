using System.ComponentModel;
using KKStudioSocket.Models.Requests;
using KoikatuMCP.Services;
using ModelContextProtocol.Server;

namespace KoikatuMCP.Tools;

[McpServerToolType]
public static class KoikatuAudioTools
{
    [McpServerTool, Description("List Studio BGM and environment IDs and current scene items with SEComponent audio.")]
    public static Task<string> AudioCatalog(WebSocketService webSocketService) =>
        webSocketService.SendJsonAsync(new AudioCommand {
            type = "audio", command = "audio_catalog" });

    [McpServerTool, Description("Compatibility probe. This Studio build lacks a native factory for arbitrary spatial sound sources. Returns CAPABILITY_UNAVAILABLE.")]
    public static Task<string> SoundSourceCreate(WebSocketService webSocketService,
        string name, string path, float[]? position = null) =>
        webSocketService.SendJsonAsync(new AudioCommand {
            type = "audio", command = "sound_source_create",
            name = name, path = path, position = position });

    [McpServerTool, Description("Change volume (0-1) or looping for an active SEComponent item from audio_catalog.")]
    public static Task<string> SoundSourceSet(WebSocketService webSocketService,
        int objectId, float? volume = null, bool? loop = null) =>
        webSocketService.SendJsonAsync(new AudioCommand {
            type = "audio", command = "sound_source_set",
            objectId = objectId, volume = volume, loop = loop });

    [McpServerTool, Description("Play the active SEComponent on a Studio item from audio_catalog.")]
    public static Task<string> AudioPlay(WebSocketService webSocketService,
        int objectId) =>
        webSocketService.SendJsonAsync(new AudioCommand {
            type = "audio", command = "audio_play",
            objectId = objectId });
}
