using System.Collections.Generic;
using UnityEngine;

namespace Xenobiology
{
    /// <summary>
    /// 3D positional calls for a creature (idle calls, alarm, attack, flyby screech...).
    /// To sound natural rather than mechanical: each call picks one of several takes (see XenoSounds),
    /// pitch and loudness vary a little every time, distant calls lose their high end and arrive late
    /// (sound travels about 340 m/s), thin air makes them quieter, and water muffles anything that
    /// crosses the surface.
    /// </summary>
    public class CreatureAudio : MonoBehaviour
    {
        const float SpeedOfSound = 340f;
        const float MaxDelay = 3f;

        SoundInfo info;
        AudioSource src;
        AudioLowPassFilter lowPass;
        System.Random rng;
        float idleTimer, stepTimer;
        CreatureController cc;
        readonly Dictionary<string, int> lastTake = new Dictionary<string, int>();

        struct Pending { public AudioClip clip; public float wait, pitch, volume; }
        readonly List<Pending> pending = new List<Pending>();

        static AnimationCurve rolloff;
        /// <summary>Natural fall-off: loud close up, dropping quickly, then a long quiet tail out to the range.</summary>
        static AnimationCurve Rolloff()
        {
            if (rolloff == null)
                rolloff = new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(0.05f, 0.7f), new Keyframe(0.15f, 0.38f),
                    new Keyframe(0.35f, 0.16f), new Keyframe(0.65f, 0.05f), new Keyframe(1f, 0f));
            return rolloff;
        }

        public void Init(SoundInfo s, int seed)
        {
            info = s;
            rng = new System.Random(seed ^ 0x5eed);
            src = gameObject.AddComponent<AudioSource>();
            src.playOnAwake = false;
            src.spatialBlend = 1f;
            src.rolloffMode = AudioRolloffMode.Custom;
            src.SetCustomCurve(AudioSourceCurveType.CustomRolloff, Rolloff());
            src.minDistance = 4f;
            src.maxDistance = Mathf.Max(10f, s.range);
            src.dopplerLevel = 0.5f;
            lowPass = gameObject.AddComponent<AudioLowPassFilter>();
            lowPass.cutoffFrequency = 22000f;
            lowPass.lowpassResonanceQ = 1f;
            idleTimer = (float)(rng.NextDouble() * s.idleInterval);
        }

        float Jitter(float amount) { return 1f + (float)(rng.NextDouble() * 2 - 1) * amount; }

        public void Play(string path, float pitchJitter = 0.08f)
        {
            if (src == null || string.IsNullOrEmpty(path)) return;
            int last;
            if (!lastTake.TryGetValue(path, out last)) last = -1;
            AudioClip c = XenoSounds.Pick(path, rng, ref last);
            lastTake[path] = last;
            if (c == null) return;

            var p = new Pending { clip = c, pitch = info.pitch * Jitter(pitchJitter), volume = Jitter(0.12f) };
            Vector3? ear = XenoSounds.ListenerPos();
            if (ear.HasValue)
            {
                float dist = Vector3.Distance(ear.Value, transform.position);
                if (dist > src.maxDistance) return;
                if (dist > 150f) p.wait = Mathf.Min(MaxDelay, dist / SpeedOfSound);
            }
            if (p.wait <= 0f) Emit(p); else pending.Add(p);
        }

        void Emit(Pending p)
        {
            CelestialBody body = FlightGlobals.currentMainBody;
            float air = body != null ? XenoSounds.AirFactor(body, body.GetAltitude(transform.position)) : 1f;
            if (air <= 0f) return;
            src.pitch = p.pitch;
            src.volume = Mathf.Clamp01(info.volume * GameSettings.SHIP_VOLUME);
            src.PlayOneShot(p.clip, Mathf.Clamp(p.volume * air, 0f, 1.5f));
        }

        public void OnState(CreatureState s)
        {
            switch (s)
            {
                case CreatureState.Alert: Play(info.alert); break;
                case CreatureState.Attack: Play(info.attack); break;
                case CreatureState.Flee: Play(info.flee); break;
                case CreatureState.Screech: Play(info.flyby, 0.12f); break;
                case CreatureState.Burrow: Play(info.dig); break;
                case CreatureState.Roar: Play(info.roar, 0.05f); break;
            }
        }

