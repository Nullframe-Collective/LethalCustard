using Il2Cpp;
using UnityEngine;

namespace LethalCustard;

internal sealed class LethalHud
{
    private readonly LethalView _view;
    private GUIStyle _title;
    private GUIStyle _text;
    private GUIStyle _small;
    private GUIStyle _prompt;
    private GUIStyle _tag;
    private GUIStyle _clock;
    private GUIStyle _corner;
    private GUIStyle _cornerRight;
    private GUIStyle _smallRight;
    private GUIStyle _console;
    private GUIStyle _consoleRight;
    private GUIStyle _consoleDim;
    private GUIStyle _consoleDimRight;
    private Texture2D _terminalBack;
    private Font _font;
    private Texture2D _panel;
    private Texture2D _fill;
    private Texture2D _empty;
    private Texture2D _vignette;

    internal LethalHud(LethalView view) => _view = view;

    internal void Draw()
    {
        ExpeditionSnapshot state = _view.State;
        if (state == null)
        {
            return;
        }

        Styles();
        float scale = Screen.height / 1080f;
        var phase = (ExpeditionPhase)state.Phase;
        float age = Time.time - _view.SnapshotAt;
        DrawWeather();
        DrawEject(scale);
        DrawVignette();
        if (!string.IsNullOrEmpty(state.Build) && state.Build != LethalBuild.Id)
        {
            GUI.color = new Color(1f, 0.3f, 0.25f);
            Shadowed(new Rect(0f, Screen.height * 0.18f, Screen.width, 40f * scale),
                "Lethal Custard version differs from the host (" + LethalBuild.Id + " vs " + state.Build + ") - update LethalCustard.dll", _prompt);
            GUI.color = Color.white;
        }
        DrawHeader(state, phase, age, scale);
        DrawFeed(scale);
        DrawCompany(state, scale);
        if (!_view.Spectating && _view.Me is not { Alive: false })
        {
            DrawControl(scale);
        }

        if (phase is ExpeditionPhase.Running or ExpeditionPhase.Leaving)
        {
            DrawThreats(scale);
            DrawScan(scale);
            if (_view.Spectating)
            {
                DrawSpectator(scale);
            }
            else if (_view.Me is { Alive: true })
            {
                DrawCarry(state, scale);
                DrawHazard(scale);
                DrawPrompt(state, scale);
                DrawDropship(scale);
            }
        }

        bool fired = (DayOutcome)state.Outcome == DayOutcome.Fired && (ExpeditionResult)state.Result != ExpeditionResult.Wiped;
        if (phase == ExpeditionPhase.Over && !_view.TerminalOpen && !fired)
        {
            DrawResults(state, scale);
        }

        if (_view.TerminalOpen)
        {
            DrawTerminal(scale);
        }
    }

    private void DrawCompany(ExpeditionSnapshot state, float scale)
    {
        if (state.Days <= 0)
        {
            return;
        }

        int progress = state.Progress + ((ExpeditionPhase)state.Phase == ExpeditionPhase.Over ? 0 : state.Banked);
        string text = $"DAY {state.Day}/{state.Days}   ·   QUOTA {progress}/{state.Quota}   ·   ${state.Credits}";
        Shadowed(new Rect(Screen.width - 724f * scale, 22f * scale, 700f * scale, 30f * scale), text, _cornerRight);
        if (!string.IsNullOrEmpty(state.Moon))
        {
            Shadowed(new Rect(Screen.width - 724f * scale, 52f * scale, 700f * scale, 26f * scale), LethalRoute.Base(state.Moon).ToUpperInvariant(), _smallRight);
        }
    }

