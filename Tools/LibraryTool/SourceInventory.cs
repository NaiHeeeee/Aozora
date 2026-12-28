// SPDX-License-Identifier: MPL-2.0
//
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.
// Copyright (c) 2026 NaiHe

using System;
using System.Collections.Generic;
using System.IO;
using static LumaDeck.NativeFiles;

namespace LumaDeck.Tools
{
    internal static class SourceInventory
    {
        internal static IEnumerable<string> Walk(string directory)
        {
            foreach (string entry in Directory.EnumerateFileSystemEntries(directory))
            {
                var mode = File.GetAttributes(entry);
                Require((mode & FileAttributes.ReparsePoint) == 0, "不读取链接 " + entry);
                if ((mode & FileAttributes.Directory) == 0) yield return entry;
                else foreach (string child in Walk(entry)) yield return child;
            }
        }

        internal static void Separate(string source, string output)
        {
            bool Contains(string a, string b) => (b.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar)
                .StartsWith(a.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
            Require(!Contains(source, output) && !Contains(output, source), "输入与输出目录不能重叠。");
        }

        internal static void Fresh(string path)
        {
            Require(!File.Exists(path) && !Directory.Exists(path), "输出已存在，未覆盖 " + path);
            Directory.CreateDirectory(path);
        }
    }
}
