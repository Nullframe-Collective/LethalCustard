using Il2Cpp;
using Il2CppInterop.Runtime;
using MelonLoader;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace LethalCustard;

internal sealed class LethalMap
{
    private readonly List<(Light Light, bool Enabled, float Intensity, Color Color)> _lights = new();
    private readonly List<Renderer> _sky = new();
    private bool _applied;
    private bool _cloudsHidden;
    private AmbientMode _ambientMode;
    private Color _ambientLight;
    private Color _ambientSky;
    private float _ambientIntensity;
    private bool _fog;
    private FogMode _fogMode;
    private Color _fogColor;
    private float _fogDensity;
    private float _fogStart;
    private float _fogEnd;
    private float _reflections;
    private Camera _camera;
    private CameraClearFlags _cameraClear;
    private Color _cameraBackground;

    internal const string LootTag = "custardPos";

    internal const float FarLootStart = 120f;
    internal const float FarLootSpan = 280f;
    internal const float FarLootBonus = 0.75f;

    internal static float PlayRadius => LethalMaps.Current() is { PlayRadius: > 0f } profile ? profile.PlayRadius : float.PositiveInfinity;

    internal static bool InPlay(Vector3 point, Vector3 ship) => Vector3.Distance(Flat(point), Flat(ship)) <= PlayRadius;

    internal static float LootScale(Vector3 point, Vector3 ship) =>
        1f + FarLootBonus * Mathf.Clamp01((Vector3.Distance(Flat(point), Flat(ship)) - FarLootStart) / FarLootSpan);

    private static string _waterScene;
    private static List<Bounds> _water = new();

    internal static bool Submerged(Vector3 point)
    {
        string scene = LethalMaps.SceneName;
        if (_waterScene != scene)
        {
            _waterScene = scene;
            _water = new List<Bounds>();
            foreach (Object found in Object.FindObjectsOfType(Il2CppType.Of<Renderer>()))
            {
                Renderer renderer = found.TryCast<Renderer>();
                string name = renderer ? renderer.gameObject.name : "";
                if (renderer && name.IndexOf("water", StringComparison.OrdinalIgnoreCase) >= 0 &&
                    name.IndexOf("plant", StringComparison.OrdinalIgnoreCase) < 0 && renderer.bounds.size.y < 2f)
                {
                    _water.Add(renderer.bounds);
                }
            }
        }

        return _water.Any(surface => point.x >= surface.min.x && point.x <= surface.max.x && point.z >= surface.min.z &&
            point.z <= surface.max.z && point.y < surface.max.y - 0.1f);
    }

    internal static float MapScale(IReadOnlyList<Vector3> reachable)
    {
        if (reachable.Count == 0)
        {
            return 1f;
        }

        float width = reachable.Max(point => point.x) - reachable.Min(point => point.x);
        float depth = reachable.Max(point => point.z) - reachable.Min(point => point.z);
        return Mathf.Clamp(Mathf.Sqrt(width * depth / 28000f), 1f, 1.5f);
    }

    internal static readonly string[] SpawnTags = { "TeamASpawn", "TeamBSpawn" };

    internal static List<Transform> Tagged(params string[] tags)
    {
        var result = new List<Transform>();
        foreach (string tag in tags)
        {
            try
            {
                foreach (GameObject found in GameObject.FindGameObjectsWithTag(tag))
                {
                    if (found)
                    {
                        result.Add(found.transform);
                    }
                }
            }
            catch (Exception)
            {
            }
        }

        return result;
    }

    internal static List<Transform> LootMarkers() => Tagged(LootTag);

    internal static List<Transform> SpawnMarkers() => Tagged(SpawnTags);

    internal static bool OnMap => SpawnMarkers().Count > 0;

    internal static bool Playable => SpawnMarkers().Count > 0 && Snap(SpawnMarkers()[0].position, 6f, out _);

    internal static Bounds Area()
    {
        List<Vector3> points = LootMarkers().Concat(SpawnMarkers()).Select(marker => marker.position).ToList();
        if (points.Count == 0)
        {
            return new Bounds(Vector3.zero, new Vector3(120f, 20f, 120f));
        }

        var bounds = new Bounds(points[0], Vector3.zero);
        foreach (Vector3 point in points)
        {
            bounds.Encapsulate(point);
        }

        bounds.Expand(new Vector3(30f, 6f, 30f));
        return bounds;
    }

