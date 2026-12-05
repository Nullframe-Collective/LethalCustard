using Il2CppInterop.Runtime;
using UnityEngine;
using UnityEngine.Audio;
using Object = UnityEngine.Object;

namespace LethalCustard;

internal static class LethalMixer
{
    private static AudioMixerGroup _sfx;
    private static AudioMixerGroup _music;
    private static float _retry;

    internal static void Route(AudioSource source, bool music = false)
    {
        if (!source)
        {
            return;
        }

        Find();
        AudioMixerGroup group = music ? _music : _sfx;
        if (group && source.outputAudioMixerGroup != group)
        {
            source.outputAudioMixerGroup = group;
        }
    }

    private static void Find()
    {
        if (_sfx && _music || Time.unscaledTime < _retry)
        {
            return;
        }

        _retry = Time.unscaledTime + 2f;
        foreach (Object item in Resources.FindObjectsOfTypeAll(Il2CppType.Of<AudioMixerGroup>()))
        {
            AudioMixerGroup group = item ? item.TryCast<AudioMixerGroup>() : null;
            if (!group)
            {
                continue;
            }

            bool main = group.audioMixer && group.audioMixer.name == "MainMixer";
            if (group.name == "SFX" && (!_sfx || main))
            {
                _sfx = group;
            }
            else if (group.name == "Music" && (!_music || main))
            {
                _music = group;
            }
        }
    }
}
