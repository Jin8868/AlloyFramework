mergeInto(LibraryManager.library, {
    $AlloyAds: {
        active: null,
        cached: null,
        banner: null,
        result: -1,

        supports: function (method) {
            return typeof wx !== 'undefined' && typeof wx[method] === 'function';
        },

        release: function (entry) {
            if (!entry) return;
            var ad = entry.ad;
            // 解除当前实例的监听，迟到的 Promise 回调也会检查实例归属。
            try { if (ad.offLoad && entry.loaded) ad.offLoad(entry.loaded); } catch (error) { }
            try { if (ad.offError && entry.failed) ad.offError(entry.failed); } catch (error) { }
            try { if (ad.offClose && entry.closed) ad.offClose(entry.closed); } catch (error) { }
            try { if (ad.offResize && entry.resized) ad.offResize(entry.resized); } catch (error) { }
            try { if (ad.destroy) ad.destroy(); } catch (error) { }
        },

        clearCache: function () {
            var entry = AlloyAds.cached;
            AlloyAds.cached = null;
            AlloyAds.release(entry);
        },

        createFullscreen: function (id, rewarded) {
            var ad = rewarded
                ? wx.createRewardedVideoAd({ adUnitId: id, multiton: true })
                : wx.createInterstitialAd({ adUnitId: id });
            var entry = { id: id, rewarded: rewarded, ad: ad, ready: false, opening: false };
            entry.loaded = function () {
                if (entry.opening) return;
                if (AlloyAds.active === entry) AlloyAds.showFullscreen(entry);
                else if (AlloyAds.cached === entry) entry.ready = true;
            };
            entry.failed = function () {
                if (AlloyAds.active === entry) AlloyAds.endFullscreen(entry, -1, false);
                else if (AlloyAds.cached === entry) AlloyAds.clearCache();
            };
            entry.closed = function (event) {
                if (AlloyAds.active !== entry || !entry.opening) return;
                var completed = !rewarded || (event && event.isEnded === true);
                AlloyAds.endFullscreen(entry, completed ? 4 : -1, rewarded);
            };
            return entry;
        },

        listenFullscreen: function (entry) {
            // 激励广告的 load Promise 标识本次加载，插屏也兼容只提供 onLoad 的平台版本。
            entry.ad.onError(entry.failed);
            entry.ad.onClose(entry.closed);
            if (!entry.rewarded && entry.ad.onLoad) entry.ad.onLoad(entry.loaded);
        },

        loadFullscreen: function (entry) {
            try {
                if (entry.ad.load) {
                    Promise.resolve(entry.ad.load()).then(entry.loaded, entry.failed);
                } else if (entry.rewarded || !entry.ad.onLoad) {
                    entry.failed();
                }
            } catch (error) {
                entry.failed();
            }
        },

        showFullscreen: function (entry) {
            entry.opening = true;
            try {
                Promise.resolve(entry.ad.show()).then(function () {
                    if (AlloyAds.active === entry) AlloyAds.result = 3;
                }, entry.failed);
            } catch (error) {
                entry.failed();
            }
        },

        startFullscreen: function (id, rewarded) {
            var ads = AlloyAds;
            var method = rewarded ? 'createRewardedVideoAd' : 'createInterstitialAd';
            if (!id || ads.active || !ads.supports(method)) return -1;

            try {
                if (rewarded && ads.cached && ads.cached.id === id) {
                    var cached = ads.cached;
                    ads.cached = null;
                    ads.active = cached;
                    ads.result = cached.ready ? 2 : 1;
                    if (cached.ready) ads.showFullscreen(cached);
                } else {
                    if (rewarded) ads.clearCache();
                    ads.active = ads.createFullscreen(id, rewarded);
                    ads.result = 1;
                    ads.listenFullscreen(ads.active);
                    if (ads.active) ads.loadFullscreen(ads.active);
                }
                return ads.result;
            } catch (error) {
                ads.cancelFullscreen();
                return -1;
            }
        },

        endFullscreen: function (entry, result, refill) {
            var ads = AlloyAds;
            if (ads.active !== entry) return;

            ads.active = null;
            ads.result = result;
            ads.release(entry);
            if (!refill) return;

            // 已播放实例立即销毁，预加载用新实例，避免旧实例关闭事件串到下一次请求。
            ads.clearCache();
            try {
                ads.cached = ads.createFullscreen(entry.id, true);
                ads.listenFullscreen(ads.cached);
                if (ads.cached) ads.loadFullscreen(ads.cached);
            } catch (error) {
                ads.clearCache();
            }
        },

        cancelFullscreen: function () {
            var ads = AlloyAds;
            var entry = ads.active;
            ads.active = null;
            ads.result = -1;
            ads.release(entry);
        },

        windowInfo: function () {
            return wx.getWindowInfo ? wx.getWindowInfo() : wx.getSystemInfoSync();
        },

        positionBanner: function (entry) {
            if (AlloyAds.banner !== entry) return;
            try {
                var info = AlloyAds.windowInfo();
                var style = entry.ad.style;
                var width = Math.min(info.windowWidth, 360);
                if (style.width !== width) {
                    entry.width = 0;
                    entry.height = 0;
                    style.width = width;
                }
                var bottom = info.safeArea ? Math.min(info.safeArea.bottom, info.windowHeight) : info.windowHeight;
                var measuredWidth = entry.width || style.realWidth || width;
                var height = entry.height || style.realHeight || 0;
                style.left = Math.max(0, (info.windowWidth - measuredWidth) / 2);
                style.top = entry.visible && height ? Math.max(0, bottom - height) : info.windowHeight;
            } catch (error) {
                AlloyAds.clearBanner();
            }
        },

        resizeBanner: function () {
            var entry = AlloyAds.banner;
            if (entry) AlloyAds.positionBanner(entry);
        },

        clearBanner: function () {
            var entry = AlloyAds.banner;
            if (!entry) return;

            AlloyAds.banner = null;
            entry.visible = false;
            try {
                if (entry.watchingWindow) wx.offWindowResize(AlloyAds.resizeBanner);
            } catch (error) { }
            AlloyAds.hideBanner(entry);
            AlloyAds.release(entry);
        },

        hideBanner: function (entry) {
            try {
                Promise.resolve(entry.ad.hide()).catch(function () { });
            } catch (error) { }
        },

        createBanner: function (id) {
            var info = AlloyAds.windowInfo();
            var ad = wx.createBannerAd({
                adUnitId: id,
                style: { left: 0, top: info.windowHeight, width: Math.min(info.windowWidth, 360) }
            });
            var entry = { id: id, ad: ad, visible: false, width: 0, height: 0, watchingWindow: false };
            AlloyAds.banner = entry;
            entry.failed = function () {
                if (AlloyAds.banner === entry) AlloyAds.clearBanner();
            };
            entry.loaded = function () { AlloyAds.positionBanner(entry); };
            entry.resized = function (size) {
                entry.width = size.width;
                entry.height = size.height;
                AlloyAds.positionBanner(entry);
            };
            ad.onError(entry.failed);
            if (ad.onLoad) ad.onLoad(entry.loaded);
            if (ad.onResize) ad.onResize(entry.resized);
            if (wx.onWindowResize && wx.offWindowResize) {
                wx.onWindowResize(AlloyAds.resizeBanner);
                entry.watchingWindow = true;
            }
        },

        setBanner: function (id, visible) {
            var ads = AlloyAds;
            if (ads.banner && ads.banner.id !== id) ads.clearBanner();
            if (!id || !ads.supports('createBannerAd')) return;

            try {
                if (visible && !ads.banner) ads.createBanner(id);
                var entry = ads.banner;
                if (!entry || entry.visible === visible) return;

                entry.visible = visible;
                ads.positionBanner(entry);
                if (ads.banner !== entry) return;
                if (!visible) {
                    ads.hideBanner(entry);
                    return;
                }
                Promise.resolve(entry.ad.show()).then(function () {
                    if (ads.banner !== entry || !entry.visible) ads.hideBanner(entry);
                    else ads.positionBanner(entry);
                }, entry.failed);
            } catch (error) {
                ads.clearBanner();
            }
        }
    },

    AlloyAdStartFullscreen__deps: ['$AlloyAds'],
    AlloyAdStartFullscreen: function (id, rewarded) {
        return AlloyAds.startFullscreen(UTF8ToString(id), !!rewarded);
    },

    AlloyAdReadFullscreenStatus__deps: ['$AlloyAds'],
    AlloyAdReadFullscreenStatus: function () {
        return AlloyAds.result;
    },

    AlloyAdCancelFullscreen__deps: ['$AlloyAds'],
    AlloyAdCancelFullscreen: function () {
        AlloyAds.cancelFullscreen();
    },

    AlloyAdSetBanner__deps: ['$AlloyAds'],
    AlloyAdSetBanner: function (id, visible) {
        AlloyAds.setBanner(UTF8ToString(id), !!visible);
    },

    AlloyAdReset__deps: ['$AlloyAds'],
    AlloyAdReset: function () {
        AlloyAds.cancelFullscreen();
        AlloyAds.clearCache();
        AlloyAds.clearBanner();
    }
});
