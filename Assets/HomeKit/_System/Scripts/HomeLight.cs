using UnityEngine;

/// <summary>
/// Sits on every light in Assets/Prefabs/Lights. Drag a light into the scene and let go:
/// it moves up to its usual height by itself. A sun also sets the sky and the overall mood.
/// </summary>
[DisallowMultipleComponent]
public class HomeLight : MonoBehaviour
{
    [Tooltip("Height above the floor when the light is dropped on the floor. 0 = stays where you drop it.")]
    public float usualHeight = 2.8f;

    [Tooltip("This light is the sun or the moon. Only one is on at a time.")]
    public bool isSun;
    public Material sky;
    public Color skyColor = Color.grey, sideColor = Color.grey, groundColor = Color.grey;

    [Tooltip("0 = steady. Candles and fire flicker.")]
    [Range(0f, 1f)] public float flicker;
    public float flickerSpeed = 6f;

    [HideInInspector] public bool placed;

    private Light lamp;
    private float full, seed;

    private void Awake()
    {
        if (isSun) DynamicGI.UpdateEnvironment(); // Unity 6 needs this, or metal and mirrors reflect black
        lamp = GetComponent<Light>();
        if (lamp != null) full = lamp.intensity;
        seed = Random.value * 100f;
        if (flicker <= 0f || lamp == null) enabled = false;
    }

    private void Update()
    {
        float n = Mathf.PerlinNoise(seed, Time.time * flickerSpeed);
        lamp.intensity = full * (1f - flicker * n);
    }

    /// Puts the sky and the light from all sides in the mood of this sun.
    public void ApplyMood()
    {
        RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = skyColor;
        RenderSettings.ambientEquatorColor = sideColor;
        RenderSettings.ambientGroundColor = groundColor;
        if (sky != null) RenderSettings.skybox = sky;
        RenderSettings.sun = GetComponent<Light>();
        DynamicGI.UpdateEnvironment();
    }
}
