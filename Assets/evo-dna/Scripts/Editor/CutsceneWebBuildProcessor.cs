using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEngine;
using UnityEngine.Video;
using EvoDNA.Systems;

namespace EvoDNA.EditorTools
{
    /// <summary>
    /// Khi build bản web (WebGL): tự đưa 2 video trong EvoDNA_CutsceneLibrary vào StreamingAssets của bản build,
    /// vì trình duyệt không phát được VideoClip. Không tạo thêm file trong project; đổi video thì build lại là có.
    /// </summary>
    public class CutsceneWebBuildProcessor : BuildPlayerProcessor
    {
        private const string LibraryPath = "Assets/evo-dna/Resources/EvoDNA_CutsceneLibrary.asset";

        public override void PrepareForBuild(BuildPlayerContext context)
        {
            if (context.BuildPlayerOptions.target != BuildTarget.WebGL) return;

            CutsceneLibrary library = AssetDatabase.LoadAssetAtPath<CutsceneLibrary>(LibraryPath);
            if (library == null)
            {
                Debug.LogWarning($"[CutsceneWebBuildProcessor] Không tìm thấy {LibraryPath}, bản web sẽ không có cutscene.");
                return;
            }

            AddVideo(context, library.introCutscene, IntroCutsceneController.WebIntroFileName);
            AddVideo(context, library.endingCutscene, IntroCutsceneController.WebEndingFileName);
        }

        private static void AddVideo(BuildPlayerContext context, VideoClip clip, string fileName)
        {
            if (clip == null) return;
            string source = Path.GetFullPath(AssetDatabase.GetAssetPath(clip));
            context.AddAdditionalPathToStreamingAssets(source, IntroCutsceneController.WebVideoFolder + "/" + fileName);
        }
    }
}
