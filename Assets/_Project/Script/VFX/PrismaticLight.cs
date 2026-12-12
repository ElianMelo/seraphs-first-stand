using UnityEngine;

// Cycles a light through the rainbow so the projectile casts shifting prismatic colour.
[RequireComponent(typeof(Light))]
public class PrismaticLight : MonoBehaviour
{
    public float hueSpeed = 0.6f;
    [Range(0f, 1f)] public float saturation = 0.55f;
    public float baseIntensity = 3f;
    public float flicker = 0.25f;

    private Light lightSource;
    private float hueOffset;

    private void Awake()
    {
        lightSource = GetComponent<Light>();
        hueOffset = Random.value;
    }

    private void Update()
    {
        float hue = Mathf.Repeat(hueOffset + Time.time * hueSpeed, 1f);
        lightSource.color = Color.HSVToRGB(hue, saturation, 1f);
        float noise = Mathf.PerlinNoise(Time.time * 8f, hueOffset * 10f);
        lightSource.intensity = baseIntensity * (1f + (noise - 0.5f) * 2f * flicker);
    }
}
