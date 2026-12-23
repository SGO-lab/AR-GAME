mergeInto(LibraryManager.library, {
    WebAR_StartSession: function (callbackObjectPtr) {
        var objName = UTF8ToString(callbackObjectPtr);
        if (window.WebARBridge && typeof window.WebARBridge.startSession === "function") {
            window.WebARBridge.startSession(objName);
        } else if (window.unityInstance) {
            window.unityInstance.SendMessage(objName, "OnWebARSessionError", "WebARBridge is missing from WebGL template.");
        }
    },

    WebAR_GetOrientation: function (outFloatPtr) {
        var idx = outFloatPtr >> 2;
        if (window.WebARBridge && window.WebARBridge.hasGyro) {
            HEAPF32[idx] = window.WebARBridge.alpha;
            HEAPF32[idx + 1] = window.WebARBridge.beta;
            HEAPF32[idx + 2] = window.WebARBridge.gamma;
            HEAPF32[idx + 3] = window.WebARBridge.screenAngle;
            return 1;
        }
        HEAPF32[idx] = 0;
        HEAPF32[idx + 1] = 0;
        HEAPF32[idx + 2] = 0;
        HEAPF32[idx + 3] = 0;
        return 0;
    },

    WebAR_GetQRAnchor: function (outFloatPtr) {
        var idx = outFloatPtr >> 2;
        var a = window.WebARBridge && window.WebARBridge.qrAnchor;
        if (a && a.valid) {
            HEAPF32[idx] = a.u;
            HEAPF32[idx + 1] = a.v;
            HEAPF32[idx + 2] = a.sizeFraction;
            HEAPF32[idx + 3] = a.rollDeg;
            HEAPF32[idx + 4] = a.timestampSec;
            var c = a.cornersUV;
            if (c && c.length >= 8) {
                for (var i = 0; i < 8; i++) {
                    HEAPF32[idx + 5 + i] = c[i];
                }
            } else {
                for (var j = 0; j < 8; j++) {
                    HEAPF32[idx + 5 + j] = 0;
                }
            }
            return 1;
        }
        for (var k = 0; k < 13; k++) {
            HEAPF32[idx + k] = 0;
        }
        return 0;
    }
});
