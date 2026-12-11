using UniGLTF;
using UnityEngine;
#if UNITY_2020_2_OR_NEWER
using UnityEditor.AssetImporters;
#else
using UnityEditor.Experimental.AssetImporters;
#endif


namespace UniVRM10
{
    [ScriptedImporter(1, "vrm")]
    public class VrmScriptedImporter : ScriptedImporter
    {
        [SerializeField]
        public bool MigrateToVrm1 = true;

        [SerializeField]
        public ImporterRenderPipelineTypes RenderPipeline = default;

        // Material descriptors resolve these shaders by name during a clean import.
        static string[] GatherDependenciesFromSourceFile(string path) => new[]
        {
            "Packages/com.vrmc.vrm/MToon10/Shaders/vrmc_materials_mtoon.shader",
            "Packages/com.vrmc.gltf/UniUnlit/Shaders/UniUnlit.shader"
        };

        public override void OnImportAsset(AssetImportContext ctx)
        {
            VrmScriptedImporterImpl.Import(this, ctx, MigrateToVrm1, RenderPipeline);
        }
    }
}