    private void DrawControl(float scale)
    {
        if (_view.TerminalOpen)
        {
            return;
        }

        Camera camera = _view.ViewCamera();
        if (camera)
        {
            foreach ((ShipControl control, string name) in new[] { (ShipControl.Lever, "LEVER"), (ShipControl.Door, "DOOR"), (ShipControl.Terminal, "TERMINAL"), (ShipControl.Teleporter, "TELEPORTER"), (ShipControl.Inverse, "INVERSE") })
            {
                if (control == ShipControl.Teleporter && !_view.Installed("teleporter") || control == ShipControl.Inverse && !_view.Installed("inverse"))
                {
                    continue;
                }

                if (_view.ControlPoint(control) is not { } point || Vector3.Distance(camera.transform.position, point) > 9f)
                {
                    continue;
                }

                Vector3 screen = camera.WorldToScreenPoint(point);
                if (screen.z > 0f)
                {
                    GUI.color = control == _view.Control ? new Color(1f, 0.9f, 0.5f, 0.95f) : new Color(0.75f, 0.9f, 1f, 0.6f);
                    Shadowed(new Rect(screen.x - 90f * scale, Screen.height - screen.y - 14f * scale, 180f * scale, 28f * scale), name, _tag);
                }
            }

            GUI.color = Color.white;
        }

        string text = _view.Control switch
        {
            ShipControl.Lever => (ExpeditionPhase)_view.State.Phase == ExpeditionPhase.Running ? "[E] Pull the lever — take off" : "[E] Pull the lever — land",
            ShipControl.Door => "[E] Open the door",
            ShipControl.DoorClose => $"[E] Lock the door ({Mathf.RoundToInt(_view.DoorPower * 100f)}%)",
            ShipControl.Terminal => "[E] Use the terminal",
            ShipControl.Teleporter => "[E] Teleport " + (_view.State.MonitorName ?? "nobody") + " back",
            ShipControl.Inverse => "[E] Charge the inverse teleporter",
            _ => null
        };
        if (text != null)
        {
            Shadowed(new Rect(0f, Screen.height * 0.56f, Screen.width, 40f * scale), text, _prompt);
        }
    }

    private void DrawTerminal(float scale)
    {
        float width = Mathf.Min(1240f * scale, Screen.width - 40f);
        float height = Mathf.Min(700f * scale, Screen.height - 40f);
        Rect area = new((Screen.width - width) / 2f, (Screen.height - height) / 2f, width, height);
        float pad = 22f * scale;
        float border = Mathf.Max(2f, 2f * scale);
        GUI.color = new Color(0.25f, 0.9f, 0.4f, 0.9f);
        GUI.DrawTexture(new Rect(area.x - border, area.y - border, area.width + border * 2f, area.height + border * 2f), _fill);
        GUI.color = Color.white;
        GUI.DrawTexture(area, _terminalBack);

        Rect header = new(area.x, area.y, area.width, 46f * scale);
        GUI.color = new Color(0.12f, 0.35f, 0.18f, 1f);
        GUI.DrawTexture(header, _fill);
        GUI.color = Color.white;
        GUI.Label(new Rect(header.x + pad, header.y, header.width / 2f, header.height), "NULLFRAME SHIP TERMINAL", _console);
        ExpeditionSnapshot state = _view.State;
        if (state != null)
        {
            GUI.Label(new Rect(header.center.x, header.y, header.width / 2f - pad, header.height),
                $"${state.Credits}   ·   DAY {state.Day}/{state.Days}   ·   QUOTA {state.Progress}/{state.Quota}", _consoleRight);
        }

        float side = 400f * scale;
        float top = header.yMax + pad;
        Rect input = new(area.x + pad, area.yMax - 92f * scale, area.width - pad * 2f, 40f * scale);
        Rect text = new(area.x + pad, top, area.width - side - pad * 3f, input.y - top - pad);
        float line = 30f * scale;
        int visible = Mathf.Max(1, Mathf.FloorToInt(text.height / line));
        IReadOnlyList<string> lines = _view.TerminalLines;
        float y = text.y;
        GUI.BeginGroup(text);
        for (int index = Mathf.Max(0, lines.Count - visible); index < lines.Count; index++)
        {
            GUI.Label(new Rect(0f, y - text.y, text.width, line), lines[index], _console);
            y += line;
        }

        GUI.EndGroup();

        Rect column = new(area.xMax - side - pad, top, side, input.y - top - pad);
        GUI.color = new Color(0.25f, 0.9f, 0.4f, 0.35f);
        GUI.DrawTexture(new Rect(column.x - pad / 2f - 1f, column.y, 1f, column.height), _fill);
        GUI.color = Color.white;
        Rect feed = new(column.x, column.y, column.width, column.width * 9f / 16f);
        GUI.DrawTexture(new Rect(feed.x - 2f, feed.y - 2f, feed.width + 4f, feed.height + 4f), _empty);
        if (_view.MonitorTexture)
        {
            GUI.DrawTexture(feed, _view.MonitorTexture, ScaleMode.StretchToFill, false);
        }

        string label = state == null ? "NO SIGNAL" : "RADAR" + "   ·   " + (state.MonitorName ?? "no signal");
        GUI.Label(new Rect(feed.x, feed.yMax + 8f * scale, feed.width, 28f * scale), label, _console);
        string[] tips = { "STORE  /  BUY <item>", "MOONS  /  ROUTE <moon>", "VIEW MONITOR  /  SWITCH", "DOOR   SCAN   QUOTA   HELP" };
        float tipY = feed.yMax + 48f * scale;
        foreach (string tip in tips)
        {
            GUI.Label(new Rect(feed.x, tipY, feed.width, 26f * scale), tip, _consoleDim);
            tipY += 28f * scale;
        }

        GUI.color = new Color(0.25f, 0.9f, 0.4f, 0.18f);
        GUI.DrawTexture(input, _fill);
        GUI.color = Color.white;
        string caret = Mathf.Repeat(Time.unscaledTime, 1f) < 0.5f ? "_" : " ";
        GUI.Label(new Rect(input.x + 12f * scale, input.y, input.width - 24f * scale, input.height), "> " + _view.TerminalInput + caret, _console);
        GUI.Label(new Rect(input.x, input.yMax + 8f * scale, input.width, 26f * scale), "[Enter] Run      [Esc] / [Tab] Close", _consoleDimRight);
    }

