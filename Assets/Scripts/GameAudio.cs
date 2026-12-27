using UnityEngine;
using UnityEngine.Audio;

// Volume control for Assets/Resources/GameAudio.mixer, for use by an options menu.
// Values are slider positions from 0 to 1 (show them as 0-100%); the mixer works in decibels.
// Defaults are the mixer faders: Master 50%, Music and SFX 100%.
public static class GameAudio
{
    public const string Master = "MasterVolume", Music = "MusicVolume", Sfx = "SFXVolume";

    static AudioMixer mixer;
    static AudioMixer Mixer => mixer ? mixer : mixer = Resources.Load<AudioMixer>("GameAudio");

    public static float GetVolume(string channel) =>
        Mixer.GetFloat(channel, out float db) ? (db <= -80 ? 0 : Mathf.Pow(10, db / 20)) : 1;

    public static void SetVolume(string channel, float value)
    {
        value = Mathf.Clamp01(value);
        Apply(channel, value);
        PlayerPrefs.SetFloat(channel, value);
    }

    // Restores the player's choices. Call from Start or later: Unity ignores mixer changes in Awake.
    public static void LoadSaved()
    {
        foreach (var channel in new[] { Master, Music, Sfx })
            if (PlayerPrefs.HasKey(channel)) Apply(channel, PlayerPrefs.GetFloat(channel));
    }

    static void Apply(string channel, float value) =>
        Mixer.SetFloat(channel, value > .0001f ? 20 * Mathf.Log10(value) : -80);
}
