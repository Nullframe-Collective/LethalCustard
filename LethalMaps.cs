using System.Text.Json;
using MelonLoader;
using MelonLoader.Utils;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace LethalCustard;

internal sealed class MapProfile
{
    public float[] Dropship { get; set; }
    public float DropshipYaw { get; set; }
    public float[][] Loot { get; set; }
    public float PlayRadius { get; set; }

    internal bool HasDropship => Dropship is { Length: 3 } && Dropship.All(float.IsFinite);

    internal Vector3 DropshipPosition => new(Dropship[0], Dropship[1], Dropship[2]);

    internal IEnumerable<Vector3> LootPoints => (Loot ?? Array.Empty<float[]>())
        .Where(point => point is { Length: 3 } && point.All(float.IsFinite))
        .Select(point => new Vector3(point[0], point[1], point[2]));
}

internal static class LethalMaps
{
    private static readonly Dictionary<string, MapProfile> BuiltIn = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Custard Facility"] = new MapProfile { Dropship = new[] { -110f, 0f, -20.5f }, DropshipYaw = 90f },
        ["Outskirts"] = new MapProfile { Dropship = new[] { 439.7f, -33.4f, 369.7f }, DropshipYaw = 45f },
        ["Mountains"] = new MapProfile { Dropship = new[] { 302f, 0f, 618f }, DropshipYaw = 135f },
        ["Fortress"] = new MapProfile { Dropship = new[] { -74.7f, 0f, -43.9f }, DropshipYaw = 0f },
        ["Lake"] = new MapProfile { Dropship = new[] { 159.9f, -2.3f, 140.4f }, DropshipYaw = 0f },
        ["Main Land"] = new MapProfile { Dropship = new[] { 40.1f, 2f, 442f }, DropshipYaw = 0f },
        ["Military Base"] = new MapProfile { Dropship = new[] { -54f, 0f, -125.5f }, DropshipYaw = 90f }
    };

    internal static IReadOnlyList<string> Moons
    {
        get
        {
            var moons = new List<string>(BuiltIn.Keys);
            try
            {
                if (Directory.Exists(Folder))
                {
                    moons.AddRange(Directory.GetFiles(Folder, "*.json").Select(Path.GetFileNameWithoutExtension));
                }
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
            }

            return moons.Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(moon => moon, StringComparer.OrdinalIgnoreCase).ToList();
        }
    }

    internal static string Folder => Path.Combine(MelonEnvironment.UserDataDirectory, "NullFrame", "LethalCustard", "Maps");

    internal static string SceneName
    {
        get
        {
            for (int index = 0; index < SceneManager.sceneCount; index++)
            {
                Scene scene = SceneManager.GetSceneAt(index);
                if (scene.isLoaded && scene.name != "MovedObjectsHolder" && scene.rootCount > 0)
                {
                    return scene.name;
                }
            }

            return SceneManager.GetActiveScene().name;
        }
    }

    internal static MapProfile Current()
    {
        string scene = SceneName;
        try
        {
            string path = Path.Combine(Folder, scene + ".json");
            if (File.Exists(path) && new FileInfo(path).Length < 262144)
            {
                MapProfile custom = JsonSerializer.Deserialize<MapProfile>(File.ReadAllText(path));
                if (custom != null)
                {
                    return custom;
                }
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
        {
            MelonLogger.Warning("Lethal Custard map profile for " + scene + ": " + exception.Message);
        }

        string key = BuiltIn.Keys.FirstOrDefault(name => scene.StartsWith(name, StringComparison.OrdinalIgnoreCase));
        return key != null ? BuiltIn[key] : null;
    }
}
