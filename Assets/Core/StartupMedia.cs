// SPDX-License-Identifier: MPL-2.0
//
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.
// Copyright (c) 2026 NaiHe

using System;
using System.IO;
using System.Text.RegularExpressions;
using Newtonsoft.Json.Linq;

namespace LumaDeck
{
    public sealed partial class Library
    {
        public (string Video, string Audio) StartupMedia() =>
            StartupMediaIn(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData));

        public const string ProfileName = "Aozora Desktop";
        internal static (string Video, string Audio) StartupMediaIn(string local) =>
            PersonalMedia(Path.Combine(local, ProfileName));

        public static (string Video, string Audio) PersonalMedia(string folder)
        {
            try
            {
                string file = NativeFiles.Under(NativeFiles.Local(folder), "startup.json");
                if (!File.Exists(file)) return default;
                var config = NativeFiles.Json(file);
                return (Resolve(config["video"], "mp4|m4v|mov|wmv|webm"), Resolve(config["audio"], "wav|ogg|mp3"));
            }
            catch (Exception e) when (e is ArgumentException or IOException or InvalidDataException or UnauthorizedAccessException)
            {
                return default;
            }

            static string Resolve(JToken value, string extensions)
            {
                if (value?.Type != JTokenType.String || !Path.IsPathFullyQualified((string)value) ||
                    !Regex.IsMatch((string)value, @"\.(?:" + extensions + @")\z",
                        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)) return null;
                try
                {
                    string local = NativeFiles.Local((string)value);
                    return File.Exists(local) ? local : null;
                }
                catch (Exception e) when (e is ArgumentException or IOException or InvalidDataException or UnauthorizedAccessException)
                {
                    return null;
                }
            }
        }
    }
}
