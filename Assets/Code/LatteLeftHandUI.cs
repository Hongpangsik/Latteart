using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using UnityEngine.XR.Hands;

public class LatteLeftHandUI : MonoBehaviour
{
    [SerializeField] private Canvas canvas;
    [SerializeField] private Camera xrCamera;
    [SerializeField] private Transform trackingSpace;
    [SerializeField] private float pinchThreshold = 0.025f;
    [SerializeField] private float releaseThreshold = 0.04f;
    [SerializeField] private LineRenderer rayLine;
    private readonly List<XRHandSubsystem> subsystems = new();
    private readonly List<RaycastResult> hits = new();
    private bool pinched, armed;
    private GameObject hovered, pressed;

    private void OnDisable() { ClearPointer(); }
    private void ClearPointer()
    {
        if (EventSystem.current != null)
        {
            var e = new PointerEventData(EventSystem.current);
            if (hovered != null) ExecuteEvents.Execute(hovered, e, ExecuteEvents.pointerExitHandler);
            if (pressed != null) ExecuteEvents.Execute(pressed, e, ExecuteEvents.pointerUpHandler);
        }
        hovered = pressed = null;
        pinched = armed = false;
        if (rayLine != null) rayLine.enabled = false;
    }

    private void Update()
    {
        if (canvas == null || xrCamera == null || trackingSpace == null ||
            canvas.renderMode != RenderMode.WorldSpace || !xrCamera.isActiveAndEnabled ||
            EventSystem.current == null) { ClearPointer(); return; }
        subsystems.Clear();
        SubsystemManager.GetSubsystems(subsystems);
        XRHandSubsystem sub = subsystems.Find(s => s.running);
        if (sub == null || !sub.leftHand.isTracked ||
            !sub.leftHand.GetJoint(XRHandJointID.IndexTip).TryGetPose(out Pose tip) ||
            !sub.leftHand.GetJoint(XRHandJointID.IndexProximal).TryGetPose(out Pose basePose) ||
            !sub.leftHand.GetJoint(XRHandJointID.ThumbTip).TryGetPose(out Pose thumb))
        { ClearPointer(); return; }

        Vector3 origin = trackingSpace.TransformPoint(tip.position);
        Vector3 direction = trackingSpace.TransformVector(tip.position - basePose.position).normalized;
        Plane plane = new Plane(canvas.transform.forward, canvas.transform.position);
        Ray ray = new Ray(origin, direction);
        float distance = Vector3.Distance(tip.position, thumb.position);
        bool next = pinched ? distance < releaseThreshold : distance < pinchThreshold;
        if (!next) armed = true;
        GameObject target = null;
        var data = new PointerEventData(EventSystem.current) { button = PointerEventData.InputButton.Left };
        Vector3 end = origin + direction * 3f;
        if (plane.Raycast(ray, out float length) && length <= 5f)
        {
            end = ray.GetPoint(length);
            Vector3 screen = xrCamera.WorldToScreenPoint(end);
            if (screen.z > 0)
            {
                data.position = new Vector2(screen.x, screen.y);
                hits.Clear();
                var caster = canvas.GetComponent<GraphicRaycaster>();
                if (caster != null) caster.Raycast(data, hits);
                if (hits.Count > 0)
                {
                    data.pointerCurrentRaycast = hits[0];
                    target = ExecuteEvents.GetEventHandler<IPointerClickHandler>(hits[0].gameObject);
                }
            }
        }
        if (rayLine != null)
        {
            rayLine.enabled = true;
            rayLine.useWorldSpace = true;
            rayLine.positionCount = 2;
            rayLine.SetPosition(0, origin);
            rayLine.SetPosition(1, end);
        }
        if (hovered != target)
        {
            if (hovered != null) ExecuteEvents.Execute(hovered, data, ExecuteEvents.pointerExitHandler);
            hovered = target;
            if (hovered != null) ExecuteEvents.Execute(hovered, data, ExecuteEvents.pointerEnterHandler);
        }
        if (next && !pinched && armed)
        {
            pressed = target;
            if (pressed != null) ExecuteEvents.Execute(pressed, data, ExecuteEvents.pointerDownHandler);
        }
        if (!next && pinched)
        {
            GameObject old = pressed;
            pressed = null;
            if (old != null)
            {
                ExecuteEvents.Execute(old, data, ExecuteEvents.pointerUpHandler);
                if (old == target) ExecuteEvents.Execute(old, data, ExecuteEvents.pointerClickHandler);
            }
        }
        pinched = next;
    }
}
