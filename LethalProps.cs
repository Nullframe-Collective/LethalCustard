using System.Text.Json;
using MelonLoader;
using MelonLoader.Utils;
using UnityEngine;
using Object = UnityEngine.Object;

namespace LethalCustard;

internal static class LethalProps
{
    private const string Prefix = "lethalcustard.";
    private static readonly Dictionary<string, GameObject> Loaded = new(StringComparer.OrdinalIgnoreCase);
    private static readonly HashSet<string> Missing = new(StringComparer.OrdinalIgnoreCase);
    private static Dictionary<string, (string Bundle, string Prefab)> _index;

    internal static void Refresh()
    {
        _index = null;
        Missing.Clear();
    }

    internal static bool Has(string name)
    {
        _index ??= BuildIndex();
        return _index.ContainsKey(Prefix + name);
    }

    internal static GameObject Spawn(string name, Transform parent, bool colliders = false)
    {
        GameObject source = Source(name);
        if (!source)
        {
            return null;
        }

        GameObject copy = Object.Instantiate(source, parent, false);
        copy.name = name;
        copy.SetActive(true);
        if (!colliders)
        {
            foreach (Collider collider in copy.GetComponentsInChildren<Collider>(true))
            {
                Object.Destroy(collider);
            }
        }

        return copy;
    }

    private static GameObject Source(string name)
    {
        if (Loaded.TryGetValue(name, out GameObject cached) && cached)
        {
            return cached;
        }

        if (Missing.Contains(name))
        {
            return null;
        }

        _index ??= BuildIndex();
        GameObject result = null;
        if (_index.TryGetValue(Prefix + name, out (string Bundle, string Prefab) entry))
        {
            try
            {
                Il2CppAssetBundle bundle = Il2CppAssetBundleManager.LoadFromFile(entry.Bundle);
                if (bundle != null)
                {
                    try
                    {
                        result = bundle.Load<GameObject>(entry.Prefab);
                    }
                    finally
                    {
                        bundle.Unload(false);
                    }
                }
            }
            catch (Exception exception)
            {
                MelonLogger.Warning("Lethal Custard prop " + name + ": " + exception.Message);
            }
        }

        if (!result)
        {
            Missing.Add(name);
            return null;
        }

        result.hideFlags |= HideFlags.DontUnloadUnusedAsset;
        Loaded[name] = result;
        return result;
    }

    private static Dictionary<string, (string Bundle, string Prefab)> BuildIndex()
    {
        var index = new Dictionary<string, (string Bundle, string Prefab)>(StringComparer.OrdinalIgnoreCase);
        string userData = MelonEnvironment.UserDataDirectory;
        Scan(Path.Combine(userData, "NullFrame", "Content", "Props"), index, 2, false);
        Scan(Path.Combine(userData, "NullFrame", "Downloads"), index, 3, true);
        return index;
    }

    private static void Scan(string directory, Dictionary<string, (string Bundle, string Prefab)> index, int depth, bool downloaded)
    {
        if (depth < 0 || !Directory.Exists(directory))
        {
            return;
        }

        try
        {
            string definition = Path.Combine(directory, "prop.json");
            if (File.Exists(definition) && new FileInfo(definition).Length <= 4096)
            {
                using JsonDocument document = JsonDocument.Parse(File.ReadAllText(definition));
                JsonElement root = document.RootElement;
                if (root.TryGetProperty("Id", out JsonElement id) && id.GetString() is { } value &&
                    value.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase) &&
                    root.TryGetProperty("Prefab", out JsonElement prefab) && prefab.GetString() is { Length: > 0 } prefabName)
                {
                    string bundleName = !downloaded && root.TryGetProperty("Bundle", out JsonElement bundle) &&
                        bundle.GetString() is { Length: > 0 } named && named == Path.GetFileName(named)
                        ? named
                        : "bundle";
                    string bundlePath = Path.Combine(directory, bundleName);
                    if (File.Exists(bundlePath) && (!index.TryGetValue(value, out var known) ||
                        File.GetLastWriteTimeUtc(bundlePath) > File.GetLastWriteTimeUtc(known.Bundle)))
                    {
                        index[value] = (bundlePath, prefabName);
                    }
                }
            }

            foreach (string child in Directory.GetDirectories(directory))
            {
                Scan(child, index, depth - 1, downloaded);
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
        {
        }
    }
}
