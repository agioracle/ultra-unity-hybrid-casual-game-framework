// WX.CallJSFunctionWithReturn JSON-encodes the result. Keep exceptions on the JS side.
// The SDK's StorageSetStringSync queues asynchronous writes behind a memory cache.
if (typeof GameGlobal !== 'undefined' && typeof wx !== 'undefined') {
    GameGlobal['HcgfWeChatStorage'] = {
        'read': function (key) {
            try {
                var value = wx.getStorageSync(key);
                if (value === '') return 0;
                return typeof value === 'string' ? value : -1;
            } catch (error) { return -1; }
        },
        'write': function (key, value) {
            try {
                wx.setStorageSync(key, value);
                return 1;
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
