using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.InputSystem.XR;

namespace RCDriftDash
{
    public sealed class HandControls : MonoBehaviour
    {
        public OVRCameraRig rig;
        public Transform wheel, transmitter;
        [Range(30, 100)] public float wheelTravel = 60f;
        private const float GrabRadius = .12f;
        private bool wheelGrabbed;
        private Vector3 grabAxis;
        private float lastTwist, wheelAngle;
        public float Steer { get; private set; }
        public float Gas { get; private set; }
        public float Brake { get; private set; }
        private Quaternion neutralHand;
        private Quaternion neutralWheel;
        public bool Desktop { get; set; }
        public Transform Head => rig.centerEyeAnchor;
        public Ray Pointer => new Ray(rig.rightHandAnchor.position, rig.rightHandAnchor.forward);
        public bool PointerTracked => Desktop || OVRInput.GetControllerPositionTracked(OVRInput.Controller.RTouch) ||
            XRController.rightHand?.isTracked.isPressed == true;
        public bool TryGetTrackGrip(out Vector3 left, out Vector3 right)
        {
            left = right = default;
            if (Desktop || !PointerTracked) return false;
            var leftInput = XRController.leftHand;
            bool leftTracked = OVRInput.GetControllerPositionTracked(OVRInput.Controller.LTouch) ||
                leftInput?.isTracked.isPressed == true;
            if (!leftTracked || !GripHeld(OVRInput.Controller.LTouch, leftInput) ||
                !GripHeld(OVRInput.Controller.RTouch, XRController.rightHand)) return false;
            left = rig.leftHandAnchor.position;
            right = rig.rightHandAnchor.position;
            return true;
        }

        private static bool GripHeld(OVRInput.Controller controller, XRController input) =>
            OVRInput.Get(OVRInput.Button.PrimaryHandTrigger, controller) ||
            input?.TryGetChildControl<ButtonControl>("gripPressed")?.isPressed == true;

        public bool RightTriggerDown => !Desktop && (OVRInput.GetDown(OVRInput.RawButton.RIndexTrigger) || RightButton("triggerPressed"));
        private static bool RightButton(string name) =>
            XRController.rightHand?.TryGetChildControl<ButtonControl>(name)?.wasPressedThisFrame == true;

        public bool Select => Desktop ? Keyboard.current?.enterKey.wasPressedThisFrame == true :
            (OVRInput.GetDown(OVRInput.RawButton.A) || RightButton("primaryButton"));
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
            ResetSteering();
        }

        public void ResetSteering()
        {
            wheelGrabbed = false;
            lastTwist = wheelAngle = 0f;
            Steer = 0f;
            wheel.localRotation = neutralWheel;
        }

        public void Sample()
        {
            if (Desktop)
            {
                var keyboard = Keyboard.current;
                Gas = keyboard?.wKey.isPressed == true ? 1f : 0f;
                Brake = keyboard?.spaceKey.isPressed == true ? 1f : 0f;
                Steer = (keyboard?.dKey.isPressed == true ? 1f : 0f) -
                    (keyboard?.aKey.isPressed == true ? 1f : 0f);
                wheel.localRotation = neutralWheel * Quaternion.AngleAxis(-Steer * wheelTravel, Vector3.right);
                return;
            }

            var leftInput = XRController.leftHand;
            bool leftTracked = OVRInput.GetControllerPositionTracked(OVRInput.Controller.LTouch) ||
                leftInput?.isTracked.isPressed == true;
            Gas = Brake = 0f;
            if (leftTracked)
            {
                var left = rig.leftHandAnchor;
                transmitter.SetPositionAndRotation(left.TransformPoint(0, .018f, .026f), left.rotation);
                Gas = Mathf.Max(OVRInput.Get(OVRInput.Axis1D.PrimaryIndexTrigger, OVRInput.Controller.LTouch),
                    leftInput?.TryGetChildControl<AxisControl>("trigger")?.ReadValue() ?? 0f);
                Brake = Mathf.Max(OVRInput.Get(OVRInput.Axis1D.PrimaryHandTrigger, OVRInput.Controller.LTouch),
                    leftInput?.TryGetChildControl<AxisControl>("grip")?.ReadValue() ?? 0f);
            }

            var rightInput = XRController.rightHand;
            bool gripping = GripHeld(OVRInput.Controller.RTouch, rightInput);
            if (!leftTracked || !PointerTracked || !gripping)
            {
                ResetSteering();
                return;
            }

            var right = rig.rightHandAnchor;
            if (!wheelGrabbed)
            {
                if ((right.position - wheel.position).sqrMagnitude > GrabRadius * GrabRadius) return;
                wheelGrabbed = true;
                neutralHand = right.rotation;
                // Keep the grab axis fixed so tilting the left-hand transmitter cannot steer.
                grabAxis = transmitter.rotation * neutralWheel * Vector3.right;
            }

            Quaternion delta = right.rotation * Quaternion.Inverse(neutralHand);
            float twist = ReadTwist(delta, grabAxis, lastTwist);
            wheelAngle = Mathf.Clamp(wheelAngle + Mathf.DeltaAngle(lastTwist, twist), -wheelTravel, wheelTravel);
            lastTwist = twist;
            wheel.localRotation = neutralWheel * Quaternion.AngleAxis(wheelAngle, Vector3.right);
            Steer = Mathf.Sign(wheelAngle) * Mathf.InverseLerp(3f, wheelTravel, Mathf.Abs(wheelAngle));
        }

        private static float ReadTwist(Quaternion delta, Vector3 axis, float fallback)
        {
            float alongAxis = Vector3.Dot(new Vector3(delta.x, delta.y, delta.z), axis);
            if (alongAxis * alongAxis + delta.w * delta.w < .000001f) return fallback;
            return Mathf.DeltaAngle(0f, 2f * Mathf.Atan2(alongAxis, delta.w) * Mathf.Rad2Deg);
        }
    }
}
