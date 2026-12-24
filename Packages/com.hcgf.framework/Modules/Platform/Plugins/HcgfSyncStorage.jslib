mergeInto(LibraryManager.library, {
    HcgfStorageCall: function (hostKind, operation, keyPointer, valuePointer) {
        var result;
        try {
            var host = hostKind === 0 && typeof wx !== 'undefined' ? wx : (hostKind === 1 && typeof tt !== 'undefined' ? tt : null);
            if (!host || !host.getStorageInfoSync || !host.getStorageSync || !host.setStorageSync || !host.removeStorageSync) {
                result = { status: -1 };
            } else if (operation === 5) {
                var qInfo = host.getStorageInfoSync();
                if (!qInfo || typeof qInfo.limitSize !== 'number' || typeof qInfo.currentSize !== 'number') {
                    result = { status: -1 };
                } else {
                    var remBytes = Math.max(0, (qInfo.limitSize - qInfo.currentSize) * 1024);
                    result = { status: 0, value: String(remBytes) };
                }
            } else {
                var key = UTF8ToString(keyPointer);
                if (operation === 0 || operation === 4) {
                    var info = host.getStorageInfoSync();
                    if (!info || !Array.isArray(info.keys)) throw new Error('Storage key inventory unavailable');
                    if (info.keys.indexOf(key) < 0) result = { status: 1 };
                    else if (operation === 4) result = { status: 0 };
                    else {
                        var stored = host.getStorageSync(key);
                        if (typeof stored !== 'string') throw new Error('Stored record is not a string');
                        result = { status: 0, value: stored };
                    }
                } else if (operation === 1) {
                    host.setStorageSync(key, UTF8ToString(valuePointer));
                    result = { status: 0 };
                } else if (operation === 2) {
                    host.removeStorageSync(key);
                    result = { status: 0 };
                } else {
                    result = { status: -1 };
                }
            }
        } catch (error) {
            // Never coerce host storage errors into empty defaults or successful writes.
            result = { status: -2 };
        }
        var json = JSON.stringify(result);
        var size = lengthBytesUTF8(json) + 1;
        var buffer = _malloc(size);
        stringToUTF8(json, buffer, size);
        return buffer;
    },

    HcgfFree: function (ptr) {
        if (ptr) {
            _free(ptr);
        }
    }
});
