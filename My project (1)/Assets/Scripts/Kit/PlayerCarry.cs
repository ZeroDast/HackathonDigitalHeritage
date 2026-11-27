using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>Raccoglie un oggetto inquadrato e lo tiene davanti alla camera in prima persona.</summary>
[DisallowMultipleComponent]
[DefaultExecutionOrder(PlayerCarry.AfterCameraRotation)]
public sealed class PlayerCarry : MonoBehaviour
{
    // Il controller in prima persona aggiorna la rotazione della camera in LateUpdate.
    const int AfterCameraRotation = 100;

    [SerializeField] Transform holdPoint;
    [SerializeField, Min(0f), Tooltip("Distanza massima per raccogliere o consegnare un oggetto.")] float pickupDistance = 2.2f;

    Camera viewCamera;

    void Awake()
    {
        if (holdPoint) viewCamera = holdPoint.GetComponentInParent<Camera>();
    }

    void LateUpdate()
    {
        if (!holdPoint || !viewCamera || !viewCamera.isActiveAndEnabled || Time.timeScale == 0f) return;
        if (Keyboard.current?.eKey.wasPressedThisFrame != true) return;

        if (holdPoint.childCount != 0)
        {
            TryDeliver(holdPoint.GetChild(0).GetComponent<Carryable>());
            return;
        }

        Ray ray = viewCamera.ScreenPointToRay(viewCamera.pixelRect.center);
        Transform item = FindTarget(ray);
        if (!item) return;

        foreach (var collectible in item.GetComponentsInChildren<Collectible>())
            collectible.enabled = false;

        foreach (var body in item.GetComponentsInChildren<Rigidbody>())
        {
            body.isKinematic = true;
            body.interpolation = RigidbodyInterpolation.None;
        }

        foreach (var collider in item.GetComponentsInChildren<Collider>())
            collider.enabled = false;

        item.SetParent(holdPoint, true);
        item.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
    }

    void TryDeliver(Carryable item)
    {
        if (!item) return;

        Vector3 origin = viewCamera.transform.position;
        ItemSocket nearestSocket = null;
        float nearestDistance = float.PositiveInfinity;
        foreach (var collider in Physics.OverlapSphere(origin, pickupDistance, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Collide))
        {
            var socket = collider.GetComponentInParent<ItemSocket>();
            if (!socket || !socket.CanPlaceHeld(item)) continue;

            float distance = (collider.ClosestPoint(origin) - origin).sqrMagnitude;
            if (distance >= nearestDistance) continue;

            nearestSocket = socket;
            nearestDistance = distance;
        }

        if (nearestSocket) nearestSocket.TryPlaceHeld(item);
    }

    Transform FindTarget(Ray ray)
    {
        Transform target = null;
        float nearestDistance = pickupDistance;

        foreach (var hit in Physics.RaycastAll(ray, pickupDistance, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Collide))
        {
            Collider collider = hit.collider;
            if (hit.distance > nearestDistance || collider.transform.IsChildOf(transform)) continue;

            var carryable = collider.GetComponentInParent<Carryable>();
            var collectible = collider.GetComponentInParent<Collectible>();
            if (carryable && carryable.isActiveAndEnabled)
                target = carryable.transform;
            else if (collectible && collectible.isActiveAndEnabled)
                target = collectible.transform;
            else if (collider.isTrigger)
                continue;
            else
                target = null; // Un collider solido impedisce di raccogliere ciò che sta dietro.

            nearestDistance = hit.distance;
        }

        return target;
    }
}
