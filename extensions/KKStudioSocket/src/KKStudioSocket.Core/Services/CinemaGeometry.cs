using System;
using UnityEngine;

namespace KKStudioSocket.Services
{
    internal static class CinemaGeometry
    {
        internal static Vector3 Spline(Vector3[] points, bool loop, float u)
        {
            int n = points.Length;
            Vector3 At(int index) => points[loop ? (index + n) % n : Math.Max(0, Math.Min(n - 1, index))];
            float segment = u * (loop ? n : n - 1);
            int i = (int)segment;
            float t = segment - i;
            var a = At(i - 1);
            var b = At(i);
            var c = At(i + 1);
            var d = At(i + 2);
            return 0.5f * (2*b + (c-a)*t + (2*a-5*b+4*c-d)*t*t + (-a+3*b-3*c+d)*t*t*t);
        }

        private static readonly Vector3 Up = new Vector3(0, 1, 0);
        private const float Degrees = (float)(180 / Math.PI);

        internal struct Landmarks
        {
            internal Vector3 Head, Top, Left, Right;
            internal float Width, HeadHeight;
        }

        internal sealed class Frame
        {
            internal Vector3 Position, Aim;
            internal float Fov, Headroom, HeadCoverage, HeadX, ForegroundCoverage, ShoulderHeight;
            internal bool Clipped, Overlap, TooWide;
        }

        private static float Length(Vector3 v) => (float)Math.Sqrt(Vector3.Dot(v, v));
        private static float Clamp(float x, float min, float max) => Math.Max(min, Math.Min(max, x));

        // Fraction of the frame extending in from the foreground edge. The inner
        // tangent to a sphere accounts for both the width and depth of a close object.
        private static float Coverage(float x, float z, float radius, float horizontalSlope)
        {
            if (z <= radius) return 1;
            float tangent = (x*z - radius*(float)Math.Sqrt(x*x + z*z - radius*radius)) / (z*z - radius*radius);
            return Clamp(0.5f - tangent / (2 * horizontalSlope), 0, 1);
        }

        // Match the angle between the crown at viewport y=.85 and shoulder rim at y=.30.
        private static float EyeHeight(float crown, float rim, float far, float close, float slope, float scale)
        {
            double angle = Math.Atan(0.70f * slope) + Math.Atan(0.40f * slope);
            float low = rim - scale * 0.4f, high = rim + scale * 2.3f;
            for (int i = 0; i < 12; ++i)
            {
                float y = (low + high) / 2;
                if (Math.Atan2(crown - y, far) - Math.Atan2(rim - y, close) < angle) low = y;
                else high = y;
            }
            return (low + high) / 2;
        }

