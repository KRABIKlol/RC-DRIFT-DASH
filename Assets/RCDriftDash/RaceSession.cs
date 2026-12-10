using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR.Management;

namespace RCDriftDash
{
    [DefaultExecutionOrder(-200)]
    public sealed class RaceSession : MonoBehaviour
    {
        public enum Phase { Placement, Ready, Countdown, Driving, Paused, Result }
        public Phase State { get; private set; }
        public HandControls hands;
        public RoomPlacement placement;
        public DriftCar car;
        public Transform spawn, panel;
        public Camera desktopCamera;
        public GameObject xrRoot;
        public TextMesh title, info;
        public TextMesh[] buttons;
        public BoxCollider[] targets;
        public LineRenderer beam;
        public AudioSource speaker;
        public AudioClip tick, go, finish, record, checkpoint, penalty, confirm, back;
        private PaceRivals rivals;
        [Min(1)] public int laps = 1;
        public int gateCount = 8;
        private int expected, lap, lastBeat;
        private float clock, remaining, best, nextDisplay, tipUntil;
        private bool improved, restartCountdown, lapValid, resultValid;
        private string tip;
        private Transform viewer;
        private string Key => (hands.Desktop ? "RCDriftDash.Practice.SnowMountain.v2." : "RCDriftDash.SnowMountain.v2.") + laps;
        public int NextGate => expected;
        public float Elapsed => clock;

        private void Awake()
        {
            // Link can have an initialized loader before the headset starts presenting frames.
            var xrManager = XRGeneralSettings.Instance?.Manager;
            hands.Desktop = Application.isEditor && xrManager?.activeLoader == null;
            desktopCamera.stereoTargetEye = StereoTargetEyeMask.None;
            Debug.Log(hands.Desktop ? "RC Drift Dash: desktop controls" : "RC Drift Dash: headset controls");
            xrRoot.SetActive(!hands.Desktop);
            desktopCamera.gameObject.SetActive(hands.Desktop);
        }

        private void Start()
        {
            rivals = placement.track.GetComponent<PaceRivals>();
            viewer = hands.Desktop ? desktopCamera.transform : hands.Head;
            if (hands.Desktop)
            {
                viewer.position *= placement.TrackScale;
                viewer.LookAt(new Vector3(0f, .08f * placement.TrackScale, 0f));
            }
            best = PlayerPrefs.GetFloat(Key,0);
            if (!float.IsFinite(best) || best < 0) best = 0;
            NewPlacement();
            if (!hands.Desktop) placement.ReloadRoom();
        }

        private void NewPlacement()
        {
            placement.BeginPlacement();
            if (rivals) rivals.Hide();
            State = Phase.Placement;
            car.SetMotion(false);
            car.gameObject.SetActive(false);
            placement.track.gameObject.SetActive(false);
            hands.gameObject.SetActive(false);
            clock = 0;
            nextDisplay = 0;
        }

        private void Ready()
        {
            car.Park(spawn);
            if (rivals) rivals.ResetGrid(placement.LayoutScale);
            lapValid = resultValid = true;
            expected = 1;
            lap = 1;
            clock = 0;
            tipUntil = 0;
            State = Phase.Ready;
            nextDisplay = 0;
        }

        private void Pause()
        {
            if (State != Phase.Driving && State != Phase.Countdown) return;
            restartCountdown = State == Phase.Countdown;
            SetCarsInMotion(false);
            State = Phase.Paused;
            if (back) speaker.PlayOneShot(back);
            nextDisplay = 0;
        }

        private void OnApplicationPause(bool paused) { if (paused) Pause(); }
        private void OnApplicationFocus(bool focused) { if (!focused && hands.Desktop) Pause(); }

