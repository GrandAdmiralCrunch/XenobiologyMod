// The Xenozoo's animals follow the camera instead of the active vessel.
//
// ZooFacility.FlightTick used to spawn the residents when the ACTIVE VESSEL is within 1700 m of the zoo and
// showed the zoo itself within 30 km. Here the vessel's distance no longer matters for the animals: they are out while
// the flight camera is within 250 m of the zoo grounds, and go away once it is more than 270 m away. The distance is measured from the edge of the grounds (halfWidth / back / front of ZooFacilityDef): the
// zoo is 300 m wide, so from its centre the limit would fall inside the outer exhibits' own viewing range.
using UnityEngine;

namespace Xenobiology
{
    public static class ZooCamera
    {
        /// <summary>
        /// Replaces FlightTick's vessel distance. Camera in range: 0 (animals out, zoo shown). Otherwise the vessel's
        /// distance but at least 1700, which FlightTick reads as "no animals"; its 30 km rule for the zoo is unchanged.
        /// </summary>
        public static double Gate(double vesselDist, bool residentsOut, GameObject root, float halfWidth, float back, float front)
        {
            double d = CameraDistance(root, halfWidth, back, front);
            if (d < (residentsOut ? 270.0 : 250.0)) return 0.0;
            return vesselDist < 1700.0 ? 1700.0 : vesselDist;
        }

        /// <summary>Metres from the flight camera to the zoo grounds (0 over them at ground level).</summary>
        public static double CameraDistance(GameObject root, float halfWidth, float back, float front)
        {
            if (root == null || FlightCamera.fetch == null || FlightCamera.fetch.mainCamera == null) return double.MaxValue;
            // site frame: x right, y up from the plateau, z toward the sea (the mirror in ZooBuilder's x does not matter)
            Vector3 p = Quaternion.Inverse(root.transform.rotation) * (FlightCamera.fetch.mainCamera.transform.position - root.transform.position);
            float dx = p.x - Mathf.Clamp(p.x, -halfWidth, halfWidth);
            float dz = p.z - Mathf.Clamp(p.z, -back, front);
            return new Vector3(dx, p.y, dz).magnitude;
        }
    }
}
