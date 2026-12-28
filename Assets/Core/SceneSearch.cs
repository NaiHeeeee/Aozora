// SPDX-License-Identifier: MPL-2.0
//
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.
// Copyright (c) 2026 NaiHe

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace LumaDeck
{
    public enum SceneScope { All, Home, Scenario }

    public static class SceneSearch
    {
        public static SceneInfo[] Filter(Library library, SceneScope scope, string query, string locale,
            Func<SceneInfo, bool> isFavorite = null, int school = 0, int club = 0, int order = 0)
        {
            // A saved home filter must not hide stories when switching to the full library.
            if (scope != SceneScope.Home) school = club = 0;
            var matches = library.Scenes.Where(s => (scope == SceneScope.All || s.Scenario == (scope == SceneScope.Scenario))
                && (school == 0 || s.School == school) && (club == 0 || s.Club == club)
                && (isFavorite == null || isFavorite(s)) && s.Matches(query));
            var comparer = order == 1 || order == 2
                ? StringComparer.Create(CultureInfo.GetCultureInfo(locale == "zh" ? "zh-CN" : locale), true)
                : null;
            return (order switch
            {
                1 => matches.OrderBy(s => s.NameFor(locale), comparer),
                2 => matches.OrderByDescending(s => s.NameFor(locale), comparer),
                3 => matches.OrderBy(s => s.Id),
                4 => matches.OrderByDescending(s => s.Id),
                5 when scope == SceneScope.Home => matches.OrderBy(s => s.School),
                6 when scope == SceneScope.Home => matches.OrderBy(s => s.Club),
                _ => matches
            }).ToArray();
        }

        public static int Locate(IReadOnlyList<SceneInfo> results, string key, int fallback = 0)
        {
            if (results.Count == 0) return -1;
            if (!string.IsNullOrEmpty(key))
                for (int i = 0; i < results.Count; i++)
                    if (results[i].Key == key) return i;
            return Math.Clamp(fallback, 0, results.Count - 1);
        }
    }
}
