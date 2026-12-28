// SPDX-License-Identifier: MPL-2.0
//
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.
// Copyright (c) 2026 NaiHe

using System.Linq;
using Newtonsoft.Json.Linq;

namespace LumaDeck
{
    public sealed partial class Library
    {
        public string[] ThumbnailBundles(bool portraits) => ArtworkBundles(portraits ? "portraits" : "covers");

        string[] ArtworkBundles(string group)
        {
            var owner = catalog;
            return References(owner.Artwork, group).Select(id => owner.Asset(id, "bundle").Resolve(owner.Root)).ToArray();
        }

        static ObjectRef ThumbnailAsset(SceneInfo scene, JObject data)
        {
            var id = data["thumbnail"];
            return id == null || id.Type == JTokenType.Null ? null :
                scene.Owner.Asset(NativeFiles.Text(id, scene.Key + " thumbnail"), "image");
        }

        public string ThumbnailFile(SceneInfo scene)
        {
            return ThumbnailAsset(scene, SceneDocument(scene))?.Resolve(scene.Owner.Root, true);
        }
    }
}