        // Axis points from subject to foreground. Both cameras use the same signed side.
        internal static Frame ShoulderCamera(Landmarks subject, Landmarks foreground, Vector3 shoulder,
            Vector3 axis, Vector3 side, Vector3 targetOffset, string size, float aspect, float near,
            float? forcedFov, float? height)
        {
            float gap = Vector3.Dot(foreground.Head - subject.Head, axis);
            float span = size == "closeUp" ? 1.85f : size == "bust" ? 2.85f : size == "medium" ? 4.1f : 5.25f;
            float frameHeight = span * Math.Max(subject.HeadHeight, subject.Width * 0.95f);
            float scale = Math.Max(foreground.Width, foreground.HeadHeight);
            // A wider lens needs a closer foreground to retain separation on screen.
            float autoBack = Math.Max(near, scale * (size == "wide" ? 0.4f : size == "medium" ? 1.45f : 2.4f));
            float lensDistance = forcedFov.HasValue
                ? frameHeight / (2 * (float)Math.Tan(forcedFov.Value / (2 * Degrees))) : 0;

            var anchor = subject.Top + targetOffset;
            var shoulderTop = shoulder + Up * (foreground.Width * 0.28f);
            var chin = subject.Top - Up * subject.HeadHeight;
            var face = (subject.Top + chin) / 2;
            var frontFace = foreground.Top - Up * (foreground.HeadHeight * 0.5f);
            float crown = Vector3.Dot(anchor, Up);
            float rim = Vector3.Dot(shoulderTop, Up);
            var frame = new Frame();
            float best = float.MaxValue;
            float hairLimit = size == "bust" || size == "closeUp" ? 0.20f : 0.30f;
            // Foreground coverage can increase again at oblique angles. Keep the best
            // projection within 36 degrees of the action axis, including for fixed lenses.
            for (int i = 1; i <= 72; ++i)
            {
                float tangent = i * 0.01f;
                float back = autoBack;
                if (forcedFov.HasValue)
                    back = Math.Max(Math.Max(near, scale * 0.5f),
                        lensDistance / (float)Math.Sqrt(1 + tangent * tangent) - gap);
                float slide = (gap + back) * tangent;
                var eye = foreground.Head + axis * back + side * slide;
                var horizontal = anchor - eye;
                horizontal -= Up * Vector3.Dot(horizontal, Up);
                float distance = Length(horizontal);
                if (distance < 0.001f) continue;
                var forward = horizontal / distance;
                var across = Vector3.Cross(Up, forward);
                if (Vector3.Dot(across, side) > 0) across = -across;

                float fov = forcedFov ?? Clamp(2 * Degrees * (float)Math.Atan(frameHeight / (2 * distance)), 1, 179);
                float slope = (float)Math.Tan(fov / (2 * Degrees));
                float wide = slope * aspect;
                // Aim a little towards the foreground so the subject lands near the free third.
                float yaw = (float)Math.Atan((size == "wide" ? 0.21f : 0.30f) * wide);
                var level = forward * (float)Math.Cos(yaw) + across * (float)Math.Sin(yaw);
                var lateral = across * (float)Math.Cos(yaw) - forward * (float)Math.Sin(yaw);
                float far = Vector3.Dot(horizontal, level);
                float close = Vector3.Dot(shoulderTop - eye, level);
                float eyeY = height ?? EyeHeight(crown, rim, far, close, slope, scale);
                eye += Up * (eyeY - Vector3.Dot(eye, Up));
                float pitch = (float)(Math.Atan2(crown - eyeY, far) - Math.Atan(0.70f * slope));
                var view = level * (float)Math.Cos(pitch) + Up * (float)Math.Sin(pitch);
                var vertical = Up * (float)Math.Cos(pitch) - level * (float)Math.Sin(pitch);
                float Depth(Vector3 p) => Vector3.Dot(p - eye, view);
                float Y(Vector3 p) => 0.5f + Vector3.Dot(p - eye, vertical) / (2 * slope * Math.Max(0.001f, Depth(p)));
                float Extent(Vector3 p, float r) => Coverage(Vector3.Dot(p - eye, lateral), Depth(p), r, wide);

                float hair = Extent(frontFace, foreground.HeadHeight * 0.60f);
                float body = Math.Max(Extent(foreground.Left, foreground.Width * 0.32f),
                    Extent(foreground.Right, foreground.Width * 0.32f));
                float score = Math.Abs(Math.Max(body - 0.30f, hair - hairLimit)) +
                    Math.Abs(Y(shoulderTop) - 0.30f);
                bool outside = Depth(shoulder) <= near || Depth(frontFace) <= near ||
                    Depth(face) <= near || Depth(frontFace) >= Depth(face);
                if (outside) score += 1;
                if (score >= best) continue;
                best = score;
                frame.Fov = fov;
                frame.Position = eye;
                frame.Aim = eye + view * Math.Max(near, Depth(anchor));
                frame.HeadX = 0.5f + Vector3.Dot(face - eye, lateral) / (2 * wide * Math.Max(0.001f, Depth(face)));
                frame.Headroom = 1 - Y(subject.Top);
                frame.HeadCoverage = Y(subject.Top) - Y(chin);
                frame.ForegroundCoverage = Math.Max(hair, body);
                frame.ShoulderHeight = Y(shoulderTop);
                frame.Clipped = outside || frame.HeadX < 0.1f || frame.HeadX > 0.9f ||
                    frame.Headroom < 0.1f || Y(chin) < 0.1f;
                frame.TooWide = Depth(face) * 2 * slope > frameHeight * 1.25f;
                frame.Overlap = frame.HeadX + 0.5f * frame.HeadCoverage / aspect >= 1 - frame.ForegroundCoverage;
            }
            return frame;
        }
    }
}