    internal static (Vector3 Position, float Yaw) LandingSpot(System.Random random)
    {
        MapProfile profile = LethalMaps.Current();
        if (profile is { HasDropship: true })
        {
            Vector3 planned = profile.DropshipPosition;
            Vector3 surface = Physics.Raycast(planned + Vector3.up * 4f, Vector3.down, out RaycastHit below, 8f, -1, QueryTriggerInteraction.Ignore)
                ? below.point
                : planned;
            if (Landable(surface, profile.DropshipYaw))
            {
                return (surface, profile.DropshipYaw);
            }

            if (NearLanding(planned, profile.DropshipYaw) is { } moved)
            {
                MelonLogger.Warning($"Lethal Custard: dropship spot {planned} on {LethalMaps.SceneName} is blocked, landing at {moved.Position} instead.");
                return moved;
            }

            MelonLogger.Warning($"Lethal Custard: dropship spot {planned} on {LethalMaps.SceneName} is blocked, searching the map.");
        }

        List<Vector3> spawns = SpawnMarkers().Select(marker => marker.position).ToList();
        float ground = spawns.Count > 0 ? spawns.Min(point => point.y) : 0f;
        var connected = new HashSet<(int, int)>(LethalReach.Points(spawns).Select(point => (Mathf.RoundToInt(point.x / 5f), Mathf.RoundToInt(point.z / 5f))));
        Bounds area = Area();
        var candidates = new List<Vector3>(spawns);
        for (int index = 0; index < 400; index++)
        {
            candidates.Add(new Vector3(
                Mathf.Lerp(area.min.x, area.max.x, (float)random.NextDouble()),
                area.max.y + 20f,
                Mathf.Lerp(area.min.z, area.max.z, (float)random.NextDouble())));
        }

        (Vector3 Position, float Yaw) best = (spawns.Count > 0 ? spawns[0] : area.center, 0f);
        float bestScore = float.MaxValue;
        foreach (Vector3 candidate in candidates)
        {
            if (!Physics.Raycast(new Vector3(candidate.x, area.max.y + 30f, candidate.z), Vector3.down, out RaycastHit hit, area.size.y + 80f,
                -1, QueryTriggerInteraction.Ignore) || hit.point.y > ground + 1.5f || Submerged(hit.point) || !Snap(hit.point, 2f, out _) ||
                (connected.Count > 0 && !connected.Contains((Mathf.RoundToInt(hit.point.x / 5f), Mathf.RoundToInt(hit.point.z / 5f)))))
            {
                continue;
            }

            foreach (float yaw in new[] { 0f, 45f, 90f, 135f })
            {
                int blockers = Blockers(hit.point, yaw);
                float nearest = spawns.Count > 0 ? spawns.Min(spawn => Vector3.Distance(Flat(spawn), Flat(hit.point))) : 0f;
                float score = blockers * 1000f + Mathf.Abs(nearest - 14f);
                if (score < bestScore)
                {
                    bestScore = score;
                    best = (hit.point, yaw);
                }
            }
        }

        return best;
    }

    private static bool Landable(Vector3 ground, float yaw) => !Buried(ground) && !Submerged(ground) && Hull(ground, yaw) == 0;

    private static bool Open(Vector3 ground, float yaw) => !Buried(ground) && !Submerged(ground) && Blockers(ground, yaw) == 0;

    private static int Hull(Vector3 ground, float yaw)
    {
        Quaternion turn = Quaternion.Euler(0f, yaw, 0f);
        Vector3 center = ground + turn * new Vector3(0f, 3.4f, 0.77f);
        return Physics.OverlapBox(center, new Vector3(6.4f, 2.9f, 7.2f), turn, -1, QueryTriggerInteraction.Ignore).Count(found => Solid(found, ground));
    }

    private static bool Solid(Collider found, Vector3 ground) =>
        found.bounds.max.y >= ground.y + 0.5f && found.name.IndexOf("decal", StringComparison.OrdinalIgnoreCase) < 0 &&
        !found.GetComponentInParent<PlayerNetworkController>() && !found.GetComponentInParent<Bot>();

    private static (Vector3 Position, float Yaw)? NearLanding(Vector3 planned, float yaw)
    {
        float[] yaws = { yaw, yaw + 45f, yaw - 45f, yaw + 90f };
        for (float radius = 4f; radius <= 80f; radius += 4f)
        {
            int steps = Mathf.Max(8, Mathf.RoundToInt(2f * Mathf.PI * radius / 4f));
            for (int step = 0; step < steps; step++)
            {
                float angle = step * Mathf.PI * 2f / steps;
                var probe = new Vector3(planned.x + Mathf.Cos(angle) * radius, planned.y + 80f, planned.z + Mathf.Sin(angle) * radius);
                if (!Physics.Raycast(probe, Vector3.down, out RaycastHit hit, 160f, -1, QueryTriggerInteraction.Ignore) || !Snap(hit.point, 2f, out _))
                {
                    continue;
                }

                foreach (float turn in yaws)
                {
                    if (Open(hit.point, turn))
                    {
                        return (hit.point, turn);
                    }
                }
            }
        }

        return null;
    }

