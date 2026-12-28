// SPDX-License-Identifier: MPL-2.0
//
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.
// Copyright (c) 2026 NaiHe

using UnityEngine;

namespace LumaDeck
{
    public sealed partial class Viewer
    {
        bool wallpaperMode, wallArmed, wallHeld, rotationScenario;
        int wallpaperSession;
        long rotationAfter;
        double rotationElapsed;

        bool pendingAutoWallpaper;
        DesktopHost.Display[] settling;
        double stableSince, nextSample;

        void EnterWallpaper(DesktopHost.Display[] screens)
        {
            pendingAutoWallpaper = false;
            settling = null;
            if (!deck.ResolveMonitor(screens, out var selected))
            {
                problem = deck.MissingMonitor;
                return;
            }
            // Probes use their own native test windows, never the real Explorer host.
            if (check != null) return;
            if (!desktop.Attach(selected, screens, out problem)) return;
            editing = false;
            viewNotice = float.NegativeInfinity;
            cursor?.Tick(false);
            SetWallpaperMode(true);
        }

        void UpdateDesktop()
        {
            var change = desktop.Poll(deck.ReattachWallpaper);
            if (desktop.Active != wallpaperMode) SetWallpaperMode(desktop.Active);
            double now = Time.realtimeSinceStartupAsDouble;
            if (change != null) StartSettling(change, now);
            if (settling == null && !pendingAutoWallpaper) return;
            if (!desktop.Active) AdvanceWallpaperEntry(DesktopHost.ExitRequested || Input.anyKeyDown, now);
        }

        void AdvanceWallpaperEntry(bool cancelled, double now)
        {
            if (cancelled || deck.Popup || deck.Expanded || skipPrompt ||
                problem != null || deck.GuidePage != 0 || deck.AssetOverlay)
            {
                pendingAutoWallpaper = false;
                settling = null;
                return;
            }
            if (current == null || pending != null || LoadingVisible) return;
            if (pendingAutoWallpaper) EnterWallpaper(DesktopHost.Displays());
            else if (now >= nextSample) ObserveLayout(DesktopHost.Displays(), now);
        }

        void StartSettling(DesktopHost.Display[] screens, double now)
        {
            settling = screens;
            stableSince = now;
            nextSample = now + .5;
        }

        void ObserveLayout(DesktopHost.Display[] screens, double now)
        {
            if (!DesktopHost.SameLayout(settling, screens)) StartSettling(screens, now);
            else if (now - stableSince >= 1) EnterWallpaper(screens);
            else nextSample = now + .5;
        }

        void SetWallpaperMode(bool active)
        {
            wallpaperMode = active;
            wallpaperSession++;
            CancelGesture();
            current?.Pointer.Reset();
            wallArmed = wallHeld = false;
            feedback?.Clear();
            deck.ResetCoverInfo();
            if (!active)
            {
                desktop.ClearWindowFilters();
                deck.PollCoverage(desktop, false);
                return;
            }
            rotationElapsed = 0;
            rotationScenario = current.Info.Scenario;
            rotationAfter = current.Info.Id;
        }

        void TickRotation(double seconds)
        {
            if (!wallpaperMode || !deck.RotateWallpaper || paused || pending != null || problem != null) return;
            rotationElapsed += seconds;
            if (rotationElapsed < deck.RotateMinutes * 60d || wallHeld) return;
            rotationElapsed = 0;
            var next = deck.RotationChoice(library, rotationScenario, current.Info, rotationAfter);
            if (next == null) return;
            LoadWallpaperScene(next);
        }

        void LoadWallpaperScene(SceneInfo next)
        {
            // Advance the sequence even if the asset is missing, keeping the visible stage on failure.
            if (next.Scenario == rotationScenario) rotationAfter = next.Id;
            CancelGesture();
            wallArmed = wallHeld = false;
            feedback?.Clear();
            wanted = next;
            StartCoroutine(Load(null, automatic: true));
        }

        void WallpaperPointer(bool blank, Vector2 point, bool pressed)
        {
            point += new Vector2(deck.OffsetX, -(float)deck.OffsetY);
            bool valid = blank && pending == null && problem == null &&
                point.x >= 0 && point.y >= 0 && point.x < Screen.width && point.y < Screen.height;
            bool overInfo = deck.CoverPointer(desktop, point, valid, pressed);
            if (!valid || overInfo || (deck.BlockCovered && deck.CoverState != DesktopHost.Cover.None))
            {
                wallArmed = wallHeld = false;
                current.Pointer.End(false);
                if (!paused) current.Pointer.Move(default);
                feedback?.Clear();
                return;
            }

            // A press that entered from a desktop icon or another window is never a new click.
            bool down = pressed && wallArmed && !wallHeld;
            bool up = !pressed && wallHeld;
            if (!pressed) wallArmed = true;
            wallHeld = pressed && (wallHeld || down);
            if (deck.WallpaperFx) feedback?.Tick(point, down, wallHeld, Time.unscaledTimeAsDouble);
            else feedback?.Clear();
            if (!current.Actor.Opening) HandlePress(point, true, down, up);
        }
    }
}
