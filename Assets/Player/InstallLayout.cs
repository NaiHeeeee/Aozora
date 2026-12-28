// SPDX-License-Identifier: MPL-2.0
//
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.
// Copyright (c) 2026 NaiHe

using System;
using System.IO;

namespace LumaDeck
{
    internal static class InstallLayout
    {
        internal static string Resources(string program)
        {
            var runtime = new DirectoryInfo(program);
            return runtime.Name.Equals("Runtime", StringComparison.OrdinalIgnoreCase) &&
                runtime.Parent?.Name.Equals("Resources", StringComparison.OrdinalIgnoreCase) == true
                ? runtime.Parent.FullName : runtime.FullName;
        }

        internal static string Entry(string player)
        {
            string program = Path.GetDirectoryName(player);
            string resources = Resources(program);
            return resources.Equals(program, StringComparison.OrdinalIgnoreCase) ? player :
                Path.Combine(Path.GetDirectoryName(resources), AppIdentity.FileName);
        }
    }
}
