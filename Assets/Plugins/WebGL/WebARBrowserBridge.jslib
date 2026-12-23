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
    }
});
