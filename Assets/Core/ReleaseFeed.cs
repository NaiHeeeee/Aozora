// SPDX-License-Identifier: MPL-2.0
//
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.
// Copyright (c) 2026 NaiHe

using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace LumaDeck
{
    public sealed class AppRelease
    {
        public string Version { get; internal set; }
        public string Published { get; internal set; }
        public Uri Download { get; internal set; }
        public string Sha256 { get; internal set; }
        public long Size { get; internal set; }
    }

    public static class ReleaseFeed
    {
        public const string Repository = "NaiHeeeee/Aozora";
        public static readonly Uri Official = new("https://api.github.com/repos/" + Repository + "/releases?per_page=30");
        const long PackageLimit = 512L * 1024 * 1024;

        public static bool Proxy(string input, out string normalized)
        {
            normalized = "";
            if (string.IsNullOrWhiteSpace(input)) return true;
            if (!Address(input.Trim(' '), true, out var value)) return false;
            normalized = value.GetLeftPart(UriPartial.Authority);
            return true;
        }

        public static bool Https(string input, out Uri uri) => Address(input, false, out uri);

        static bool Address(string input, bool proxy, out Uri uri)
        {
            uri = null;
            if (string.IsNullOrEmpty(input) || input.Any(c => c == '\\' || char.IsControl(c) || char.IsWhiteSpace(c)) ||
                !Uri.TryCreate(input, UriKind.Absolute, out var value) || !value.IsWellFormedOriginalString() ||
                (value.Scheme != Uri.UriSchemeHttps && !(proxy && value.Scheme == Uri.UriSchemeHttp)) ||
                !input.StartsWith(value.Scheme + "://", StringComparison.OrdinalIgnoreCase) ||
                value.Host.Length == 0 || value.Port == 0 || value.UserInfo.Length != 0) return false;

            // Inspect the original authority and suffix before Uri collapses empty userinfo and dot segments.
            int start = value.Scheme.Length + 3;
            int end = input.IndexOfAny(new[] { '/', '?', '#' }, start);
            if (end < 0) end = input.Length;
            if (end == start || input[end - 1] == ':' || input.IndexOfAny(new[] { '@', '%' }, start, end - start) >= 0 ||
                proxy && end != input.Length && input.Substring(end) != "/") return false;
            uri = value;
            return true;
        }

        static (int Major, int Minor, int Patch, long Revision) Number(string text)
        {
            var match = Regex.Match(text ?? "", @"\A([0-9]+)\.([0-9]+)\.([0-9]+)(?:-beta\.([0-9]+))?\z");
            if (!match.Success) throw new InvalidDataException("Invalid release version.");
            int Part(int index)
            {
                string digits = match.Groups[index].Value;
                if ((digits.Length > 1 && digits[0] == '0') ||
                    !int.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out int number))
                    throw new InvalidDataException("Invalid release number.");
                return number;
            }
            return (Part(1), Part(2), Part(3), match.Groups[4].Success ? Part(4) : long.MaxValue);
        }

        public static AppRelease Read(string json, bool beta, string local, string variant = null, bool github = false)
        {
            JToken feed;
            try
            {
                using var reader = new JsonTextReader(new StringReader(json ?? "")) { DateParseHandling = DateParseHandling.None };
                feed = JToken.Load(reader, new JsonLoadSettings { DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error });
                if (reader.Read()) throw new InvalidDataException("Unexpected data after release feed.");
            }
            catch (JsonException ex) { throw new InvalidDataException("Invalid release feed.", ex); }

            if (github)
                return GitHub(feed as JArray ?? throw new InvalidDataException("Invalid release list."), beta, local, variant);
            if (feed is not JObject) throw new InvalidDataException("Invalid release feed.");
            var channel = feed[beta ? "beta" : "stable"];
            if (channel == null) return default;
            if (channel is not JObject item || item["version"] is not JValue { Value: string version })
                throw new InvalidDataException("Missing release version.");
            var package = item;
            if (item["packages"] != null)
            {
                if (item["packages"] is not JObject packages || variant == null)
                    throw new InvalidDataException("Invalid package list.");
                if (packages[variant] == null) return null;
                package = packages[variant] as JObject ?? throw new InvalidDataException("Invalid package.");
            }
            return Parse(version, beta, local, item["published"], package["url"], package["sha256"], package["size"]);
        }

        static AppRelease GitHub(JArray list, bool beta, string local, string variant)
        {
            string latest = null;
            JObject selected = null, asset = null;
            foreach (var item in list.OfType<JObject>())
            {
                if (item["draft"]?.Type != JTokenType.Boolean || (bool)item["draft"] ||
                    item["prerelease"]?.Type != JTokenType.Boolean || (!beta && (bool)item["prerelease"])) continue;
                if (item["tag_name"] is not JValue { Value: string tag }) continue;
                string version = tag.StartsWith("v", StringComparison.Ordinal) ? tag.Substring(1) : tag;
                if (!Regex.IsMatch(version, @"\A[0-9]+\.[0-9]+\.[0-9]+(-beta\.[0-9]+)?\z") ||
                    (!beta && version.Contains("-beta.")) || item["assets"] is not JArray assets) continue;
                if (latest != null && Number(version).CompareTo(Number(latest)) <= 0) continue;
                var uploaded = assets.OfType<JObject>().Where(a => (string)a["state"] == "uploaded");
                var package = variant == "Spine" ? uploaded.FirstOrDefault(a => (string)a["name"] == "Aozora-Windows-x64.zip") : null;
                package ??= uploaded.FirstOrDefault(a => (string)a["name"] == $"Aozora-Sky-Windows-x64-{variant}.zip");
                if (package == null) continue;
                latest = version;
                selected = item;
                asset = package;
            }
            if (selected == null) return null;
            string expected = $"https://github.com/{Repository}/releases/download/{selected["tag_name"]}/{asset["name"]}";
            if ((string)asset["browser_download_url"] != expected)
                throw new InvalidDataException("Unexpected release asset location.");
            string digest = (string)asset["digest"];
            return Parse(latest, beta, local, selected["published_at"], asset["browser_download_url"],
                digest?.StartsWith("sha256:", StringComparison.Ordinal) == true ? digest.Substring(7) : null,
                asset["size"], true);
        }

        static AppRelease Parse(string version, bool beta, string local, JToken publishedAt, JToken url,
            JToken digest, JToken size, bool requireHash = false)
        {
            var number = Number(version);
            if (!beta && number.Revision != long.MaxValue) throw new InvalidDataException("Unexpected beta version.");
            bool newer = number.CompareTo(Number(local)) > 0;
            string published = "";
            if (publishedAt != null)
            {
                if (publishedAt is not JValue { Value: string date } ||
                    !DateTime.TryParseExact(date, new[] { "yyyy-MM-dd", "yyyy-MM-dd'T'HH:mm:ssK", "yyyy-MM-dd'T'HH:mm:ss.FFFFFFFK" },
                        CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out _))
                    throw new InvalidDataException("Invalid release date.");
                published = date;
            }
            Uri download = null;
            if ((newer || url != null) && !Https((url as JValue)?.Value as string, out download))
                throw new InvalidDataException("Invalid release URL.");
            var release = new AppRelease { Version = version, Published = published, Download = newer ? download : null };
            if (newer && (requireHash || digest != null || size != null))
            {
                if (digest is not JValue { Value: string hash } || !Regex.IsMatch(hash, @"\A[0-9a-fA-F]{64}\z") ||
                    size?.Type != JTokenType.Integer || (long)size <= 0 || (long)size > PackageLimit || download.Fragment != "")
                    throw new InvalidDataException("Invalid program package verification data.");
                release.Sha256 = hash.ToLowerInvariant();
                release.Size = (long)size;
            }
            return release;
        }
    }
}
