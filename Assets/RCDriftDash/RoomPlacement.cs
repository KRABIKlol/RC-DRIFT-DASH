using Meta.XR.MRUtilityKit;
using UnityEngine;
#if UNITY_ANDROID && !UNITY_EDITOR
using UnityEngine.Android;
#endif

namespace RCDriftDash
{
    public sealed class RoomPlacement : MonoBehaviour
    {
        public MRUK rooms;
        public Transform preview, track;
        public Renderer previewSurface;
        public Material allowed, blocked;
        [SerializeField, Min(.9f)] private float trackScale = 2.6f;

        private const float MinHandDistance = .12f;
        private const float MinWidth = .9f;
        private const float MaxWidth = 4f;
        private const float EdgeClearance = .02f;
        private const float SurfaceOffset = .003f;
        private static readonly LabelFilter Floor = new LabelFilter(MRUKAnchor.SceneLabels.FLOOR);
        private const MRUKAnchor.SceneLabels Supports = MRUKAnchor.SceneLabels.FLOOR | MRUKAnchor.SceneLabels.TABLE;

        private Vector3 defaultScale;
        private MRUKRoom previewRoom, placedRoom;
        private float floorHeight;
        private string roomStatus = "Ожидаем модель комнаты Quest…";
        private float grabDistance;
        private Vector3 grabOffset, grabScale;
        public bool TrackGrabbed => grabDistance > 0f;
        public float TrackScale => trackScale;
        public float LayoutScale => track.localScale.x / defaultScale.x;
        public string Hint { get; private set; }
        public bool Valid { get; private set; }
        public bool Loading { get; private set; }

        private void Awake()
        {
            track.localScale *= trackScale;
            preview.localScale *= trackScale;
            defaultScale = track.localScale;
        }

        public void BeginPlacement()
        {
            EndTrackGrab();
            placedRoom = null;
            ClearPreview(roomStatus);
        }

        public void ReloadRoom()
        {
            if (Loading || !rooms) return;
            Loading = true;
            ClearPreview("Загружаем модель комнаты Quest…");
#if UNITY_ANDROID && !UNITY_EDITOR
            if (!Permission.HasUserAuthorizedPermission(OVRPermissionsRequester.ScenePermission))
            {
                var callbacks = new PermissionCallbacks();
                callbacks.PermissionGranted += _ => LoadRoom();
                callbacks.PermissionDenied += _ => RoomLoadFailed("Разреши доступ к пространству.\nB — загрузить снова.");
                Permission.RequestUserPermission(OVRPermissionsRequester.ScenePermission, callbacks);
                return;
            }
#endif
            LoadRoom();
        }

        private async void LoadRoom()
        {
            rooms.gameObject.SetActive(true);
            try
            {
                var result = await rooms.LoadSceneFromDevice(requestSceneCaptureIfNoDataFound: false);
                if (!this) return;
                roomStatus = result switch
                {
                    MRUK.LoadDeviceResult.Success => "Встань в отсканированную комнату.\nB — загрузить снова.",
                    MRUK.LoadDeviceResult.NoScenePermission => "Разреши доступ к пространству.\nB — загрузить снова.",
                    MRUK.LoadDeviceResult.NoRoomsFound => "Модель комнаты не найдена.\nB — загрузить снова.",
                    _ => "Модель комнаты пока недоступна.\nB — загрузить снова."
                };
            }
            catch (System.Exception exception)
            {
                if (!this) return;
                Debug.LogWarning("RC Drift Dash: " + exception.Message, this);
                roomStatus = "Не удалось загрузить комнату.\nB — загрузить снова.";
            }
            finally
            {
                if (this) Loading = false;
            }
        }

        private void RoomLoadFailed(string message)
        {
            if (!this) return;
            roomStatus = message;
            Loading = false;
            ClearPreview(message);
        }

        public void Aim(Ray ray, float yaw, bool desktop, bool pointing)
        {
            var rotation = Quaternion.Euler(0, yaw, 0);
            if (desktop)
            {
                ShowPreview(Vector3.zero, rotation, trackScale, true);
                return;
            }
            if (Loading)
            {
                ClearPreview("Загружаем модель комнаты Quest…");
                return;
            }

            var room = rooms && rooms.isActiveAndEnabled ? rooms.GetCurrentRoom() : null;
            if (room == null && rooms && rooms.isActiveAndEnabled && rooms.Rooms.Count == 1)
                room = rooms.Rooms[0];
            if (room == null)
            {
                ClearPreview(roomStatus);
                return;
            }
            if (!pointing || !room.Raycast(ray, 4f, out var hit, out var support) ||
                (support.Label & Supports) == 0 || hit.normal.y < .97f)
            {
                ClearPreview("Наведи правый контроллер на пол или стол.");
                return;
            }

            float width = FindWidth(room, support, hit.point, rotation);
            ShowPreview(hit.point, rotation, Mathf.Max(width, MinWidth), width >= MinWidth);
            previewRoom = Valid ? room : null;
        }

