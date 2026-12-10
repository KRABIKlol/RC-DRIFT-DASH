using UnityEngine;

namespace RCDriftDash
{
    // Four engine layers with the equal-power crossfade used by RallyLineVR's CarAudio.
    [RequireComponent(typeof(DriftCar))]
    public sealed class CarAudio : MonoBehaviour
    {
        [SerializeField] private AudioClip[] engineClips = System.Array.Empty<AudioClip>();
        [SerializeField] private AudioClip skidClip;
        [SerializeField] private AudioClip[] impacts;
        [SerializeField] private float volume = .36f;

        private static readonly float[] LayerRpm = { 900f, 2800f, 4800f, 6800f };
        private readonly AudioSource[] layers = new AudioSource[4];
        private DriftCar car;
        private AudioSource skid, impact;
        private float rpm = 900f, nextImpact;

        public void Configure(AudioClip[] engine, AudioClip tire, AudioClip[] collisions, float gain)
        {
            engineClips = engine;
            skidClip = tire;
            impacts = collisions;
            volume = gain;
        }

        private void Awake()
        {
            car = GetComponent<DriftCar>();
            if (car.motor) car.motor.enabled = false;
            if (car.skid) car.skid.enabled = false;
            if (car.impact) car.impact.enabled = false;
            for (int i = 0; i < layers.Length && i < engineClips.Length; i++)
                layers[i] = Source("Engine " + LayerRpm[i], engineClips[i], true);
            skid = Source("Tires", skidClip, true);
            impact = Source("Impacts", null, false);
        }

        private AudioSource Source(string sourceName, AudioClip clip, bool loop)
        {
            var source = new GameObject(sourceName).AddComponent<AudioSource>();
            source.transform.SetParent(transform, false);
            source.clip = clip;
            source.loop = loop;
            source.playOnAwake = false;
            source.spatialBlend = 1f;
            source.dopplerLevel = 0f;
            source.minDistance = .45f;
            source.maxDistance = 6f;
            source.volume = loop ? 0f : 1f;
            return source;
        }

        private void OnEnable()
        {
            foreach (var layer in layers) if (layer && layer.clip) layer.Play();
            if (skid && skid.clip) skid.Play();
        }

        private void Update()
        {
            float speed = Vector3.Dot(car.transform.forward, car.body.linearVelocity);
            float speed01 = Mathf.Clamp01(Mathf.Abs(speed) / (car.maxSpeed * car.LayoutScale));
            float targetRpm = Mathf.Lerp(LayerRpm[0], LayerRpm[3], Mathf.Max(speed01, car.throttle * .55f));
            rpm = Mathf.MoveTowards(rpm, targetRpm, (targetRpm > rpm ? 9000f : 5000f) * Time.deltaTime);
            float gain = car.driving ? volume * Mathf.Lerp(.55f, 1f, car.throttle) : 0f;

            for (int i = 0; i < layers.Length; i++)
            {
                if (!layers[i]) continue;
                float center = LayerRpm[i];
                float weight = rpm <= center
                    ? i == 0 ? 1f : Mathf.Sin(Mathf.InverseLerp(LayerRpm[i - 1], center, rpm) * Mathf.PI * .5f)
                    : i == layers.Length - 1 ? 1f : Mathf.Cos(Mathf.InverseLerp(center, LayerRpm[i + 1], rpm) * Mathf.PI * .5f);
                layers[i].volume = weight * gain;
                layers[i].pitch = Mathf.Clamp(rpm / center, .5f, 2f);
            }

            float lateral = Mathf.Abs(Vector3.Dot(car.transform.right, car.body.linearVelocity)) / car.LayoutScale;
            skid.volume = car.driving ? Mathf.Clamp01(lateral * 7f - .14f) * volume : 0f;
        }

        private void OnCollisionEnter(Collision hit)
        {
            if (!car.driving || Time.time < nextImpact || impacts == null || impacts.Length == 0) return;
            float speed = hit.relativeVelocity.magnitude / car.LayoutScale;
            if (speed < .09f) return;
            if (hit.rigidbody && hit.rigidbody.TryGetComponent<CarAudio>(out var other) &&
                other.car.driving && other.GetInstanceID() < GetInstanceID()) return;
            nextImpact = Time.time + .16f;
            impact.PlayOneShot(impacts[Random.Range(0, impacts.Length)], Mathf.Clamp(speed * 1.5f, .16f, .7f));
        }
    }
}
