using UnityEngine;

namespace RCDriftDash
{
    [RequireComponent(typeof(Rigidbody))]
    public sealed class DriftCar : MonoBehaviour
    {
        public Rigidbody body;
        public Collider roadSurface, terrainSurface;
        [SerializeField, Min(.001f)] private float surfaceClearance = .018f;
        [SerializeField] private Transform visual;
        private Collider chassis;
        private Quaternion visualRestRotation;
        private Vector3 baseScale;
        private float layoutScale = 1f;
        private float appliedSteering;

        public float LayoutScale => layoutScale;
        public float SurfaceClearance => surfaceClearance * layoutScale;
        public Transform[] wheels = System.Array.Empty<Transform>();

        public void ConfigureModel(Transform model, float clearance)
        {
            visual = model;
            surfaceClearance = clearance;
        }
        public float acceleration = 1.45f, maxSpeed = .70f, steeringRate = 285f;
        public AudioSource motor, skid, impact;
        public bool driving;
        public float throttle, brake, steering;
        private bool touchingBarrier;
        private Quaternion heading;

        private void Awake()
        {
            // Heading is controlled by the steering input. Collision impulses still affect translation.
            body.constraints |= RigidbodyConstraints.FreezeRotation;
            body.maxAngularVelocity = 0f;
            chassis = GetComponent<Collider>();
            baseScale = transform.localScale;
            if (roadSurface && terrainSurface)
                body.constraints &= ~RigidbodyConstraints.FreezePositionY;
            if (visual) visualRestRotation = visual.localRotation;
        }
        private void OnEnable()
        {
            if (!chassis || !roadSurface || !terrainSurface ||
                !roadSurface.gameObject.activeInHierarchy || !terrainSurface.gameObject.activeInHierarchy) return;
            Physics.IgnoreCollision(chassis, roadSurface);
            Physics.IgnoreCollision(chassis, terrainSurface);
        }

        private float lastImpact;

        public void Park(Transform start) => Park(start.position, start.rotation);

        public void Park(Vector3 position, Quaternion rotation)
        {
            SetMotion(false);
            body.position = position;
            body.rotation = rotation;
            transform.SetPositionAndRotation(position, rotation);
        }

        public void SetMotion(bool enabled)
        {
            driving = enabled;
            heading = body.rotation;
            if (!body.isKinematic)
            {
                body.linearVelocity = Vector3.zero;
                body.angularVelocity = Vector3.zero;
            }
            body.isKinematic = !enabled;
            throttle = brake = steering = appliedSteering = 0;
            touchingBarrier = false;
        }

        public void SetLayoutPose(Vector3 position, float scale)
        {
            layoutScale = scale;
            transform.localScale = baseScale * scale;
            transform.position = position;
            body.position = position;
        }

        private void FixedUpdate()
        {
            if (!driving) return;

            float dt = Time.fixedDeltaTime;
            Vector3 forwardAxis = heading * Vector3.forward;
            Vector3 rightAxis = heading * Vector3.right;
            Vector3 velocity = body.linearVelocity;
            float forward = Vector3.Dot(velocity, forwardAxis);
            float lateral = Vector3.Dot(velocity, rightAxis);
            float braking = Mathf.Clamp01(brake);
            float gas = Mathf.Clamp01(throttle) * (1f - braking);
            appliedSteering = Mathf.MoveTowards(appliedSteering, Mathf.Clamp(steering, -1f, 1f), 5f * dt);
            float speedLimit = maxSpeed * layoutScale;
            float grip = Mathf.Lerp(9f, 4f, Mathf.Abs(appliedSteering) * Mathf.Clamp01(velocity.magnitude / speedLimit));
            forward = Mathf.MoveTowards(forward, 0f, braking * 2.8f * layoutScale * dt);
            forward += (gas * acceleration * layoutScale - forward * (.95f + (1f - gas) * 2f)) * dt;
            lateral = Mathf.MoveTowards(lateral, 0f, (Mathf.Abs(lateral) * grip + braking * layoutScale) * dt);
            Vector3 planarVelocity = Vector3.ClampMagnitude(forwardAxis * forward + rightAxis * lateral, speedLimit);
            Vector3 nextPosition = body.position + planarVelocity * dt;
            if (TrySampleSurface(nextPosition, out var surface))
                planarVelocity.y = (surface.point.y + surfaceClearance * layoutScale - body.position.y) / dt;
            body.linearVelocity = planarVelocity;
            float steerGain = Mathf.Clamp01(Mathf.Abs(forward) / (.16f * layoutScale));
            if (touchingBarrier && gas > .15f && braking < .1f)
                steerGain = Mathf.Max(steerGain, .17f);
            touchingBarrier = false;
            heading *= Quaternion.Euler(0f, appliedSteering * steeringRate * steerGain * (1f - braking) * dt, 0f);
            body.angularVelocity = Vector3.zero;
            body.MoveRotation(heading);
            foreach (var wheel in wheels) wheel.Rotate(transform.right, forward / layoutScale * 4300f * dt, Space.World);
        }

        private bool TrySampleSurface(Vector3 position, out RaycastHit hit)
        {
            hit = default;
            if (!roadSurface || !terrainSurface) return false;
            float top = Mathf.Max(roadSurface.bounds.max.y, terrainSurface.bounds.max.y) + .1f;
            float bottom = Mathf.Min(roadSurface.bounds.min.y, terrainSurface.bounds.min.y);
            var ray = new Ray(new Vector3(position.x, top, position.z), Vector3.down);
            return roadSurface.Raycast(ray, out hit, top - bottom + .1f) ||
                terrainSurface.Raycast(ray, out hit, top - bottom + .1f);
        }

        private void LateUpdate()
        {
            if (!visual || !TrySampleSurface(transform.position, out var hit)) return;
            Vector3 tangent = Vector3.ProjectOnPlane(transform.forward, hit.normal);
            if (tangent.sqrMagnitude < .001f) return;
            visual.rotation = Quaternion.LookRotation(tangent, hit.normal) * visualRestRotation;
        }

        private void Update()
        {
            if (!motor || !motor.enabled) return;
            motor.volume = driving ? .10f + throttle * .16f : 0;
            motor.pitch = .7f + throttle * .4f + body.linearVelocity.magnitude;
            skid.volume = driving ? Mathf.Clamp01(Mathf.Abs(Vector3.Dot(body.linearVelocity, transform.right)) * 4 - .12f) * .32f : 0;
        }

        private void OnCollisionEnter(Collision hit)
        {
            OnCollisionStay(hit);
            if (impact && impact.enabled && driving && Time.time > lastImpact + .16f && hit.relativeVelocity.magnitude > .09f)
            {
                lastImpact = Time.time;
                impact.Play();
            }
        }
        private void OnCollisionStay(Collision hit)
        {
            for (int i = 0; i < hit.contactCount; i++)
            {
                if (Mathf.Abs(hit.GetContact(i).normal.y) > .5f) continue;
                touchingBarrier = true;
                break;
            }
        }
    }
}
