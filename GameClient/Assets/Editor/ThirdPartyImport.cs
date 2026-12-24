#if UNITY_EDITOR
using UnityEditor;

namespace GameClient.EditorTools
{
    /// <summary>
    /// Hazır CC0 modellerin içe aktarma ayarları (Assets/Resources/ThirdParty/...):
    /// KayKit karakterleri ve animasyonları "Legacy" animasyonla (çalışma anında Animation bileşeniyle oynatılır, Animator Controller gerekmez);
    /// Kenney yapı parçaları animasyonsuz. Oyun kuralı etkilenmez.
    /// </summary>
    public sealed class ThirdPartyImport : AssetPostprocessor
    {
        private void OnPreprocessModel()
        {
            if (!assetPath.Contains("/ThirdParty/")) return;
            var mi = (ModelImporter)assetImporter;
            bool kayChar = assetPath.Contains("/KayKit/Characters/");
            bool kayAnim = assetPath.Contains("/KayKit/Animations/");
            bool quat = assetPath.Contains("/Quaternius/"); // at ve ejderha: model + kendi animasyonları tek dosyada
            if (kayChar || kayAnim || quat)
            {
                mi.animationType = ModelImporterAnimationType.Legacy;
                mi.importAnimation = kayAnim || quat;
                mi.generateAnimations = ModelImporterGenerateAnimations.GenerateAnimations;
            }
            else
            {
                mi.animationType = ModelImporterAnimationType.None;
                mi.importAnimation = false;
            }
            mi.importCameras = false;
            mi.importLights = false;
            mi.isReadable = false;
            if (assetPath.Contains("/KayKit/Medieval/")) mi.materialImportMode = ModelImporterMaterialImportMode.None; // malzemeyi MedievalArt verir (pal_*.png)
            mi.importTangents = ModelImporterTangents.None; // tanjantı dış çizgi kullanıyor (OnPostprocessModel)
        }

        private void OnPreprocessTexture() // çatı renk paletleri: küçük, sıkıştırmasız, mipmap'siz
        {
            if (!assetPath.Contains("/KayKit/Medieval/pal_")) return;
            var ti = (TextureImporter)assetImporter;
            ti.mipmapEnabled = false;
            ti.wrapMode = UnityEngine.TextureWrapMode.Clamp;
            ti.textureCompression = TextureImporterCompression.Uncompressed;
        }

        private void OnPostprocessModel(UnityEngine.GameObject g)
        {
            if (!assetPath.Contains("/ThirdParty/") || assetPath.Contains("/KayKit/Animations/")) return;
            foreach (var f in g.GetComponentsInChildren<UnityEngine.MeshFilter>(true)) if (f.sharedMesh != null) ToonMesh.Smooth(f.sharedMesh);
            foreach (var r in g.GetComponentsInChildren<UnityEngine.SkinnedMeshRenderer>(true)) if (r.sharedMesh != null) ToonMesh.Smooth(r.sharedMesh);
        }

        public override uint GetVersion() => 2; // ayar değişince modeller yeniden içe aktarılsın
    }
}
#endif
