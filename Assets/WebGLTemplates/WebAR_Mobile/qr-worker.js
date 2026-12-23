/* Off-main-thread QR detector worker (prevents jsQR from freezing Unity WebGL frames) */
importScripts("https://cdn.jsdelivr.net/npm/jsqr@1.4.0/dist/jsQR.min.js");

self.onmessage = function (e) {
  var data = e.data;
  if (!data || !data.buffer || !data.width || !data.height) {
    self.postMessage({ found: false });
    return;
  }

  try {
    var pixels = new Uint8ClampedArray(data.buffer);
    var code = self.jsQR(pixels, data.width, data.height, { inversionAttempts: "dontInvert" });
    if (code && code.location) {
      var loc = code.location;
      self.postMessage({
        found: true,
        width: data.width,
        height: data.height,
        corners: [
          loc.topLeftCorner,
          loc.topRightCorner,
          loc.bottomRightCorner,
          loc.bottomLeftCorner
        ]
      });
    } else {
      self.postMessage({ found: false });
    }
  } catch (_) {
    self.postMessage({ found: false });
  }
};
