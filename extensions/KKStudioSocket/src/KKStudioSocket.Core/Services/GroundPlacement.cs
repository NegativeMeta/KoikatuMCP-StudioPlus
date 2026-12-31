using System.Globalization;
using KKStudioSocket.Models.Requests;

namespace KKStudioSocket.Services
{
    internal sealed class GroundPlacement
    {
        internal readonly float ToY;
        internal readonly bool UsePlane, Snapped;
        internal readonly string Reason;

        internal GroundPlacement(StagingCommand cmd, float rootY, float bottomY, float? hitY)
        {
            UsePlane = !hitY.HasValue && cmd.fallbackToPlane != false;
            ToY = rootY;
            if (!hitY.HasValue && !UsePlane)
            {
                Reason = "No external solid collider below bounds center within range.";
                return;
            }
            float surface = hitY ?? cmd.planeY ?? 0;
            ToY += surface + (cmd.offset ?? 0) - bottomY;
            Snapped = cmd.dryRun != true;
            if (UsePlane)
                Reason = "No solid collider below bounds; " + (Snapped ? "used" : "would use") +
                    " reference plane Y=" + surface.ToString(CultureInfo.InvariantCulture) + ".";
            else if (!Snapped) Reason = "Dry run.";
        }
    }
}
