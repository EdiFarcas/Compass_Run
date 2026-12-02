using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.XR;

namespace CompassRun.Inventory
{
    /// <summary>
    /// Anchors the World Space Roblox-style Inventory Hotbar cleanly at the bottom-center
    /// of the player's view, complementing the bottom-left SurvivalHUD with zero overlap.
    /// Automatically adapts between flat-screen Play Mode (XR Device Simulator, any aspect ratio)
    /// and an active VR headset (comfortable stereo sweet-spot offset).
    /// </summary>
    [DisallowMultipleComponent]
    public class InventoryHotbarAnchor : MonoBehaviour
    {
        [Header("Referință Cameră (auto-detectată dacă este goală)")]
        [SerializeField] private Camera targetCamera;

        [Header("Poziționare Desktop / XR Device Simulator (Jos-Centru)")]
        [Tooltip("Distanța în metri față de Main Camera.")]
        [Range(0.35f, 1.5f)]
        [SerializeField] private float hudDistance = 0.62f;

        [Tooltip("Marginea verticală de jos (fracție din înălțimea ecranului).")]
        [Range(0.01f, 0.25f)]
        [SerializeField] private float bottomMarginViewport = 0.042f;

        [Tooltip("Înălțimea relativă a barei de inventar ca fracție din înălțimea viewport-ului.")]
        [Range(0.07f, 0.22f)]
        [SerializeField] private float barHeightViewportFraction = 0.125f;

        [Tooltip("Lățimea maximă permisă (fracție din lățimea viewport-ului) pentru aspect ratio îngust.")]
        [Range(0.25f, 0.72f)]
        [SerializeField] private float maxBarWidthViewportFraction = 0.48f;

        [Tooltip("Limita minimă pe X (stânga) în viewport pentru a nu se suprapune peste SurvivalHUD din stânga-jos.")]
        [Range(0.15f, 0.45f)]
        [SerializeField] private float minLeftEdgeViewport = 0.28f;

        [Header("Poziționare Cască VR Activă (XRSettings.isDeviceActive)")]
        [SerializeField] private Vector3 vrLocalOffset = new Vector3(0.0f, -0.195f, 0.72f);
        [SerializeField] private Vector3 vrLocalEulerAngles = new Vector3(9f, 0f, 0f);
        [SerializeField] private float vrCanvasScale = 0.00066f;

        [Range(0f, 20f)]
        [SerializeField] private float vrFollowSmoothing = 10f;

        private RectTransform canvasRect;

        public void SetTargetCamera(Camera cam)
        {
            targetCamera = cam;
            UpdatePlacement(immediate: true);
        }

        private void Awake()
        {
            canvasRect = GetComponent<RectTransform>();
            ResolveCamera();
        }

        private void OnEnable()
        {
            ResolveCamera();
            UpdatePlacement(immediate: true);
        }

        private void LateUpdate()
        {
            if (targetCamera == null)
                ResolveCamera();

            if (targetCamera == null)
                return;

            UpdatePlacement(immediate: !XRSettings.isDeviceActive || vrFollowSmoothing <= 0f);
        }

        private void ResolveCamera()
        {
            if (targetCamera != null)
                return;

            XROrigin origin = FindAnyObjectByType<XROrigin>();
            if (origin != null && origin.Camera != null)
            {
                targetCamera = origin.Camera;
                return;
            }

            targetCamera = Camera.main;
        }

        private void UpdatePlacement(bool immediate)
        {
            if (targetCamera == null)
                return;

            Transform camT = targetCamera.transform;
            Vector3 desiredWorldPos;
            Quaternion desiredWorldRot;
            float desiredScale;

            if (XRSettings.isDeviceActive)
            {
                desiredWorldPos = camT.TransformPoint(vrLocalOffset);
                desiredWorldRot = camT.rotation * Quaternion.Euler(vrLocalEulerAngles);
                desiredScale = vrCanvasScale;
            }
            else
            {
                float frustumHeight = 2f * hudDistance * Mathf.Tan(targetCamera.fieldOfView * 0.5f * Mathf.Deg2Rad);
                float frustumWidth = frustumHeight * targetCamera.aspect;

                float rectWidth = canvasRect != null && canvasRect.rect.width > 1f ? canvasRect.rect.width : 430f;
                float rectHeight = canvasRect != null && canvasRect.rect.height > 1f ? canvasRect.rect.height : 108f;

                float targetWorldHeight = frustumHeight * barHeightViewportFraction;
                desiredScale = targetWorldHeight / rectHeight;
                float targetWorldWidth = rectWidth * desiredScale;

                // Limităm lățimea pe ferestre înguste ca bara să rămână curată și centrată
                float maxWorldWidth = frustumWidth * maxBarWidthViewportFraction;
                if (targetWorldWidth > maxWorldWidth && targetWorldWidth > 0.0001f)
                {
                    desiredScale *= maxWorldWidth / targetWorldWidth;
                    targetWorldWidth = maxWorldWidth;
                    targetWorldHeight = rectHeight * desiredScale;
                }

                // Centrat pe X (stil Roblox), dar protejat față de SurvivalHUD din stânga-jos
                float centerX = 0f;
                float leftEdgeWorld = centerX - targetWorldWidth * 0.5f;
                float safeMinLeftWorld = -frustumWidth * 0.5f + frustumWidth * minLeftEdgeViewport;
                if (leftEdgeWorld < safeMinLeftWorld)
                {
                    float maxRightWorld = frustumWidth * 0.5f - frustumWidth * 0.025f;
                    centerX = Mathf.Min(safeMinLeftWorld + targetWorldWidth * 0.5f, maxRightWorld - targetWorldWidth * 0.5f);
                }

                float localY = -frustumHeight * 0.5f + frustumHeight * bottomMarginViewport + targetWorldHeight * 0.5f;

                desiredWorldPos = camT.TransformPoint(new Vector3(centerX, localY, hudDistance));
                // Ușor înclinat spre cameră, aproape plat pentru claritate maximă pe monitor
                desiredWorldRot = camT.rotation * Quaternion.Euler(2f, 0f, 0f);
            }

            if (immediate)
            {
                transform.SetPositionAndRotation(desiredWorldPos, desiredWorldRot);
            }
            else
            {
                float t = 1f - Mathf.Exp(-vrFollowSmoothing * Time.unscaledDeltaTime);
                transform.position = Vector3.Lerp(transform.position, desiredWorldPos, t);
                transform.rotation = Quaternion.Slerp(transform.rotation, desiredWorldRot, t);
            }

            transform.localScale = Vector3.one * desiredScale;
        }
    }
}
