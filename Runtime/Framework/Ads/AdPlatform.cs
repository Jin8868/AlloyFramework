using System.Runtime.InteropServices;

namespace AlloyFramework.Ads
{
    internal enum EAdStatus
    {
        Failed = -1,
        Loading = 1,
        OpeningCached = 2,
        Showing = 3,
        Completed = 4
    }

    /// <summary>隔离原生桥接和开发模拟的编译条件。</summary>
    internal static class AdPlatform
    {
        internal static bool IsSimulation
        {
            get
            {
#if UNITY_EDITOR || (DEVELOPMENT_BUILD && (UNITY_ANDROID || UNITY_STANDALONE))
                return true;
#else
                return false;
#endif
            }
        }

        internal static EAdStatus StartInterstitial(string id)
        {
#if (UNITY_WEBGL || UNITY_WEIXINMINIGAME) && !UNITY_EDITOR
            return (EAdStatus)AlloyAdStartFullscreen(id, 0);
#else
            return EAdStatus.Failed;
#endif
        }

        internal static EAdStatus StartRewardedVideo(string id)
        {
#if (UNITY_WEBGL || UNITY_WEIXINMINIGAME) && !UNITY_EDITOR
            return (EAdStatus)AlloyAdStartFullscreen(id, 1);
#else
            return EAdStatus.Failed;
#endif
        }

        internal static EAdStatus ReadFullscreenStatus()
        {
#if (UNITY_WEBGL || UNITY_WEIXINMINIGAME) && !UNITY_EDITOR
            return (EAdStatus)AlloyAdReadFullscreenStatus();
#else
            return EAdStatus.Failed;
#endif
        }

        internal static void SetBanner(string id, bool visible)
        {
#if (UNITY_WEBGL || UNITY_WEIXINMINIGAME) && !UNITY_EDITOR
            AlloyAdSetBanner(id ?? string.Empty, visible ? 1 : 0);
#endif
        }

        internal static void CancelFullscreen()
        {
#if (UNITY_WEBGL || UNITY_WEIXINMINIGAME) && !UNITY_EDITOR
            AlloyAdCancelFullscreen();
#endif
        }

        internal static void Reset()
        {
#if (UNITY_WEBGL || UNITY_WEIXINMINIGAME) && !UNITY_EDITOR
            AlloyAdReset();
#endif
        }

#if (UNITY_WEBGL || UNITY_WEIXINMINIGAME) && !UNITY_EDITOR
        [DllImport("__Internal")]
        private static extern int AlloyAdStartFullscreen(string id, int rewarded);

        [DllImport("__Internal")]
        private static extern int AlloyAdReadFullscreenStatus();

        [DllImport("__Internal")]
        private static extern void AlloyAdSetBanner(string id, int visible);

        [DllImport("__Internal")]
        private static extern void AlloyAdCancelFullscreen();

        [DllImport("__Internal")]
        private static extern void AlloyAdReset();
#endif
    }
}