    private static int Blockers(Vector3 ground, float yaw)
    {
        int blockers = Physics.OverlapBox(ground + Vector3.up * 3.9f, new Vector3(10.5f, 3.6f, 10.5f), Quaternion.Euler(0f, yaw, 0f), -1,
            QueryTriggerInteraction.Ignore).Count(found => Solid(found, ground));
        if (Physics.Raycast(ground + Vector3.up * 8f, Vector3.up, 40f, -1, QueryTriggerInteraction.Ignore))
        {
            blockers++;
        }

        return blockers;
    }

    private static Vector3 Flat(Vector3 value) => new(value.x, 0f, value.z);

    internal static IReadOnlyList<Vector3> Reachable(Vector3 ship)
    {
        IReadOnlyList<Vector3> all = LethalReach.Points(SpawnMarkers().Select(marker => marker.position).Append(ship));
        List<Vector3> near = all.Where(point => InPlay(point, ship)).ToList();
        return near.Count >= 40 ? near : all;
    }

    internal static List<Vector3> LootPoints(int count, Vector3 avoid, System.Random random)
    {
        var points = new List<Vector3>();
        foreach (Vector3 custom in LethalMaps.Current()?.LootPoints ?? Enumerable.Empty<Vector3>())
        {
            if (Vector3.Distance(custom, avoid) > 12f && InPlay(custom, avoid) && points.Count < count / 2)
            {
                points.Add(custom);
            }
        }

        List<Vector3> ordered = Reachable(avoid)
            .Where(candidate => Vector3.Distance(Flat(candidate), Flat(avoid)) > 22f && !Submerged(candidate))
            .OrderBy(candidate => Vector3.Distance(Flat(candidate), Flat(avoid)))
            .ToList();
        int rings = Mathf.Clamp(count - points.Count, 1, 5);
        for (int ring = 0; ring < rings && ordered.Count > 0; ring++)
        {
            List<Vector3> band = ordered.GetRange(ordered.Count * ring / rings, ordered.Count * (ring + 1) / rings - ordered.Count * ring / rings);
            int wanted = (count - points.Count) / (rings - ring);
            for (int index = 0; index < wanted; index++)
            {
                Vector3? point = LethalReach.Pick(band, random, candidate => points.All(other => Vector3.Distance(other, candidate) > 4f), 60);
                if (point == null)
                {
                    break;
                }

                points.Add(point.Value);
            }
        }

        foreach (Transform marker in LootMarkers().OrderBy(_ => random.Next()))
        {
            if (points.Count >= count)
            {
                break;
            }

            if (Vector3.Distance(marker.position, avoid) > 18f && InPlay(marker.position, avoid) && !Submerged(marker.position) &&
                Snap(marker.position, 3f, out Vector3 snapped))
            {
                points.Add(snapped);
            }
        }

        return points.OrderBy(_ => random.Next()).Take(count).ToList();
    }

    internal static Vector3 FarPoint(Vector3 from, float minimum, System.Random random)
    {
        IReadOnlyList<Vector3> reachable = Reachable(from);
        Vector3? point = LethalReach.Pick(reachable, random, candidate => Vector3.Distance(candidate, from) >= minimum);
        if (point != null)
        {
            return point.Value;
        }

        Bounds area = Area();
        return Snap(area.center, 30f, out Vector3 fallback) ? fallback : area.center;
    }

    internal static Vector3 NearPoint(Vector3 around, float radius, System.Random random)
    {
        for (int attempt = 0; attempt < 12; attempt++)
        {
            float angle = (float)random.NextDouble() * Mathf.PI * 2f;
            float distance = (float)random.NextDouble() * radius;
            Vector3 candidate = around + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * distance;
            if (Snap(candidate, 3f, out Vector3 point) && Clear(point))
            {
                return point;
            }
        }

        return around;
    }

