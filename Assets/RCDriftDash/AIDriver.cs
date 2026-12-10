using UnityEngine;

namespace RCDriftDash
{
    // RallyLineVR's look-ahead, corner braking, overtaking and recovery in diorama metres.
    [DefaultExecutionOrder(-50)]
    [RequireComponent(typeof(DriftCar))]
    public sealed class AIDriver : MonoBehaviour
    {
        public TrackPath track;
        public DriftCar car, player, teammate;
        [Range(.6f, 1.15f)] public float skill = .9f;
        public float preferredLane;
        public float laneLimit = .029f;
        public float lookAhead = .104f;
        public float lookAheadPerSpeed = .22f;
        public float cornerGrip = 1.05f;
        public float brakingDecel = 1.15f;
        public float yawDamping = .14f;

        private int index = -1;
        private float lane, overtakeLane, overtakeTimer, stuckTimer, offTrackTimer, previousYaw;
        public float TargetSpeed { get; private set; }

        public void ResetDriver(int start)
        {
            index = track.Wrap(start);
            previousYaw = car.body.rotation.eulerAngles.y;
            lane = preferredLane;
            overtakeTimer = stuckTimer = offTrackTimer = 0f;
        }

        public void Park(int start)
        {
            ResetDriver(start);
            SeatAt(index, preferredLane);
        }

        private void FixedUpdate()
        {
            if (!car.driving || track.Count < 2) return;

            float dt = Time.fixedDeltaTime;
            float scale = car.LayoutScale;
            float step = track.StepLength;
            Vector3 position = car.body.position;
            Quaternion rotation = car.body.rotation;
            Vector3 localVelocity = Quaternion.Inverse(rotation) * car.body.linearVelocity;
            float speed = localVelocity.z;
            index = track.FindNearestLocal(position, index, 12);
            UpdateLane(dt, scale, position, rotation);

            float look = lookAhead * scale + Mathf.Abs(speed) * lookAheadPerSpeed;
            int ahead = index + Mathf.Max(1, Mathf.RoundToInt(look / step));
            Vector3 target = track.GetPoint(ahead) + track.GetRight(ahead) * (lane * scale);
            Vector3 local = Quaternion.Inverse(rotation) * (target - position);
            float angle = Mathf.Atan2(local.x, Mathf.Max(local.z, .01f * scale)) * Mathf.Rad2Deg;
            float steer = angle / 27f;
            float planar = local.x * local.x + local.z * local.z;
            float wantedYaw = planar > .0001f * scale * scale ? Mathf.Abs(speed) * 2f * local.x / planar : 0f;
            float yaw = rotation.eulerAngles.y;
            float actualYaw = Mathf.DeltaAngle(previousYaw, yaw) * Mathf.Deg2Rad / dt;
            previousYaw = yaw;
            steer -= (actualYaw - wantedYaw) * yawDamping * Mathf.Clamp01(Mathf.Abs(speed) / (.22f * scale));

            float targetSpeed = car.maxSpeed * scale * skill;
            int brakingLook = Mathf.Max(2, Mathf.CeilToInt(.48f * scale / step));
            for (int d = 0; d <= brakingLook; d++)
            {
                float cornerSpeed = Mathf.Sqrt(cornerGrip * scale * track.GetRadius(index + d)) * skill;
                float allowed = Mathf.Sqrt(cornerSpeed * cornerSpeed + 2f * brakingDecel * scale * d * step);
                targetSpeed = Mathf.Min(targetSpeed, allowed);
            }
            TargetSpeed = targetSpeed * RubberBand(scale);

            float normalizedTarget = TargetSpeed / scale;
            float speedError = normalizedTarget - speed / scale;
            float throttle = Mathf.Clamp01(2.95f * normalizedTarget / (car.acceleration + 2f * normalizedTarget) + speedError * 4f);
            float brake = Mathf.Clamp((speedError + .025f) * -4f, 0f, .55f);
            float slip = Mathf.Abs(localVelocity.x) / Mathf.Max(Mathf.Abs(speed), .06f * scale);
            if (slip > .3f) throttle *= .35f;
            car.steering = Mathf.Clamp(steer, -1f, 1f);
            car.throttle = throttle;
            car.brake = brake;

            stuckTimer = Mathf.Abs(speed) < .035f * scale ? stuckTimer + dt : 0f;
            Vector3 toTrack = Vector3.ProjectOnPlane(position - track.GetPoint(index), Vector3.up);
            offTrackTimer = toTrack.magnitude > .16f * scale ? offTrackTimer + dt : 0f;
            if (stuckTimer < 3f && offTrackTimer < 3f) return;

            int first = Mathf.Max(1, Mathf.CeilToInt(.055f * scale / step));
            int last = Mathf.Max(first, Mathf.CeilToInt(.34f * scale / step));
            for (int offset = first; offset <= last; offset++)
            {
                int recovery = index + offset;
                Vector3 recoveryPoint = track.GetPoint(recovery) + track.GetRight(recovery) * (preferredLane * scale);
                if (Near(player, recoveryPoint, scale) || Near(teammate, recoveryPoint, scale)) continue;
                Park(recovery);
                car.SetMotion(true);
                return;
            }
        }

        private void UpdateLane(float dt, float scale, Vector3 position, Quaternion rotation)
        {
            if (overtakeTimer > 0f) overtakeTimer -= dt;
            else if (!TryOvertake(player, scale, position, rotation))
                TryOvertake(teammate, scale, position, rotation);
            float target = overtakeTimer > 0f ? overtakeLane : preferredLane;
            lane = Mathf.MoveTowards(lane, target, .07f * dt);
        }

        private bool TryOvertake(DriftCar other, float scale, Vector3 position, Quaternion rotation)
        {
            if (!other) return false;
            Vector3 relative = Quaternion.Inverse(rotation) * (other.body.position - position) / scale;
            if (relative.z < .026f || relative.z > .18f || Mathf.Abs(relative.x) > .023f) return false;
            int nearest = track.FindNearestLocal(other.body.position, index, 10);
            float otherLane = Vector3.Dot(other.body.position - track.GetPoint(nearest), track.GetRight(nearest));
            overtakeLane = Mathf.Clamp(otherLane / scale + (otherLane > 0f ? -.048f : .048f), -laneLimit, laneLimit);
            overtakeTimer = 1.2f;
            return true;
        }

        private float RubberBand(float scale)
        {
            if (!player) return 1f;
            int playerIndex = track.FindNearest(player.body.position);
            float gap = Mathf.Repeat(index - playerIndex + track.Count * .5f, track.Count) - track.Count * .5f;
            return 1f - .12f * Mathf.Clamp(gap * track.StepLength / (.65f * scale), -1f, 1f);
        }

        private void SeatAt(int point, float offset)
        {
            Vector3 position = track.GetPoint(point) + track.GetRight(point) * (offset * car.LayoutScale);
            car.Park(position + Vector3.up * car.SurfaceClearance, Quaternion.LookRotation(track.GetFlatTangent(point)));
        }

        private static bool Near(DriftCar other, Vector3 point, float scale) =>
            other && (other.body.position - point).sqrMagnitude < .0064f * scale * scale;
    }
}
