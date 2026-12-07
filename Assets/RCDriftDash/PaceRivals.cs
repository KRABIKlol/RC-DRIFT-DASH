using UnityEngine;

namespace RCDriftDash
{
    public sealed class PaceRivals : MonoBehaviour
    {
        [SerializeField] private RaceSession race;
        [SerializeField] private Transform[] rivals;
        [SerializeField] private Vector3[] route;
        private readonly float[] speeds = { .29f, .34f };
        private float[] stations;
        private float metersPerUnit;

        public void Configure(RaceSession session, Transform[] cars, Vector3[] centerline)
        {
            race = session;
            rivals = cars;
            route = centerline;
        }

        private void Start()
        {
            metersPerUnit = transform.lossyScale.x;
            foreach (var rival in rivals) rival.localScale /= metersPerUnit;
            stations = new float[route.Length + 1];
            for (int i = 0; i < route.Length; i++)
                stations[i + 1] = stations[i] + Vector3.Distance(route[i], route[(i + 1) % route.Length]);
        }

        private void LateUpdate()
        {
            for (int i = 0; i < rivals.Length; i++)
            {
                float distance = .11f + i * .12f + race.Elapsed * speeds[i] / metersPerUnit;
                Vector3 point = Sample(distance);
                Vector3 direction = Sample(distance + .015f) - Sample(distance - .015f);
                Vector3 right = Vector3.Cross(Vector3.up, direction.normalized);
                rivals[i].SetLocalPositionAndRotation(point + right * (i == 0 ? -.003f : .003f),
                    Quaternion.LookRotation(Vector3.ProjectOnPlane(direction, Vector3.up)));
            }
        }

        private Vector3 Sample(float distance)
        {
            distance = Mathf.Repeat(distance, stations[route.Length]);
            int segment = 0;
            while (stations[segment + 1] < distance) segment++;
            return Vector3.Lerp(route[segment], route[(segment + 1) % route.Length],
                Mathf.InverseLerp(stations[segment], stations[segment + 1], distance));
        }
    }
}