        void Update()
        {
            if (info == null) return;
            if (cc == null) cc = GetComponent<CreatureController>();
            for (int i = pending.Count - 1; i >= 0; i--)
            {
                Pending p = pending[i];
                p.wait -= Time.deltaTime;
                if (p.wait <= 0f) { pending.RemoveAt(i); Emit(p); } else pending[i] = p;
            }
            if (src != null && src.isPlaying) Muffle();
            Footsteps();
            if (string.IsNullOrEmpty(info.idle) || info.idleInterval <= 0f) return;
            idleTimer -= Time.deltaTime;
            if (idleTimer > 0f) return;
            idleTimer = info.idleInterval * (0.5f + (float)rng.NextDouble());
            if (cc != null && (cc.state == CreatureState.Sleep || cc.state == CreatureState.Underground)) return;
            Play(info.idle);
        }

        /// <summary>Distance and water take the high end off a call; a call that crosses the surface is mostly lost.</summary>
        void Muffle()
        {
            Vector3? ear = XenoSounds.ListenerPos();
            if (!ear.HasValue || lowPass == null) return;
            float d = Vector3.Distance(ear.Value, transform.position) / Mathf.Max(1f, src.maxDistance);
            float cutoff = Mathf.Lerp(22000f, 1800f, Mathf.Sqrt(Mathf.Clamp01(d)));
            bool earWet = XenoSounds.Underwater(ear.Value), srcWet = XenoSounds.Underwater(transform.position);
            if (earWet && srcWet) cutoff = Mathf.Min(cutoff, 4000f);
            else if (earWet != srcWet) cutoff = Mathf.Min(cutoff, 600f);
            lowPass.cutoffFrequency = cutoff;
        }

        void Footsteps()
        {
            if (string.IsNullOrEmpty(info.footstep) || info.stepInterval <= 0f || cc == null || cc.def == null) return;
            float spd = Mathf.Abs(cc.speed);
            if (cc.airborne || spd < 0.3f || cc.state == CreatureState.Underground) { stepTimer = Mathf.Min(stepTimer, info.stepInterval * 0.3f); return; }
            float native = cc.def.model != null && cc.def.model.moveAnimSpeed > 0f ? cc.def.model.moveAnimSpeed : Mathf.Max(0.5f, cc.def.speed);
            stepTimer -= Time.deltaTime * Mathf.Clamp(spd / native, 0.3f, 2.5f);
            if (stepTimer > 0f) return;
            stepTimer = info.stepInterval * Jitter(0.06f);
            Play(info.footstep, 0.1f);
        }
    }

    /// <summary>A short-lived prop glued to the surface (e.g. the spoil heap left by a burrower).</summary>
    public class SurfaceProp : MonoBehaviour
    {
        CelestialBody body; double lat, lon, alt; float life, age;
        Vector3 baseScale;

        public static void SpawnMound(CelestialBody b, double lat, double lon, double ground, float radius, Color col, float life)
        {
            GameObject g = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            Object.Destroy(g.GetComponent<Collider>());
            g.name = "XenoMound";
            g.GetComponent<Renderer>().sharedMaterial = XenoMaterials.Get(col, Color.black);
            var p = g.AddComponent<SurfaceProp>();
            p.body = b; p.lat = lat; p.lon = lon; p.alt = ground; p.life = life;
            p.baseScale = new Vector3(radius * 2.2f, radius * 0.7f, radius * 2.2f);
            g.transform.localScale = p.baseScale;
            p.LateUpdate();
        }

        void LateUpdate()
        {
            if (body == null) { Destroy(gameObject); return; }
            age += Time.deltaTime;
            if (age > life) { Destroy(gameObject); return; }
            float sink = Mathf.Clamp01((age - life * 0.7f) / (life * 0.3f));
            transform.position = body.GetWorldSurfacePosition(lat, lon, alt - baseScale.y * 0.25f - baseScale.y * 0.5f * sink);
            transform.rotation = Quaternion.FromToRotation(Vector3.up, body.GetSurfaceNVector(lat, lon));
        }
    }
}
