using System;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>Usa gli oggetti inquadrati e trasporta i raccoglibili davanti alla camera in prima persona.</summary>
[DisallowMultipleComponent]
[DefaultExecutionOrder(PlayerCarry.AfterCameraRotation)]
public sealed class PlayerCarry : MonoBehaviour
{
    // Il controller in prima persona aggiorna la rotazione della camera in LateUpdate.
    const int AfterCameraRotation = 100;
    const int InteractionBufferCapacity = 16;
    const string InteractionKeyPrompt = "Premi E";

    [SerializeField] Transform holdPoint;
    [SerializeField, Min(0f), Tooltip("Distanza massima per interagire, raccogliere o consegnare un oggetto.")] float pickupDistance = 2.2f;
    [SerializeField] GameObject actionPromptRoot;
    [SerializeField] Text actionPromptText;

    readonly RaycastHit[] rayHits = new RaycastHit[InteractionBufferCapacity];
    Collider[] nearbyColliders = new Collider[InteractionBufferCapacity];
    Camera viewCamera;

    void Awake()
    {
        if (holdPoint) viewCamera = holdPoint.GetComponentInParent<Camera>();
    }

    void LateUpdate()
    {
        if (!holdPoint || !viewCamera || !viewCamera.isActiveAndEnabled)
        {
            SetActionPrompt(null);
            return;
        }

        bool pressed = Keyboard.current?.eKey.wasPressedThisFrame == true;
        if (!pressed && !actionPromptText) return;

        if (InfoPoint.Current)
        {
            if (pressed) InfoPoint.Current.Close();
            SetActionPrompt(pressed ? null : "Premi E per chiudere");
            return;
        }
        if (Time.timeScale == 0f)
        {
            SetActionPrompt(null);
            return;
        }

        bool holdingItem = holdPoint.childCount != 0;
        Carryable heldItem = holdingItem ? holdPoint.GetChild(0).GetComponent<Carryable>() : null;
        Component target = FindNearbyTarget(heldItem);
        if (!target)
        {
            Ray ray = viewCamera.ScreenPointToRay(viewCamera.pixelRect.center);
            target = FindTarget(ray);
            if (holdingItem && !(target is Interactable)) target = null;
        }

        if (!pressed)
        {
            SetActionPrompt(PromptFor(target));
            return;
        }

        if (target is ItemSocket socket) socket.TryPlaceHeld(heldItem);
        else if (target is Interactable interactable) interactable.Use();
        else if (target) PickUp(target.transform);

        SetActionPrompt(null);
    }

    void OnDisable() => SetActionPrompt(null);

    void SetActionPrompt(string message)
    {
        string text = message ?? string.Empty;
        if (actionPromptText && actionPromptText.text != text) actionPromptText.text = text;

        bool visible = actionPromptText && text.Length != 0;
        if (actionPromptRoot && actionPromptRoot.activeSelf != visible) actionPromptRoot.SetActive(visible);
    }

    static string PromptFor(Component target)
    {
        if (!target) return null;
        if (target is ItemSocket socket) return socket.PlacementPrompt;
        if (!(target is Interactable interactable)) return "Premi E per raccogliere";

        string prompt = interactable.prompt;
        if (string.IsNullOrWhiteSpace(prompt)) return "Premi E per interagire";
        return prompt.StartsWith(InteractionKeyPrompt, StringComparison.OrdinalIgnoreCase) ? prompt : $"{InteractionKeyPrompt} · {prompt}";
    }

    void PickUp(Transform item)
    {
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

    Component FindNearbyTarget(Carryable item)
    {
        Vector3 origin = viewCamera.transform.position;
        ItemSocket nearestSocket = null;
        Interactable nearestFollowUp = null;
        float nearestPlacementDistance = float.PositiveInfinity;
        float nearestFollowUpDistance = float.PositiveInfinity;
        int count = Physics.OverlapSphereNonAlloc(origin, pickupDistance, nearbyColliders, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Collide);
        var candidates = nearbyColliders;
        if (count == candidates.Length)
        {
            candidates = Physics.OverlapSphere(origin, pickupDistance, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Collide);
            count = candidates.Length;
            nearbyColliders = new Collider[count + InteractionBufferCapacity];
        }

        for (int index = 0; index < count; index++)
        {
            Collider collider = candidates[index];
            var socket = collider.GetComponentInParent<ItemSocket>();
            if (!socket) continue;

            var followUp = socket.FollowUpInteraction;
            bool canPlace = socket.CanPlaceHeld(item);
            if (!canPlace && !followUp) continue;

            float distance = (collider.ClosestPoint(origin) - origin).sqrMagnitude;
            if (canPlace && distance < nearestPlacementDistance)
            {
                nearestSocket = socket;
                nearestPlacementDistance = distance;
            }
            if (followUp && distance < nearestFollowUpDistance)
            {
                nearestFollowUp = followUp;
                nearestFollowUpDistance = distance;
            }
        }

        return nearestSocket ? nearestSocket : (Component)nearestFollowUp;
    }

    Component FindTarget(Ray ray)
    {
        Component target = null;
        float nearestDistance = pickupDistance;
        int count = Physics.RaycastNonAlloc(ray, rayHits, pickupDistance, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Collide);
        var hits = rayHits;
        if (count == hits.Length)
        {
            hits = Physics.RaycastAll(ray, pickupDistance, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Collide);
            count = hits.Length;
        }

        for (int index = 0; index < count; index++)
        {
            RaycastHit hit = hits[index];
            Collider collider = hit.collider;
            if (hit.distance > nearestDistance || collider.transform.IsChildOf(transform)) continue;

            var carryable = collider.GetComponentInParent<Carryable>();
            var collectible = collider.GetComponentInParent<Collectible>();
            var interactable = collider.GetComponentInParent<Interactable>();
            if (carryable && carryable.isActiveAndEnabled)
                target = carryable;
            else if (collectible && collectible.isActiveAndEnabled)
                target = collectible;
            else if (interactable && interactable.CanUse)
                target = interactable;
            else if (collider.isTrigger)
                continue;
            else
                target = null; // Un collider solido impedisce di raccogliere ciò che sta dietro.

            nearestDistance = hit.distance;
        }

        return target;
    }
}
