mergeInto(LibraryManager.library, {
    AlloyStorageIsWeChat: function () {
        return typeof wx !== 'undefined'
            && typeof wx.getStorageSync === 'function'
            && typeof wx.getStorageInfoSync === 'function'
            && typeof wx.setStorageSync === 'function'
            && typeof wx.removeStorageSync === 'function' ? 1 : 0;
    },

    AlloyStorageRead: function (keyPointer, outputPointer, lengthPointer) {
        HEAPU32[outputPointer >> 2] = 0;
        HEAP32[lengthPointer >> 2] = 0;
        try {
            var key = UTF8ToString(keyPointer);
            var content = wx.getStorageSync(key);
            // 微信读取不存在的键时也返回空字符串，借助键列表区分已保存的空文本。
            if (content === '' && wx.getStorageInfoSync().keys.indexOf(key) < 0) {
                return 0;
            }
            if (typeof content !== 'string') {
                return -1;
            }

            var payload = JSON.stringify({ Text: content });
            var length = lengthBytesUTF8(payload);
            var pointer = _malloc(length + 1);
            if (!pointer) {
                return -1;
            }
            stringToUTF8(payload, pointer, length + 1);
            HEAPU32[outputPointer >> 2] = pointer;
            HEAP32[lengthPointer >> 2] = length;
            return 1;
        } catch (error) {
            console.error('[AlloyStorage] 读取微信存档失败。', error);
            return -1;
        }
    },

    AlloyStorageWrite: function (keyPointer, payloadPointer) {
        try {
            var key = UTF8ToString(keyPointer);
            var content = JSON.parse(UTF8ToString(payloadPointer)).Text;
            wx.setStorageSync(key, content);
            return 1;
        } catch (error) {
            console.error('[AlloyStorage] 写入微信存档失败。', error);
            return -1;
        }
    },

    AlloyStorageDelete: function (keyPointer) {
        try {
            wx.removeStorageSync(UTF8ToString(keyPointer));
            return 1;
        } catch (error) {
            console.error('[AlloyStorage] 删除微信存档失败。', error);
            return -1;
        }
    },

    AlloyStorageFree: function (pointer) {
        _free(pointer);
    }
});
