using System;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Yol.EditorTools
{
    /// Simpler versions of the models for the distance, chosen by size on screen. They share the vertices, so they cost little memory.
    /// Unity's own import setting goes on until whole parts are gone (eggs without their trays), so this stops before that.
    class ModelLods : AssetPostprocessor
    {
        /// A version that has lost more of its surface than this shows holes.
        const float Keep = .9f;

        public override uint GetVersion() => 1;

        void OnPostprocessModel(GameObject model)
        {
            if (!assetPath.StartsWith("Assets/Game/Art/Models/")) return;
            var meshes = model.GetComponentsInChildren<MeshFilter>(true).Select(f => f.sharedMesh).Concat(model.GetComponentsInChildren<SkinnedMeshRenderer>(true).Select(r => r.sharedMesh));
            foreach (var mesh in meshes.Where(m => m).Distinct())
            {
                MeshLodUtility.GenerateMeshLods(mesh);
                float whole = Surface(mesh, 0);
                int good = 0;
                while (good + 1 < mesh.lodCount && Surface(mesh, good + 1) >= whole * Keep) good++;
                if (good + 1 < mesh.lodCount) MeshLodUtility.GenerateMeshLods(mesh, good);
            }
        }

        static float Surface(Mesh mesh, int lod)
        {
            var at = mesh.vertices;
            float area = 0;
            for (int s = 0; s < mesh.subMeshCount; s++)
            {
                var t = mesh.GetIndices(s, lod);
                for (int i = 0; i + 2 < t.Length; i += 3) area += Vector3.Cross(at[t[i + 1]] - at[t[i]], at[t[i + 2]] - at[t[i]]).magnitude;
            }
            return area;
        }
    }
}

namespace Yol.EditorTools
{
    /// The painted ground: many pictures with the same settings, so they are set when a picture comes in.
    class GroundPictures : AssetPostprocessor
    {
        public override uint GetVersion() => 1;

        void OnPreprocessTexture()
        {
            if (!assetPath.StartsWith("Assets/Game/Resources/World/")) return;
            var t = (TextureImporter)assetImporter;
            t.anisoLevel = 4;
            t.wrapMode = TextureWrapMode.Clamp;
            t.alphaSource = TextureImporterAlphaSource.FromInput;
            t.textureCompression = TextureImporterCompression.CompressedHQ;
        }
    }
}
