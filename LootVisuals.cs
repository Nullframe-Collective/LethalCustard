using UnityEngine;
using Object = UnityEngine.Object;

namespace LethalCustard;

internal static class LootVisuals
{
    private static Shader _shader;
    private static readonly Color GlintColor = new(1f, 0.85f, 0.45f);

    internal static GameObject Create(LootKind kind, GameObject custard)
    {
        var root = new GameObject("LethalLoot_" + kind);
        if (kind != LootKind.Custard && Model(kind) is { } model)
        {
            GameObject copy = Object.Instantiate(model, root.transform, false);
            copy.name = model.name;
            copy.SetActive(true);
            copy.transform.localPosition = Vector3.zero;
            copy.transform.localRotation = Quaternion.identity;
            return root;
        }

        switch (kind)
        {
            case LootKind.Custard when custard:
                GameObject copy = Object.Instantiate(custard, root.transform, false);
                Strip(copy);
                copy.SetActive(true);
                copy.transform.localScale = Vector3.one * 0.4f;
                Ground(root, copy);
                break;
            case LootKind.Custard:
                Part(root, PrimitiveType.Cylinder, new Vector3(0f, 0.06f, 0f), new Vector3(0.18f, 0.06f, 0.18f), new Color(0.95f, 0.55f, 0.8f));
                break;
            case LootKind.Battery:
                Part(root, PrimitiveType.Cube, new Vector3(0f, 0.11f, 0f), new Vector3(0.34f, 0.22f, 0.2f), new Color(0.12f, 0.12f, 0.13f), 0.4f);
                Part(root, PrimitiveType.Cylinder, new Vector3(-0.1f, 0.24f, 0f), new Vector3(0.05f, 0.02f, 0.05f), new Color(0.75f, 0.15f, 0.1f), 0.5f);
                Part(root, PrimitiveType.Cylinder, new Vector3(0.1f, 0.24f, 0f), new Vector3(0.05f, 0.02f, 0.05f), new Color(0.6f, 0.6f, 0.62f), 0.6f);
                break;
            case LootKind.Toaster:
                Part(root, PrimitiveType.Cube, new Vector3(0f, 0.1f, 0f), new Vector3(0.3f, 0.2f, 0.18f), new Color(0.72f, 0.72f, 0.74f), 0.8f);
                Part(root, PrimitiveType.Cube, new Vector3(0f, 0.2f, 0.04f), new Vector3(0.22f, 0.012f, 0.03f), new Color(0.05f, 0.05f, 0.05f));
                Part(root, PrimitiveType.Cube, new Vector3(0f, 0.2f, -0.04f), new Vector3(0.22f, 0.012f, 0.03f), new Color(0.05f, 0.05f, 0.05f));
                break;
            case LootKind.Radio:
                Part(root, PrimitiveType.Cube, new Vector3(0f, 0.13f, 0f), new Vector3(0.36f, 0.24f, 0.13f), new Color(0.38f, 0.22f, 0.12f), 0.3f);
                Part(root, PrimitiveType.Cylinder, new Vector3(-0.08f, 0.13f, 0.066f), new Vector3(0.14f, 0.005f, 0.14f), new Color(0.15f, 0.15f, 0.15f))
                    .transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
                Part(root, PrimitiveType.Cylinder, new Vector3(0.12f, 0.36f, 0f), new Vector3(0.01f, 0.12f, 0.01f), new Color(0.7f, 0.7f, 0.7f), 0.8f);
                break;
            case LootKind.Tape:
                Part(root, PrimitiveType.Cube, new Vector3(0f, 0.015f, 0f), new Vector3(0.19f, 0.03f, 0.1f), new Color(0.08f, 0.08f, 0.08f), 0.5f);
                Part(root, PrimitiveType.Cube, new Vector3(0f, 0.031f, 0f), new Vector3(0.12f, 0.002f, 0.05f), new Color(0.9f, 0.88f, 0.8f));
                break;
            case LootKind.Gear:
                Part(root, PrimitiveType.Cylinder, new Vector3(0f, 0.03f, 0f), new Vector3(0.36f, 0.03f, 0.36f), new Color(0.72f, 0.52f, 0.2f), 0.75f);
                for (int tooth = 0; tooth < 10; tooth++)
                {
                    float angle = tooth * 36f;
                    GameObject part = Part(root, PrimitiveType.Cube, Quaternion.Euler(0f, angle, 0f) * new Vector3(0f, 0.03f, 0.2f),
                        new Vector3(0.06f, 0.06f, 0.06f), new Color(0.72f, 0.52f, 0.2f), 0.75f);
                    part.transform.localRotation = Quaternion.Euler(0f, angle, 0f);
                }

                break;
            case LootKind.Bell:
                Part(root, PrimitiveType.Sphere, new Vector3(0f, 0.06f, 0f), new Vector3(0.12f, 0.1f, 0.12f), new Color(0.85f, 0.75f, 0.3f), 0.85f);
                Part(root, PrimitiveType.Cylinder, new Vector3(0f, 0.01f, 0f), new Vector3(0.13f, 0.01f, 0.13f), new Color(0.3f, 0.3f, 0.32f), 0.6f);
                break;
            case LootKind.Trophy:
                Part(root, PrimitiveType.Cube, new Vector3(0f, 0.04f, 0f), new Vector3(0.18f, 0.08f, 0.18f), new Color(0.15f, 0.1f, 0.06f), 0.4f);
                Part(root, PrimitiveType.Cylinder, new Vector3(0f, 0.16f, 0f), new Vector3(0.04f, 0.08f, 0.04f), new Color(0.95f, 0.75f, 0.2f), 0.9f);
                Part(root, PrimitiveType.Sphere, new Vector3(0f, 0.32f, 0f), new Vector3(0.2f, 0.18f, 0.2f), new Color(0.95f, 0.75f, 0.2f), 0.9f);
                break;
        }

        return root;
    }

