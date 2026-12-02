using UnityEditor;
using UnityEngine;

namespace BianHe.EditorTools
{
    /// <summary>
    /// Food and seasoning art (Resources/Food), the baked 三渲二 food images (Resources/Food3D) and the
    /// kitchen backdrop layers (Resources/UI) import as UI sprites.
    /// </summary>
    public class FoodSpritePostprocessor : AssetPostprocessor
    {
        void OnPreprocessTexture()
        {
            if (assetPath.StartsWith("Assets/Resources/Characters/"))   // the paper figures' pieces: sprites made at run time (PaperPuppet)
            {
                var c = (TextureImporter)assetImporter;
                c.textureType = TextureImporterType.Default;
                c.npotScale = TextureImporterNPOTScale.None;            // their own size: the joints are in their pixels
                c.sRGBTexture = true;
                c.alphaIsTransparency = false;                          // the colours already run on under the clear (char_puppet.py)
                c.mipmapEnabled = true;
                c.wrapMode = TextureWrapMode.Clamp;
                c.filterMode = FilterMode.Trilinear;
                c.maxTextureSize = 2048;
                c.textureCompression = TextureImporterCompression.Uncompressed;
                return;
            }
            if (assetPath.StartsWith("Assets/Resources/Map/"))   // 《清明上河图》 in tiles (Unity/Tools/map_tiles.py): the scroll map
            {
                var m = (TextureImporter)assetImporter;
                m.textureType = TextureImporterType.Default;
                m.npotScale = TextureImporterNPOTScale.None;            // 2048 × 1800 each, as cut
                m.mipmapEnabled = true;                                 // (the scroll is mostly seen smaller than its pixels)
                m.wrapMode = TextureWrapMode.Clamp;
                m.filterMode = FilterMode.Trilinear;
                m.maxTextureSize = 2048;
                m.textureCompression = TextureImporterCompression.Compressed;
                return;
            }
            if (assetPath.StartsWith("Assets/Art/Textures/"))   // painted patches for WatercolorLit: tile mirrored
            {
                var t = (TextureImporter)assetImporter;
                t.textureType = TextureImporterType.Default;
                // the meat's detail textures (food_textures.py) are seamless data, R pattern and G height:
                // repeated, linear, and kept as uncompressed RG so the bump has no block steps
                bool detail = System.IO.Path.GetFileName(assetPath).StartsWith("food_");
                t.wrapMode = detail ? TextureWrapMode.Repeat : TextureWrapMode.Mirror;
                t.sRGBTexture = !detail && !assetPath.EndsWith("wc_noise.png");
                t.mipmapEnabled = true;
                t.maxTextureSize = detail ? 512 : 1024;
                if (detail)
                {
                    t.filterMode = FilterMode.Trilinear;
                    foreach (var platform in new[] { "Standalone", "Android", "iPhone", "WebGL" })
                        t.SetPlatformTextureSettings(new TextureImporterPlatformSettings
                        {
                            name = platform, overridden = true, maxTextureSize = 512, format = TextureImporterFormat.RG16,
                        });
                }
                return;
            }
            if (assetPath.StartsWith("Assets/Resources/UI/Portraits/") || assetPath.StartsWith("Assets/Resources/UI/Crowd/"))   // the argument's 立绘
                                                          // (Unity/Tools/portraits.py: 1400 square) and its onlookers (crowd.py),
            {                                                             // shown at 980 or so: their own size, smoothly taken down
                var p = (TextureImporter)assetImporter;
                p.textureType = TextureImporterType.Default;
                p.npotScale = TextureImporterNPOTScale.None;
                p.alphaIsTransparency = true;
                p.mipmapEnabled = true;
                p.wrapMode = TextureWrapMode.Clamp;
                p.filterMode = FilterMode.Trilinear;
                p.maxTextureSize = 2048;
                p.textureCompression = TextureImporterCompression.CompressedHQ;
                return;
            }
            bool food = assetPath.StartsWith("Assets/Resources/Food/") || assetPath.StartsWith("Assets/Resources/Food3D/");
            bool ui = assetPath.StartsWith("Assets/Resources/UI/");
            if (!food && !ui) return;
            var ti = (TextureImporter)assetImporter;
            ti.textureType = TextureImporterType.Sprite;
            ti.spriteImportMode = SpriteImportMode.Single;
            ti.alphaIsTransparency = true;
            ti.mipmapEnabled = false;
            ti.maxTextureSize = ui ? 2048 : 512;
            ti.textureCompression = TextureImporterCompression.CompressedHQ;
        }
    }
}
