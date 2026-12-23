using UnityEngine;

namespace UnityToBeamNG
{
    /// <summary>
    /// A pedestrian crossing: put it on (or next to) the painted crossing. Traffic slows down in front of it.
    /// BeamNG has no pedestrians, so nobody waits there. Unity-side configuration only.
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("BeamNG/Pedestrian Crossing")]
    public class BeamNGPedestrianCrossing : MonoBehaviour
    {
        [Tooltip("Speed of the traffic at the crossing (only used if the road is not slower anyway).")]
        [Min(5)] public int limit = 30;
        public BeamNGSpeedUnit unit = BeamNGSpeedUnit.Kmh;
        [Tooltip("Length of the slow part of the road, in front of and behind the crossing (metres).")]
        [Range(6f, 60f)] public float distance = 15f;
        public bool exportEnabled = true;

        public float MetersPerSecond { get { return unit == BeamNGSpeedUnit.Kmh ? limit / 3.6f : limit * 0.44704f; } }

        void OnDrawGizmos()
        {
            var r = GetComponentInChildren<Renderer>();
            Gizmos.color = Color.white;
            Gizmos.DrawWireSphere((r != null ? r.bounds.center : transform.position) + Vector3.up * 0.5f, 1.5f);
        }
    }
}
