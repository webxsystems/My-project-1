using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;

namespace ARBingo
{
    /// <summary>
    /// Taps: before the card is placed, a tap on a detected surface puts it there.
    /// After that, taps mark squares. Taps on the on-screen UI are ignored.
    /// </summary>
    public class BingoARPlacer : MonoBehaviour
    {
        [SerializeField] ARRaycastManager raycastManager;
        [SerializeField] ARPlaneManager planeManager;
        [SerializeField] Camera arCamera;
        [SerializeField] BingoCardView card;

        static readonly List<ARRaycastHit> s_Hits = new();
        readonly List<RaycastResult> m_UIHits = new();

        [Tooltip("If tracking stays lost this long, the card's position can't be trusted any more: take it back so the player re-places it.")]
        [SerializeField] float lostTrackingTimeout = 3f;

        public bool Placed { get; private set; }
        public bool PlanesFound => planeManager != null && planeManager.trackables.count > 0;

        /// <summary>True when the phone had tracked the room and has now lost it (fast motion, covered or blank view).</summary>
        public bool TrackingLost => m_EverTracked && ARSession.state == ARSessionState.SessionInitializing;

        /// <summary>Set when the card was taken back because tracking was lost; cleared on the next placement.</summary>
        public bool LostCard { get; private set; }

        ARPlane m_Plane;        // the surface the card lies on (null for "in front of me")
        bool m_HadPlane;
        bool m_EverTracked;
        float m_LostSince = -1f;

        void Awake() => card.gameObject.SetActive(false);

        void Update()
        {
            if (ARSession.state == ARSessionState.SessionTracking) m_EverTracked = true;
            if (Placed) WatchTracking();

            if (BingoPlayer.Local == null || !TryGetTap(out var pos) || OverUI(pos)) return;

            if (Placed)
                card.TryToggle(arCamera.ScreenPointToRay(pos));
            else if (TryHitSurface(pos, out var hit))
            {
                PlaceAt(hit.pose.position);
                m_Plane = hit.trackable as ARPlane;
                m_HadPlane = m_Plane != null;
            }
        }

        /// <summary>
        /// When ARCore loses tracking it may reset its map: the world origin moves and the card ends
        /// up somewhere random (often behind you). Take the card back when its surface disappears,
        /// or when tracking stays lost for a while.
        /// </summary>
        void WatchTracking()
        {
            if (m_HadPlane)
            {
                // Two patches of the same table merged: follow the surviving one.
                while (m_Plane != null && m_Plane.subsumedBy != null) m_Plane = m_Plane.subsumedBy;
                if (m_Plane == null) { LoseCard(); return; } // removed, e.g. by a map reset
            }

            if (!TrackingLost) { m_LostSince = -1f; return; }
            if (m_LostSince < 0f) m_LostSince = Time.time;
            else if (Time.time - m_LostSince > lostTrackingTimeout) LoseCard();
        }

        void LoseCard()
        {
            Unplace();
            LostCard = true;
        }

        /// <summary>A new touch (phone) or click (Editor) this frame.</summary>
        static bool TryGetTap(out Vector2 pos)
        {
            var touch = Touchscreen.current;
            if (touch != null && touch.primaryTouch.press.wasPressedThisFrame)
            {
                pos = touch.primaryTouch.position.ReadValue();
                return true;
            }
            var pointer = Pointer.current;
            if (pointer != null && pointer.press.wasPressedThisFrame)
            {
                pos = pointer.position.ReadValue();
                return true;
            }
            pos = default;
            return false;
        }

        /// <summary>
        /// Prefers the mapped area of a surface; ARCore maps only a patch at first, so a tap just
        /// outside it falls back to the surface's full plane (same height, keeps going).
        /// </summary>
        bool TryHitSurface(Vector2 pos, out ARRaycastHit hit)
        {
            hit = default;
            if (raycastManager == null) return false;
            if (raycastManager.Raycast(pos, s_Hits, TrackableType.PlaneWithinPolygon) ||
                raycastManager.Raycast(pos, s_Hits, TrackableType.PlaneWithinInfinity | TrackableType.PlaneEstimated))
            {
                hit = s_Hits[0];
                return true;
            }
            return false;
        }

        /// <summary>
        /// No surface needed: stands the card up facing the camera, centred in view about
        /// 70 cm away, so the whole card is visible between the top and bottom UI.
        /// </summary>
        public void PlaceInFront()
        {
            var t = arCamera.transform;
            var position = t.position + t.forward * 0.7f + t.up * 0.02f;
            // Card's face (local up) toward the camera, its top edge (local forward) up on screen.
            Show(position, Quaternion.LookRotation(t.up, -t.forward));
        }

        /// <summary>Lies the card flat on a surface, near edge (bottom row) toward the player.</summary>
        public void PlaceAt(Vector3 position)
        {
            var toCamera = Vector3.ProjectOnPlane(arCamera.transform.position - position, Vector3.up);
            var forward = toCamera.sqrMagnitude > 0.0001f ? -toCamera.normalized : Vector3.forward;
            Show(position, Quaternion.LookRotation(forward, Vector3.up));
        }

        void Show(Vector3 position, Quaternion rotation)
        {
            card.transform.SetPositionAndRotation(position, rotation);
            card.gameObject.SetActive(true);
            Placed = true;
            LostCard = false;
            m_Plane = null;      // set by the caller when placed on a surface
            m_HadPlane = false;
            m_LostSince = -1f;
            if (planeManager != null) SetPlanesVisible(false);
        }

        /// <summary>Takes the card back (marks are kept) so it can be placed again.</summary>
        public void Unplace()
        {
            Placed = false;
            LostCard = false;
            m_Plane = null;
            m_HadPlane = false;
            card.gameObject.SetActive(false);
            if (planeManager != null) SetPlanesVisible(true);
        }

        void SetPlanesVisible(bool visible)
        {
            foreach (var plane in planeManager.trackables) plane.gameObject.SetActive(visible);
        }

        bool OverUI(Vector2 pos)
        {
            var es = EventSystem.current;
            if (es == null) return false;
            m_UIHits.Clear();
            es.RaycastAll(new PointerEventData(es) { position = pos }, m_UIHits);
            return m_UIHits.Count > 0;
        }
    }
}
