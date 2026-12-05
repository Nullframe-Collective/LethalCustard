using UnityEngine;

namespace LethalCustard;

internal static class LethalVeil
{
    internal const float FadeOut = 1.4f;
    private const float FadeIn = 1.8f;
    private const float Timeout = 30f;
    private const float Stuck = 20f;
    private static float _since = -1f;
    private static float _releasedAt = -1f;
    private static float _releaseAlpha;
    private static string _from;
    private static string _target;
    private static string _title = "";
    private static string _subtitle = "";
    private static GUIStyle _big;
    private static GUIStyle _small;
    private static int _size;
    private static Font _font;
    private static float _fontSearch;

    internal static void Hold(string from, string target, string title, string subtitle)
    {
        if (_since >= 0f && _releasedAt < 0f)
        {
            return;
        }

        _since = Time.unscaledTime;
        _releasedAt = -1f;
        _from = from;
        _target = target;
        _title = title;
        _subtitle = subtitle;
    }

    internal static bool Arrived(string time) => Holding && time == _target;

    internal static bool Abandoned(string scene, string time) => Holding && scene == _from && time != _target && Time.unscaledTime - _since > Stuck;

    private static bool Holding => _since >= 0f && _releasedAt < 0f;

    internal static void Release()
    {
        if (!Holding)
        {
            return;
        }

        _releaseAlpha = Alpha(Time.unscaledTime);
        _releasedAt = Time.unscaledTime;
    }

    private static float Alpha(float now)
    {
        if (_since < 0f)
        {
            return 0f;
        }

        if (_releasedAt >= 0f)
        {
            return _releaseAlpha * (1f - Mathf.SmoothStep(0f, 1f, (now - _releasedAt) / FadeIn));
        }

        return Mathf.SmoothStep(0f, 1f, (now - _since) / FadeOut);
    }

    internal static void Draw()
    {
        if (_since < 0f)
        {
            return;
        }

        float now = Time.unscaledTime;
        if (Holding && now - _since > Timeout)
        {
            Release();
        }

        float alpha = Alpha(now);
        if (_releasedAt >= 0f && alpha <= 0.001f)
        {
            _since = -1f;
            _releasedAt = -1f;
            return;
        }

        int depth = GUI.depth;
        Color color = GUI.color;
        GUI.depth = -10000;
        GUI.color = new Color(0f, 0f, 0f, alpha);
        GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), Texture2D.whiteTexture);

        float text = _releasedAt >= 0f ? alpha : alpha * Mathf.SmoothStep(0f, 1f, (now - _since - FadeOut * 0.6f) / 1.2f);
        if (text > 0.001f)
        {
            Styles();
            float scale = Screen.height / 1080f;
            GUI.color = new Color(0.86f, 0.9f, 0.84f, text);
            GUI.Label(new Rect(0f, Screen.height * 0.5f - 90f * scale, Screen.width, 90f * scale), _title, _big);
            GUI.color = new Color(0.55f, 0.62f, 0.55f, text);
            GUI.Label(new Rect(0f, Screen.height * 0.5f + 6f * scale, Screen.width, 50f * scale), _subtitle, _small);
        }

        GUI.color = color;
        GUI.depth = depth;
    }

    private static void Styles()
    {
        bool found = false;
        if (!_font && Time.unscaledTime >= _fontSearch)
        {
            _fontSearch = Time.unscaledTime + 1f;
            _font = LethalHud.GameFont();
            found = _font;
        }

        int size = Mathf.Max(12, Mathf.RoundToInt(Screen.height / 1080f * 72f));
        if (_big != null && _size == size && !found)
        {
            return;
        }

        _size = size;
        _big = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontSize = size, font = _font };
        _big.normal.textColor = Color.white;
        _small = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontSize = Mathf.RoundToInt(size * 0.5f), font = _font };
        _small.normal.textColor = Color.white;
        foreach (GUIStyle style in new[] { _big, _small })
        {
            style.padding = new RectOffset(0, 0, 0, 0);
            style.wordWrap = false;
            style.clipping = TextClipping.Overflow;
        }
    }
}