        private void Update()
        {
            var ray = hands.Desktop ? new Ray(viewer.position,viewer.forward) : hands.Pointer;
            if (hands.Desktop && Mouse.current != null)
                ray = desktopCamera.ScreenPointToRay(Mouse.current.position.ReadValue());
            if (State == Phase.Placement)
            {
                if (!placement.Valid || PointedButton(ray, out _) < 0) placement.Aim(ray, viewer.eulerAngles.y, hands.Desktop, hands.PointerTracked);
                if (hands.Desktop)
                    panel.SetPositionAndRotation(new Vector3(0,.25f,.46f) * placement.TrackScale,Quaternion.identity);
                else
                    panel.SetPositionAndRotation(viewer.position + viewer.forward * .85f + viewer.up * .05f, viewer.rotation);
            }
            else hands.Sample();
            bool handlingTrack = UpdateTrackGrab();

            if (State == Phase.Countdown)
            {
                remaining -= Time.deltaTime;
                int beat = Mathf.CeilToInt(remaining);
                if (remaining <= 0)
                {
                    State = Phase.Driving;
                    SetCarsInMotion(true);
                    speaker.PlayOneShot(go);
                }
                else if (beat != lastBeat) { speaker.PlayOneShot(tick); lastBeat = beat; }
            }
            if (State == Phase.Driving)
            {
                clock += Time.deltaTime;
                car.throttle = hands.Gas;
                car.brake = hands.Brake;
                car.steering = hands.Steer;
                var local = placement.track.InverseTransformPoint(car.body.position);
                if (Mathf.Max(Mathf.Abs(local.x), Mathf.Abs(local.z)) > .56f || local.y < -.06f) Ready();
            }

            if (Time.unscaledTime >= nextDisplay) { Draw(); nextDisplay = Time.unscaledTime + .06f; }
            int pointed = PointedButton(ray,out float length);
            beam.enabled = !hands.Desktop;
            if (beam.enabled)
            {
                if (State == Phase.Placement && placement.preview.gameObject.activeSelf && pointed < 0)
                    length = Vector3.Distance(ray.origin,placement.preview.position);
                beam.SetPosition(0,ray.origin); beam.SetPosition(1,ray.GetPoint(length));
            }
            for (int i=0;i<buttons.Length;i++) buttons[i].color = i==pointed ? Color.yellow : Color.white;
            bool click = hands.Desktop && Mouse.current?.leftButton.wasPressedThisFrame == true;
            bool canConfirm = State != Phase.Countdown && State != Phase.Driving;
            if (handlingTrack) return;
            if (hands.Select || (hands.RightTriggerDown && (canConfirm || pointed >= 0)) || (click && pointed >= 0))
                Act(pointed >= 0 ? pointed : 0);
            else if (hands.Alternate)
            {
                if (State == Phase.Placement && !hands.Desktop) placement.ReloadRoom();
                else Act(State == Phase.Driving || State == Phase.Countdown ? 0 : 1);
            }
            if (hands.Desktop && Keyboard.current?.rKey.wasPressedThisFrame == true && State != Phase.Placement) Ready();
        }

        private bool UpdateTrackGrab()
        {
            if (State == Phase.Paused && hands.TryGetTrackGrip(out var left, out var right))
            {
                var track = placement.track;
                Matrix4x4 toOldLocal = track.worldToLocalMatrix;
                Vector3 localCarPosition = toOldLocal.MultiplyPoint3x4(car.body.position);
                if (placement.MoveTrackGrab(left, right, hands.rig.trackingSpace ? hands.rig.trackingSpace.position.y : 0f))
                {
                    car.SetLayoutPose(track.TransformPoint(localCarPosition), placement.LayoutScale);
                    if (rivals) rivals.SetLayout(toOldLocal, placement.LayoutScale);
                    PlaceRacePanel();
                }
                return true;
            }
            if (placement.TrackGrabbed)
            {
                placement.EndTrackGrab();
                Physics.SyncTransforms();
            }
            return false;
        }

        private void PlaceRacePanel()
        {
            panel.SetPositionAndRotation(placement.track.TransformPoint(0,.23f,.48f), placement.track.rotation);
        }

        private int PointedButton(Ray ray,out float length)
        {
            length=1.5f;
            for(int i=0;i<targets.Length;i++)
                if(targets[i].gameObject.activeInHierarchy && targets[i].Raycast(ray,out var hit,4))
                { length=hit.distance; return i; }
            return -1;
        }

