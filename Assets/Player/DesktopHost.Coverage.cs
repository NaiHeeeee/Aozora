// SPDX-License-Identifier: MPL-2.0
//
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.
// Copyright (c) 2026 NaiHe

using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;

namespace LumaDeck
{
    internal sealed partial class DesktopHost
    {
        internal string WindowApp { get; private set; } = "";
        internal string WindowHandle { get; private set; } = "";
        internal string WindowClass { get; private set; } = "";

#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
        readonly HashSet<string> ignoredApps = new(StringComparer.OrdinalIgnoreCase);
        readonly HashSet<string> ignoredClasses = new(StringComparer.OrdinalIgnoreCase);
        readonly HashSet<IntPtr> ignoredHandles = new();
        IntPtr reportedWindow;

        internal bool ToggleWindowFilter(int kind)
        {
            if (reportedWindow == IntPtr.Zero) return false;
            return kind switch
            {
                0 when WindowApp.Length > 0 => ignoredApps.Add(WindowApp) || ignoredApps.Remove(WindowApp),
                1 => ignoredHandles.Add(reportedWindow) || ignoredHandles.Remove(reportedWindow),
                2 when WindowClass.Length > 0 => ignoredClasses.Add(WindowClass) || ignoredClasses.Remove(WindowClass),
                _ => false
            };
        }

        internal void ClearWindowFilters()
        {
            ignoredApps.Clear();
            ignoredHandles.Clear();
            ignoredClasses.Clear();
            WindowApp = WindowClass = WindowHandle = "";
            reportedWindow = IntPtr.Zero;
        }

        sealed class WorkArea
        {
            internal readonly List<Area> Gaps = new(16);
            internal IntPtr First;
            internal int Priority;
        }

        readonly List<WorkArea> workAreas = new();
        int workCount;
        VisitMonitor visitMonitor;

        internal Cover MeasureCoverage(bool otherDisplays = false, bool details = false)
        {
            WindowApp = WindowClass = WindowHandle = "";
            reportedWindow = IntPtr.Zero;
            var desktop = GetThreadDesktop(GetCurrentThreadId());
            if (desktop == IntPtr.Zero) return Cover.None;
            workCount = 0;
            if (otherDisplays)
                EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, visitMonitor ??= InspectMonitor, IntPtr.Zero);
            const uint GetWorkArea = 0x30;
            if (workCount == 0)
            {
                if (!string.IsNullOrEmpty(target.Id))
                {
                    var work = target.Work;
                    AddWorkArea(new Area
                    {
                        left = (int)work.x, top = (int)work.y, right = (int)work.xMax, bottom = (int)work.yMax
                    }, target.Primary, true);
                }
                else if (SystemParametersInfoW(GetWorkArea, 0, out var primary, 0)) AddWorkArea(primary, true);
            }
            if (workCount == 0) return Cover.None;

            EnumDesktopWindows(desktop, visit ??= InspectWindow, IntPtr.Zero);
            var result = CoverageResult(out var first);
            if (details && first != IntPtr.Zero)
            {
                int length = GetClassNameW(first, windowClass, windowClass.Length);
                if (length == 0) return result;
                reportedWindow = first;
                WindowClass = new string(windowClass, 0, length);
                WindowHandle = "0x" + first.ToInt64().ToString("X");
                WindowApp = AppName(first);
            }
            return result;
        }

        // Resolve ties in work-area order: wallpaper target, primary, then remaining displays.
        Cover CoverageResult(out IntPtr first)
        {
            first = IntPtr.Zero;
            for (int i = 0; i < workCount; i++)
            {
                var work = workAreas[i];
                if (work.First == IntPtr.Zero) continue;
                if (work.Gaps.Count == 0)
                {
                    first = work.First;
                    return Cover.Full;
                }
                if (first == IntPtr.Zero) first = work.First;
            }
            return first == IntPtr.Zero ? Cover.None : Cover.Partial;
        }

        bool InspectMonitor(IntPtr monitor, IntPtr dc, IntPtr clip, IntPtr unused)
        {
            if (ReadMonitor(monitor, out var info))
                AddWorkArea(info.work, (info.flags & 1) != 0,
                    string.Equals(info.device, target.Id, StringComparison.OrdinalIgnoreCase));
            return true;
        }

        void AddWorkArea(Area rect, bool primary, bool selected = false)
        {
            if (rect.left >= rect.right || rect.top >= rect.bottom) return;
            if (workAreas.Count == workCount) workAreas.Add(new WorkArea());
            int index = workCount++;
            var area = workAreas[index];
            area.Priority = selected ? 2 : primary ? 1 : 0;
            while (index > 0 && workAreas[index - 1].Priority < area.Priority)
            {
                workAreas[index] = workAreas[index - 1];
                index--;
            }
            workAreas[index] = area;
            area.First = IntPtr.Zero;
            area.Gaps.Clear();
            area.Gaps.Add(rect);
        }

        bool SubtractWindow(IntPtr window, Area bounds)
        {
            bool checkApp = ignoredApps.Count != 0;
            for (int screen = 0; screen < workCount; screen++)
            {
                var work = workAreas[screen];
                var gaps = work.Gaps;
                // Only subtract from exposed pixels. Two overlapping halves must not count as full.
                for (int i = gaps.Count - 1; i >= 0; i--)
                {
                    var gap = gaps[i];
                    int left = Math.Max(gap.left, bounds.left), right = Math.Min(gap.right, bounds.right);
                    int top = Math.Max(gap.top, bounds.top), bottom = Math.Min(gap.bottom, bounds.bottom);
                    if (left >= right || top >= bottom) continue;
                    if (checkApp && ignoredApps.Contains(AppName(window))) return true;
                    checkApp = false;
                    if (work.First == IntPtr.Zero) work.First = window;
                    gaps.RemoveAt(i);
                    if (gap.top < top) gaps.Add(new Area { left = gap.left, right = gap.right, top = gap.top, bottom = top });
                    if (bottom < gap.bottom) gaps.Add(new Area { left = gap.left, right = gap.right, top = bottom, bottom = gap.bottom });
                    if (gap.left < left) gaps.Add(new Area { left = gap.left, right = left, top = top, bottom = bottom });
                    if (right < gap.right) gaps.Add(new Area { left = right, right = gap.right, top = top, bottom = bottom });
                }
            }
            return workAreas[0].Gaps.Count != 0;
        }

        static string AppName(IntPtr window)
        {
            if (GetWindowThreadProcessId(window, out uint pid) == 0) return "";
            try
            {
                using var process = Process.GetProcessById((int)pid);
                return process.ProcessName;
            }
            catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or Win32Exception
                or UnauthorizedAccessException or NotSupportedException) { return ""; }
        }

#else
        internal Cover MeasureCoverage(bool otherDisplays = false, bool details = false) => Cover.None;
        internal bool ToggleWindowFilter(int kind) => false;
        internal void ClearWindowFilters() { }
#endif
    }
}
