using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

public static class BuildProps
{
    private static readonly string[] Names = { "Dropship", "Teleporter", "InverseTeleporter", "Loot", "Tanks" };

    private static readonly HashSet<string> Furniture = new() { "Dropship", "InverseTeleporter", "Loot", "Tanks" };

    [Serializable]
    private class MaterialSpec
    {
        public float[] color;
        public float metallic;
        public float smoothness;
        public float[] emission;
        public float emissionStrength;
        public float alpha = 1f;
        public string texture;
        public string normalTexture;
    }

    private static string Art => Path.GetFullPath(Path.Combine(Application.dataPath, "../.."));

    public static void Build()
    {
        PrepareFolders();

        foreach (string texture in Directory.GetFiles(Path.Combine(Art, "Textures"), "*.png"))
        {
            File.Copy(texture, "Assets/Textures/" + Path.GetFileName(texture), true);
        }

        foreach (string name in Names)
        {
            File.Copy(Path.Combine(Art, "Export", name + ".fbx"), "Assets/Models/" + name + ".fbx", true);
        }

        AssetDatabase.Refresh(ImportAssetOptions.ForceUpdate);

        string output = Path.Combine(Art, "Props");
        foreach (string name in Names)
        {
            BuildOne(name, output);
        }

        BuildSounds(output);
        Debug.Log("LethalCustard props built.");
    }

    public static void BuildDropshipOnly()
    {
        const string name = "Dropship";
        PrepareFolders();
        var textures = new HashSet<string>(StringComparer.Ordinal);
        foreach (MaterialSpec spec in ReadSpecs(Path.Combine(Art, "Export", name + ".materials.json")).Values)
        {
            textures.Add(spec.texture);
            textures.Add(spec.normalTexture);
        }

        foreach (string texture in textures)
        {
            if (!string.IsNullOrEmpty(texture))
            {
                File.Copy(Path.Combine(Art, "Textures", texture), "Assets/Textures/" + texture, true);
            }
        }

        File.Copy(Path.Combine(Art, "Export", name + ".fbx"), "Assets/Models/" + name + ".fbx", true);
        AssetDatabase.Refresh(ImportAssetOptions.ForceUpdate);
        BuildOne(name, Path.Combine(Art, "Props"));
        Debug.Log("LethalCustard Dropship built.");
    }

    private static void PrepareFolders()
    {
        Directory.CreateDirectory("Assets/Models");
        Directory.CreateDirectory("Assets/Textures");
        Directory.CreateDirectory("Assets/Materials");
        Directory.CreateDirectory("Assets/Prefabs");
    }

    public static void BuildSoundsOnly()
    {
        Directory.CreateDirectory("Assets/Prefabs");
        BuildSounds(Path.Combine(Art, "Props"));
        Debug.Log("LethalCustard sounds built.");
    }

    private static void BuildSounds(string output)
    {
        Directory.CreateDirectory("Assets/Sounds");
        string[] files = Directory.GetFiles(Path.Combine(Art, "Sounds"), "*.wav");
        foreach (string file in files)
        {
            File.Copy(file, "Assets/Sounds/" + Path.GetFileName(file), true);
        }

        AssetDatabase.Refresh(ImportAssetOptions.ForceUpdate);
        GameObject root = new("LethalSounds");
        foreach (string file in files)
        {
            string path = "Assets/Sounds/" + Path.GetFileName(file);
            AudioImporter importer = (AudioImporter)AssetImporter.GetAtPath(path);
            AudioImporterSampleSettings settings = importer.defaultSampleSettings;
            settings.loadType = AudioClipLoadType.DecompressOnLoad;
            settings.compressionFormat = AudioCompressionFormat.Vorbis;
            settings.quality = 0.7f;
            importer.defaultSampleSettings = settings;
            importer.forceToMono = true;
            importer.SaveAndReimport();
            AudioClip clip = AssetDatabase.LoadAssetAtPath<AudioClip>(path);
            GameObject holder = new(Path.GetFileNameWithoutExtension(file));
            holder.transform.SetParent(root.transform, false);
            AudioSource source = holder.AddComponent<AudioSource>();
            source.clip = clip;
            source.playOnAwake = false;
        }

        string prefabPath = "Assets/Prefabs/LethalSounds.prefab";
        PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
        UnityEngine.Object.DestroyImmediate(root);
        string folder = Path.Combine(output, "LethalCustard", "Sounds");
        Pack(prefabPath, "LethalSounds", folder);
        File.WriteAllText(Path.Combine(folder, "prop.json"),
            "{\n  \"Id\": \"lethalcustard.sounds\",\n  \"Name\": \"Lethal Custard Sounds\",\n  \"Prefab\": \"LethalSounds\",\n  \"Bundle\": \"bundle\"\n}\n");
    }

