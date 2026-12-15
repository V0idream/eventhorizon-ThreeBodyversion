using UnityEngine;

namespace Services.Audio
{
    // Only install alongside battle MusicPlayer's two optional callbacks.
    // SubsystemRegistration reset happens first; BeforeSceneLoad precedes DI Awake/Initialize.
    internal static class StoryScoreMixBridge
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Install()
        {
            MusicPlayer.BackgroundGain = () => StoryScore.BackgroundGain;
            MusicPlayer.SettingsObserver = StoryScore.ReadSettings;
        }
    }
}
