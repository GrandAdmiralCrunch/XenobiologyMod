using System.Collections.Generic;
using UnityEngine;

namespace Xenobiology
{
    /// <summary>
    /// Sound lookup with variants. A path such as <c>Pack/Sounds/wolf_howl</c> also picks up
    /// <c>wolf_howl_1</c> … <c>wolf_howl_9</c> when they exist, so a call can ship several takes and
    /// never repeats the same one twice in a row. Packs that ship one file keep working unchanged.
    /// </summary>
    public static class XenoSounds
    {
        public const int MaxVariants = 9;
        static readonly Dictionary<string, AudioClip[]> cache = new Dictionary<string, AudioClip[]>();

        /// <summary>Every take of a sound: the base file (if any) plus _1.._9. Empty if none exist.</summary>
        public static AudioClip[] Variants(string path)
        {
            if (string.IsNullOrEmpty(path) || GameDatabase.Instance == null) return new AudioClip[0];
            AudioClip[] clips;
            if (cache.TryGetValue(path, out clips)) return clips;
            var list = new List<AudioClip>();
            if (GameDatabase.Instance.ExistsAudioClip(path)) list.Add(GameDatabase.Instance.GetAudioClip(path));
            for (int i = 1; i <= MaxVariants; i++)
            {
                string v = path + "_" + i;
                if (GameDatabase.Instance.ExistsAudioClip(v)) list.Add(GameDatabase.Instance.GetAudioClip(v));
            }
            list.RemoveAll(c => c == null);
            clips = list.ToArray();
            if (clips.Length == 0) XenoLog.Warn("Sound not found: " + path);
            cache[path] = clips;
            return clips;
        }

        /// <summary>True if the base file or at least one numbered take exists.</summary>
        public static bool Exists(string path)
        {
            if (string.IsNullOrEmpty(path) || GameDatabase.Instance == null) return false;
            if (GameDatabase.Instance.ExistsAudioClip(path)) return true;
            for (int i = 1; i <= MaxVariants; i++) if (GameDatabase.Instance.ExistsAudioClip(path + "_" + i)) return true;
            return false;
        }

        /// <summary>A random take, avoiding <paramref name="last"/> when there is a choice.</summary>
        public static AudioClip Pick(string path, System.Random rng, ref int last)
        {
            AudioClip[] clips = Variants(path);
            if (clips.Length == 0) return null;
            int i = clips.Length == 1 ? 0 : rng.Next(clips.Length - 1);
            if (clips.Length > 1 && i >= last) i++;
            last = i;
            return clips[i];
        }

        static readonly System.Random shared = new System.Random();
        static int sharedLast = -1;
        /// <summary>A random take for one-off sounds (boulders, geysers).</summary>
        public static AudioClip Pick(string path) { return Pick(path, shared, ref sharedLast); }

        /// <summary>
        /// How sound carries in the air at a point: 1 at Kerbin sea level, quieter in thin air
        /// (Duna, high peaks), a little louder in thick air (Eve). Silent in vacuum.
        /// </summary>
        public static float AirFactor(CelestialBody body, double altitude)
        {
            if (body == null) return 1f;
            if (altitude < 0 && body.ocean) return 1f;
            if (!body.atmosphere) return 0f;
            double kPa = body.GetPressure(altitude);
            return Mathf.Clamp(Mathf.Sqrt((float)(kPa / 101.325)), 0.15f, 1.4f);
        }

        /// <summary>True if a world position is below the sea surface of the current body.</summary>
        public static bool Underwater(Vector3d pos)
        {
            CelestialBody b = FlightGlobals.currentMainBody;
            return b != null && b.ocean && b.GetAltitude(pos) < 0;
        }

        /// <summary>The position of the audio listener (the flight camera), or null outside flight.</summary>
        public static Vector3? ListenerPos()
        {
            if (FlightCamera.fetch != null && FlightCamera.fetch.mainCamera != null) return FlightCamera.fetch.mainCamera.transform.position;
            return Camera.main != null ? (Vector3?)Camera.main.transform.position : null;
        }
    }
}
