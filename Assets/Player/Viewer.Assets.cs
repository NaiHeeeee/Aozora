// SPDX-License-Identifier: MPL-2.0
//
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.
// Copyright (c) 2026 NaiHe

using System;
using System.Collections.Generic;
using UnityEngine;

namespace LumaDeck
{
    public sealed partial class Viewer
    {
        void ShowAssets(string error = null)
        {
            loadingOverlay = false;
            CancelGesture();
            deck.BeginStatus(library, current != null, error);
            ApplyPause();
        }

        void LoadSelection(Library next, SceneInfo first)
        {
            wanted = first;
            StartCoroutine(Load(null, next, next.Root));
        }

        void HandleAssets(Deck.Action action)
        {
            if (action == Deck.Action.OpenFolder)
            {
                try
                {
                    var next = Library.OpenSelection(deck.Folder, out var first, allowEmpty: !ScenePlayback.Available || library == null);
                    if (first != null && ScenePlayback.Available && library == null && remember)
                    {
                        deck.SetLibrary(next, true);
                        if (BeginFirstGuide())
                        {
                            guideSelection = (next, first);
                            return;
                        }
                    }
                    LoadSelection(next, first);
                }
                catch (Exception ex) { deck.AssetMessage = deck.LoadError(ex); }
                return;
            }
            if (action != Deck.Action.LoadFirst && action != Deck.Action.CloseStatus) return;
            GUI.FocusControl(null);
            deck.CloseAssets();
            ApplyPause();
            if (action == Deck.Action.LoadFirst)
            {
                var queue = new Queue<SceneInfo>(library.Scenes);
                Request(queue.Dequeue(), queue);
            }
        }
    }
}
