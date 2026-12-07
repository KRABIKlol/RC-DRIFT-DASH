using UnityEngine;

namespace RCDriftDash
{
    [RequireComponent(typeof(Rigidbody))]
    public sealed class DriftCar : MonoBehaviour
    {
        public Rigidbody body;
        public Transform[] wheels;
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
        }
        private float lastImpact;

        public void Park(Transform start)
        {
            SetMotion(false);
            body.position = start.position;
            body.rotation = start.rotation;
            transform.SetPositionAndRotation(start.position, start.rotation);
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
            throttle = brake = steering = 0;
            touchingBarrier = false;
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
            float grip = Mathf.Lerp(9f, 4f, Mathf.Abs(steering) * Mathf.Clamp01(velocity.magnitude / maxSpeed));
            forward = Mathf.MoveTowards(forward, 0f, braking * 2.8f * dt);
            forward += (gas * acceleration - forward * (.95f + (1f - gas) * 2f)) * dt;
            lateral = Mathf.MoveTowards(lateral, 0f, (Mathf.Abs(lateral) * grip + braking) * dt);
            body.linearVelocity = Vector3.ClampMagnitude(forwardAxis * forward + rightAxis * lateral, maxSpeed);
            float steerGain = Mathf.Clamp01(Mathf.Abs(forward) / .16f);
            if (touchingBarrier && gas > .15f && braking < .1f)
                steerGain = Mathf.Max(steerGain, .17f);
            touchingBarrier = false;
            heading *= Quaternion.Euler(0f, steering * steeringRate * steerGain * (1f - braking) * dt, 0f);
            body.angularVelocity = Vector3.zero;
            body.MoveRotation(heading);
            foreach (var wheel in wheels) wheel.Rotate(transform.right, forward * 4300f * Time.fixedDeltaTime, Space.World);
        }

        private void Update()
        {
            motor.volume = driving ? .10f + throttle * .16f : 0;
            motor.pitch = .7f + throttle * .4f + body.linearVelocity.magnitude;
            skid.volume = driving ? Mathf.Clamp01(Mathf.Abs(Vector3.Dot(body.linearVelocity, transform.right)) * 4 - .12f) * .32f : 0;
        }

        private void OnCollisionEnter(Collision hit)
        {
            OnCollisionStay(hit);
            if (driving && Time.time > lastImpact + .16f && hit.relativeVelocity.magnitude > .09f)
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