        private float FindWidth(MRUKRoom room, MRUKAnchor support, Vector3 center, Quaternion rotation)
        {
            if (Fits(room, support, center, rotation, trackScale)) return trackScale;
            if (!Fits(room, support, center, rotation, MinWidth)) return 0f;
            float min = MinWidth, max = trackScale;
            for (int step = 0; step < 5; step++)
            {
                float middle = (min + max) * .5f;
                if (Fits(room, support, center, rotation, middle)) min = middle;
                else max = middle;
            }
            return min;
        }

        private static bool Fits(MRUKRoom room, MRUKAnchor support, Vector3 center, Quaternion rotation, float width)
        {
            float half = width * .5f + EdgeClearance;
            if (support.PlaneBoundary2D != null && Vector3.Dot(support.transform.forward, Vector3.up) > .97f)
            {
                var inverse = Quaternion.Inverse(rotation);
                foreach (var vertex in support.PlaneBoundary2D)
                {
                    Vector3 local = inverse * (support.transform.TransformPoint(vertex) - center);
                    if (Mathf.Abs(local.x) < half && Mathf.Abs(local.z) < half) return false;
                }
            }

            for (int x = -2; x <= 2; x++)
            for (int z = -2; z <= 2; z++)
            {
                Vector3 p = center + rotation * new Vector3(x * half * .5f, 0, z * half * .5f);
                if (!room.IsPositionInRoom(p, testVerticalBounds: false) ||
                    !room.Raycast(new Ray(p + Vector3.up * .55f, Vector3.down), .57f, out var hit, out var anchor) ||
                    anchor != support || Mathf.Abs(hit.point.y - center.y) > .012f || hit.normal.y < .97f) return false;
            }
            return true;
        }

        private void ShowPreview(Vector3 point, Quaternion rotation, float width, bool valid)
        {
            Valid = valid;
            preview.localScale = defaultScale * (width / trackScale);
            preview.SetPositionAndRotation(point + Vector3.up * SurfaceOffset, rotation);
            preview.gameObject.SetActive(true);
            previewSurface.sharedMaterial = Valid ? allowed : blocked;
            Hint = Valid ? "Курок или A — поставить трассу" : "Нужна свободная площадка от 0,9 м.";
        }

        private void ClearPreview(string hint)
        {
            Valid = false;
            previewRoom = null;
            preview.gameObject.SetActive(false);
            Hint = hint;
        }

        public void Confirm()
        {
            track.localScale = preview.localScale;
            track.SetPositionAndRotation(preview.position, preview.rotation);
            placedRoom = previewRoom;
            floorHeight = track.position.y - SurfaceOffset;
            floorHeight = FindFloorHeight(track.position, floorHeight);
            ClearPreview(Hint);
            track.gameObject.SetActive(true);
        }

        private float FindFloorHeight(Vector3 position, float fallback)
        {
            if (placedRoom && placedRoom.Raycast(new Ray(position + Vector3.up * 3f, Vector3.down), 7f,
                Floor, out var hit)) return hit.point.y;
            return fallback;
        }

        public bool MoveTrackGrab(Vector3 left, Vector3 right, float fallbackFloor)
        {
            float distance = Vector3.Distance(left, right);
            Vector3 midpoint = (left + right) * .5f;
            if (!TrackGrabbed)
            {
                if (distance < MinHandDistance) return false;
                grabDistance = distance;
                grabOffset = track.position - midpoint;
                grabScale = track.localScale;
            }

            float width = Mathf.Clamp(grabScale.x * distance / grabDistance, MinWidth, MaxWidth);
            float ratio = width / grabScale.x;
            Vector3 position = midpoint + grabOffset * ratio;
            float minHeight = placedRoom ? FindFloorHeight(position, floorHeight) : fallbackFloor;
            position.y = Mathf.Max(position.y, minHeight + SurfaceOffset);
            track.localScale = grabScale * ratio;
            track.position = position;
            return true;
        }

        public void EndTrackGrab() => grabDistance = 0f;
    }
}
