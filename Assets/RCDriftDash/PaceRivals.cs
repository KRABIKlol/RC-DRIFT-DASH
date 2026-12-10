using UnityEngine;

namespace RCDriftDash
{
    // Builds the physical cars once from the two models already placed in the track prefab.
    public sealed class PaceRivals : MonoBehaviour
    {
        [SerializeField] private RaceSession race;
        [SerializeField] private Transform[] rivals;
        [SerializeField] private Vector3[] route;
        [SerializeField] private AudioClip[] engineClips, impacts;
        [SerializeField] private AudioClip skid;
        private TrackPath path;
        private AIDriver[] drivers;
        private bool placed;

        public void Configure(RaceSession session, Transform[] cars, Vector3[] centerline)
        {
            race = session;
            rivals = cars;
            route = centerline;
        }

        public void Place()
        {
            if (rivals == null || route == null || route.Length < 3) return;
            if (drivers == null)
            {
                path = gameObject.AddComponent<TrackPath>();
                path.SetPoints(route, true);
                drivers = new AIDriver[rivals.Length];
                for (int i = 0; i < rivals.Length; i++)
                    drivers[i] = CreateDriver(rivals[i], i);
                if (drivers.Length == 2)
                {
                    drivers[0].teammate = drivers[1].car;
                    drivers[1].teammate = drivers[0].car;
                }
            }

            foreach (var driver in drivers) driver.gameObject.SetActive(true);
            placed = true;
        }

        public void Hide()
        {
            if (!placed) return;
            SetMotion(false);
            foreach (var driver in drivers) driver.gameObject.SetActive(false);
            placed = false;
        }

        public void ResetGrid(float scale)
        {
            if (!placed) return;
            int start = path.FindNearest(race.spawn.position);
            float step = path.StepLength;
            for (int i = 0; i < drivers.Length; i++)
            {
                var driver = drivers[i];
                float ahead = (.13f + i * .12f) * scale;
                driver.car.SetLayoutPose(race.spawn.position, scale);
                driver.Park(start + Mathf.Max(i + 1, Mathf.RoundToInt(ahead / step)));
            }
        }

        public void SetMotion(bool enabled)
        {
            if (!placed) return;
            foreach (var driver in drivers) driver.car.SetMotion(enabled);
        }

        public void SetLayout(Matrix4x4 toOldLocal, float scale)
        {
            if (!placed) return;
            foreach (var driver in drivers)
            {
                Vector3 local = toOldLocal.MultiplyPoint3x4(driver.car.body.position);
                driver.car.SetLayoutPose(transform.TransformPoint(local), scale);
            }
        }

        private AIDriver CreateDriver(Transform model, int index)
        {
            model.gameObject.SetActive(false);
            model.SetParent(race.transform, false);
            var body = model.gameObject.AddComponent<Rigidbody>();
            body.mass = race.car.body.mass;
            body.useGravity = false;
            body.isKinematic = true;
            body.interpolation = RigidbodyInterpolation.Interpolate;
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            var collider = model.gameObject.AddComponent<BoxCollider>();
            var playerCollider = race.car.GetComponent<BoxCollider>();
            collider.size = playerCollider.size;
            collider.center = playerCollider.center;
            collider.sharedMaterial = playerCollider.sharedMaterial;

            var car = model.gameObject.AddComponent<DriftCar>();
            car.body = body;
            car.roadSurface = race.car.roadSurface;
            car.terrainSurface = race.car.terrainSurface;
            car.ConfigureModel(model.GetChild(0), race.car.SurfaceClearance);
            car.acceleration = race.car.acceleration;
            car.maxSpeed = race.car.maxSpeed;
            car.steeringRate = race.car.steeringRate;

            var driver = model.gameObject.AddComponent<AIDriver>();
            driver.track = path;
            driver.car = car;
            driver.player = race.car;
            driver.skill = index == 0 ? .87f : .96f;
            driver.preferredLane = index == 0 ? -.014f : .014f;
            if (engineClips != null && engineClips.Length != 0)
                model.gameObject.AddComponent<CarAudio>().Configure(engineClips, skid, impacts, .19f);
            return driver;
        }
    }
}
