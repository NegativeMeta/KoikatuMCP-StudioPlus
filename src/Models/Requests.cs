using System;
using System.Collections.Generic;

namespace KKStudioSocket.Models.Requests
{
    [Serializable]
    public class BaseCommand
    {
        public required string type;
    }

    [Serializable]
    public class PingCommand : BaseCommand
    {
        public string? message;
        public long? timestamp;
    }

    [Serializable]
    public class UpdateCommand : BaseCommand
    {
        public required string command;
        public int id;
        public float[]? pos;
        public float[]? rot;
        public float[]? scale;
        public float[]? color;
        public int? colorIndex;
        public float? alpha;
        public bool? visible;
        public float? intensity; // Light intensity (0.1-2.0)
        public float? range; // Light range (Point: 0.1-100, Spot: 0.5-100)
        public float? spotAngle; // Spot angle (1-179 degrees)
        public bool? enable; // Light enabled/disabled
    }

    [Serializable]
    public class AddCommand : BaseCommand
    {
        public required string command;
        public int? group;
        public int? category;
        public int? itemId;
        public int? lightId;
        public int? parentId;
        public string? path;
        public string? sex;
        public string? name;
    }

    [Serializable]
    public class HierarchyCommand : BaseCommand
    {
        public required string command;
        public int childId;
        public int? parentId; // Required for attach, ignored for detach
    }

    [Serializable]
    public class DeleteCommand : BaseCommand
    {
        public int id;
    }

    [Serializable]
    public class CameraCommand : BaseCommand
    {
        public required string command;
        public float[]? pos;
        public float[]? rot;
        public float? fov;
        public int? cameraId;
        public float[]? target;
        public float[]? lookAt;
        public float? distance;
        public float? roll;
        public int? characterId;
        public string? framing;
        public string? angle;
        public float? margin;
        public int? foregroundId;
        public int? targetId;
        public string? shoulder;
        public float[]? offset;
        public string? targetBone;
    }

    [Serializable]
    public class TargetRef
    {
        public required int objectId { get; set; }
        public string? bone { get; set; }
        public float[]? offset { get; set; }
    }

    [Serializable]
    public class SpatialCommand : BaseCommand
    {
        public required string command;
        public int? objectId;
        public string[]? include;
        public int? characterId;
        public string? bone;
        public string? space;
        public string[]? landmarks;
        public bool? includeChildren;
        public float[][]? positions;
        public int? cameraId;
        public TargetRef? from;
        public TargetRef? to;
    }

    [Serializable]
    public class CharacterAnimationCommand : BaseCommand
    {
        public required string command;
        public int[]? characterIds;
        public string? mmddPolicy;
        public float? normalizedTime;
        public int? characterId;
        public int? group;
        public int? category;
        public int? no;
        public string? search;
        public int offset;
        public int limit = 50;
        public bool refresh;
        public float? speed;
        public string? mode;
    }

    [Serializable]
    public class MmddCommand : BaseCommand
    {
        public required string command;
        public int? frame;
        public int? characterId;
        public string? path;
        public int? cameraIndex;
    }

    [Serializable]
    public class ItemCommand : BaseCommand
    {
        public required string command;
        public int? groupId;
        public int? categoryId;
    }

    [Serializable]
    public class TreeCommand : BaseCommand
    {
        public int? depth; // Maximum depth to retrieve (null = unlimited)
        public int? id; // Specific object ID to start from (null = all roots)
    }

    [Serializable]
    public class ScreenshotCommand : BaseCommand
    {
        public int? waitFrames;
        public bool? hideUI;
        public int? width; // Screenshot width (default: 854)
        public int? height; // Screenshot height (default: 480)
        public bool? transparency; // Include alpha channel (default: false)
        public bool? mark; // Include capture mark (default: true)
    }

    [Serializable]
    public class AutomationCommand : BaseCommand
    {
        public string? command;
        public string? mcpVersion;
        public string? operationId;
        public int? timeoutMs;
        public string[]? include;
        public int? depth;
    }

    [Serializable]
    public class BatchOperation
    {
        public required string tool { get; set; }
        public string? @ref { get; set; }
        public Dictionary<string, System.Text.Json.JsonElement>? args { get; set; }
    }

    [Serializable]
    public class BatchCommand : BaseCommand
    {
        public BatchOperation[]? operations;
        public int? expectedSceneRevision;
        public int? expectedMutationRevision;
        public string? mode;
        public bool dryRun;
        public string? mcpVersion;
    }

    [Serializable]
    public class SceneCommand : BaseCommand
    {
        public required string command;
        public string? fileName;
        public bool overwrite;
        public bool confirmReplace;
        public bool backupCurrent = true;
        public string? search;
        public int offset;
        public int limit = 50;
        public string? order;
        public bool includeBackups;
        public int? expectedSceneRevision;
        public bool ignoreAnimationControl;
        public string? animationPolicy;
    }

    [Serializable]
    public class ClothingCommand : BaseCommand
    {
        public required string command;
        public int objectId;
        public string? category;
        public string? state;
        public int? slot;
        public bool? all;
        public bool? visible;
        public bool? includeAccessories;
        public int? expectedSceneRevision;
        public string? preset;
        public Dictionary<string, string>? states;
        public string? coordinate;
        public bool force;
        public bool resetClothes;
        public bool includeEmpty;
        public string? parentKey;
        public float[]? move;
        public float[]? rotation;
        public float[]? scale;
    }

    [Serializable]
    public class StudioMapCommand : BaseCommand
    {
        public required string command;
        public int no = -1;
        public bool? close;
        public int? expectedSceneRevision;
    }

    [Serializable]
    public class FaceCommand : BaseCommand
    {
        public required string command;
        public int objectId;
        public int? eyes;
        public int? eyebrow;
        public int? mouth;
        public float? eyesOpen;
        public float? mouthOpen;
        public float? eyebrowOpen;
        public bool? blink;
        public int? eyesLook;
        public int? neckLook;
        public int? tears;
        public int? tongue;
        public float? blush;
        public bool? mouthFixed;
        public bool? eyesYure;
        public bool? hideEyesHighlight;
        public int? expectedSceneRevision;
    }

    [Serializable]
    public class PoseCommand : BaseCommand
    {
        public required string command;
        public int objectId;
        public string? bone;
        public float[]? rot;
        public string? mode;
        public string? scope;
        public string? group;
        public string? name;
        public string? fileName;
        public bool disableFk = true;
        public string? search;
        public int offset;
        public int limit = 50;
        public int? expectedSceneRevision;
    }
}
