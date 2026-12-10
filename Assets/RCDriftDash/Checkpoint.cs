using UnityEngine;

namespace RCDriftDash
{
    // RallyLineVR checkpoint trigger, adapted to the RC race session.
    [RequireComponent(typeof(BoxCollider))]
    public sealed class Checkpoint : MonoBehaviour
    {
        public RaceSession session;
        public int index;

        private void OnTriggerEnter(Collider other)
        {
            var body = other.attachedRigidbody;
            if (body && body.TryGetComponent<DriftCar>(out var car) && session)
                session.OnCheckpoint(car, index, Vector3.Dot(body.linearVelocity, transform.forward));
        }
    }
}
