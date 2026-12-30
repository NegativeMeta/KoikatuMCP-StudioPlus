using System.ComponentModel;
using System.Text.Json;
using KoikatuMCP.Services;
using KKStudioSocket.Models.Requests;
using ModelContextProtocol.Server;

namespace KoikatuMCP.Tools;

[McpServerToolType]
public static class KoikatuClothingTools
{
    [McpServerTool, Description("Read a character's clothing: 9 physical categories (top, bottom, bra, panties, gloves, pantyhose, socks, shoes_inner, shoes_outer) with present/state/supportedStates, plus accessories and shoesType. objectId is the character ID from the Studio scene tree.")]
    public static Task<string> GetClothing(
        WebSocketService webSocketService,
        int objectId,
        [Description("Also list accessory slots with present/visible (default true)")] bool includeAccessories = true) =>
        Send(webSocketService, new ClothingCommand
        {
            type = "clothing",
            command = "get",
            objectId = objectId,
            includeAccessories = includeAccessories
        }, 10000);

    [McpServerTool, Description("Change one clothing category's state on a character. category: top|bottom|bra|panties|gloves|pantyhose|socks|shoes|shoes_inner|shoes_outer (shoes = the active shoes type). state: wear|half|half2|off (only states listed in supportedStates are accepted). Flags categories changed indirectly by the game.")]
    public static Task<string> SetClothingState(
        WebSocketService webSocketService,
        int objectId,
        [Description("Category: top, bottom, bra, panties, gloves, pantyhose, socks, shoes, shoes_inner, shoes_outer")] string category,
        [Description("State: wear, half, half2, off")] string state,
        [Description("Optional: refuse to change if the scene revision differs from this value")] int? expectedSceneRevision = null) =>
        Send(webSocketService, new ClothingCommand
        {
            type = "clothing",
            command = "set",
            objectId = objectId,
            category = category,
            state = state,
            expectedSceneRevision = expectedSceneRevision
        }, 10000);

    [McpServerTool, Description("Set all clothing categories on a character to wear or off. Optionally apply the same state to all accessories.")]
    public static Task<string> SetClothingAll(
        WebSocketService webSocketService,
        int objectId,
        [Description("wear or off")] string state,
        [Description("Also show/hide all accessories (default false)")] bool includeAccessories = false,
        [Description("Optional: refuse to change if the scene revision differs from this value")] int? expectedSceneRevision = null) =>
        Send(webSocketService, new ClothingCommand
        {
            type = "clothing",
            command = "set_all",
            objectId = objectId,
            state = state,
            includeAccessories = includeAccessories,
            expectedSceneRevision = expectedSceneRevision
        }, 15000);

    [McpServerTool, Description("Show or hide an accessory slot on a character (slot number), or all occupied accessory slots with all=true. slot and all are mutually exclusive.")]
    public static Task<string> SetAccessoryVisibility(
        WebSocketService webSocketService,
        int objectId,
        [Description("Accessory slot index (0-based); omit when using all=true")] int? slot = null,
        [Description("Apply to every occupied accessory slot")] bool? all = null,
        [Description("true to show, false to hide (default true)")] bool visible = true,
        [Description("Optional: refuse to change if the scene revision differs from this value")] int? expectedSceneRevision = null) =>
        Send(webSocketService, new ClothingCommand
        {
            type = "clothing",
            command = "accessory",
            objectId = objectId,
            slot = slot,
            all = all,
            visible = visible,
            expectedSceneRevision = expectedSceneRevision
        }, 10000);

    [McpServerTool, Description("Apply a clothing preset to a character in one call: preset 'dressed' | 'nude' | 'underwear' | 'topless' | 'bottomless' | 'half', or a custom states map {category: state} (e.g. {\"top\":\"off\",\"panties\":\"half\"}). Unsupported or missing categories are skipped and reported. Returns applied {category: state}, skipped [{category, reason}] and changedCategories.")]
    public static Task<string> SetClothingPreset(
        WebSocketService webSocketService,
        int objectId,
        [Description("Preset name: dressed, nude, underwear, topless, bottomless, half")] string? preset = null,
        [Description("Custom map {category: state} (overrides preset)")] Dictionary<string, string>? states = null,
        [Description("Optional: refuse to change if the scene revision differs from this value")] int? expectedSceneRevision = null) =>
        Send(webSocketService, new ClothingCommand
        {
            type = "clothing",
            command = "preset",
            objectId = objectId,
            preset = preset,
            states = states,
            expectedSceneRevision = expectedSceneRevision
        }, 15000);

    private static async Task<string> Send(WebSocketService service, ClothingCommand request, int timeoutMs)
    {
        try
        {
            return await service.SendRequestAsync<ClothingCommand, string>(request, timeoutMs)
                ?? JsonSerializer.Serialize(new { type = "error", message = "Empty clothing response." });
        }
        catch (Exception ex)
        {
            return JsonSerializer.Serialize(new { type = "error", message = ex.Message });
        }
    }
}
