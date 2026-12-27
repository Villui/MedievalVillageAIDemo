using UnityEngine;
using UnityEngine.Audio;

// The horses' hoof sounds, shared by all of them: Assets/Resources/HoofSounds.
// Each set is one recorded stride; its sounds play in order, one per hoof landing.
public sealed class HoofSounds : ScriptableObject
{
    [System.Serializable]
    public struct Stride { public AudioClip[] hooves; }

    public Stride[] strides;
    public AudioMixerGroup output;
    [Range(0, 1)] public float walkVolume = .35f;
    [Range(0, 1)] public float runVolume = .6f;
}
