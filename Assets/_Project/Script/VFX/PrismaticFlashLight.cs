using UnityEngine;

// Short rainbow light flash for impacts: pops to peak intensity, then fades out.
[RequireComponent(typeof(Light))]
public class PrismaticFlashLight : MonoBehaviour
{
    public float peakIntensity = 12f;
    public float duration = 0.4f;
    public float hueSpeed = 2.5f;
    [Range(0f, 1f)] public float saturation = 0.5f;

    private Light lightSource;
    private float startTime;
    private float hueOffset;

    // OnEnable rather than Awake so pooled impacts flash again each time they are reused.
    private void OnEnable()
    {
        if (!lightSource) lightSource = GetComponent<Light>();
        lightSource.enabled = true;
        startTime = Time.time;
        hueOffset = Random.value;
    }

    private void Update()
    {
        float t = (Time.time - startTime) / duration;
        if (t >= 1f)
        {
            lightSource.enabled = false;
            return;
        }
        float fade = 1f - t;
        lightSource.intensity = peakIntensity * fade * fade;
        lightSource.color = Color.HSVToRGB(Mathf.Repeat(hueOffset + Time.time * hueSpeed, 1f), saturation, 1f);
    }
}
