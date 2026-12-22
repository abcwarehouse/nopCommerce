using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace Nop.Plugin.Misc.AbcCore.Services
{
    /// <summary>
    /// Looks up each store's official location page in the Storepoint locator, so the clearance
    /// stock table links to the same pages as the store locator. The location list is cached for an hour.
    /// Returns null when a store can't be matched safely.
    /// </summary>
    public static class StorepointStoreUrls
    {
        private const string LocationsEndpoint = "https://api.storepoint.co/v1/15faae969dbf06/locations?rq";
        private static readonly TimeSpan RefreshEvery = TimeSpan.FromHours(1);

        // Stores whose names differ between our data and Storepoint, mapped by hand to the right page.
        private static readonly Dictionary<string, string> Overrides = new()
        {
            // "Lansing Mall Area" is the Storepoint "Lansing" location on W. Saginaw.
            ["lansingmallarea"] = "https://www.abcwarehouse.com/lansing-mall-mi-store-location"
        };

        private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(10) };
        private static readonly SemaphoreSlim Gate = new(1, 1);
        private static volatile Dictionary<string, List<string>> _urlsByName = new();
        private static volatile bool _loaded;
        private static DateTime _loadedUtc = DateTime.MinValue;

        /// <summary>
        /// Returns the Storepoint page for a shop name, or null when there is no single clear match.
        /// </summary>
        public static async Task<string> GetWebsiteAsync(string shopName)
        {
            if (string.IsNullOrWhiteSpace(shopName))
                return null;

            var key = NormalizeName(shopName);
            if (Overrides.TryGetValue(key, out var overrideUrl))
                return overrideUrl;

            await EnsureLoadedAsync();

            var map = _urlsByName;
            if (!map.TryGetValue(key, out var urls))
                return null;

            // Two Storepoint locations with the same name (e.g. two "Lansing") are not guessed.
            return urls.Count == 1 ? urls[0] : null;
        }

        private static async Task EnsureLoadedAsync()
        {
            if (_loaded && DateTime.UtcNow - _loadedUtc < RefreshEvery)
                return;

            await Gate.WaitAsync();
            try
            {
                if (_loaded && DateTime.UtcNow - _loadedUtc < RefreshEvery)
                    return;

                try
                {
                    var json = await Http.GetStringAsync(LocationsEndpoint);
                    var parsed = Parse(json);
                    if (parsed.Count > 0)
                        _urlsByName = parsed;
                }
                catch
                {
                    // Keep the last good list if Storepoint is unavailable.
                }

                _loadedUtc = DateTime.UtcNow;
                _loaded = true;
            }
            finally
            {
                Gate.Release();
            }
        }

        private static Dictionary<string, List<string>> Parse(string json)
        {
            var map = new Dictionary<string, List<string>>();

            using var document = JsonDocument.Parse(json);
            if (!document.RootElement.TryGetProperty("results", out var results))
                return map;
            if (!results.TryGetProperty("locations", out var items) || items.ValueKind != JsonValueKind.Array)
                return map;

            foreach (var item in items.EnumerateArray())
            {
                var name = GetString(item, "name");
                var website = GetString(item, "website");
                if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(website))
                    continue;

                var key = NormalizeName(name);
                if (!map.TryGetValue(key, out var list))
                {
                    list = new List<string>();
                    map[key] = list;
                }

                if (!list.Contains(website.Trim()))
                    list.Add(website.Trim());
            }

            return map;
        }

        private static string GetString(JsonElement element, string propertyName)
        {
            return element.TryGetProperty(propertyName, out var value) && value.ValueKind == JsonValueKind.String
                ? value.GetString()
                : null;
        }

        /// <summary>
        /// Makes names comparable: lower case, no punctuation or spaces, and common abbreviations spelled out
        /// ("Bloomfield Twp" and "Bloomfield Township" both become "bloomfield"; "Ft. Wayne" becomes "fortwayne").
        /// </summary>
        private static string NormalizeName(string name)
        {
            var text = name.ToLowerInvariant();
            text = Regex.Replace(text, @"\b(twp|township)\b", " ");
            text = Regex.Replace(text, @"\bft\b", "fort");
            text = Regex.Replace(text, @"\bmt\b", "mount");
            return Regex.Replace(text, "[^a-z0-9]", "");
        }
    }
}
