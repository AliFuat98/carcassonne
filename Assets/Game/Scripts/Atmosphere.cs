using Unity.Mathematics;
using UnityEngine;

namespace Yol
{
    /// Mist that lies in the low parts of the country. Yol/Stylized reads it once per vertex.
    [ExecuteAlways]
    public class Atmosphere : MonoBehaviour
    {
        public Color Mist = Color.white;
        [Tooltip("Metres that the mist ends below the usual height around here, and how far below that it is thickest")]
        public float Below = 2, Depth = 9;
        [Tooltip("Metres away from the camera where it is thickest")]
        public float Distance = 190;
        [Range(0, 1)] public float Most = .35f;

        static readonly int MistColor = Shader.PropertyToID("_MistColor"), MistShape = Shader.PropertyToID("_MistShape");

        float top, wanted, next;
        Country country;

        void OnEnable() => Apply();
        void OnValidate() => Apply();
        void OnDisable() => Shader.SetGlobalVector(MistShape, Vector4.zero);

        void Update()
        {
            if (!Application.isPlaying || Places.Country == null) return;
            if (Time.unscaledTime >= next)
            {
                next = Time.unscaledTime + 1;
                wanted = Usual() - Below;
            }
            // A new country or a jump: nobody saw the old mist here.
            bool fresh = country != Places.Country || Mathf.Abs(wanted - top) > 15;
            country = Places.Country;
            top = fresh ? wanted : Mathf.Lerp(top, wanted, 1 - Mathf.Exp(-Time.unscaledDeltaTime / 6));
            Apply();
        }

        /// Height of the country around the eyes.
        static float Usual()
        {
            var at = WorldPoint.Of(Land.Instance.Eye.position);
            int2 region = Country.RegionAt(at.X, at.Z);
            var hills = new Country.Hills(Places.Country, region);
            float2 eye = new((float)(at.X - (double)region.x * Country.Region), (float)(at.Z - (double)region.y * Country.Region));
            float sum = hills.At(eye);
            for (int i = 0; i < 8; i++) sum += hills.At(eye + 220 * new float2(math.cos(i * math.PI / 4), math.sin(i * math.PI / 4)));
            return sum / 9;
        }

        void Apply()
        {
            Shader.SetGlobalVector(MistColor, Mist.linear);
            Shader.SetGlobalVector(MistShape, new Vector4(top, 1 / Mathf.Max(.1f, Depth), 1 / Mathf.Max(1, Distance), Most));
        }
    }
}