    private void DrawHeader(ExpeditionSnapshot state, ExpeditionPhase phase, float age, float scale)
    {
        string center = null;
        switch (phase)
        {
            case ExpeditionPhase.Running:
                DrawClock(state, age, scale);
                if (_view.ShipState == ShipPhase.Descending)
                {
                    center = "LANDING...";
                }
                else if (_view.ShipState == ShipPhase.Opening)
                {
                    center = "DOORS OPENING";
                }
                else if (state.Countdown > 0f)
                {
                    center = $"LIFT-OFF IN {Mathf.CeilToInt(Mathf.Max(0f, state.Countdown - age))}";
                }

                break;
            case ExpeditionPhase.Leaving:
                DrawClock(state, age, scale);
                center = "THE DROPSHIP IS LEAVING";
                break;
            case ExpeditionPhase.Over:
                center = $"Next drop in {Mathf.CeilToInt(Mathf.Max(0f, state.NextRun - age))}s";
                break;
            default:
                center = "IN ORBIT   ·   pull the lever to land";
                break;
        }

        if (center != null)
        {
            Shadowed(new Rect(0f, 28f * scale, Screen.width, 44f * scale), center, _prompt);
        }
    }

    private void DrawClock(ExpeditionSnapshot state, float age, float scale)
    {
        float left = Mathf.Max(0f, state.TimeLeft - age);
        float x = 28f * scale;
        float y = 22f * scale;
        float width = 420f * scale;
        float minute = DayClock.MinuteLeft(left);
        GUI.color = minute >= DayClock.WarningMinute && Mathf.Repeat(Time.time, 1f) < 0.5f ? new Color(1f, 0.4f, 0.35f) : Color.white;
        string weather = (Weather)state.Weather == Weather.Clear ? "" : "   " + DayClock.Name((Weather)state.Weather);
        Shadowed(new Rect(x, y, width, 48f * scale), DayClock.Text(minute) + weather, _clock);
        GUI.color = Color.white;
        int progress = state.Progress + state.Banked;
        bool met = progress >= state.Quota;
        Shadowed(new Rect(x, y + 48f * scale, width, 28f * scale), $"TODAY  ${state.Banked}", _corner);
        Rect bar = new(x, y + 80f * scale, 220f * scale, 6f * scale);
        GUI.DrawTexture(bar, _empty);
        GUI.color = met ? new Color(0.55f, 1f, 0.55f) : new Color(1f, 0.82f, 0.4f);
        GUI.DrawTexture(new Rect(bar.x, bar.y, bar.width * Mathf.Clamp01(state.Quota > 0 ? (float)progress / state.Quota : 0f), bar.height), _fill);
        GUI.color = Color.white;
    }

