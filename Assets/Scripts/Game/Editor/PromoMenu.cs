using ResortEmpire.Game.Promo;
using UnityEditor;
using UnityEditor.SceneManagement;

namespace ResortEmpire.Game.EditorTools
{
    // CAM-154: Resort Empire > Record Promo Video plays the game scene and records the 30-second promo (PromoRecorder).
    // The player's save and settings are left as they were. Afterwards Tools/Promo/encode-promo.sh makes the videos.
    [InitializeOnLoad]
    public static class PromoMenu
    {
        const string Pending = "ResortEmpire.RecordPromo";
        const string GameScene = "Assets/Scenes/GameScene.unity";

        static PromoMenu()
        {
            EditorApplication.playModeStateChanged += state =>
            {
                if (state != PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool(Pending, false)) return;
                SessionState.SetBool(Pending, false);
                PromoRecorder.Begin();
            };
        }

        [MenuItem("Resort Empire/Record Promo Video (30 s)")]
        static void Record()
        {
            if (EditorApplication.isPlaying)
            {
                PromoRecorder.Begin();
                return;
            }
            if (EditorSceneManager.GetActiveScene().path != GameScene)
            {
                if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
                EditorSceneManager.OpenScene(GameScene);
            }
            PromoRecorder.RememberDeviceKeys();
            SessionState.SetBool(Pending, true);
            EditorApplication.isPlaying = true;
        }
    }
}
