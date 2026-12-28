// SPDX-License-Identifier: MPL-2.0
//
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.
// Copyright (c) 2026 NaiHe

using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace LumaDeck
{
    internal enum SceneAA { Off, Smaa, Enhanced }

    internal sealed partial class Deck
    {
        static readonly Vector2Int[] Sizes =
        {
            new(1440, 900), new(1600, 900), new(1680, 1050), new(1920, 1080),
            new(1920, 1200), new(2560, 1440), new(3440, 1440), new(3840, 2160)
        };
        static readonly string[] SizeLabels = Array.ConvertAll(Sizes,SizeLabel);
        const string DelayControl = "settings-delay", LockControl = "settings-lock";
        string delayText = "2", lockText = "5";
        double coveredSince = -1, nextCoverage;

        internal int SizeIndex { get; private set; } = -1;
        internal SceneAA AntiAliasing { get; private set; } = SceneAA.Smaa;
        internal bool Optimize { get; private set; } = true;
        internal bool PartialCover { get; private set; }
        internal int CoverDelay { get; private set; } = 2;
        internal int CoverRate { get; private set; } = 5;
        internal bool LimitedByCover { get; private set; }

        internal void LoadGraphics(bool resize)
        {
            var saved = new Vector2Int(PlayerPrefs.GetInt("WindowWidth"), PlayerPrefs.GetInt("WindowHeight"));
            SizeIndex = Array.IndexOf(Sizes, saved);
            if (resize && SizeIndex >= 0) Screen.SetResolution(saved.x, saved.y, FullScreenMode.Windowed);
            int aa = PlayerPrefs.GetInt(nameof(AntiAliasing), (int)SceneAA.Smaa);
            AntiAliasing = aa >= 0 && aa <= (int)SceneAA.Enhanced ? (SceneAA)aa : SceneAA.Smaa;
            Optimize = PlayerPrefs.GetInt("Optimize", 1) != 0;
            PartialCover = PlayerPrefs.GetInt("PartialCover") == 1;
            int delay = PlayerPrefs.GetInt("CoverDelay", 2), rate = PlayerPrefs.GetInt("CoverRate", 5);
            CoverDelay = delay >= 0 ? delay : 2;
            CoverRate = rate >= 1 && rate <= 10 ? rate : 5;
            ResetSettingsInput();
        }

        void SelectSize(int index)
        {
            var size = Sizes[index];
            if (Screen.width != size.x || Screen.height != size.y || Screen.fullScreen)
                Screen.SetResolution(size.x, size.y, FullScreenMode.Windowed);
            if (index == SizeIndex) return;
            SizeIndex = index;
            if (!remember) return;
            PlayerPrefs.SetInt("WindowWidth", size.x);
            PlayerPrefs.SetInt("WindowHeight", size.y);
        }

        internal void SetOptimization(bool enabled, bool partial, int delay, int fps)
        {
            if (Optimize == enabled && PartialCover == partial && CoverDelay == delay && CoverRate == fps) return;
            Optimize = enabled;
            PartialCover = partial;
            CoverDelay = delay;
            CoverRate = fps;
            coveredSince = -1;
            nextCoverage = 0;
            SetCoveredRate(false);
            if (!remember) return;
            PlayerPrefs.SetInt("Optimize", enabled ? 1 : 0);
            PlayerPrefs.SetInt("PartialCover", partial ? 1 : 0);
            PlayerPrefs.SetInt("CoverDelay", delay);
            PlayerPrefs.SetInt("CoverRate", fps);
        }

        internal void PollCoverage(DesktopHost desktop, bool active)
        {
            if (!active || (!Optimize && CoverMute == 2 && !BlockCovered && !ShowCoverInfo))
            {
                CoverState = DesktopHost.Cover.None;
                Levels.Covered = false;
                coveredSince = -1;
                nextCoverage = 0;
                SetCoveredRate(false);
                return;
            }
            double now = Time.realtimeSinceStartupAsDouble;
            if (now < nextCoverage) return;
            nextCoverage = now + .2;
            var state = CoverState = desktop.MeasureCoverage(CheckAllDisplays, ShowCoverInfo);
            ObserveCover(state);
            bool full = state == DesktopHost.Cover.Full;
            bool any = state != DesktopHost.Cover.None;
            Levels.Covered = CoverMute == 0 ? full : CoverMute == 1 && any;
            if (!Optimize || !(PartialCover ? any : full)) coveredSince = -1;
            else if (coveredSince < 0) coveredSince = now;
            SetCoveredRate(coveredSince >= 0 && now - coveredSince >= CoverDelay);
        }

        void SetCoveredRate(bool limited)
        {
            if (LimitedByCover == limited) return;
            LimitedByCover = limited;
            ApplyRenderRate();
        }

        void ApplyRenderRate()
        {
            int interval = 1;
            int target = FrameRateMode == 1 ? FrameRateLimit : -1;
            if (LimitedByCover && (target < 0 || target > CoverRate))
            {
                // Keep animation and audio clocks advancing even at one rendered frame per second.
                interval = (29 + CoverRate) / CoverRate;
                if (target > 0) interval = Mathf.Min(interval, target / CoverRate);
                target = interval * CoverRate;
            }
            QualitySettings.vSyncCount = !LimitedByCover && FrameRateMode == 0 ? 1 : 0;
            Application.targetFrameRate = target;
            OnDemandRendering.renderFrameInterval = interval;
        }

        internal void ResetSettingsInput()
        {
            minutesText = RotateMinutes.ToString();
            offsetXText = OffsetX.ToString();
            offsetYText = OffsetY.ToString();
            frameText = FrameRateLimit.ToString();
            delayText = CoverDelay.ToString();
            lockText = CoverRate.ToString();
        }

        static string SizeLabel(Vector2Int size) => $"{size.x} × {size.y}";
    }
}
