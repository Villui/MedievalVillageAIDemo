using UnityEngine;
using UnityEngine.Audio;
using UnityEngine.SceneManagement;

// Crossfades looping music by where the player stands: island, town, otherwise wilderness.
// Settings live on the Assets/Resources/ZoneMusic prefab.
public sealed class ZoneMusic : MonoBehaviour
{
    enum Zone { Island, Town, Wilderness }

    [Header("Clips")]
    [SerializeField] AudioClip islandMusic;
    [SerializeField] AudioClip townMusic;
    [SerializeField] AudioClip wildernessMusic;
    [SerializeField] AudioClip forestAmbience;
    [SerializeField] AudioClip townAmbience;

    [Header("Mix")]
    [SerializeField] AudioMixerGroup musicOutput;
    [SerializeField] AudioMixerGroup sfxOutput;
    [SerializeField, Range(0, 1)] float musicVolume = 1f;
    [SerializeField, Range(0, 1)] float ambienceVolume = 1f;
    [Tooltip("Village noise at its loudest, at the market.")]
    [SerializeField, Range(0, 1)] float townAmbienceVolume = .8f;
    [SerializeField, Min(.01f)] float fadeSeconds = 4f;

    [Header("Village noise by distance (world X and Z)")]
    [Tooltip("Middle of the stalls and well.")]
    [SerializeField] Vector2 marketCentre = new(-5.3f, 130.5f);
    [Tooltip("Full loudness within this distance of the market.")]
    [SerializeField, Min(0)] float marketRadius = 10f;
    [Tooltip("Loudness at the town border, as a fraction of the loudest.")]
    [SerializeField, Range(0, 1)] float borderLoudness = .2f;

    [Header("Area names shown on screen")]
    [SerializeField] string townName = "Vesila";
    [SerializeField] string islandName = "The River Hut";
    [SerializeField] string wildernessName = "Wilderness";

    [Header("Zones (world X and Z)")]
    [Tooltip("Island circle radius as a fraction of the distance from the island to the lake shore.")]
    [SerializeField, Range(.1f, 1)] float lakeFraction = .75f;
    [Tooltip("The village walls plus a 6 unit border.")]
    [SerializeField] Vector2 townMin = new(-35f, 99.8f);
    [SerializeField] Vector2 townMax = new(26.6f, 165f);
    [Tooltip("A point on the island. The exact centre and lake size are measured from here.")]
    [SerializeField] Vector2 islandPoint = new(-3.4f, 187.1f);
    [SerializeField] float fallbackIslandRadius = 25f;
    [Tooltip("How far past a border the player walks before the music changes back.")]
    [SerializeField, Min(0)] float borderMargin = 1.5f;

    AudioSource island, town, wilderness, ambience, village;
    Transform player;
    Vector2 islandCentre;
    float islandRadius;
    Zone zone = Zone.Wilderness;
    AreaTitle areaTitle;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Spawn()
    {
        if (SceneManager.GetActiveScene().name != "VikingVillage") return;
        var prefab = Resources.Load<ZoneMusic>("ZoneMusic");
        if (prefab) Instantiate(prefab).name = prefab.name;
        else Debug.LogWarning("Resources/ZoneMusic prefab missing; zone music disabled.");
    }

    void Start()
    {
        var controller = FindAnyObjectByType<PlayerController>();
        if (!controller)
        {
            Debug.LogWarning("No PlayerController found; zone music disabled.", this);
            enabled = false;
            return;
        }
        player = controller.transform;
        if (!FindAnyObjectByType<AudioListener>())
            (Camera.main ? Camera.main.gameObject : gameObject).AddComponent<AudioListener>();

        GameAudio.LoadSaved();
        MeasureLake();
        island = Source(islandMusic, musicOutput);
        town = Source(townMusic, musicOutput);
        wilderness = Source(wildernessMusic, musicOutput);
        ambience = Source(forestAmbience, sfxOutput);
        village = Source(townAmbience, sfxOutput);

        // Start at full volume in whichever zone the player spawns in.
        zone = Locate();
        Fade(float.MaxValue);

        areaTitle = GetComponent<AreaTitle>();
        if (areaTitle) areaTitle.Prepare(townName, islandName, wildernessName);
        ShowAreaName();
    }

    void ShowAreaName()
    {
        if (!areaTitle) return;
        areaTitle.Show(zone switch
        {
            Zone.Town => townName,
            Zone.Island => islandName,
            _ => wildernessName
        });
    }

    AudioSource Source(AudioClip clip, AudioMixerGroup output)
    {
        var source = gameObject.AddComponent<AudioSource>();
        source.clip = clip;
        source.outputAudioMixerGroup = output;
        source.loop = true;
        source.playOnAwake = false;
        source.spatialBlend = 0;
        source.volume = 0;
        return source;
    }

