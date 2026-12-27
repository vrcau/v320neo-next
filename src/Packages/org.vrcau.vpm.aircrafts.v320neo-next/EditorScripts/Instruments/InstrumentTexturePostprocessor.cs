using System;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace VAU.V320NeoNext.Editor.Instruments
{
    /// <summary>
    /// Enforces instrument texture import contracts from sibling *_import_manifest.json files.
    /// Guarantees uncompressed RGBA32, sRGB, no mipmaps, Bilinear, NPOT None, exact WrapU/WrapV,
    /// and deterministic Multiple Sprite slicing for symbol atlases.
    /// </summary>
    public class InstrumentTexturePostprocessor : AssetPostprocessor
    {
        [Serializable]
        private class ManifestRoot
        {
            public string instrument;
            public int schemaVersion;
            public ManifestTexture[] textures;
        }

        [Serializable]
        private class ManifestTexture
        {
            public string file;
            public int width;
            public int height;
            public string textureType;
            public string format;
            public bool sRGB;
            public bool mipmap;
            public string filterMode;
            public string wrapU;
            public string wrapV;
            public ManifestSprite[] sprites;
        }

        [Serializable]
        private class ManifestSprite
        {
            public string name;
            public float x;
            public float y;
            public float w;
            public float h;
            public float pivotX;
            public float pivotY;
        }

        private void OnPreprocessTexture()
        {
            if (string.IsNullOrEmpty(assetPath)) return;
            if (!assetPath.EndsWith(".png", StringComparison.OrdinalIgnoreCase)) return;
            if (assetPath.IndexOf("/Instruments/", StringComparison.OrdinalIgnoreCase) < 0) return;

            ManifestTexture entry = FindManifestEntry(assetPath);
            if (entry == null) return;

            TextureImporter importer = assetImporter as TextureImporter;
            if (importer == null) return;

            ApplyManifestToImporter(importer, entry);
        }

        [MenuItem("V320neo/Instruments/Reimport All From Manifests")]
        public static void ReimportAllFromManifests()
        {
            string[] jsonGuids = AssetDatabase.FindAssets("import_manifest", new[] { "Packages/org.vrcau.vpm.aircrafts.v320neo-next/Aircraft/Scripts/Systems/Instruments" });
            int reimported = 0;

            for (int i = 0; i < jsonGuids.Length; i++)
            {
                string jsonAssetPath = AssetDatabase.GUIDToAssetPath(jsonGuids[i]);
                if (!jsonAssetPath.EndsWith("_import_manifest.json", StringComparison.OrdinalIgnoreCase)) continue;

                string fullJsonPath = Path.GetFullPath(jsonAssetPath);
                if (!File.Exists(fullJsonPath)) continue;

                ManifestRoot root = JsonUtility.FromJson<ManifestRoot>(File.ReadAllText(fullJsonPath));
                if (root == null || root.textures == null) continue;

                string folder = Path.GetDirectoryName(jsonAssetPath).Replace('\\', '/');
                for (int t = 0; t < root.textures.Length; t++)
                {
                    ManifestTexture entry = root.textures[t];
                    if (entry == null || string.IsNullOrEmpty(entry.file)) continue;

                    string texAssetPath = folder + "/" + entry.file;
                    TextureImporter importer = AssetImporter.GetAtPath(texAssetPath) as TextureImporter;
                    if (importer == null)
                    {
                        Debug.LogWarning("[InstrumentTexturePostprocessor] Missing texture asset for manifest entry: " + texAssetPath);
                        continue;
                    }

                    ApplyManifestToImporter(importer, entry);
                    importer.SaveAndReimport();
                    reimported++;
                }
            }

            Debug.Log("[InstrumentTexturePostprocessor] Reimported " + reimported + " instrument texture(s) from manifests.");
        }

        private static ManifestTexture FindManifestEntry(string textureAssetPath)
        {
            string fullTexPath = Path.GetFullPath(textureAssetPath);
            string dir = Path.GetDirectoryName(fullTexPath);
            if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) return null;

            string fileName = Path.GetFileName(fullTexPath);
            string[] manifests = Directory.GetFiles(dir, "*_import_manifest.json");
            for (int i = 0; i < manifests.Length; i++)
            {
                string json = File.ReadAllText(manifests[i]);
                ManifestRoot root = JsonUtility.FromJson<ManifestRoot>(json);
                if (root == null || root.textures == null) continue;

                for (int t = 0; t < root.textures.Length; t++)
                {
                    ManifestTexture entry = root.textures[t];
                    if (entry != null && string.Equals(entry.file, fileName, StringComparison.OrdinalIgnoreCase))
                    {
                        return entry;
                    }
                }
            }
            return null;
        }

        private static void ApplyManifestToImporter(TextureImporter importer, ManifestTexture entry)
        {
            bool isSpriteMultiple = string.Equals(entry.textureType, "SpriteMultiple", StringComparison.OrdinalIgnoreCase);

            importer.textureType = isSpriteMultiple ? TextureImporterType.Sprite : TextureImporterType.Default;
            importer.sRGBTexture = entry.sRGB;
            importer.mipmapEnabled = entry.mipmap;
            importer.npotScale = TextureImporterNPOTScale.None;
            importer.alphaIsTransparency = true;
            importer.isReadable = false;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.filterMode = ParseFilterMode(entry.filterMode);
            importer.wrapModeU = ParseWrapMode(entry.wrapU);
            importer.wrapModeV = ParseWrapMode(entry.wrapV);
            int maxDim = Mathf.Max(entry.width, entry.height);
            int targetMaxSize = Mathf.Clamp(Mathf.Max(2048, Mathf.NextPowerOfTwo(Mathf.Max(1, maxDim))), 2048, 8192);
            importer.maxTextureSize = targetMaxSize;

            TextureImporterPlatformSettings defaultPlatform = importer.GetDefaultPlatformTextureSettings();
            defaultPlatform.format = TextureImporterFormat.RGBA32;
            defaultPlatform.textureCompression = TextureImporterCompression.Uncompressed;
            defaultPlatform.maxTextureSize = targetMaxSize;
            importer.SetPlatformTextureSettings(defaultPlatform);

            if (isSpriteMultiple)
            {
                importer.spriteImportMode = SpriteImportMode.Multiple;
                importer.spritePixelsPerUnit = 1f;
                TextureImporterSettings tis = new TextureImporterSettings();
                importer.ReadTextureSettings(tis);
                tis.spriteMeshType = SpriteMeshType.FullRect;
                importer.SetTextureSettings(tis);

                if (entry.sprites != null && entry.sprites.Length > 0)
                {
                    SpriteMetaData[] metas = new SpriteMetaData[entry.sprites.Length];
                    for (int i = 0; i < entry.sprites.Length; i++)
                    {
                        ManifestSprite s = entry.sprites[i];
                        metas[i] = new SpriteMetaData
                        {
                            name = s.name,
                            rect = new Rect(s.x, s.y, s.w, s.h),
                            alignment = (int)SpriteAlignment.Custom,
                            pivot = new Vector2(s.pivotX, s.pivotY)
                        };
                    }

#pragma warning disable 0618
                    importer.spritesheet = metas;
#pragma warning restore 0618
                }
            }
        }

        private static FilterMode ParseFilterMode(string value)
        {
            if (string.Equals(value, "Point", StringComparison.OrdinalIgnoreCase)) return FilterMode.Point;
            if (string.Equals(value, "Trilinear", StringComparison.OrdinalIgnoreCase)) return FilterMode.Trilinear;
            return FilterMode.Bilinear;
        }

        private static TextureWrapMode ParseWrapMode(string value)
        {
            if (string.Equals(value, "Repeat", StringComparison.OrdinalIgnoreCase)) return TextureWrapMode.Repeat;
            if (string.Equals(value, "Mirror", StringComparison.OrdinalIgnoreCase)) return TextureWrapMode.Mirror;
            return TextureWrapMode.Clamp;
        }
    }
}
