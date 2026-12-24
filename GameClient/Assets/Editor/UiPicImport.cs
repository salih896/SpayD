using UnityEditor;

// Resources/Ui altındaki simge ve karolar: sıkıştırma yok; küçük çizilince pürüzsüz kalsın diye mipmap var.
public sealed class UiPicImport : AssetPostprocessor
{
    private void OnPreprocessTexture()
    {
        if (!assetPath.Replace('\\', '/').Contains("Resources/Ui/")) return;
        var ti = (TextureImporter)assetImporter;
        ti.textureType = TextureImporterType.Default;
        ti.alphaIsTransparency = true;
        ti.mipmapEnabled = true;
        ti.filterMode = UnityEngine.FilterMode.Trilinear;
        ti.wrapMode = UnityEngine.TextureWrapMode.Clamp;
        ti.textureCompression = TextureImporterCompression.Uncompressed;
        ti.npotScale = TextureImporterNPOTScale.None;
    }
}