    private static void BuildOne(string name, string output)
    {
        string modelPath = "Assets/Models/" + name + ".fbx";
        Dictionary<string, MaterialSpec> specs = ReadSpecs(Path.Combine(Art, "Export", name + ".materials.json"));

        ModelImporter importer = (ModelImporter)AssetImporter.GetAtPath(modelPath);
        importer.globalScale = 1f;
        importer.useFileScale = true;
        importer.importAnimation = false;
        importer.importCameras = false;
        importer.importLights = false;
        importer.animationType = ModelImporterAnimationType.None;
        importer.isReadable = true;
        importer.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
        importer.importNormals = ModelImporterNormals.Import;
        foreach (KeyValuePair<string, MaterialSpec> pair in specs)
        {
            Material material = CreateMaterial(pair.Key, pair.Value);
            importer.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), pair.Key), material);
        }

        importer.SaveAndReimport();

        GameObject model = AssetDatabase.LoadAssetAtPath<GameObject>(modelPath);
        GameObject root = new("Lethal" + name);
        GameObject child = (GameObject)PrefabUtility.InstantiatePrefab(model);
        PrefabUtility.UnpackPrefabInstance(child, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
        child.name = "Model";
        child.transform.SetParent(root.transform, false);

        foreach (MeshRenderer renderer in root.GetComponentsInChildren<MeshRenderer>(true))
        {
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            renderer.receiveShadows = true;
            // CabinTrim contains flush markings, text and other visual details.
            if (Furniture.Contains(name) && !(name == "Dropship" && renderer.name == "CabinTrim"))
            {
                MeshCollider collider = renderer.gameObject.AddComponent<MeshCollider>();
                collider.sharedMesh = renderer.GetComponent<MeshFilter>().sharedMesh;
            }
        }

        if (!Furniture.Contains(name))
        {
            Bounds bounds = new(root.transform.position, Vector3.zero);
            bool first = true;
            foreach (Renderer renderer in root.GetComponentsInChildren<Renderer>(true))
            {
                if (first)
                {
                    bounds = renderer.bounds;
                    first = false;
                }
                else
                {
                    bounds.Encapsulate(renderer.bounds);
                }
            }

            BoxCollider box = root.AddComponent<BoxCollider>();
            box.center = bounds.center - root.transform.position;
            box.size = bounds.size;
        }

        foreach (Transform node in root.GetComponentsInChildren<Transform>(true))
        {
            Renderer part = node.GetComponent<Renderer>();
            Debug.Log("LAYOUT " + node.name + " local " + node.localPosition.ToString("F3") + " euler " + node.localEulerAngles.ToString("F1") +
                (part ? " bounds " + part.bounds.center.ToString("F2") + " size " + part.bounds.size.ToString("F2") : ""));
        }

        string prefabPath = "Assets/Prefabs/Lethal" + name + ".prefab";
        PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
        UnityEngine.Object.DestroyImmediate(root);

        string folder = Path.Combine(output, "LethalCustard", name);
        Pack(prefabPath, "Lethal" + name, folder);
        string json = "{\n  \"Id\": \"lethalcustard." + name.ToLowerInvariant() + "\",\n  \"Name\": \"Lethal Custard " + name +
            "\",\n  \"Prefab\": \"Lethal" + name + "\",\n  \"Bundle\": \"bundle\"\n}\n";
        File.WriteAllText(Path.Combine(folder, "prop.json"), json);
    }

    private static readonly string[] Packed = { "Dropship", "Teleporter", "InverseTeleporter", "Loot", "Tanks", "Creatures", "Sounds" };

    public static void Repack()
    {
        string output = Path.Combine(Art, "Props", "LethalCustard");
        foreach (string name in Packed)
        {
            string prefabPath = "Assets/Prefabs/Lethal" + name + ".prefab";
            if (!AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath))
            {
                throw new InvalidOperationException("Missing prefab: " + prefabPath);
            }

            Pack(prefabPath, "Lethal" + name, Path.Combine(output, name));
        }

        var opened = new List<AssetBundle>();
        try
        {
            foreach (string name in Packed)
            {
                AssetBundle bundle = AssetBundle.LoadFromFile(Path.Combine(output, name, "bundle"));
                if (!bundle || !bundle.LoadAsset<GameObject>("Lethal" + name))
                {
                    throw new InvalidOperationException("Repack verify failed: " + name);
                }

                opened.Add(bundle);
                Debug.Log("REPACK " + name + " as " + bundle.name);
            }
        }
        finally
        {
            foreach (AssetBundle bundle in opened)
            {
                bundle.Unload(true);
            }
        }

        Debug.Log("LethalCustard repacked " + opened.Count + " bundles.");
    }

    private static void Pack(string prefabPath, string addressable, string folder)
    {
        Directory.CreateDirectory(folder);
        string bundleName = "lethalcustard_" + addressable.Substring("Lethal".Length).ToLowerInvariant();
        string staging = Path.Combine(Path.GetTempPath(), "LethalCustardPack", "stage_" + bundleName);
        if (Directory.Exists(staging))
        {
            Directory.Delete(staging, true);
        }

        Directory.CreateDirectory(staging);
        AssetBundleBuild build = new()
        {
            assetBundleName = bundleName,
            assetNames = new[] { prefabPath },
            addressableNames = new[] { addressable }
        };
        if (!BuildPipeline.BuildAssetBundles(staging, new[] { build }, BuildAssetBundleOptions.ChunkBasedCompression, BuildTarget.StandaloneWindows64))
        {
            throw new InvalidOperationException("Bundle build failed: " + addressable);
        }

        File.Copy(Path.Combine(staging, bundleName), Path.Combine(folder, "bundle"), true);
        foreach (string extra in Directory.GetFiles(folder))
        {
            string file = Path.GetFileName(extra);
            if (file != "bundle" && file != "prop.json")
            {
                File.Delete(extra);
            }
        }

        Directory.Delete(staging, true);
    }

    private static Material CreateMaterial(string name, MaterialSpec spec)
    {
        string path = "Assets/Materials/" + name + ".mat";
        Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (!material)
        {
            material = new Material(Shader.Find("Standard"));
            AssetDatabase.CreateAsset(material, path);
        }

        material.shader = Shader.Find("Standard");
        Color color = new(spec.color[0], spec.color[1], spec.color[2], spec.alpha);
        material.SetColor("_Color", color.gamma);
        material.SetFloat("_Metallic", Mathf.Min(spec.metallic, 0.35f));
        material.SetFloat("_Glossiness", spec.smoothness);
        if (!string.IsNullOrEmpty(spec.texture))
        {
            material.SetTexture("_MainTex", AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Textures/" + spec.texture));
        }

        if (!string.IsNullOrEmpty(spec.normalTexture))
        {
            string normalPath = "Assets/Textures/" + spec.normalTexture;
            TextureImporter normalImporter = (TextureImporter)AssetImporter.GetAtPath(normalPath);
            if (normalImporter.textureType != TextureImporterType.NormalMap)
            {
                normalImporter.textureType = TextureImporterType.NormalMap;
                normalImporter.SaveAndReimport();
            }

            material.SetTexture("_BumpMap", AssetDatabase.LoadAssetAtPath<Texture2D>(normalPath));
            material.EnableKeyword("_NORMALMAP");
        }

        if (spec.emission != null && spec.emission.Length >= 3 && spec.emissionStrength > 0f)
        {
            float strength = Mathf.Min(spec.emissionStrength, 4f) * 0.6f;
            Color emission = new Color(spec.emission[0], spec.emission[1], spec.emission[2]).gamma * strength;
            material.EnableKeyword("_EMISSION");
            material.SetColor("_EmissionColor", emission);
            material.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
        }
        else
        {
            material.DisableKeyword("_EMISSION");
            material.SetColor("_EmissionColor", Color.black);
        }

        if (spec.alpha < 0.999f)
        {
            material.SetFloat("_Mode", 2f);
            material.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
            material.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            material.SetInt("_ZWrite", 0);
            material.DisableKeyword("_ALPHATEST_ON");
            material.EnableKeyword("_ALPHABLEND_ON");
            material.DisableKeyword("_ALPHAPREMULTIPLY_ON");
            material.renderQueue = 3000;
        }

        EditorUtility.SetDirty(material);
        AssetDatabase.SaveAssets();
        return material;
    }

    private static Dictionary<string, MaterialSpec> ReadSpecs(string path)
    {
        Dictionary<string, MaterialSpec> result = new();
        string json = File.ReadAllText(path).Trim();
        json = json.Substring(1, json.Length - 2);
        int depth = 0;
        int start = 0;
        string key = null;
        for (int index = 0; index < json.Length; index++)
        {
            char character = json[index];
            if (character == '"' && depth == 0 && key == null)
            {
                int end = json.IndexOf('"', index + 1);
                key = json.Substring(index + 1, end - index - 1);
                index = end;
            }
            else if (character == '{')
            {
                if (depth == 0)
                {
                    start = index;
                }

                depth++;
            }
            else if (character == '}')
            {
                depth--;
                if (depth == 0)
                {
                    string body = json.Substring(start, index - start + 1).Replace("null", "[]").Replace("\"texture\": []", "\"texture\": \"\"");
                    result[key] = JsonUtility.FromJson<MaterialSpec>(body);
                    key = null;
                }
            }
        }

        return result;
    }
}
