using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

public class Joystick : MonoBehaviour, IPointerDownHandler, IDragHandler, IPointerUpHandler
{
    const float DeadZone = 0.12f;
    const float AxisSnapRatio = 0.14f;

    public RectTransform baseRect;
    public RectTransform knob;
    public float radius = 110f;
    public Vector2 Value { get; private set; }
    int? pointerId;
    Vector2 home;

    public void OnPointerDown(PointerEventData e)
    {
        if (pointerId.HasValue) return;
        var area = (RectTransform)transform;
        if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(area, e.position, e.pressEventCamera, out var point)) return;

        pointerId = e.pointerId;
        home = baseRect.anchoredPosition;
        baseRect.anchoredPosition = point - area.rect.min;
        e.useDragThreshold = false;
    }

    public void OnDrag(PointerEventData e)
    {
        if (pointerId != e.pointerId) return;
        if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(baseRect, e.position, e.pressEventCamera, out var offset)) return;

        float strength = Mathf.InverseLerp(DeadZone, 1f, offset.magnitude / radius);
        if (Mathf.Abs(offset.x) < Mathf.Abs(offset.y) * AxisSnapRatio) offset.x = 0f;
        else if (Mathf.Abs(offset.y) < Mathf.Abs(offset.x) * AxisSnapRatio) offset.y = 0f;
        Value = offset.normalized * strength;
        knob.anchoredPosition = Value * radius;
    }

    public void OnPointerUp(PointerEventData e)
    {
        if (pointerId == e.pointerId) ResetInput();
    }

    void OnDisable() => ResetInput();

    void ResetInput()
    {
        if (!pointerId.HasValue) return;
        pointerId = null;
        Value = Vector2.zero;
        knob.anchoredPosition = Vector2.zero;
        baseRect.anchoredPosition = home;
    }
}

public class LookPad : MonoBehaviour, IPointerDownHandler, IDragHandler, IPointerUpHandler
{
    int? pointerId;
    Vector2 delta;

    public void OnPointerDown(PointerEventData e)
    {
        if (!pointerId.HasValue) pointerId = e.pointerId;
    }

    public void OnDrag(PointerEventData e)
    {
        if (pointerId == e.pointerId) delta += e.delta;
    }

    public void OnPointerUp(PointerEventData e)
    {
        if (pointerId == e.pointerId) pointerId = null;
    }

    public Vector2 ConsumeDelta()
    {
        Vector2 result = delta;
        delta = Vector2.zero;
        return result;
    }

    void OnDisable()
    {
        pointerId = null;
        delta = Vector2.zero;
    }
}

public class HoldButton : MonoBehaviour, IPointerDownHandler, IPointerUpHandler
{
    public bool Pressed { get; private set; }
    public Text Label { get; set; }
    public void OnPointerDown(PointerEventData e) { Pressed = true; transform.localScale = Vector3.one * 0.92f; }
    public void OnPointerUp(PointerEventData e) { transform.localScale = Vector3.one; }
    void OnDisable() { Pressed = false; transform.localScale = Vector3.one; }
    void LateUpdate() { Pressed = false; }
}
