using UnityEngine;

namespace Yol
{
    /// Centre line of the dirt road loop, written by the world builder.
    public class RoadPath : MonoBehaviour
    {
        public Vector3[] Points;

        public int Nearest(Vector3 p)
        {
            int best = 0;
            for (int i = 1; i < Points.Length; i++)
                if ((Points[i] - p).sqrMagnitude < (Points[best] - p).sqrMagnitude) best = i;
            return best;
        }
    }
}
