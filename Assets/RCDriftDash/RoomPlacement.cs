using UnityEngine;

namespace RCDriftDash
{
    public sealed class RoomPlacement : MonoBehaviour
    {
        public Transform preview, track;
        public Renderer previewSurface;
        public Material allowed;
        [SerializeField, Min(.5f)] private float trackScale = 1.7f;

        public float TrackScale => trackScale;
        public string Hint { get; private set; }
        public bool Valid { get; private set; }

        private void Awake()
        {
            track.localScale *= trackScale;
            preview.localScale *= trackScale;
        }

        public void Aim(Ray ray, float yaw, bool desktop, Transform trackingSpace, bool pointing)
        {
            Vector3 point = Vector3.zero;
            if (!desktop)
            {
                if (!pointing || trackingSpace == null)
                {
                    ClearPreview("Возьми правый контроллер.");
                    return;
                }

                var floor = new Plane(Vector3.up, trackingSpace.position);
                if (ray.direction.y >= -.08f || !floor.Raycast(ray, out float distance) || distance > 4f)
                {
                    ClearPreview("Наведи правый контроллер на пол.");
                    return;
                }

                point = ray.GetPoint(distance);
            }

            preview.SetPositionAndRotation(point + Vector3.up * .003f, Quaternion.Euler(0, yaw, 0));
            preview.gameObject.SetActive(true);
            previewSurface.sharedMaterial = allowed;
            Valid = true;
            Hint = desktop ? "Enter — поставить трассу" : "Курок или A — поставить трассу";
        }

        private void ClearPreview(string hint)
        {
            Valid = false;
            preview.gameObject.SetActive(false);
            Hint = hint;
        }

        public void Confirm()
        {
            track.SetPositionAndRotation(preview.position, preview.rotation);
            preview.gameObject.SetActive(false);
            track.gameObject.SetActive(true);
            Valid = false;
        }
    }
}
