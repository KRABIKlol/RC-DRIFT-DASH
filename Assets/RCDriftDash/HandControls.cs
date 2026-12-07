using UnityEngine;
using UnityEngine.InputSystem;

namespace RCDriftDash
{
    public sealed class HandControls : MonoBehaviour
    {
        public OVRCameraRig rig;
        public Transform wheel, transmitter;
        [Range(30, 100)] public float wheelTravel = 60f;
        public bool Held { get; private set; }
        public float Steer { get; private set; }
        public float Gas { get; private set; }
        public float Brake { get; private set; }
        private Quaternion neutralHand;
        private Quaternion neutralWheel;
        public bool Desktop { get; set; }
        public Transform Head => rig.centerEyeAnchor;
        public Ray Pointer => new Ray(rig.rightHandAnchor.position, rig.rightHandAnchor.forward);
        public bool Tracked => Desktop || (OVRManager.hasInputFocus && OVRManager.tracker.isPositionTracked &&
            OVRInput.GetControllerPositionTracked(OVRInput.Controller.LTouch) &&
            OVRInput.GetControllerPositionTracked(OVRInput.Controller.RTouch));
        public bool Select => Desktop ? Keyboard.current?.enterKey.wasPressedThisFrame == true :
            OVRInput.GetDown(OVRInput.RawButton.A);
        public bool Alternate => Desktop ? Keyboard.current?.pKey.wasPressedThisFrame == true :
            OVRInput.GetDown(OVRInput.RawButton.B);

        private void Awake() => neutralWheel = wheel.localRotation;

        public void Dock(Transform viewer)
        {
            if (Desktop)
            {
                var yaw = Quaternion.Euler(0, viewer.eulerAngles.y, 0);
                transmitter.SetPositionAndRotation(viewer.position + yaw * new Vector3(-.2f, -.28f, .52f), yaw);
            }
            Drop();
        }

        public void Drop()
        {
            Held = false;
            Steer = Gas = Brake = 0;
            wheel.localRotation = neutralWheel;
        }

        public void Sample()
        {
            if (Desktop)
            {
                var keyboard = Keyboard.current;
                if (keyboard == null) { Drop(); return; }
                if (keyboard.gKey.wasPressedThisFrame) Held = !Held;
                Gas = Held && keyboard.wKey.isPressed ? 1f : 0f;
                Brake = Held && keyboard.spaceKey.isPressed ? 1f : 0f;
                Steer = Held ? (keyboard.dKey.isPressed ? 1 : 0) - (keyboard.aKey.isPressed ? 1 : 0) : 0;
                wheel.localRotation = neutralWheel * Quaternion.AngleAxis(-Steer * wheelTravel, Vector3.right);
                return;
            }

            if (!Tracked) { Drop(); return; }
            var left = rig.leftHandAnchor;
            var right = rig.rightHandAnchor;
            transmitter.SetPositionAndRotation(left.TransformPoint(0, .018f, .026f), left.rotation);
            bool grip = OVRInput.Get(OVRInput.Button.PrimaryHandTrigger, OVRInput.Controller.RTouch);
            float reach = Held ? .19f : .11f;
            if (!grip || Vector3.Distance(right.position, wheel.position) > reach) { Drop(); return; }

            Quaternion relativeHand = Quaternion.Inverse(transmitter.rotation) * right.rotation;
            if (!Held) neutralHand = relativeHand;
            Held = true;
            Quaternion delta = relativeHand * Quaternion.Inverse(neutralHand);
            Vector3 axis = neutralWheel * Vector3.right;
            float twist = Mathf.DeltaAngle(0, 2 * Mathf.Atan2(Vector3.Dot(new Vector3(delta.x, delta.y, delta.z), axis), delta.w) * Mathf.Rad2Deg);
            twist = Mathf.Clamp(twist, -wheelTravel, wheelTravel);
            wheel.localRotation = neutralWheel * Quaternion.AngleAxis(twist, Vector3.right);
            Steer = -Mathf.Sign(twist) * Mathf.InverseLerp(3, wheelTravel, Mathf.Abs(twist));
            Gas = OVRInput.Get(OVRInput.Axis1D.PrimaryIndexTrigger, OVRInput.Controller.LTouch);
            Brake = OVRInput.Get(OVRInput.Axis1D.PrimaryHandTrigger, OVRInput.Controller.LTouch);
        }
    }
}
