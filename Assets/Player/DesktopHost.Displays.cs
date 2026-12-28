// SPDX-License-Identifier: MPL-2.0
//
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.
// Copyright (c) 2026 NaiHe

using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using UnityEngine;

namespace LumaDeck
{
    internal sealed partial class DesktopHost
    {
        internal readonly struct Display
        {
            internal readonly string Id, Name;
            internal readonly Rect Bounds, Work;
            internal readonly bool Primary;

            internal Display(string id, string name, Rect bounds, Rect work, bool primary)
            {
                Id = id;
                Name = name;
                Bounds = bounds;
                Work = work;
                Primary = primary;
            }
        }

        internal static bool TryDisplay(Display[] options, string id, out Display display)
        {
            foreach (var option in options ?? Array.Empty<Display>())
                if (string.IsNullOrEmpty(id) ? option.Primary : string.Equals(option.Id, id, StringComparison.OrdinalIgnoreCase))
                {
                    display = option;
                    return true;
                }
            display = default;
            return false;
        }

#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
        internal static Display[] Displays()
        {
            var found = new List<Display>();
            bool Collect(IntPtr monitor, IntPtr dc, IntPtr clip, IntPtr unused)
            {
                if (ReadMonitor(monitor, out var info))
                    found.Add(new Display(info.device, MonitorName(info.device), ToRect(info.monitor), ToRect(info.work),
                        (info.flags & 1) != 0));
                return true;
            }
            if (!EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, Collect, IntPtr.Zero)) return Array.Empty<Display>();
            found.Sort((a, b) => a.Primary == b.Primary
                ? StringComparer.OrdinalIgnoreCase.Compare(a.Id, b.Id) : a.Primary ? -1 : 1);
            return found.ToArray();
        }

        static Rect ToRect(Area rect) => new Rect(rect.left, rect.top, rect.right - rect.left, rect.bottom - rect.top);

        static bool ReadMonitor(IntPtr monitor, out MonitorInfo info)
        {
            info = new MonitorInfo { size = Marshal.SizeOf<MonitorInfo>() };
            return GetMonitorInfoW(monitor, ref info) && !string.IsNullOrEmpty(info.device)
                && info.monitor.left < info.monitor.right && info.monitor.top < info.monitor.bottom
                && info.work.left < info.work.right && info.work.top < info.work.bottom;
        }

        static string MonitorName(string id)
        {
            // A driver can report the same model or a generic name for several displays.
            var device = new MonitorDevice { size = Marshal.SizeOf<MonitorDevice>() };
            for (uint index = 0; EnumDisplayDevicesW(id, index, ref device, 0); index++)
                if ((device.flags & 1) != 0 && !string.IsNullOrWhiteSpace(device.description)) return device.description;
            return id.StartsWith(@"\\.\", StringComparison.Ordinal) ? id.Substring(4) : id;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct MonitorInfo
        {
            public int size;
            public Area monitor, work;
            public uint flags;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string device;
        }

        // DISPLAY_DEVICEW is 840 bytes. Leave its trailing device ID and registry key out of managed strings.
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode, Size = 840)]
        struct MonitorDevice
        {
            public int size;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string name;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string description;
            public uint flags;
        }

        delegate bool VisitMonitor(IntPtr monitor, IntPtr dc, IntPtr clip, IntPtr unused);
        [DllImport("user32.dll")] static extern bool EnumDisplayMonitors(IntPtr dc, IntPtr clip, VisitMonitor visit, IntPtr unused);
        [DllImport("user32.dll", ExactSpelling = true)] static extern bool GetMonitorInfoW(IntPtr monitor, ref MonitorInfo info);
        [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        static extern bool EnumDisplayDevicesW(string device, uint index, ref MonitorDevice info, uint flags);
#else
        internal static Display[] Displays() => Array.Empty<Display>();
#endif
    }
}