    private void DrawEject(float scale)
    {
        float clock = _view.EjectClock;
        if (float.IsNaN(clock) || clock < -2.6f || clock > 13f)
        {
            return;
        }

        if (clock < 1.5f)
        {
            GUI.color = new Color(0.8f, 0f, 0f, Mathf.Repeat(clock, 0.6f) < 0.3f ? 0.28f : 0.08f);
            GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), Texture2D.whiteTexture);
            GUI.color = new Color(1f, 0.3f, 0.25f);
            Shadowed(new Rect(0f, Screen.height * 0.3f, Screen.width, 50f * scale), "QUOTA NOT MET - CREW DISMISSAL IN PROGRESS", _prompt);
        }

        float black = clock < 3.5f ? 0f : clock < 5.5f ? (clock - 3.5f) / 2f : clock < 7f ? 1f - (clock - 5.5f) / 1.5f : 0f;
        if (black > 0f)
        {
            GUI.color = new Color(0f, 0f, 0f, Mathf.Clamp01(black));
            GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), Texture2D.whiteTexture);
        }

        if (clock >= 5.5f)
        {
            GUI.color = new Color(1f, 0.25f, 0.2f, Mathf.Clamp01((13f - clock) / 1.5f));
            Shadowed(new Rect(0f, Screen.height * 0.18f, Screen.width, 60f * scale), "MISSION FAILED", _title);
            GUI.color = new Color(1f, 1f, 1f, Mathf.Clamp01((13f - clock) / 1.5f));
            Shadowed(new Rect(0f, Screen.height * 0.18f + 64f * scale, Screen.width, 34f * scale), "The crew was fired. The company starts over.", _text);
        }

        GUI.color = Color.white;
    }

    private void DrawWeather()
    {
        LethalSky sky = _view.Sky;
        if (sky.Underwater)
        {
            GUI.color = new Color(0.04f, 0.16f, 0.2f, 0.72f);
            GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), Texture2D.whiteTexture);
        }

        if (sky.Flash > 0.01f)
        {
            GUI.color = new Color(0.9f, 0.95f, 1f, sky.Flash * 0.55f);
            GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), Texture2D.whiteTexture);
        }

        GUI.color = Color.white;
    }

    private void DrawHazard(float scale)
    {
        CrewState me = _view.Me;
        if (me == null)
        {
            return;
        }

        float level = Mathf.Max(me.Sink, me.Air);
        if (level <= 0.02f)
        {
            return;
        }

        string label = me.Sink >= me.Air ? "SINKING - GET OUT!" : "OUT OF AIR - SURFACE!";
        float width = 360f * scale;
        var bar = new Rect((Screen.width - width) / 2f, Screen.height * 0.62f, width, 10f * scale);
        GUI.color = new Color(1f, 0.35f, 0.25f, 0.6f + 0.4f * Mathf.Repeat(Time.time * 2f, 1f));
        Shadowed(new Rect(bar.x, bar.y - 34f * scale, width, 30f * scale), label, _corner);
        GUI.color = new Color(0f, 0f, 0f, 0.6f);
        GUI.DrawTexture(bar, Texture2D.whiteTexture);
        GUI.color = new Color(1f, 0.3f, 0.2f, 0.95f);
        GUI.DrawTexture(new Rect(bar.x, bar.y, bar.width * Mathf.Clamp01(level), bar.height), Texture2D.whiteTexture);
        GUI.color = Color.white;
    }

    private void DrawVignette()
    {
        if (_view.Dread <= 0.01f || _view.Spectating)
        {
            return;
        }

        _vignette ??= Vignette();
        float pulse = 0.85f + 0.15f * Mathf.Sin(Time.time * (4f + _view.Dread * 6f));
        GUI.color = new Color(0.08f, 0f, 0f, Mathf.Clamp01(_view.Dread * pulse));
        GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), _vignette);
        GUI.color = Color.white;
    }

    private static Texture2D Vignette()
    {
        const int size = 128;
        var texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float dx = (x + 0.5f) / size * 2f - 1f;
                float dy = (y + 0.5f) / size * 2f - 1f;
                float distance = Mathf.Sqrt(dx * dx + dy * dy) / 1.4142f;
                float alpha = Mathf.Clamp01((distance - 0.35f) / 0.65f);
                texture.SetPixel(x, y, new Color(1f, 1f, 1f, alpha * alpha));
            }
        }

        texture.Apply();
        texture.wrapMode = TextureWrapMode.Clamp;
        texture.hideFlags = HideFlags.HideAndDontSave;
        return texture;
    }

    private static void Shadowed(Rect rect, string text, GUIStyle style)
    {
        Color color = GUI.color;
        GUI.color = new Color(0f, 0f, 0f, 0.75f * color.a);
        GUI.Label(new Rect(rect.x + 2f, rect.y + 2f, rect.width, rect.height), text, style);
        GUI.color = color;
        GUI.Label(rect, text, style);
    }

    private void DrawCarry(ExpeditionSnapshot state, float scale)
    {
        List<LootState> items = _view.Carried.ToList();
        float width = 330f * scale;
        float line = 30f * scale;
        float height = (items.Count + 3) * line + 46f * scale;
        Rect area = new(Screen.width - width - 24f * scale, Screen.height - height - 110f * scale, width, height);
        GUI.DrawTexture(area, _panel);
        float y = area.y + 10f * scale;
        float weight = _view.Weight;
        GUI.Label(new Rect(area.x + 14f * scale, y, width, line), $"CARRYING {items.Count}/{state.MaxCarry}   ·   {weight:0.#} kg", _small);
        y += line;
        foreach (LootState item in items)
        {
            GUI.Label(new Rect(area.x + 14f * scale, y, width, line), $"{Loot.Spec((LootKind)item.Kind).Name}   ${item.Value}", _small);
            y += line;
        }

        int speed = Mathf.RoundToInt(Loot.SpeedFactor(weight) * 100f);
        GUI.Label(new Rect(area.x + 14f * scale, y, width, line), $"Speed {speed}%", _small);
        y += line;
        Rect stamina = new(area.x + 14f * scale, y + 6f * scale, width - 28f * scale, 8f * scale);
        GUI.DrawTexture(stamina, _empty);
        GUI.color = _view.Exhausted ? new Color(1f, 0.3f, 0.25f) : new Color(0.95f, 0.95f, 0.95f);
        GUI.DrawTexture(new Rect(stamina.x, stamina.y, stamina.width * _view.Stamina, stamina.height), _fill);
        GUI.color = Color.white;
        y += 20f * scale;
        float noise = Mathf.Clamp01(_view.Noise / 40f);
        Rect bar = new(area.x + 14f * scale, y + 8f * scale, width - 28f * scale, 10f * scale);
        GUI.DrawTexture(bar, _empty);
        GUI.color = Color.Lerp(new Color(0.5f, 0.9f, 0.5f), new Color(1f, 0.3f, 0.25f), noise);
        GUI.DrawTexture(new Rect(bar.x, bar.y, bar.width * noise, bar.height), _fill);
        GUI.color = Color.white;
    }

    private void DrawPrompt(ExpeditionSnapshot state, float scale)
    {
        string text = null;
        if (_view.Focus is { } focus)
        {
            LootSpec spec = Loot.Spec((LootKind)focus.Kind);
            text = _view.Me.Carry.Count >= state.MaxCarry
                ? $"Hands full   ·   {spec.Name}"
                : $"[E] Pick up {spec.Name}   ·   ${focus.Value}   ·   {spec.Weight:0.#} kg";
        }

        if (_view.Rescue >= 0)
        {
            text = "[E] Pull the Leech off " + _view.RescueName;
        }

        if (_view.Me.Carry.Count > 0)
        {
            text = text == null ? "[G] Drop" : text + "      [G] Drop";
        }

        if (text != null)
        {
            Rect area = new(Screen.width / 2f - 420f * scale, Screen.height * 0.62f, 840f * scale, 40f * scale);
            GUI.Label(area, text, _prompt);
        }

        GUI.Label(new Rect(24f * scale, Screen.height - 150f * scale, 600f * scale, 30f * scale), "[Q] Scan for loot", _small);
    }

    private void DrawDropship(float scale)
    {
        Camera camera = _view.ViewCamera();
        PlayerNetworkController me = GameAccess.LocalAvatar();
        if (!camera || !me)
        {
            return;
        }

        float distance = Vector3.Distance(me.transform.position, _view.Heli);
        if (_view.ShipState is ShipPhase.Descending or ShipPhase.Opening)
        {
            return;
        }

        if (_view.Me is { Aboard: true })
        {
            GUI.Label(new Rect(0f, Screen.height * 0.68f, Screen.width, 34f * scale), "ABOARD — loot is secured", _prompt);
            return;
        }

        Vector3 screen = camera.WorldToScreenPoint(_view.Heli + Vector3.up * 4f);
        if (screen.z <= 0f)
        {
            return;
        }

        float x = Mathf.Clamp(screen.x, 60f * scale, Screen.width - 60f * scale);
        float y = Mathf.Clamp(Screen.height - screen.y, 60f * scale, Screen.height - 60f * scale);
        GUI.color = new Color(0.6f, 0.85f, 1f, 0.8f);
        GUI.Label(new Rect(x - 100f * scale, y - 14f * scale, 200f * scale, 28f * scale), $"DROPSHIP {distance:0} m", _tag);
        GUI.color = Color.white;
    }

    private void DrawThreats(float scale)
    {
        if (_view.Spectating)
        {
            return;
        }

        if (_view.Latched)
        {
            float pulse = 0.82f + 0.1f * Mathf.Sin(Time.time * 7f);
            GUI.color = new Color(0.04f, 0.02f, 0.01f, pulse);
            GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), _fill);
            _vignette ??= Vignette();
            GUI.color = new Color(0.25f, 0f, 0f, 1f);
            GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), _vignette);
            GUI.color = Color.white;
            Shadowed(new Rect(0f, Screen.height * 0.42f, Screen.width, 44f * scale), "SOMETHING IS ON YOUR HEAD", _prompt);
            Shadowed(new Rect(0f, Screen.height * 0.42f + 44f * scale, Screen.width, 32f * scale), "Get to the ship or let the crew hit it", _text);
        }
        else if (_view.Winding)
        {
            GUI.color = new Color(1f, 0.55f, 0.85f, 0.65f + 0.35f * Mathf.Abs(Mathf.Sin(Time.time * 5f)));
            Shadowed(new Rect(0f, Screen.height * 0.18f, Screen.width, 40f * scale), "A crank is turning somewhere nearby...", _prompt);
            GUI.color = Color.white;
        }
    }

    private void DrawScan(float scale)
    {
        if (Time.time > _view.ScanUntil)
        {
            return;
        }

        Camera camera = _view.ViewCamera();
        if (!camera)
        {
            return;
        }

        float fade = Mathf.Clamp01((_view.ScanUntil - Time.time) / 1f);
        foreach (LootState item in _view.Loot.Values)
        {
            if (item.Carrier != LootItem.Nobody)
            {
                continue;
            }

            Vector3 world = new(item.X, item.Y + 0.4f, item.Z);
            float distance = Vector3.Distance(camera.transform.position, world);
            if (distance > 30f)
            {
                continue;
            }

            Vector3 screen = camera.WorldToScreenPoint(world);
            if (screen.z <= 0f)
            {
                continue;
            }

            GUI.color = new Color(1f, 0.85f, 0.4f, fade);
            GUI.Label(new Rect(screen.x - 120f * scale, Screen.height - screen.y - 30f * scale, 240f * scale, 50f * scale),
                $"{Loot.Spec((LootKind)item.Kind).Name}\n${item.Value}", _tag);
        }

        foreach ((MonsterInfo info, Transform body) in _view.Creatures)
        {
            Vector3 world = body.position + Vector3.up * (1.6f * body.localScale.y + 0.4f);
            if (Vector3.Distance(camera.transform.position, world) > 28f)
            {
                continue;
            }

            Vector3 screen = camera.WorldToScreenPoint(world);
            if (screen.z <= 0f)
            {
                continue;
            }

            GUI.color = new Color(1f, 0.35f, 0.3f, fade);
            GUI.Label(new Rect(screen.x - 120f * scale, Screen.height - screen.y - 16f * scale, 240f * scale, 32f * scale),
                Creatures.Spec((CreatureKind)info.Type).Name.ToUpperInvariant(), _tag);
        }

        GUI.color = Color.white;
    }

    private void DrawSpectator(float scale)
    {
        Rect area = new(Screen.width / 2f - 300f * scale, Screen.height - 110f * scale, 600f * scale, 86f * scale);
        GUI.DrawTexture(area, _panel);
        GUI.Label(new Rect(area.x, area.y + 6f * scale, area.width, 38f * scale), "YOU ARE DEAD", _title);
        string watching = _view.Watching;
        GUI.Label(new Rect(area.x, area.y + 46f * scale, area.width, 30f * scale),
            watching == null ? "Waiting for the expedition to end" : $"Watching {watching}   ·   [LMB] next", _text);
    }

    private void DrawResults(ExpeditionSnapshot state, float scale)
    {
        Rect area = new(Screen.width / 2f - 380f * scale, Screen.height * 0.24f, 760f * scale, (190f + state.Crew.Count * 34f) * scale);
        GUI.DrawTexture(area, _panel);
        bool wiped = (ExpeditionResult)state.Result == ExpeditionResult.Wiped;
        GUI.color = wiped ? new Color(1f, 0.45f, 0.4f) : new Color(0.6f, 1f, 0.6f);
        GUI.Label(new Rect(area.x, area.y + 12f * scale, area.width, 50f * scale), wiped ? "ALL CREW LOST" : "DAY COMPLETE", _title);
        GUI.color = Color.white;
        GUI.Label(new Rect(area.x, area.y + 64f * scale, area.width, 34f * scale), $"Secured today: ${state.Banked}", _text);
        string outcome = (DayOutcome)state.Outcome switch
        {
            DayOutcome.QuotaMet => $"QUOTA FULFILLED   ·   new quota ${state.Quota}",
            DayOutcome.Fired => "QUOTA MISSED   ·   YOU ARE FIRED   ·   the company starts over",
            _ => $"Quota {state.Progress}/{state.Quota}   ·   {Mathf.Max(0, state.Days - state.Day + 1)} day(s) left"
        };
        GUI.color = (DayOutcome)state.Outcome == DayOutcome.Fired ? new Color(1f, 0.45f, 0.4f) : new Color(1f, 0.85f, 0.5f);
        GUI.Label(new Rect(area.x, area.y + 102f * scale, area.width, 34f * scale), outcome, _text);
        GUI.color = Color.white;
        float y = area.y + 148f * scale;
        foreach (CrewState member in state.Crew)
        {
            string status = member.Extracted ? "extracted" : member.Alive ? "left behind" : "lost";
            GUI.Label(new Rect(area.x, y, area.width, 30f * scale), $"{member.Name}   ·   ${member.Banked}   ·   {status}", _text);
            y += 34f * scale;
        }
    }

    private void DrawFeed(float scale)
    {
        float y = Screen.height * 0.3f;
        foreach (string text in _view.Feed)
        {
            GUI.Label(new Rect(24f * scale, y, 700f * scale, 30f * scale), text, _small);
            y += 30f * scale;
        }
    }

    private void Styles()
    {
        float scale = Screen.height / 1080f;
        int Size(int value) => Mathf.Max(10, Mathf.RoundToInt(value * scale));
        if (_title != null && _title.fontSize == Size(34))
        {
            return;
        }

        _font ??= GameFont();
        _panel ??= Solid(new Color(0f, 0f, 0f, 0.6f));
        _fill ??= Solid(Color.white);
        _empty ??= Solid(new Color(1f, 1f, 1f, 0.15f));
        _title = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontSize = Size(34), fontStyle = FontStyle.Bold };
        _title.normal.textColor = new Color(1f, 0.85f, 0.45f);
        _text = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontSize = Size(24) };
        _text.normal.textColor = Color.white;
        _small = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleLeft, fontSize = Size(21) };
        _small.normal.textColor = new Color(0.92f, 0.92f, 0.92f);
        _prompt = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontSize = Size(26), fontStyle = FontStyle.Bold };
        _prompt.normal.textColor = Color.white;
        _tag = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontSize = Size(20), fontStyle = FontStyle.Bold };
        _tag.normal.textColor = Color.white;
        _clock = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleLeft, fontSize = Size(40), fontStyle = FontStyle.Bold };
        _clock.normal.textColor = Color.white;
        _corner = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleLeft, fontSize = Size(22) };
        _corner.normal.textColor = new Color(1f, 0.85f, 0.5f);
        _cornerRight = new GUIStyle(_corner) { alignment = TextAnchor.MiddleRight };
        _smallRight = new GUIStyle(_small) { alignment = TextAnchor.MiddleRight };
        _terminalBack ??= Solid(new Color(0.012f, 0.035f, 0.02f, 1f));
        _console = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleLeft, fontSize = Size(22) };
        foreach (GUIStyleState look in new[] { _console.normal, _console.focused, _console.hover, _console.active })
        {
            look.textColor = new Color(0.45f, 1f, 0.55f);
            look.background = null;
        }

        _consoleRight = new GUIStyle(_console) { alignment = TextAnchor.MiddleRight };
        _consoleDim = new GUIStyle(_console) { fontSize = Size(19) };
        _consoleDim.normal.textColor = new Color(0.35f, 0.75f, 0.45f);
        _consoleDimRight = new GUIStyle(_consoleDim) { alignment = TextAnchor.MiddleRight };
        foreach (GUIStyle style in new[] { _title, _text, _small, _prompt, _tag, _clock, _corner, _cornerRight, _smallRight, _console, _consoleRight, _consoleDim, _consoleDimRight })
        {
            style.font = _font;
            style.padding = new RectOffset(0, 0, 0, 0);
            style.margin = new RectOffset(0, 0, 0, 0);
            style.contentOffset = Vector2.zero;
            style.wordWrap = false;
            style.clipping = TextClipping.Overflow;
        }
    }

    internal static Font GameFont()
    {
        foreach (UnityEngine.Object found in Resources.FindObjectsOfTypeAll(Il2CppInterop.Runtime.Il2CppType.Of<Font>()))
        {
            Font font = found.TryCast<Font>();
            if (font && font.name == "LD SLENDER")
            {
                return font;
            }
        }

        return null;
    }

    private static Texture2D Solid(Color color)
    {
        var texture = new Texture2D(1, 1);
        texture.SetPixel(0, 0, color);
        texture.Apply();
        texture.hideFlags = HideFlags.HideAndDontSave;
        return texture;
    }
}
