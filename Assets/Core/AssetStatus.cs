// SPDX-License-Identifier: MPL-2.0
//
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.
// Copyright (c) 2026 NaiHe

using System.Linq;

namespace LumaDeck
{
    public sealed partial class Library
    {
        public readonly struct AssetStatus
        {
            public readonly int Home, Scenario, CharacterCollect, LobbyIllust, SchoolIcon;
            public readonly bool CharacterInfo, BgmPlay, BgmInfo;
            public int ConfigCount => (CharacterInfo ? 1 : 0) + (BgmPlay ? 1 : 0) + (BgmInfo ? 1 : 0);
            public int BundleGroups => (CharacterCollect > 0 ? 1 : 0) + (LobbyIllust > 0 ? 1 : 0) + (SchoolIcon > 0 ? 1 : 0);

            internal AssetStatus(Library library)
            {
                Scenario = library.Scenes.Count(s => s.Scenario);
                Home = library.Scenes.Count - Scenario;
                CharacterInfo = library.catalog.Files.ContainsKey("assets.json");
                BgmInfo = library.catalog.Files.ContainsKey("music.json");
                BgmPlay = library.catalog.Music.Count != 0;
                CharacterCollect = library.ThumbnailBundles(true).Length;
                LobbyIllust = library.ThumbnailBundles(false).Length;
                SchoolIcon = library.ArtworkBundles("schools").Length;
            }
        }

        public AssetStatus GetAssetStatus() => new AssetStatus(this);
    }
}
