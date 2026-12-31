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

        // The forward axis goes from the subject to the foreground. Both shots share the same normal.
        internal static Vector3 ShoulderCamera(Vector3 head, Vector3 shoulder, Vector3 axis, Vector3 normal,
            float width, float gap, float back, float slope, float aspect)
        {
            float lateral = Math.Max(width * 0.45f, Vector3.Dot(shoulder - head, normal));
            float shift = Math.Min(width, back * slope * aspect * 0.65f);
            return head + axis * back + normal * (lateral * (1 + back / gap) + shift);
        }
    }
}
