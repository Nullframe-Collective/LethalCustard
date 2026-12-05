using CustomGameModesFramework;
using Il2Cpp;
using UnityEngine;

namespace LethalCustard;

[GameModeInfo("LethalCustard", "LETHAL CUSTARD", "4", "4", "4", "4", BaseMode = "SBX",
    SupportedMaps = new[] { "Custard Facility", "Outskirts", "Mountains", "Fortress", "Lake", "Main Land", "Military Base" })]
public sealed class LethalCustardMode : CustomGameMode
{
    private LethalHost _host;
    private LethalView _view;
    private LethalHud _hud;
    private AudioSource _music;

    internal static LethalCustardMode Current { get; private set; }

    internal bool Weapons { get; private set; }

    internal bool CanRespawn => _view == null || !_view.Locked;

    internal bool TerminalOpen => _view?.TerminalOpen == true;

    public override bool UseNativeHUD => true;

    public override bool UseNativeRespawnGUI => false;

    public override void ConfigureSettings(GameModeSettings settings)
    {
        settings.Number("quota", "Quota", 300f, 50f, 1500f);
        settings.Number("loot", "Loot on the map", 45f, 15f, 120f);
        settings.Number("carry", "Hand slots", 4f, 1f, 8f);
        settings.Toggle("weapons", "Allow weapons", false);
    }

    public override void OnStart(RoomMultiplayerMenu instance)
    {
        Stop();
        Current = this;
        Weapons = Toggle("weapons");
        _view = new LethalView(message => LethalChannel.ToHost(GameAccess.Network, message), Weapons);
        _hud = new LethalHud(_view);
        LethalChannel.ReceivedByClient += OnClient;
        LethalChannel.ReceivedByHost += OnHost;
        LethalChannel.Active = true;
    }

    public override void OnGUI(RoomMultiplayerMenu instance)
    {
        _hud?.Draw();
    }

    public override void OnQuitRoom(RoomMultiplayerMenu instance)
    {
        LethalVeil.Release();
        Stop();
    }

    internal void Update()
    {
        if (_view == null)
        {
            return;
        }

        var manager = GameAccess.Network;
        if (Context?.IsHost == true && manager && manager.ServerManager.Started)
        {
            LethalChannel.Register(manager);
            _host ??= new LethalHost(new LethalSettings
            {
                Quota = Number("quota", 300),
                Loot = Number("loot", 45),
                MaxCarry = Number("carry", 4),
                Weapons = Weapons
            });
            _host.Update(manager);
        }

        _view.Update();
        MuteMapMusic();
    }

    private void MuteMapMusic()
    {
        if (!_music)
        {
            RoomMultiplayerMenu room = RoomMultiplayerMenu.KDJGMPKBLCC;
            _music = room ? room.GetComponent<AudioSource>() : null;
        }

        if (_music && !_music.mute)
        {
            _music.mute = true;
        }
    }

    internal void LateUpdate()
    {
        _view?.LateUpdate();
    }

    private int Number(string id, int fallback)
    {
        try
        {
            return (int)Math.Round(Settings?.GetNumber(id) ?? fallback);
        }
        catch (Exception)
        {
            return fallback;
        }
    }

    private bool Toggle(string id)
    {
        try
        {
            return Settings?.GetBool(id) ?? false;
        }
        catch (Exception)
        {
            return false;
        }
    }

    private void OnClient(LethalMessage message) => _view?.Receive(message);

    private void OnHost(int clientId, LethalMessage message) => _host?.Receive(clientId, message);

    private void Stop()
    {
        LethalChannel.ReceivedByClient -= OnClient;
        LethalChannel.ReceivedByHost -= OnHost;
        LethalChannel.Active = false;
        LethalChannel.Unregister();
        _host?.Stop();
        _view?.Leave();
        if (_music)
        {
            _music.mute = false;
        }

        _music = null;
        _view = null;
        _hud = null;
        _host = null;
        if (Current == this)
        {
            Current = null;
        }
    }
}
