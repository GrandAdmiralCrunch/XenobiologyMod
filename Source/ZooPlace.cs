// Keeps the whole Xenozoo exactly where it belongs.
//
// The zoo used to hang under the planet's PQS. That transform's origin is the planet's centre: 600 km away on stock
// Kerbin and 3000 km on a 5x rescale, where a float resolves 0.25 m: every collider of the zoo ends up a few decimetres off, each in its
// own way, and the scenery is drawn somewhere else again. Here the zoo stays at the top of the scene, where positions are
// small numbers, and is put at its site's exact (double precision) position:
//   - at the end of every physics step, after KSP's floating origin and Principia have moved the planet, so the ground
//     moves in the same step as the vessels and kerbals standing on it;
//   - at the start of every frame, for drawing and for the scenes without physics steps.
// The animals need nothing: they stand where a ray from their own exact position meets these colliders.
using UnityEngine;

namespace Xenobiology
{
    public static class ZooPlace
    {
        private static Transform zoo;
        private static CelestialBody body;
        private static double lat;
        private static double lon;
        private static double alt;
        private static double heading;

        /// <summary>In ZooFacility.Build, in place of root.transform.SetParent(planet, true).</summary>
        public static void Adopt(Transform root, Transform planet, bool stays, CelestialBody b, double la, double lo, double al, double hd)
        {
            zoo = root;
            body = b;
            lat = la;
            lon = lo;
            alt = al;
            heading = hd;
            // a static callback: it belongs to no scene object and does nothing while there is no zoo
            TimingManager.FixedUpdateRemove(TimingManager.TimingStage.BetterLateThanNever, Place);
            TimingManager.FixedUpdateAdd(TimingManager.TimingStage.BetterLateThanNever, Place);
            Place();
        }

        public static void Place()
        {
            if (zoo == null || body == null)
            {
                return;
            }
            Vector3d at = body.GetWorldSurfacePosition(lat, lon, alt);
            // the site's frame, as Geo.Frame and ZooFacility.Build make it
            Vector3 up = body.GetSurfaceNVector(lat, lon);
            Vector3 north = Vector3.ProjectOnPlane(body.transform.up, up).normalized;
            Vector3d step = body.GetWorldSurfacePosition(lat, lon + 0.001, 0.0) - body.GetWorldSurfacePosition(lat, lon, 0.0);
            Vector3 east = Vector3.ProjectOnPlane(step, up).normalized;
            double a = heading * (System.Math.PI / 180.0);
            Quaternion rot = Quaternion.LookRotation(north * (float)System.Math.Cos(a) + east * (float)System.Math.Sin(a), up);
            Vector3 pos = at;
            Quaternion now = zoo.rotation;
            // leave it alone unless it really has moved: no needless stirring of several hundred colliders
            if ((zoo.position - pos).sqrMagnitude < 1e-6f
                && Mathf.Abs(now.x - rot.x) < 1e-6f && Mathf.Abs(now.y - rot.y) < 1e-6f
                && Mathf.Abs(now.z - rot.z) < 1e-6f && Mathf.Abs(now.w - rot.w) < 1e-6f)
            {
                return;
            }
            zoo.SetPositionAndRotation(pos, rot);
        }
    }
}
