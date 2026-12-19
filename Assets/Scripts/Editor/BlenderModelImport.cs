using UnityEditor;

namespace ForestCamp.EditorTools
{
    /// <summary>Import settings for the Blender models (Assets/Art/Monsters and Assets/Art/Props).</summary>
    public class BlenderModelImport : AssetPostprocessor
    {
        void OnPreprocessModel()
        {
            if (assetPath.StartsWith("Assets/Art/Characters/") || assetPath.StartsWith("Assets/Art/LocalOnly/"))
            {
                // Rigged, animated creatures: keep their skeleton and clips.
                var rigged = (ModelImporter)assetImporter;
                rigged.animationType = ModelImporterAnimationType.Generic;
                rigged.importAnimation = true;
                rigged.importCameras = false;
                rigged.importLights = false;
                return;
            }
            if (!assetPath.StartsWith("Assets/Art/")) return;
            var importer = (ModelImporter)assetImporter;
            importer.bakeAxisConversion = true;   // Blender Z-up -> Unity Y-up without a -90° root rotation
            importer.importAnimation = false;     // limbs are animated in code (MonsterAnimator)
            importer.animationType = ModelImporterAnimationType.None;
            importer.importCameras = false;
            importer.importLights = false;
            importer.addCollider = false;
        }

        void OnPreprocessAnimation()
        {
            // Creature clips loop (walk cycles).
            if (!assetPath.StartsWith("Assets/Art/Characters/") && !assetPath.StartsWith("Assets/Art/LocalOnly/")) return;
            var importer = (ModelImporter)assetImporter;
            var clips = importer.defaultClipAnimations;
            foreach (var c in clips) c.loopTime = true;
            importer.clipAnimations = clips;
        }

        void OnPreprocessTexture()
        {
            // Downloaded scenery: *_normal maps must be imported as normal maps.
            if (!assetPath.StartsWith("Assets/Art/Scenery/Textures/") || !assetPath.Contains("_normal")) return;
            var importer = (TextureImporter)assetImporter;
            importer.textureType = TextureImporterType.NormalMap;
        }
    }
}
