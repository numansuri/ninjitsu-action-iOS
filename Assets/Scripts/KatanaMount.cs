using UnityEngine;

public class KatanaMount : MonoBehaviour
{
    public Material bladeMat, wrap, guard;
    Transform sword, nunchaku, looseGrip;

    void Awake()
    {
        sword = Katana.Build(transform, bladeMat, wrap, guard, out var blade).transform;
        var player = GetComponentInParent<Player>();
        if (player)
        {
            BuildNunchaku();
            player.weaponMount = this;
            Equip(FightingStyle.Unarmed);
        }
        else
        {
            var ninja = GetComponentInParent<Ninja>();
            if (ninja) ninja.SetBladeRenderer(blade);
        }
    }

    void BuildNunchaku()
    {
        nunchaku = new GameObject("Nunchaku").transform;
        nunchaku.SetParent(transform, false);
        AddGrip(nunchaku, 0.04f);
        looseGrip = new GameObject("Animated grip").transform;
        looseGrip.SetParent(nunchaku, false);
        looseGrip.localPosition = Vector3.up * 0.19f;
        for (int i = 0; i < 3; i++)
        {
            var link = Katana.Part(looseGrip, PrimitiveType.Capsule, guard, Vector3.up * (0.023f + i * 0.046f), new Vector3(0.029f, 0.026f, 0.015f));
            link.transform.localRotation = Quaternion.Euler(0f, i * 90f, 0f);
        }
        AddGrip(looseGrip, 0.27f);
        PoseNunchaku(-1f);
    }

    void AddGrip(Transform parent, float middle)
    {
        Katana.Part(parent, PrimitiveType.Cylinder, wrap, Vector3.up * middle, new Vector3(0.041f, 0.15f, 0.041f));
        Katana.Part(parent, PrimitiveType.Cylinder, guard, Vector3.up * (middle + 0.13f), new Vector3(0.048f, 0.017f, 0.048f));
    }

    public void Equip(FightingStyle style)
    {
        sword.gameObject.SetActive(style == FightingStyle.Sword);
        nunchaku.gameObject.SetActive(style == FightingStyle.Nunchaku);
        PoseNunchaku(-1f);
    }

    public void PoseNunchaku(float progress)
    {
        if (!looseGrip) return;
        float sweep = progress < 0f ? 130f : Mathf.Lerp(140f, -115f, Mathf.SmoothStep(0f, 1f, progress));
        looseGrip.localRotation = Quaternion.Euler(15f, 0f, sweep);
    }

    internal void GetStrikeSegment(StrikePart part, out Vector3 start, out Vector3 end)
    {
        if (part == StrikePart.Sword)
        {
            start = sword.TransformPoint(Vector3.up * 0.16f);
            end = sword.TransformPoint(Vector3.up * 0.94f);
        }
        else
        {
            start = looseGrip.TransformPoint(Vector3.up * 0.13f);
            end = looseGrip.TransformPoint(Vector3.up * 0.43f);
        }
    }
}
