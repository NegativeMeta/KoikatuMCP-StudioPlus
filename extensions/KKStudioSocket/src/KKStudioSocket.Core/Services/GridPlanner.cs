using System;
using System.Collections.Generic;
using KKStudioSocket.Commands;

namespace KKStudioSocket.Services
{
    // Four-connected A* with a consistent Manhattan heuristic. Bound grid and frontier work.
    internal static class GridPlanner
    {
        internal static bool Obstructs(float feet, float top, float minY, float maxY, float stepHeight) =>
            maxY > feet + stepHeight && minY < top;

        internal static void Mark(bool[,] blocked, int left, int right, int low, int high,
            int start, int end, List<string> blockers, int id, string name)
        {
            int width = blocked.GetLength(0);
            bool Covers(int cell) => cell % width >= left && cell % width <= right &&
                cell / width >= low && cell / width <= high;
            bool from = Covers(start), to = Covers(end);
            if (from || to)
                blockers.Add((from && to ? "start and destination" : from ? "start" : "destination")
                    + " blocked by #" + id + " (" + name + ")");
            for (int i = left; i <= right; ++i)
                for (int j = low; j <= high; ++j) blocked[i, j] = true;
        }

        internal static int[] Plan(bool[,] blocked, int start, int end, List<string> blockers = null)
        {
            int width = blocked.GetLength(0), height = blocked.GetLength(1);
            if (blocked[start % width, start / width] || blocked[end % width, end / width])
                throw new CommandException("PATH_BLOCKED", "Start or destination overlaps an expanded obstacle." +
                    (blockers == null || blockers.Count == 0 ? "" : " " + string.Join("; ", blockers.ToArray()) + "."));
            var open = new SortedDictionary<int, Stack<int>>();
            var costs = new int[blocked.Length];
            var parent = new int[blocked.Length];
            var closed = new bool[blocked.Length];
            Action<int, int, int> visit = (id, prev, cost) =>
            {
                int x = id % width, z = id / width;
                if (blocked[x, z] || closed[id] || (costs[id] > 0 && costs[id] <= cost)) return;
                costs[id] = cost;
                parent[id] = prev;
                int f = cost + Math.Abs(end % width - x) + Math.Abs(end / width - z);
                if (!open.TryGetValue(f, out var bucket)) open[f] = bucket = new Stack<int>();
                bucket.Push(id);
            };
            visit(start, -1, 1);
            while (open.Count != 0)
            {
                var first = open.GetEnumerator();
                first.MoveNext();
                int key = first.Current.Key;
                var bucket = first.Current.Value;
                int id = bucket.Pop();
                if (bucket.Count == 0) open.Remove(key);
                if (closed[id]) continue;
                closed[id] = true;
                if (id == end)
                {
                    var turns = new List<int>();
                    int previousStep = 0;
                    for (int p = end; p != start; p = parent[p])
                    {
                        int step = p - parent[p];
                        if (step != previousStep) turns.Add(p);
                        previousStep = step;
                    }
                    turns.Reverse();
                    return turns.ToArray();
                }
                int next = costs[id] + 1;
                if (id % width > 0) visit(id - 1, id, next);
                if (id % width + 1 < width) visit(id + 1, id, next);
                if (id >= width) visit(id - width, id, next);
                if (id + width < height * width) visit(id + width, id, next);
            }
            throw new CommandException("NO_PATH", "No route through the local XZ search grid.");
        }
    }
}