    // Walk outward from the island in every direction: land, then water, then the lake shore.
    void MeasureLake()
    {
        islandCentre = islandPoint;
        islandRadius = fallbackIslandRadius;
        var water = GameObject.Find("Landscape/Water")?.GetComponent<MeshCollider>();
        var landscape = GameObject.Find("Landscape");
        // The island and the mainland are separate meshes, so test every piece.
        var ground = landscape
            ? System.Array.FindAll(landscape.GetComponentsInChildren<MeshCollider>(), c => c != water)
            : null;
        if (!water || ground == null || ground.Length == 0)
        {
            Debug.LogWarning("Lake colliders missing; using the fallback island radius.", this);
            return;
        }
        float level = water.bounds.max.y;
        // A lake survey can visit thousands of points. Cache bounds once and
        // reject unrelated terrain tiles before crossing into the physics engine.
        var bounds = System.Array.ConvertAll(ground, piece => piece.bounds);

        bool Land(Vector2 p)
        {
            var ray = new Ray(new Vector3(p.x, level + 100, p.y), Vector3.down);
            for (int i = 0; i < ground.Length; i++)
            {
                var min = bounds[i].min;
                var max = bounds[i].max;
                if (p.x < min.x || p.x > max.x || p.y < min.z || p.y > max.z || max.y <= level) continue;
                if (ground[i].Raycast(ray, out var hit, 200) && hit.point.y > level) return true;
            }
            return false;
        }

        // First distance along a direction where the ground is (or stops being) land.
        float March(Vector2 from, Vector2 direction, float start, bool wantLand)
        {
            for (float d = start; d <= 150; d += .5f)
                if (Land(from + direction * d) == wantLand) return d;
            return -1;
        }

        const int Rays = 72;
        static Vector2 Direction(int i) =>
            new(Mathf.Cos(i * Mathf.PI * 2 / Rays), Mathf.Sin(i * Mathf.PI * 2 / Rays));

        // Centre the circle on the island's outline rather than on the house.
        Vector2 sum = Vector2.zero;
        int count = 0;
        for (int i = 0; i < Rays; i++)
        {
            float edge = March(islandPoint, Direction(i), 0, false);
            if (edge < 0) continue;
            sum += islandPoint + Direction(i) * edge;
            count++;
        }
        if (count == Rays) islandCentre = sum / count;

        var shores = new System.Collections.Generic.List<float>();
        for (int i = 0; i < Rays; i++)
        {
            float edge = March(islandCentre, Direction(i), 0, false);
            if (edge < 0) continue;
            float shore = March(islandCentre, Direction(i), edge, true);
            if (shore > 0) shores.Add(shore);
        }
        if (shores.Count < Rays / 2)
        {
            Debug.LogWarning("Could not find the lake shore; using the fallback island radius.", this);
            return;
        }
        // The median ignores inlets and narrow spits.
        shores.Sort();
        float lakeRadius = shores[shores.Count / 2];
        islandRadius = lakeRadius * lakeFraction;
    }

    Zone Locate()
    {
        var p = new Vector2(player.position.x, player.position.z);
        // The village walls win where the lake circle reaches into the town.
        float m = zone == Zone.Town ? borderMargin : 0;
        if (p.x >= townMin.x - m && p.x <= townMax.x + m && p.y >= townMin.y - m && p.y <= townMax.y + m)
            return Zone.Town;
        float islandEdge = islandRadius + (zone == Zone.Island ? borderMargin : 0);
        if ((p - islandCentre).sqrMagnitude <= islandEdge * islandEdge) return Zone.Island;
        return Zone.Wilderness;
    }

    void Update()
    {
        if (!player) return;
        var next = Locate();
        if (next != zone)
        {
            zone = next;
            ShowAreaName();
        }
        Fade(Time.unscaledDeltaTime / fadeSeconds);
    }

    // 1 around the market, easing down to borderLoudness at the edge of town.
    float VillageLoudness()
    {
        var p = new Vector2(player.position.x, player.position.z);
        float past = Mathf.Max(0, Vector2.Distance(p, marketCentre) - marketRadius);
        if (past <= 0) return 1;
        float xEdge = Mathf.Min(p.x - townMin.x, townMax.x - p.x);
        float zEdge = Mathf.Min(p.y - townMin.y, townMax.y - p.y);
        float toBorder = Mathf.Max(0, Mathf.Min(xEdge, zEdge));
        // How far along the way from the market to the nearest border the player is.
        float along = past / (past + toBorder);
        return Mathf.Lerp(1, borderLoudness, Mathf.SmoothStep(0, 1, along));
    }

    void Fade(float step)
    {
        Fade(island, zone == Zone.Island, musicVolume, step);
        Fade(town, zone == Zone.Town, musicVolume, step);
        Fade(village, zone == Zone.Town, townAmbienceVolume, step, zone == Zone.Town ? VillageLoudness() : 0);
        bool wild = zone == Zone.Wilderness;
        Fade(wilderness, wild, musicVolume, step);
        Fade(ambience, wild, ambienceVolume, step);
    }

    // A track starts from the beginning each time it comes back from silence.
    static void Fade(AudioSource source, bool audible, float volume, float step, float loudness = 1)
    {
        float current = source.volume;
        if (!audible && current <= 0) return;
        float target = audible ? volume * loudness : 0;
        if (current != target)
        {
            current = Mathf.MoveTowards(current, target, Mathf.Min(step, 1) * Mathf.Max(volume, .01f));
            source.volume = current;
        }
        if (current <= 0)
        {
            if (source.isPlaying) source.Stop();
            return;
        }
        if (!audible) return;

        // The five clips preload compressed data in the background. Keep the
        // startup volume even when the first clip is still being prepared.
        if (source.isPlaying || !source.clip) return;
        var state = source.clip.loadState;
        if (state == AudioDataLoadState.Loading || state == AudioDataLoadState.Failed) return;
        source.Play();
    }
}
