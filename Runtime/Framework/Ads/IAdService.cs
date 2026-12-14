using System;

namespace AlloyFramework.Ads
{
    /// <summary>提供小游戏广告入口。请在 Unity 主线程调用。</summary>
    public interface IAdService : IFrameworkSystem
    {
        /// <summary>展示指定广告位的插屏广告。</summary>
        /// <param name="id">平台广告单元标识。</param>
        void ShowInterstitial(string id);

        /// <summary>展示指定广告位的横幅广告，空标识用于隐藏当前横幅。</summary>
        /// <param name="id">平台广告单元标识。</param>
        void ShowBanner(string id);

        /// <summary>展示激励视频，并在本次请求结束时回调一次完整观看结果。</summary>
        /// <param name="id">平台广告单元标识。</param>
        /// <param name="callback">完整观看时返回 true，取消或失败时返回 false。</param>
        void ShowRewardedVideo(string id, Action<bool> callback);

        /// <summary>按激励视频时长档位展示默认配置的激励视频广告。</summary>
        /// <param name="duration">激励视频时长档位。</param>
        /// <param name="callback">完整观看时返回 true，取消或失败时返回 false。</param>
        void ShowRewardedVideo(ERewardVideoDuration duration, Action<bool> callback);
    }
}
