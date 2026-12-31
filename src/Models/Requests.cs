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
    public class ShotSettings
    {
        public string? shotSize { get; set; }
        public string? shoulder { get; set; }
        public float? fov { get; set; }
        public float? height { get; set; }
        public bool? createCameras { get; set; }
        public bool? switchCamera { get; set; }
        public string? targetBone { get; set; }
    }

    [Serializable]
    public class SeatSettings
    {
        public int? objectId { get; set; }
        public float[]? position { get; set; }
        public float[]? rotation { get; set; }
        public float? height { get; set; }
        public float[]? leftHand { get; set; }
        public float[]? rightHand { get; set; }
    }

    [Serializable]
    public class NavigationSettings
    {
        public float? speed { get; set; }
        public float? clearance { get; set; }
        public float? cellSize { get; set; }
        public float? stepHeight { get; set; }
        public bool? faceDirection { get; set; }
    }

    [Serializable]
    public class CinemaCommand : BaseCommand
    {
        public required string command;
        public int? actorA;
        public int? actorB;
        public ShotSettings? options;
        public object[]? points;
        public float? duration;
        public string? easing;
        public TargetRef? lookAt;
        public float? fov;
        public bool? loop;
        public string? cameraName;
        public string? pathId;
        public float? speed;
    }

    [Serializable]
    public class StagingCommand : BaseCommand
    {
        public required string command;
        public int? objectId;
        public float? offset;
        public float? maxDistance;
        public bool? dryRun;
        public bool? fallbackToPlane;
        public float? planeY;
        public int[]? ids;
        public string? layout;
        public float? spacing;
        public float? radius;
        public float[]? center;
        public float? rotation;
        public bool? faceCenter;
        public int? characterId;
        public SeatSettings? seat;
        public string[]? checks;
        public string? fileName;
    }

    [Serializable]
    public class SequenceCommand : BaseCommand
    {
        public required string command;
        public string? outputDir;
        public float? start;
        public float? end;
        public int? fps;
        public int? width;
        public int? height;
        public string? source;
        public string? prefix;
        public int? expectedSceneRevision;
    }

    [Serializable]
    public class NavigationCommand : BaseCommand
    {
        public required string command;
        public int? characterId;
        public float[]? destination;
        public NavigationSettings? options;
    }

    [Serializable]
    public class CharacterCommand : BaseCommand
    {
        public required string command;
        public string? search;
        public string? folder;
        public string? sex;
        public int? offset;
        public int? limit;
        public string? path;
        public int? characterId;
        public bool? preserveTransform;
        public bool? preservePose;
        public bool? preserveAnimation;
    }

    [Serializable]
    public class PhysicsCommand : BaseCommand
    {
        public required string command;
        public int? characterId;
        public bool? hair;
        public bool? skirt;
        public bool? bustLeft;
        public bool? bustRight;
        public int[]? characterIds;
        public int? frames;
    }

    [Serializable]
    public class MaterialCommand : BaseCommand
    {
        public required string command;
        public int? objectId;
        public float[]? emissionColor;
        public float? emissionPower;
        public float[]? lineColor;
        public float? lineWidth;
        public string? texturePath;
        public string? renderer;
        public string? material;
        public string? property;
        public object? value;
        public string? shader;
    }

    [Serializable]
    public class AccessoryCommand : BaseCommand
    {
        public required string command;
        public int? category;
        public string? search;
        public int? offset;
        public int? limit;
        public int? characterId;
        public int? itemId;
        public int? slot;
        public string? parent;
        public int? colorIndex;
        public float[]? color;
        public string? path;
        public string? fileName;
    }

    [Serializable]
    public class HistoryCommand : BaseCommand
    {
        public required string command;
        public int? steps;
        public string? name;
        public string? checkpointId;
        public string? fileName;
        public int? expectedSceneRevision;
        public bool? backupCurrent;
    }

    [Serializable]
    public class TemplateCommand : BaseCommand
    {
        public required string command;
        public string? name;
        public BatchOperation[]? operations;
        public string? template;
        public Dictionary<string, System.Text.Json.JsonElement>? bindings;
    }

    [Serializable]
    public class RoutePoint
    {
        public required float[] position { get; set; }
        public float? speed { get; set; }
        public string? easing { get; set; }
    }

    [Serializable]
    public class AnimationRef
    {
        public required int group { get; set; }
        public required int category { get; set; }
        public required int no { get; set; }
    }

    [Serializable]
    public class TimelineKey
    {
        public required float time { get; set; }
        public required object value { get; set; }
        public string? interpolation { get; set; }
    }

    [Serializable]
    public class RouteCommand : BaseCommand
    {
        public required string command;
        public string? name;
        public RoutePoint[]? points;
        public bool? loop;
        public bool? orient;
        public int? routeId;
        public int? index;
        public float[]? position;
        public float? speed;
        public string? easing;
        public int? objectId;
        public bool? keepWorld;
    }

    [Serializable]
    public class MovementCommand : BaseCommand
    {
        public required string command;
        public int? characterId;
        public float[]? destination;
        public float? speed;
        public AnimationRef? animation;
        public bool? faceDirection;
        public AnimationRef? endAnimation;
        public float[][]? points;
        public bool? loop;
    }

    [Serializable]
    public class FollowCommand : BaseCommand
    {
        public required string command;
        public TargetRef? target;
        public float[]? offset;
        public float? smoothing;
        public bool? enabled;
    }

    [Serializable]
    public class TimelineCommand : BaseCommand
    {
        public required string command;
        public TargetRef? target;
        public string? property;
        public string? trackId;
        public float? time;
        public object? value;
        public string? interpolation;
        public TimelineKey[]? keys;
        public float? start;
        public float? end;
        public bool? loop;
    }

    [Serializable]
    public class VideoCommand : BaseCommand
    {
        public required string command;
        public string? outputPath;
        public string? source;
        public float? start;
        public float? end;
        public int? fps;
        public int? width;
        public int? height;
    }

    [Serializable]
    public class AudioCommand : BaseCommand
    {
        public required string command;
        public string? name;
        public string? path;
        public float[]? position;
        public int? objectId;
        public float? volume;
        public bool? loop;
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
        public bool? shadow;
        public bool? drawTarget;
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
    public class BloomSettings
    {
        public bool? enabled { get; set; }
        public float? intensity { get; set; }
        public float? blur { get; set; }
        public float? threshold { get; set; }
    }

    [Serializable]
    public class FogSettings
    {
        public bool? enabled { get; set; }
        public float[]? color { get; set; }
        public float? height { get; set; }
        public float? startDistance { get; set; }
    }

    [Serializable]
    public class DofSettings
    {
        public bool? enabled { get; set; }
        public float? aperture { get; set; }
        public float? focalSize { get; set; }
    }

    [Serializable]
    public class AmbientOcclusionSettings
    {
        public bool? enabled { get; set; }
        public float[]? color { get; set; }
        public float? radius { get; set; }
    }

    [Serializable]
    public class VignetteSettings
    {
        public bool? enabled { get; set; }
    }

    [Serializable]
    public class SunShaftsSettings
    {
        public bool? enabled { get; set; }
        public float[]? color { get; set; }
        public float[]? thresholdColor { get; set; }
        public int? caster { get; set; }
    }

    [Serializable]
    public class ColorCorrectionSettings
    {
        public int? no { get; set; }
        public float? blend { get; set; }
    }

    [Serializable]
    public class LightingCommand : BaseCommand
    {
        public required string command;
        public int? objectId;
        public int? lightId;
        public TargetRef? target;
        public float[]? color;
        public float? intensity;
        public float[]? rotation;
        public bool? shadow;
        public int? sunType;
        public int? mapLightType;
        public string? fileName;
        public bool? visible;
        public string? preset;
    }

    [Serializable]
    public class EffectsCommand : BaseCommand
    {
        public required string command;
        public BloomSettings? bloom;
        public FogSettings? fog;
        public DofSettings? dof;
        public AmbientOcclusionSettings? ambientOcclusion;
        public VignetteSettings? vignette;
        public SunShaftsSettings? sunShafts;
        public ColorCorrectionSettings? colorCorrection;
        public TargetRef? target;
        public float? aperture;
        public float? focalSize;
        public bool? follow;
    }

    [Serializable]
    public class IKCommand : BaseCommand
    {
        public required string command;
        public int? characterId;
        public string? mode;
        public string? target;
        public float[]? position;
        public float[]? rotation;
        public string? space;
        public bool? enabled;
        public string? side;
        public int? poseId;
    }

    [Serializable]
    public class GazeCommand : BaseCommand
    {
        public required string command;
        public int? characterId;
        public TargetRef? target;
        public string? mode;
        public bool? follow;
    }

    [Serializable]
    public class AttachmentCommand : BaseCommand
    {
        public required string command;
        public int? characterId;
        public int? objectId;
        public string? bone;
        public bool? keepWorld;
        public float[]? localPosition;
        public float[]? localRotation;
    }

    [Serializable]
    public class ConstraintCommand : BaseCommand
    {
        public required string command;
        public TargetRef? source;
        public TargetRef? target;
        public bool? position;
        public bool? rotation;
        public bool? scale;
        public bool? keepOffset;
        public int? constraintId;
    }

    [Serializable]
    public class TransferCommand : BaseCommand
    {
        public required string command;
        public int? objectId;
        public int? count;
        public float[]? offset;
        public bool? includeChildren;
        public string? name;
        public int? sourceId;
        public int[]? targetIds;
        public bool? position;
        public bool? rotation;
        public bool? scale;
        public string? space;
        public int? sourceCharacterId;
        public int[]? targetCharacterIds;
        public bool? includeFK;
        public bool? includeIK;
        public bool? includeHands;
        public bool? includeExpression;
        public int? characterId;
        public string? direction;
    }

    [Serializable]
    public class SkyboxCommand : BaseCommand
    {
        public required string command;
        public string? preset;
        public float? rotation;
        public float? exposure;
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
        public bool? enabled;
        public bool? replace;
        public float? speed;
        public int? delay;
        public int? startFrame;
        public int? endFrame;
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
        public string? source;
        public float? time;
        public int? frame;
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
