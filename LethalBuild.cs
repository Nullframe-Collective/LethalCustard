namespace LethalCustard;

internal static class LethalBuild
{
    internal static readonly string Id = typeof(LethalBuild).Assembly.ManifestModule.ModuleVersionId.ToString("N").Substring(0, 6).ToUpperInvariant();
}
