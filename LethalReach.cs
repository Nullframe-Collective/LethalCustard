using MelonLoader;
using UnityEngine;
using UnityEngine.AI;

namespace LethalCustard;

internal static class LethalReach
{
    private const float Cell = 2.5f;
    private const float Layer = 2.5f;
    private const float StepHeight = 1.3f;
    private const int MaxNodes = 40000;
    private const int MaxColumns = 16000;

    private static string _scene;
    private static List<Vector3> _points = new();

    internal static IReadOnlyList<Vector3> Points(IEnumerable<Vector3> seeds)
    {
        string scene = LethalMaps.SceneName;
        if (_scene == scene && _points.Count > 0)
        {
            return _points;
        }

        _scene = scene;
        _points = Build(seeds.ToList());
        MelonLogger.Msg($"Lethal Custard: {_points.Count} reachable spawn points on {scene}.");
        return _points;
    }

    internal static Vector3? Pick(IReadOnlyList<Vector3> points, System.Random random, Func<Vector3, bool> accept, int attempts = 200)
    {
        if (points.Count == 0)
        {
            return null;
        }

        for (int attempt = 0; attempt < attempts; attempt++)
        {
            Vector3 point = points[random.Next(points.Count)];
            var jitter = new Vector3((float)random.NextDouble() - 0.5f, 0f, (float)random.NextDouble() - 0.5f) * (Cell * 0.8f);
            if (LethalMap.Snap(point + jitter, 1.2f, out Vector3 snapped) && Mathf.Abs(snapped.y - point.y) < 0.8f && LethalMap.Clear(snapped) && accept(snapped))
            {
                return snapped;
            }

            if (accept(point))
            {
                return point;
            }
        }

        return null;
    }

    private static List<Vector3> Build(List<Vector3> seeds)
    {
        Bounds area = LethalMap.Area();
        var nodes = new Dictionary<(int X, int Z, int Y), Vector3>();
        float cell = Mathf.Max(Cell, Mathf.Sqrt(area.size.x * area.size.z / MaxColumns));
        float rise = Mathf.Max(StepHeight * 1.5f, cell * 0.75f);
        int width = Mathf.CeilToInt(area.size.x / cell);
        int depth = Mathf.CeilToInt(area.size.z / cell);
        int layers = Mathf.Max(1, Mathf.CeilToInt(area.size.y / Layer));
        for (int x = 0; x <= width && nodes.Count < MaxNodes; x++)
        {
            for (int z = 0; z <= depth && nodes.Count < MaxNodes; z++)
            {
                for (int y = 0; y <= layers; y++)
                {
                    var probe = new Vector3(area.min.x + x * cell, area.min.y + y * Layer, area.min.z + z * cell);
                    if (!NavMesh.SamplePosition(probe, out NavMeshHit hit, Layer * 0.75f, NavMesh.AllAreas) ||
                        Mathf.Abs(hit.position.x - probe.x) > cell * 0.6f || Mathf.Abs(hit.position.z - probe.z) > cell * 0.6f)
                    {
                        continue;
                    }

                    if (LethalMap.Buried(hit.position))
                    {
                        continue;
                    }

                    int level = Mathf.RoundToInt((hit.position.y - area.min.y) / Layer);
                    nodes.TryAdd((x, z, level), hit.position);
                }
            }
        }

        var reached = new HashSet<(int X, int Z, int Y)>();
        var queue = new Queue<(int X, int Z, int Y)>();
        foreach (Vector3 seed in seeds)
        {
            if (!LethalMap.Snap(seed, 4f, out Vector3 snapped))
            {
                continue;
            }

            (int X, int Z, int Y) key = nodes.Keys
                .Where(node => Mathf.Abs(nodes[node].y - snapped.y) < rise * 1.4f)
                .OrderBy(node => (nodes[node] - snapped).sqrMagnitude)
                .FirstOrDefault((-1, -1, -1));
            if (key.X >= 0 && reached.Add(key))
            {
                queue.Enqueue(key);
            }
        }

        while (queue.Count > 0)
        {
            (int X, int Z, int Y) current = queue.Dequeue();
            Vector3 from = nodes[current];
            foreach ((int dx, int dz) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
            {
                int span = Mathf.CeilToInt(rise / Layer);
                for (int dy = -span; dy <= span; dy++)
                {
                    (int X, int Z, int Y) next = (current.X + dx, current.Z + dz, current.Y + dy);
                    if (reached.Contains(next) || !nodes.TryGetValue(next, out Vector3 to) || Mathf.Abs(to.y - from.y) > rise ||
                        NavMesh.Raycast(from, to, out _, NavMesh.AllAreas))
                    {
                        continue;
                    }

                    reached.Add(next);
                    queue.Enqueue(next);
                }
            }
        }

        return reached.Select(key => nodes[key])
            .Where(point => !Physics.Raycast(point + Vector3.up * 0.2f, Vector3.up, 1.7f, -1, QueryTriggerInteraction.Ignore))
            .Where(point => LethalMap.Clear(point))
            .ToList();
    }
}