        public void Act(int button)
        {
            nextDisplay = 0;
            if (State == Phase.Placement)
            {
                if (button == 1 && !hands.Desktop) { placement.ReloadRoom(); return; }
                if (button != 0 || !placement.Valid || !hands.PointerTracked) return;
                placement.Confirm();
                car.gameObject.SetActive(true);
                hands.gameObject.SetActive(true);
                hands.Dock(viewer);
                car.SetLayoutPose(spawn.position, placement.LayoutScale);
                if (rivals) rivals.Place();
                if (confirm) speaker.PlayOneShot(confirm);
                PlaceRacePanel();
                Ready();
                return;
            }
            if (button == 2) { NewPlacement(); return; }
            if (State == Phase.Result || (button == 1 && State == Phase.Paused)) { Ready(); return; }
            if (State == Phase.Driving || State == Phase.Countdown) { Pause(); return; }
            if (State == Phase.Ready && button == 1) { NewPlacement(); return; }
            hands.ResetSteering();
            if (confirm) speaker.PlayOneShot(confirm);
            if (State == Phase.Paused && !restartCountdown)
            { State = Phase.Driving; SetCarsInMotion(true); }
            else { State = Phase.Countdown; remaining = 3; lastBeat = 0; }
        }

        private void SetCarsInMotion(bool enabled)
        {
            car.SetMotion(enabled);
            if (rivals) rivals.SetMotion(enabled);
        }

        // RallyLineVR time-trial rules: ignore repeats and reverse travel, invalidate a skipped lap.
        public void OnCheckpoint(DriftCar racer, int index, float forwardSpeed)
        {
            if (State != Phase.Driving || racer != car || forwardSpeed <= .015f * car.LayoutScale) return;
            if (index != expected)
            {
                int skipped = (index - expected + gateCount) % gateCount;
                if (skipped > gateCount / 2 || (index == 0 && expected == 1)) return;
                lapValid = false;
                tip = "Пропущен чекпоинт — круг не в зачёт";
                tipUntil = Time.time + 2.5f;
                if (penalty) speaker.PlayOneShot(penalty);
            }
            else if (index != 0 && checkpoint) speaker.PlayOneShot(checkpoint);

            expected = (index + 1) % gateCount;
            if (index != 0) return;
            resultValid &= lapValid;
            lapValid = true;
            if (lap < laps) { lap++; return; }

            State = Phase.Result;
            SetCarsInMotion(false);
            if (clock <= 0 || !float.IsFinite(clock)) { Ready(); return; }
            improved = resultValid && (best <= 0 || clock < best);
            speaker.PlayOneShot(finish);
            if (improved)
            {
                best = clock;
                PlayerPrefs.SetFloat(Key,best); PlayerPrefs.Save();
                speaker.PlayOneShot(record,.65f);
            }
            nextDisplay = 0;
        }
        private void Draw()
        {
            string a="", b="", c="";
            string time = clock.ToString("0.00") + " с";
            string pb = best>0 ? best.ToString("0.00")+" с" : "—";
            switch(State)
            {
                case Phase.Placement:
                    title.text = "RC DRIFT DASH";
                    info.text = placement.Hint;
                    a=placement.Valid ? "Установить" : "";
                    b=!hands.Desktop && !placement.Loading && !placement.Valid ? "Загрузить" : ""; break;
                case Phase.Ready:
                    title.text="ПОДГОТОВКА";
                    info.text=hands.Desktop ? "Enter — старт" : "A или правый курок — старт";
                    a="Старт"; b="Переставить"; break;
                case Phase.Countdown:
                    title.text=Mathf.Max(1,Mathf.CeilToInt(remaining)).ToString();
                    info.text="Приготовьтесь"; a="Пауза"; break;
                case Phase.Driving:
                    title.text=time;
                    info.text=Time.time < tipUntil ? tip : $"Круг {lap}/{laps}   ·   Ворота {(expected==0?"Ф":expected.ToString())}   ·   Рекорд {pb}";
                    a="Пауза"; break;
                case Phase.Paused:
                    title.text="ПАУЗА";
                    info.text=hands.Desktop ? "Enter — продолжить" : "Два хвата — поднять или изменить размер";
                    a="Продолжить"; b="На старт"; c="Переставить"; break;
                case Phase.Result:
                    title.text=improved ? "НОВЫЙ РЕКОРД" : resultValid ? "ФИНИШ" : "ЗАЕЗД НЕ В ЗАЧЁТ";
                    info.text=$"Время {time}   ·   Лучшее {pb}"; a="Повторить"; c="Переставить"; break;
            }
            Button(0,a); Button(1,b); Button(2,c);
        }

        private void Button(int slot,string caption)
        {
            buttons[slot].transform.parent.gameObject.SetActive(caption.Length>0);
            buttons[slot].text=caption;
        }
    }
}