    internal static bool Buried(Vector3 point)
    {
        foreach (Terrain terrain in Terrain.activeTerrains)
        {
            if (!terrain || !terrain.terrainData)
            {
                continue;
            }

            Vector3 origin = terrain.transform.position;
            Vector3 size = terrain.terrainData.size;
            if (point.x >= origin.x && point.x <= origin.x + size.x && point.z >= origin.z && point.z <= origin.z + size.z &&
                point.y < terrain.SampleHeight(point) + origin.y - 0.5f)
            {
                return true;
            }
        }

        return false;
    }

    internal static bool Clear(Vector3 point, float edge = 0.75f)
    {
        if (Buried(point))
        {
            return false;
        }

        if (NavMesh.FindClosestEdge(point, out NavMeshHit hit, NavMesh.AllAreas) && hit.distance < edge)
        {
            return false;
        }

        foreach (Collider collider in Physics.OverlapCapsule(point + Vector3.up * 0.55f, point + Vector3.up * 1.5f, 0.4f, -1, QueryTriggerInteraction.Ignore))
        {
            if (collider && !collider.attachedRigidbody && !collider.GetComponentInParent<CharacterController>())
            {
                return false;
            }
        }

        return true;
    }

    // Stairs and ramps carry a sloped navmesh that runs through the steps: a creature placed there ends up inside
    // the stair geometry. A spawn spot needs level floor all around it and headroom above it.
    internal static bool Standable(Vector3 point, float radius = 0.5f, float headroom = 2.2f)
    {
        if (Physics.Raycast(point + Vector3.up * 0.25f, Vector3.up, headroom, -1, QueryTriggerInteraction.Ignore))
        {
            return false;
        }

        if (!Physics.Raycast(point + Vector3.up * 1.2f, Vector3.down, out RaycastHit center, 2.5f, -1, QueryTriggerInteraction.Ignore)
            || center.normal.y < 0.85f || Mathf.Abs(center.point.y - point.y) > 0.35f)
        {
            return false;
        }

        foreach (Vector3 offset in new[] { Vector3.forward, Vector3.back, Vector3.left, Vector3.right })
        {
            Vector3 probe = point + offset * radius;
            if (!Physics.Raycast(probe + Vector3.up * 1.2f, Vector3.down, out RaycastHit hit, 2.5f, -1, QueryTriggerInteraction.Ignore)
                || hit.collider.attachedRigidbody || Mathf.Abs(hit.point.y - center.point.y) > 0.2f)
            {
                return false;
            }
        }

        return true;
    }

    internal static bool Snap(Vector3 point, float range, out Vector3 snapped)
    {
        if (NavMesh.SamplePosition(point, out NavMeshHit hit, range, NavMesh.AllAreas))
        {
            snapped = hit.position;
            return true;
        }

        snapped = point;
        return false;
    }

    internal static float Darkness(string time, float? minute)
    {
        float variant = time == "NIGHT" ? 1f : time == "DUSK" ? 0.55f : 0f;
        if (minute is not { } now)
        {
            return variant;
        }

        float clock = now >= DayClock.NightMinute ? 1f
            : now >= DayClock.EveningMinute ? 0.65f * (now - DayClock.EveningMinute) / (DayClock.NightMinute - DayClock.EveningMinute)
            : 0f;
        return Mathf.Max(variant, clock);
    }

