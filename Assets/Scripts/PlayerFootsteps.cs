using UnityEngine;
using UnityEngine.Audio;

// Plays a step each time a foot lands: the grass set on grass, the dirt set on anything else.
// Varied the same way as the axe chops: no clip twice in a row, random pitch and volume.
[DisallowMultipleComponent]
public sealed class PlayerFootsteps : MonoBehaviour
{
    [SerializeField] AudioClip[] dirtSteps;
    [SerializeField] AudioClip[] grassSteps;
    [SerializeField] AudioMixerGroup output;
    [SerializeField, Range(0, 1)] float volume = .2f;
    [Tooltip("Higher frequencies are trimmed off. Lower sounds duller and softer.")]
    [SerializeField, Range(500, 22000)] float lowPassHertz = 3000f;

    AudioSource source;
    AudioClip lastStep;
    Collider water;
    readonly RaycastHit[] hits = new RaycastHit[12];

    void Awake()
    {
        // A child of its own, so the filter leaves the player's other sounds alone.
        var speaker = new GameObject("Footstep audio");
        speaker.transform.SetParent(transform, false);
        source = speaker.AddComponent<AudioSource>();
        speaker.AddComponent<AudioLowPassFilter>().cutoffFrequency = lowPassHertz;
        source.playOnAwake = false;
        source.outputAudioMixerGroup = output;
        var surface = GameObject.Find("Landscape/Water");
        if (surface) water = surface.GetComponent<Collider>();
    }

    public void Step(Vector3 foot)
    {
        // Wading makes no step sound: the water is then the first thing under the ray.
        if (!Ground(foot, out var ground) || ground.collider == water) return;

        var clips = GrassSampler.TryGetGrassColor(ground, out _) ? grassSteps : dirtSteps;

        // Sample uniformly among the clips except the last one played.
        AudioClip next = null;
        int choices = 0;
        foreach (var clip in clips)
        {
            if (!clip || clip == lastStep) continue;
            if (Random.Range(0, ++choices) == 0) next = clip;
        }
        if (!next) return;
        source.pitch = Random.Range(.94f, 1.06f);
        source.PlayOneShot(next, volume * Random.Range(.82f, .98f));
        lastStep = next;
    }

    // The closest surface under the foot that is not part of the player.
    bool Ground(Vector3 foot, out RaycastHit ground)
    {
        ground = default;
        int count = Physics.RaycastNonAlloc(foot + Vector3.up * .4f, Vector3.down, hits, 1f,
            Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        bool found = false;
        for (int i = 0; i < count; i++)
        {
            if (hits[i].transform.IsChildOf(transform) || (found && hits[i].distance >= ground.distance)) continue;
            ground = hits[i];
            found = true;
        }
        return found;
    }
}
