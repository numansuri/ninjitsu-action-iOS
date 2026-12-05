using UnityEngine;

public static class Katana
{
    public static GameObject Build(Transform hand, Material blade, Material wrap, Material guard, out Renderer bladeRenderer)
    {
        var root = new GameObject("Katana");
        root.transform.SetParent(hand, false);
        root.transform.localPosition = new Vector3(0.0f, 0.0f, 0.0f);
        root.transform.localRotation = Quaternion.identity;
        Part(root.transform, PrimitiveType.Cylinder, wrap, Vector3.zero, new Vector3(0.032f, 0.13f, 0.032f));
        Part(root.transform, PrimitiveType.Cylinder, guard, new Vector3(0, 0.13f, 0), new Vector3(0.085f, 0.008f, 0.085f));
        var b = Part(root.transform, PrimitiveType.Cube, blade, new Vector3(0, 0.52f, 0.004f), new Vector3(0.012f, 0.76f, 0.032f));
        var tip = Part(root.transform, PrimitiveType.Cube, blade, new Vector3(0, 0.915f, 0.0f), new Vector3(0.011f, 0.06f, 0.022f));
        tip.transform.localRotation = Quaternion.Euler(-25f, 0, 0);
        bladeRenderer = b.GetComponent<Renderer>();
        return root;
    }

    internal static GameObject Part(Transform parent, PrimitiveType t, Material m, Vector3 pos, Vector3 scale)
    {
        var g = GameObject.CreatePrimitive(t);
        Object.Destroy(g.GetComponent<Collider>());
        g.transform.SetParent(parent, false);
        g.transform.localPosition = pos;
        g.transform.localScale = scale;
        var r = g.GetComponent<Renderer>();
        r.sharedMaterial = m;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        return g;
    }
}