    internal void ApplyNight()
    {
        if (_applied)
        {
            return;
        }

        _applied = true;
        _ambientMode = RenderSettings.ambientMode;
        _ambientLight = RenderSettings.ambientLight;
        _ambientSky = RenderSettings.ambientSkyColor;
        _ambientIntensity = RenderSettings.ambientIntensity;
        _fog = RenderSettings.fog;
        _fogMode = RenderSettings.fogMode;
        _fogColor = RenderSettings.fogColor;
        _fogDensity = RenderSettings.fogDensity;
        _fogStart = RenderSettings.fogStartDistance;
        _fogEnd = RenderSettings.fogEndDistance;
        _reflections = RenderSettings.reflectionIntensity;
        _lights.Clear();
        foreach (Object found in Object.FindObjectsOfType(Il2CppType.Of<Light>()))
        {
            Light light = found.TryCast<Light>();
            if (light && light.type == LightType.Directional)
            {
                _lights.Add((light, light.enabled, light.intensity, light.color));
            }
        }

        _sky.Clear();
        _cloudsHidden = false;
        foreach (Object found in Object.FindObjectsOfType(Il2CppType.Of<Renderer>()))
        {
            Renderer renderer = found.TryCast<Renderer>();
            Material material = renderer ? renderer.sharedMaterial : null;
            if (renderer && renderer.enabled && material && material.shader &&
                material.shader.name.IndexOf("cloud", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                _sky.Add(renderer);
            }
        }
    }

    internal void HoldNight(float darkness, Weather weather)
    {
        if (!_applied)
        {
            return;
        }

        float dark = Mathf.Clamp01(darkness);
        bool clear = weather == Weather.Clear;
        (float density, Color fog, float ambient, float sun, Color tint) = clear
            ? (_fog ? _fogDensity : 0.004f, _fog ? _fogColor : new Color(0.5f, 0.55f, 0.6f), 1f, 1f, Color.white)
            : LethalSky.Look(weather);
        Color baseAmbient = (_ambientMode == AmbientMode.Flat ? _ambientLight : _ambientSky) * ambient * tint;
        if (dark < 0.01f && clear)
        {
            RenderSettings.ambientMode = _ambientMode;
            RenderSettings.ambientLight = _ambientLight;
            RenderSettings.fog = _fog;
            RenderSettings.fogMode = _fogMode;
            RenderSettings.fogColor = _fogColor;
            RenderSettings.fogDensity = _fogDensity;
            RenderSettings.fogStartDistance = _fogStart;
            RenderSettings.fogEndDistance = _fogEnd;
            RenderSettings.reflectionIntensity = _reflections;
        }
        else
        {
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = Color.Lerp(baseAmbient, new Color(0.035f, 0.035f, 0.045f), dark);
            RenderSettings.reflectionIntensity = Mathf.Lerp(_reflections, 0.1f, dark);
            RenderSettings.fog = true;
            RenderSettings.fogColor = Color.Lerp(fog, new Color(0.005f, 0.005f, 0.008f), dark);
            if (dark > 0.97f)
            {
                RenderSettings.fogMode = FogMode.ExponentialSquared;
                RenderSettings.fogDensity = 0.055f;
            }
            else
            {
                RenderSettings.fogMode = FogMode.Exponential;
                RenderSettings.fogDensity = Mathf.Lerp(Mathf.Max(density, 0.004f), 0.03f, dark * dark);
            }
        }

        foreach ((Light light, bool enabled, float intensity, Color color) in _lights)
        {
            if (!light)
            {
                continue;
            }

            float level = intensity * sun * (1f - dark);
            light.enabled = enabled && level > 0.02f;
            light.intensity = level;
            light.color = color * tint;
        }

        bool hideClouds = dark > 0.6f;
        if (hideClouds != _cloudsHidden)
        {
            _cloudsHidden = hideClouds;
            foreach (Renderer renderer in _sky.Where(renderer => renderer))
            {
                renderer.enabled = !hideClouds;
            }
        }

        GameObject found = GameObject.Find("__Room/TrueCamera");
        Camera view = found ? found.GetComponent<Camera>() : null;
        if (!view)
        {
            return;
        }

        if (_camera != view)
        {
            RestoreCamera();
            _camera = view;
            _cameraClear = view.clearFlags;
            _cameraBackground = view.backgroundColor;
        }

        if (dark > 0.85f)
        {
            view.clearFlags = CameraClearFlags.SolidColor;
            view.backgroundColor = Color.black;
        }
        else
        {
            view.clearFlags = _cameraClear;
            view.backgroundColor = _cameraBackground;
        }
    }

    internal void RestoreNight()
    {
        if (!_applied)
        {
            return;
        }

        _applied = false;
        RenderSettings.ambientMode = _ambientMode;
        RenderSettings.ambientLight = _ambientLight;
        RenderSettings.ambientIntensity = _ambientIntensity;
        RenderSettings.fog = _fog;
        RenderSettings.fogMode = _fogMode;
        RenderSettings.fogColor = _fogColor;
        RenderSettings.fogDensity = _fogDensity;
        RenderSettings.fogStartDistance = _fogStart;
        RenderSettings.fogEndDistance = _fogEnd;
        RenderSettings.reflectionIntensity = _reflections;
        RestoreCamera();
        foreach ((Light light, bool enabled, float intensity, Color color) in _lights)
        {
            if (light)
            {
                light.enabled = enabled;
                light.intensity = intensity;
                light.color = color;
            }
        }

        _lights.Clear();
        foreach (Renderer renderer in _sky)
        {
            if (renderer)
            {
                renderer.enabled = true;
            }
        }

        _sky.Clear();
        _cloudsHidden = false;
    }

    private void RestoreCamera()
    {
        if (_camera)
        {
            _camera.clearFlags = _cameraClear;
            _camera.backgroundColor = _cameraBackground;
        }

        _camera = null;
    }
}
