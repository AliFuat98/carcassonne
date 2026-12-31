using UnityEngine;

namespace Yol
{
    /// Mist that lies in the low parts of the valley. Yol/Stylized reads it once per vertex.
    [ExecuteAlways]
    public class Atmosphere : MonoBehaviour
    {
        public Color Mist = Color.white;
        [Tooltip("Height where the mist ends, and how many metres below that it is thickest")]
        public float Top = 2, Depth = 9;
        [Tooltip("Metres away from the camera where it is thickest")]
        public float Distance = 190;
        [Range(0, 1)] public float Most = .35f;

        static readonly int MistColor = Shader.PropertyToID("_MistColor"), MistShape = Shader.PropertyToID("_MistShape");

        void OnEnable() => Apply();
        void OnValidate() => Apply();
        void OnDisable() => Shader.SetGlobalVector(MistShape, Vector4.zero);

        void Apply()
        {
            Shader.SetGlobalVector(MistColor, Mist.linear);
            Shader.SetGlobalVector(MistShape, new Vector4(Top, 1 / Mathf.Max(.1f, Depth), 1 / Mathf.Max(1, Distance), Most));
        }
    }
}
