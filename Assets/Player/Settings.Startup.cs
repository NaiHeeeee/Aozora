// SPDX-License-Identifier: MPL-2.0
//
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.
// Copyright (c) 2026 NaiHe

using System;
using System.Threading.Tasks;
using UnityEngine;

namespace LumaDeck
{
    internal sealed partial class Deck
    {
        internal bool LaunchAtLogin { get; private set; }
        internal bool ViaRegistry { get; private set; }
        internal bool CustomIntro;
        internal Func<LoginMode, LoginMode, Task> ApplyLogin;
        internal bool LoginPending { get; private set; }
        internal bool LoginFailed { get; private set; }

        void LoadStartup()
        {
            LaunchAtLogin = remember && PlayerPrefs.GetInt(nameof(LaunchAtLogin)) == 1;
            ViaRegistry = remember && PlayerPrefs.GetInt(nameof(ViaRegistry)) == 1;
            CustomIntro = remember && PlayerPrefs.GetInt(nameof(CustomIntro)) == 1;
        }

        async void ChangeLogin(bool enabled, bool registry)
        {
            if (LoginPending || (enabled == LaunchAtLogin && registry == ViaRegistry)) return;
            LoginFailed = false;
            static LoginMode Mode(bool on, bool useRegistry) =>
                !on ? LoginMode.Off : useRegistry ? LoginMode.Registry : LoginMode.Task;
            var previous = Mode(LaunchAtLogin, ViaRegistry);
            var next = Mode(enabled, registry);
            if (previous != next)
            {
                LoginPending = true;
                try
                {
                    if (ApplyLogin == null) throw new InvalidOperationException();
                    await ApplyLogin(previous, next);
                }
                catch (Exception error)
                {
                    LoginFailed = true;
                    Debug.LogWarning("Windows login setting failed: " + error.Message);
                    return;
                }
                finally { LoginPending = false; }
            }
            LaunchAtLogin = enabled;
            ViaRegistry = registry;
            if (!remember) return;
            PlayerPrefs.SetInt(nameof(LaunchAtLogin), enabled ? 1 : 0);
            PlayerPrefs.SetInt(nameof(ViaRegistry), registry ? 1 : 0);
            PlayerPrefs.Save();
        }
    }
}
