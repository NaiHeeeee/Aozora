// SPDX-License-Identifier: MPL-2.0
//
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.
// Copyright (c) 2026 NaiHe

using System;
using UnityEngine;
using Object = UnityEngine.Object;

namespace LumaDeck
{
    internal sealed class DockArt : IDisposable
    {
        internal Font Face { get; } = Font.CreateDynamicFontFromOSFont(new[] {
            "Microsoft YaHei UI", "Microsoft YaHei", "Microsoft JhengHei UI", "Yu Gothic UI",
            "Meiryo", "Malgun Gothic", "Leelawadee UI", "Segoe UI" }, 18);

        internal Material Transition { get; }

        internal DockArt()
        {
            var shader = Resources.Load<Shader>("AozoraSky");
            if (shader && shader.isSupported) Transition = new Material(shader);
        }

        public void Dispose()
        {
            if (Transition) Object.Destroy(Transition);
            if (Face) Object.Destroy(Face);
        }
    }
}