    private static GameObject _template;
    private static float _nextTemplate;

    private static GameObject Model(LootKind kind)
    {
        if (!_template)
        {
            if (Time.time < _nextTemplate)
            {
                return null;
            }

            _nextTemplate = Time.time + 10f;
            if (!LethalProps.Has("Loot"))
            {
                LethalProps.Refresh();
            }

            _template = LethalProps.Spawn("Loot", null);
            if (!_template)
            {
                return null;
            }

            Object.DontDestroyOnLoad(_template);
            _template.SetActive(false);
        }

        string name = "Loot_" + kind;
        foreach (Transform child in _template.GetComponentsInChildren<Transform>(true))
        {
            if (child.name == name)
            {
                return child.gameObject;
            }
        }

        return null;
    }

    internal static void Glint(GameObject root, float strength)
    {
        foreach (Renderer renderer in root.GetComponentsInChildren<Renderer>())
        {
            Material material = renderer.material;
            if (!material.HasProperty("_EmissionColor"))
            {
                continue;
            }

            material.EnableKeyword("_EMISSION");
            material.SetColor("_EmissionColor", GlintColor * (0.12f * strength));
        }
    }

    private static GameObject Part(GameObject root, PrimitiveType type, Vector3 position, Vector3 scale, Color color, float smoothness = 0.25f)
    {
        GameObject part = GameObject.CreatePrimitive(type);
        Object.Destroy(part.GetComponent<Collider>());
        part.transform.SetParent(root.transform, false);
        part.transform.localPosition = position;
        part.transform.localScale = scale;
        _shader ??= Shader.Find("Standard");
        var material = new Material(_shader) { color = color };
        material.SetFloat("_Glossiness", smoothness);
        material.SetFloat("_Metallic", smoothness > 0.7f ? 0.35f : 0f);
        part.GetComponent<Renderer>().material = material;
        return part;
    }

    private static void Ground(GameObject root, GameObject model)
    {
        Renderer[] renderers = model.GetComponentsInChildren<Renderer>(true);
        if (renderers.Length == 0)
        {
            return;
        }

        Bounds bounds = renderers[0].bounds;
        foreach (Renderer renderer in renderers)
        {
            bounds.Encapsulate(renderer.bounds);
        }

        model.transform.position += root.transform.position - new Vector3(bounds.center.x, bounds.min.y, bounds.center.z);
    }

    private static void Strip(GameObject copy)
    {
        foreach (Behaviour behaviour in copy.GetComponentsInChildren<Behaviour>(true))
        {
            if (!behaviour.TryCast<Renderer>())
            {
                Object.DestroyImmediate(behaviour);
            }
        }

        foreach (Collider collider in copy.GetComponentsInChildren<Collider>(true))
        {
            Object.DestroyImmediate(collider);
        }

        foreach (Rigidbody body in copy.GetComponentsInChildren<Rigidbody>(true))
        {
            Object.DestroyImmediate(body);
        }
    }
}
