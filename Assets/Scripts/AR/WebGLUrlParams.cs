using System;
using System.Collections.Generic;
using UnityEngine;

namespace ARGame.WebAR
{
    /// <summary>
    /// Parses query parameters from <see cref="Application.absoluteURL"/> when the player is
    /// redirected into the browser game from a scanned QR code or web link (e.g. ?target=poster1).
    /// </summary>
    public static class WebGLUrlParams
    {
        private static Dictionary<string, string> _cachedParams;
        private static string _cachedUrl;

        /// <summary>
        /// Returns the value for <paramref name="key"/> if present in the page URL query string.
        /// </summary>
        public static string Get(string key, string defaultValue = "")
        {
            if (string.IsNullOrEmpty(key))
            {
                return defaultValue;
            }

            EnsureParsed();
            return _cachedParams.TryGetValue(key, out string value) ? value : defaultValue;
        }

        private static void EnsureParsed()
        {
            string currentUrl = Application.absoluteURL ?? string.Empty;
            if (_cachedParams != null && _cachedUrl == currentUrl)
            {
                return;
            }

            _cachedUrl = currentUrl;
            _cachedParams = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            int queryStart = currentUrl.IndexOf('?');
            if (queryStart < 0 || queryStart + 1 >= currentUrl.Length)
            {
                return;
            }

            string query = currentUrl.Substring(queryStart + 1);
            int hashIndex = query.IndexOf('#');
            if (hashIndex >= 0)
            {
                query = query.Substring(0, hashIndex);
            }

            string[] pairs = query.Split('&', StringSplitOptions.RemoveEmptyEntries);
            foreach (string pair in pairs)
            {
                int eqIndex = pair.IndexOf('=');
                if (eqIndex <= 0)
                {
                    continue;
                }

                string rawKey = pair.Substring(0, eqIndex);
                string rawValue = pair.Substring(eqIndex + 1);
                string decodedKey = Uri.UnescapeDataString(rawKey.Replace('+', ' '));
                string decodedValue = Uri.UnescapeDataString(rawValue.Replace('+', ' '));
                _cachedParams[decodedKey] = decodedValue;
            }
        }
    }
}
