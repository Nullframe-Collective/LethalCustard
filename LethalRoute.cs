using System.Reflection;
using System.Text.RegularExpressions;
using System.Text.Json;
using MelonLoader;
using UnityEngine;

namespace LethalCustard;

internal static class LethalRoute
{
    private const float CarryLifetime = 300f;
    private static LethalCampaign _carried;
    private static float _carriedAt;

    internal static void Carry(LethalCampaign campaign)
    {
        _carried = campaign;
        _carriedAt = Time.realtimeSinceStartup;
    }

    internal static LethalCampaign Take()
    {
        LethalCampaign campaign = Time.realtimeSinceStartup - _carriedAt < CarryLifetime ? _carried : null;
        _carried = null;
        return campaign;
    }

    private static readonly Regex TimeOfDay = new(@"\s*\((Day|Dusk|Night)\)\s*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    internal static readonly string[] Times = { "DAY", "DUSK", "NIGHT" };

    internal static bool Fixed(string scene) => TimeOfDay.IsMatch(scene ?? "");

    internal static string TimeName(string scene)
    {
        Match match = TimeOfDay.Match(scene ?? "");
        return match.Success ? match.Groups[1].Value.ToUpperInvariant() : "DAY";
    }

    internal static string Base(string scene) => TimeOfDay.Replace(scene ?? "", "").Trim();

    internal static IReadOnlyList<string> Moons() =>
        AllScenes().Select(Base).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(moon => moon, StringComparer.OrdinalIgnoreCase).ToList();

    internal static string Variant(string moon, System.Random random)
    {
        List<string> variants = AllScenes().Where(scene => Base(scene).Equals(moon, StringComparison.OrdinalIgnoreCase)).ToList();
        return variants.Count > 0 ? variants[random.Next(variants.Count)] : moon;
    }

    internal static string Later(string scene, System.Random random)
    {
        string moon = Base(scene);
        List<string> others = AllScenes().Where(other => Base(other).Equals(moon, StringComparison.OrdinalIgnoreCase) &&
            !other.Equals(scene, StringComparison.OrdinalIgnoreCase)).ToList();
        return others.Count > 0 ? others[random.Next(others.Count)] : null;
    }

    private static IReadOnlyList<string> AllScenes()
    {
        IReadOnlyList<string> configured = LethalMaps.Moons;
        IReadOnlyList<string> scenes = Scenes();
        if (scenes.Count == 0)
        {
            return configured;
        }

        return scenes.Where(scene => configured.Any(moon => scene.StartsWith(moon, StringComparison.OrdinalIgnoreCase)))
            .OrderBy(scene => scene, StringComparer.OrdinalIgnoreCase).ToList();
    }

    internal static string Find(string text)
    {
        string query = Base((text ?? "").Trim());
        if (query.Length == 0)
        {
            return null;
        }

        IReadOnlyList<string> moons = Moons();
        return moons.FirstOrDefault(moon => moon.Equals(query, StringComparison.OrdinalIgnoreCase))
            ?? moons.FirstOrDefault(moon => moon.StartsWith(query, StringComparison.OrdinalIgnoreCase))
            ?? moons.FirstOrDefault(moon => moon.Contains(query, StringComparison.OrdinalIgnoreCase));
    }

    internal static bool Go(string scene, out string error)
    {
        error = "Routing needs NullServers on the host.";
        object control = Control();
        if (control == null)
        {
            return false;
        }

        try
        {
            object room = Member(control, "Room");
            string data = room == null ? null : Member(room, "RoomData") as string;
            if (string.IsNullOrEmpty(data))
            {
                error = "The room settings are not available.";
                return false;
            }

            using JsonDocument document = JsonDocument.Parse(data);
            JsonElement root = document.RootElement;
            string mode = Text(root, "GameMode") ?? "SBX";
            int minutes = Math.Clamp((int)Math.Round(Number(root, "RoundDuration", 900) / 60.0), 1, 60);
            int custards = Math.Clamp((int)Number(root, "Custards", 10), 1, 200);
            int difficulty = Math.Clamp((int)Number(root, "Difficulty", 1), 0, 3);
            bool mute = root.TryGetProperty("MuteGuests", out JsonElement muted) && muted.ValueKind == JsonValueKind.True;
            MethodInfo restart = control.GetType().GetMethod("RestartRound", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            if (restart == null)
            {
                return false;
            }

            int? extra = root.TryGetProperty("Extra", out JsonElement extraValue) && extraValue.ValueKind == JsonValueKind.Number
                ? Math.Clamp(extraValue.GetInt32(), 0, 3)
                : null;
            ParameterInfo[] parameters = restart.GetParameters();
            var known = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase)
            {
                ["scene"] = scene,
                ["mode"] = mode,
                ["minutes"] = minutes,
                ["custards"] = custards,
                ["difficulty"] = difficulty,
                ["muteGuests"] = mute,
                ["extra"] = extra
            };
            object[] arguments = parameters.Select(parameter => known.TryGetValue(parameter.Name ?? "", out object value)
                ? value
                : parameter.HasDefaultValue ? parameter.DefaultValue : null).ToArray();
            bool started = restart.Invoke(control, arguments) is true;
            int errorIndex = Array.FindIndex(parameters, parameter => parameter.IsOut);
            error = errorIndex >= 0 ? arguments[errorIndex] as string : null;
            return started;
        }
        catch (Exception exception) when (exception is TargetInvocationException or JsonException or InvalidOperationException or ArgumentException or
            TargetParameterCountException)
        {
            MelonLogger.Warning("Lethal Custard route: " + exception.Message);
            error = "The route could not be set.";
            return false;
        }
    }

    private static IReadOnlyList<string> Scenes()
    {
        try
        {
            return Member(Control(), "Maps") is IEnumerable<string> maps ? maps.ToList() : new List<string>();
        }
        catch (Exception exception) when (exception is TargetInvocationException or InvalidOperationException)
        {
            return new List<string>();
        }
    }

    private static object Control()
    {
        Type type = AppDomain.CurrentDomain.GetAssemblies()
            .Where(assembly => assembly.GetName().Name == "NullServers")
            .Select(assembly => assembly.GetType("NullServers.Server.ServerControl", false))
            .FirstOrDefault(found => found != null);
        return type?.GetField("_instance", BindingFlags.Static | BindingFlags.NonPublic)?.GetValue(null);
    }

    private static object Member(object target, string name)
    {
        if (target == null)
        {
            return null;
        }

        Type type = target.GetType();
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        PropertyInfo property = type.GetProperty(name, flags);
        if (property != null)
        {
            return property.GetValue(target);
        }

        return type.GetField(name, flags)?.GetValue(target);
    }

    private static string Text(JsonElement root, string name) =>
        root.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static double Number(JsonElement root, string name, double fallback) =>
        root.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.Number ? value.GetDouble() : fallback;
}
