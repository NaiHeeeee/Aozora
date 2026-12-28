// SPDX-License-Identifier: MPL-2.0
//
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.
// Copyright (c) 2026 NaiHe

namespace LumaDeck
{
    public static class AppIdentity
    {
        public const string Name = "晴窗 Aozora";
        public const string ShortName = "Aozora";
        public const string SourceRepository = "https://github.com/" + ReleaseFeed.Repository;
        public const string ResourceRepository = "https://github.com/NaiHeeeee/Aozora-Resources";
        public const string ResourceFeed = ResourceRepository + "/releases/latest/download/resources.json";
#if !LUMA_PORTABLE
        public const string TestName = "Aozora-PreferenceCheck";
#endif
        public const string FileName = "Aozora.exe";
    }
}
