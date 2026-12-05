using UnityEngine;

public sealed class HeroLightingModel : ScriptableObject
{
    public const int InputCount = 7;
    public const int HiddenCount = 20;
    public const int OutputCount = 3;
    public const int CanopySize = 96;
    const float VisibilityRange = 21f;

    static readonly Vector3[] SampleDirections =
    {
        Vector3.up,
        new Vector3(0.81f, 0.586f, 0).normalized,
        new Vector3(-0.81f, 0.586f, 0).normalized,
        new Vector3(0, 0.586f, 0.81f).normalized,
        new Vector3(0, 0.586f, -0.81f).normalized
    };

    [HideInInspector] public byte[] canopy;
    [HideInInspector] public Vector4 terrainBounds;
    [HideInInspector] public float[] coefficients;
    [HideInInspector] public float validationSkyError;

    public static int OutputOffset => HiddenCount * (InputCount + 1);
    public static int CoefficientCount => OutputOffset + OutputCount * (HiddenCount + 1);
    public bool Ready => canopy?.Length == CanopySize * CanopySize && coefficients?.Length == CoefficientCount;

    public float SampleCanopy(Vector3 position)
    {
        float u = Mathf.Clamp01((position.x - terrainBounds.x) / terrainBounds.z) * (CanopySize - 1);
        float v = Mathf.Clamp01((position.z - terrainBounds.y) / terrainBounds.w) * (CanopySize - 1);
        int x = (int)u, y = (int)v;
        int nextX = Mathf.Min(x + 1, CanopySize - 1);
        int nextY = Mathf.Min(y + 1, CanopySize - 1);
        float a = Mathf.Lerp(canopy[y * CanopySize + x], canopy[y * CanopySize + nextX], u - x);
        float b = Mathf.Lerp(canopy[nextY * CanopySize + x], canopy[nextY * CanopySize + nextX], u - x);
        return Mathf.Lerp(a, b, v - y) / 255f;
    }

    public float Visibility(Vector3 position, Vector3 direction, float localCanopy)
    {
        float trace = Physics.Raycast(position, direction, out var hit, VisibilityRange, World.GroundLayers, QueryTriggerInteraction.Ignore)
            ? Mathf.SmoothStep(0f, 1f, hit.distance / VisibilityRange) : 1f;
        float canopyAlongRay = SampleCanopy(position + direction * (9f / Mathf.Max(0.65f, direction.y)));
        float shade = Mathf.Lerp(localCanopy, canopyAlongRay, 0.68f);
        return trace * (1f - shade * 0.81f);
    }

    public void Gather(Vector3 position, Terrain terrain, float[] inputs)
    {
        inputs[0] = SampleCanopy(position);
        inputs[1] = 0f;
        if (terrain)
        {
            Vector3 relative = position - terrain.transform.position;
            var data = terrain.terrainData;
            inputs[1] = 1f - data.GetInterpolatedNormal(Mathf.Clamp01(relative.x / data.size.x),
                Mathf.Clamp01(relative.z / data.size.z)).y;
        }
        for (int i = 0; i < SampleDirections.Length; i++)
            inputs[i + 2] = Visibility(position, SampleDirections[i], inputs[0]);
    }

    public void Predict(float[] input, float[] hidden, float[] output)
    {
        Forward(coefficients, input, hidden, output);
        for (int i = 0; i < OutputCount; i++) output[i] = Mathf.Clamp01(output[i]);
    }

    public static void Forward(float[] weights, float[] input, float[] hidden, float[] output)
    {
        for (int i = 0; i < HiddenCount; i++)
        {
            int row = i * (InputCount + 1);
            float sum = weights[row + InputCount];
            for (int k = 0; k < InputCount; k++) sum += weights[row + k] * input[k];
            hidden[i] = Mathf.Max(0f, sum);
        }
        for (int i = 0; i < OutputCount; i++)
        {
            int row = OutputOffset + i * (HiddenCount + 1);
            float sum = weights[row + HiddenCount];
            for (int k = 0; k < HiddenCount; k++) sum += weights[row + k] * hidden[k];
            output[i] = sum;
        }
    }
}
