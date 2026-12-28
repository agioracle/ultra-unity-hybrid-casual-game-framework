// WX.CallJSFunctionWithReturn JSON-encodes the result. Keep exceptions on the JS side.
// The SDK's StorageSetStringSync queues asynchronous writes behind a memory cache.
if (typeof GameGlobal !== 'undefined' && typeof wx !== 'undefined') {
    GameGlobal['HcgfWeChatStorage'] = {
        'read': function (key) {
            try {
                var value = wx.getStorageSync(key);
                if (value === '') return 0;
                // An empty queue is a committed frame. wx also returns '' for a missing key.
                if (value === '~') return '';
                return typeof value === 'string' ? value : -1;
            } catch (error) { return -1; }
        },
        'writeVerified': function (key, value) {
            try {
                // '~' cannot collide with any nonempty Base64 frame.
                var stored = value === '' ? '~' : value;
                wx.setStorageSync(key, stored);
                return wx.getStorageSync(key) === stored ? 1 : -1;
            } catch (error) { return -1; }
        },
        'remove': function (key) {
            try {
                wx.removeStorageSync(key);
                return wx.getStorageSync(key) === '' ? 1 : -1;
            } catch (error) { return -1; }
        }
    };
}
