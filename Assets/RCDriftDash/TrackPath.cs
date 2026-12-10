using UnityEngine;

namespace RCDriftDash
{
    /// <summary>
    /// Осевая линия трассы с шагом в пару метров (заполняется генератором острова).
    /// Нужна для респауна, чек-пойнтов, прогресса в гонке, AI соперников и «призрака».
    /// </summary>
    public class TrackPath : MonoBehaviour
    {
        [SerializeField] Vector3[] points = new Vector3[0];
        [SerializeField] bool closed = true;

        float[] radius;
        float length = -1f;

        public int Count => points.Length;
        public bool Closed => closed;

        /// <summary>Длина круга, м.</summary>
        public float Length { get { EnsureCache(); return length * transform.lossyScale.x; } }

        /// <summary>Средний шаг между точками, м (точки идут равномерно).</summary>
        public float StepLength => Count > 0 ? Length / (closed ? Count : Mathf.Max(1, Count - 1)) : 1f;

        public void SetPoints(Vector3[] localPoints, bool isClosed)
        {
            points = localPoints;
            closed = isClosed;
            radius = null;
            length = -1f;
        }

        /// <summary>Поднять или опустить точку трассы (мосты: трасса идёт по настилу, а не по дну).</summary>
        public void SetPointHeight(int i, float worldY)
        {
            i = Wrap(i);
            Vector3 p = transform.TransformPoint(points[i]);
            p.y = worldY;
            points[i] = transform.InverseTransformPoint(p);
            radius = null;
            length = -1f;
        }

        public int Wrap(int i)
        {
            int n = points.Length;
            if (n == 0) return 0;
            return closed ? ((i % n) + n) % n : Mathf.Clamp(i, 0, n - 1);
        }

        public Vector3 GetPoint(int i) => transform.TransformPoint(points[Wrap(i)]);

        public Vector3 GetTangent(int i)
        {
            Vector3 d = GetPoint(i + 1) - GetPoint(i - 1);
            return d.sqrMagnitude > 1e-6f ? d.normalized : transform.forward;
        }

        public Vector3 GetFlatTangent(int i)
        {
            Vector3 t = GetTangent(i);
            t.y = 0f;
            return t.sqrMagnitude > 1e-6f ? t.normalized : Vector3.forward;
        }

        /// <summary>Вправо от направления движения, горизонтально.</summary>
        public Vector3 GetRight(int i)
        {
            Vector3 t = GetFlatTangent(i);
            return new Vector3(t.z, 0f, -t.x);
        }

        /// <summary>Радиус поворота в точке, м (по трём точкам через ±10 м).</summary>
        public float GetRadius(int i)
        {
            EnsureCache();
            return radius.Length == 0 ? 1000f : radius[Wrap(i)] * transform.lossyScale.x;
        }

        public int FindNearest(Vector3 worldPos)
        {
            Vector3 p = transform.InverseTransformPoint(worldPos);
            int best = 0;
            float bestD = float.MaxValue;
            for (int i = 0; i < points.Length; i++)
            {
                float d = (points[i] - p).sqrMagnitude;
                if (d < bestD) { bestD = d; best = i; }
            }
            return best;
        }

        /// <summary>Быстрый поиск ближайшей точки рядом с прошлым индексом; если далеко ушли — полный поиск.</summary>
        public int FindNearestLocal(Vector3 worldPos, int hint, int window)
        {
            if (points.Length == 0) return 0;
            if (hint < 0 || hint >= points.Length) return FindNearest(worldPos);
            Vector3 p = transform.InverseTransformPoint(worldPos);
            int best = hint;
            float bestD = float.MaxValue;
            for (int o = -window; o <= window; o++)
            {
                int i = Wrap(hint + o);
                float d = (points[i] - p).sqrMagnitude;
                if (d < bestD) { bestD = d; best = i; }
            }
            return bestD > .08f * .08f ? FindNearest(worldPos) : best;
        }

        /// <summary>Пройденная доля круга 0..1.</summary>
        public float GetProgress(Vector3 worldPos) => points.Length == 0 ? 0f : (float)FindNearest(worldPos) / points.Length;

        void EnsureCache()
        {
            int n = points.Length;
            if (radius != null && radius.Length == n && length >= 0f) return;
            length = 0f;
            for (int i = 0; i < n - 1; i++) length += Vector3.Distance(points[i], points[i + 1]);
            if (closed && n > 1) length += Vector3.Distance(points[n - 1], points[0]);

            radius = new float[n];
            const int span = 5;
            for (int i = 0; i < n; i++)
            {
                Vector3 a = points[Wrap(i - span)], b = points[i], c = points[Wrap(i + span)];
                a.y = b.y = c.y = 0f;
                float ab = Vector3.Distance(a, b), bc = Vector3.Distance(b, c), ca = Vector3.Distance(c, a);
                float area2 = Mathf.Abs(Vector3.Cross(b - a, c - a).y);
                radius[i] = area2 < 1e-8f ? 1000f : Mathf.Clamp(ab * bc * ca / (2f * area2), .002f, 1000f);
            }
        }

        void OnValidate()
        {
            radius = null;
            length = -1f;
        }

        void OnDrawGizmosSelected()
        {
            if (points == null || points.Length < 2) return;
            Gizmos.color = new Color(1f, 0.6f, 0.1f);
            for (int i = 0; i < points.Length - 1; i++)
                Gizmos.DrawLine(GetPoint(i) + Vector3.up * .01f, GetPoint(i + 1) + Vector3.up * .01f);
            if (closed) Gizmos.DrawLine(GetPoint(points.Length - 1) + Vector3.up * .01f, GetPoint(0) + Vector3.up * .01f);
        }
    }
}
