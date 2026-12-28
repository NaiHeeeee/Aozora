// SPDX-License-Identifier: MPL-2.0
//
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.
// Copyright (c) 2026 NaiHe

using System;
using System.Runtime.InteropServices;
using UnityEngine;

namespace LumaDeck
{
    internal sealed partial class DesktopHost : IDisposable
    {
        internal enum Cover { None, Partial, Full }

        internal static bool SameLayout(Display[] a, Display[] b)
        {
            if (a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++)
                if (a[i].Id != b[i].Id || a[i].Name != b[i].Name || a[i].Primary != b[i].Primary ||
                    a[i].Bounds != b[i].Bounds) return false;
            return true;
        }
#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
        const int Style = -16;
        const uint Child = 0x40000000, Popup = 0x80000000, WindowFrame = 0x00CF0000;
        const uint Maximized = 0x01000000, Minimized = 0x20000000;
        const uint FrameChanged = 0x20, NoActivate = 0x10, NoMove = 2, NoSize = 1;

        IntPtr player, shell, worker;
        uint originalStyle;
        Placement placement;
        bool restoring;
        Display target;
        Display[] layout;
        double nextLayout;

        public bool Active => player != IntPtr.Zero;
        internal static bool ExitRequested => GetAsyncKeyState(0x11) < 0 && GetAsyncKeyState(0x12) < 0 && GetAsyncKeyState(0x4C) < 0;

        internal bool Attach(Display selected, Display[] screens, out string reason)
        {
            reason = null;
            if (Active)
            {
                if (restoring) reason = "正在恢复播放器窗口，请稍后重试。";
                return !restoring;
            }

            reason = "未找到可用的 Windows 桌面壁纸层。";
            shell = GetShellWindow();
            if (shell == IntPtr.Zero || shell != FindWindowEx(IntPtr.Zero, IntPtr.Zero, "Progman", null))
                return false;

            var host = FindWorker(selected.Bounds);
            if (host == IntPtr.Zero)
            {
                // Some Explorer builds create the wallpaper layer only on request.
                SendMessageTimeoutW(shell, 0x052C, new IntPtr(13), new IntPtr(1), 2, 500, out _);
                host = FindWorker(selected.Bounds);
            }
            if (host == IntPtr.Zero) return false;

            reason = "无法获取播放器窗口，请切换到窗口模式重试。";
            IntPtr window = PlayerWindow();
            if (window == IntPtr.Zero || !AttachWindow(window, host, selected, out reason)) return false;
            layout = screens;
            nextLayout = Time.realtimeSinceStartupAsDouble + .5;
            return true;
        }

        bool AttachWindow(IntPtr window, IntPtr host, Display selected, out string reason)
        {
            reason = "无法获取播放器窗口状态。";
            // A tray command can arrive while minimized. Save the last usable window placement.
            if (IsIconic(window)) ShowWindow(window, 9);
            placement = new Placement { length = Marshal.SizeOf<Placement>() };
            originalStyle = GetWindowLongW(window, Style);
            if (originalStyle == 0 || (originalStyle & (Child | Minimized)) != 0 ||
                !GetWindowPlacement(window, ref placement)) return false;

            reason = "无法将播放器放到桌面图标下方。";
            uint style = (originalStyle & ~(Popup | WindowFrame | Maximized)) | Child;
            if (SetWindowLongW(window, Style, style) == 0) return false;
            player = window;
            worker = host;
            target = selected;
            SetParent(player, worker);
            if (GetParent(player) != worker || !FitScreen())
            {
                Dispose();
                return false;
            }
            reason = null;
            return true;
        }

        IntPtr FindWorker(Rect screen)
        {
            GetWindowThreadProcessId(shell, out uint shellPid);
            if (shellPid == 0) return IntPtr.Zero;

            // Explorer places WorkerW below the icon view, either as a sibling
            // inside Progman or as a top-level window below the icon host.
            var icons = FindWindowEx(shell, IntPtr.Zero, "SHELLDLL_DefView", null);
            var parent = icons == IntPtr.Zero ? IntPtr.Zero : shell;
            var cursor = icons;
            while ((cursor = FindWindowEx(parent, cursor, "WorkerW", null)) != IntPtr.Zero)
            {
                GetWindowThreadProcessId(cursor, out uint pid);
                if (pid != shellPid || !IsWindowVisible(cursor)) continue;
                var view = FindWindowEx(cursor, IntPtr.Zero, "SHELLDLL_DefView", null);
                if (view != IntPtr.Zero) icons = view;
                else if (icons != IntPtr.Zero && CoversScreen(cursor, screen)) return cursor;
            }
            return IntPtr.Zero;
        }

        internal static IntPtr PlayerWindow()
        {
            IntPtr window = IntPtr.Zero;
            while ((window = FindWindowEx(IntPtr.Zero, window, "UnityWndClass", null)) != IntPtr.Zero)
                if (IsPlayer(window) && IsWindowVisible(window) && GetParent(window) == IntPtr.Zero) return window;
            return IntPtr.Zero;
        }

        internal static bool WindowMaximized
        {
            get
            {
                var window = PlayerWindow();
                return window != IntPtr.Zero && (GetWindowLongW(window, Style) & Maximized) != 0;
            }
        }

        public void ToggleMaximize()
        {
            if (Active) return;
            var window = PlayerWindow();
            if (window != IntPtr.Zero)
                ShowWindow(window, (GetWindowLongW(window, Style) & Maximized) != 0 ? 9 : 3);
        }

        static bool IsPlayer(IntPtr window)
        {
            GetWindowThreadProcessId(window, out uint pid);
            return pid == GetCurrentProcessId();
        }

        static bool CoversScreen(IntPtr host, Rect screen)
        {
            return GetWindowRect(host, out var area) && area.left <= screen.xMin && area.top <= screen.yMin &&
                area.right >= screen.xMax && area.bottom >= screen.yMax;
        }

        bool FitScreen()
        {
            Rect bounds = target.Bounds;
            var origin = new Point { x = (int)bounds.x, y = (int)bounds.y };
            return CoversScreen(worker, bounds) && ScreenToClient(worker, ref origin) &&
                SetWindowPos(player, IntPtr.Zero, origin.x, origin.y, (int)bounds.width,
                    (int)bounds.height, FrameChanged | NoActivate);
        }

        delegate bool VisitWindow(IntPtr window, IntPtr unused);
        VisitWindow visit;
        readonly char[] windowClass = new char[256];

        bool InspectWindow(IntPtr window, IntPtr unused)
        {
            const int ExtendedStyle = -20;
            const uint ToolWindow = 0x80, Transparent = 0x20, Layered = 0x80000;
            const uint Cloaked = 14, ExtendedFrameBounds = 9;
            if (!IsWindowVisible(window) || IsIconic(window) || IsPlayer(window) ||
                window == shell || window == worker || ignoredHandles.Contains(window) ||
                (GetWindowLongW(window, Style) & Child) != 0) return true;
            uint style = GetWindowLongW(window, ExtendedStyle);
            if ((style & (ToolWindow | Transparent)) != 0) return true;
            // Per-pixel layers and color-keyed windows don't guarantee an opaque rectangle.
            if ((style & Layered) != 0 && (!GetLayeredWindowAttributes(window, out _, out byte alpha, out uint flags)
                || flags != 2 || alpha != 255)) return true;
            if (DwmGetWindowAttribute(window, Cloaked, out uint hidden, 4) == 0 && hidden != 0) return true;
            int length = GetClassNameW(window, windowClass, windowClass.Length);
            ReadOnlySpan<char> name = windowClass.AsSpan(0, length);
            if (length == 0 || name.SequenceEqual("WorkerW".AsSpan()) || name.SequenceEqual("Progman".AsSpan())
                || name.SequenceEqual("Shell_TrayWnd".AsSpan()) || name.SequenceEqual("Shell_SecondaryTrayWnd".AsSpan())) return true;
            foreach (string ignored in ignoredClasses)
                if (name.Equals(ignored.AsSpan(), StringComparison.OrdinalIgnoreCase)) return true;
            if (DwmGetWindowAttribute(window, ExtendedFrameBounds, out Area bounds, 16) != 0
                && !GetWindowRect(window, out bounds)) return true;
            return SubtractWindow(window, bounds);
        }

        // Return a new topology only for an automatic reattach, never on manual exit.
        internal Display[] Poll(bool reattach)
        {
            if (!Active) return null;
            if (restoring || ExitRequested || !IsPlayer(player))
            {
                Dispose();
                return null;
            }

            bool lost = GetShellWindow() != shell || GetParent(player) != worker || !IsWindowVisible(worker);
            double now = Time.realtimeSinceStartupAsDouble;
            if (!lost && now < nextLayout) return null;
            nextLayout = now + .5;
            return ApplyLayout(Displays(), lost, reattach);
        }

        Display[] ApplyLayout(Display[] screens, bool lost, bool reattach)
        {
            bool changed = !SameLayout(layout, screens);
            if (lost || (changed && reattach) || !TryDisplay(screens, target.Id, out var selected) || selected.Name != target.Name)
            {
                Dispose();
                return changed && reattach ? screens : null;
            }

            layout = screens;
            target = selected;
            var box = target.Bounds;
            bool aligned = GetWindowRect(player, out var rect) && rect.left == box.x && rect.top == box.y &&
                rect.right == box.xMax && rect.bottom == box.yMax;
            if (!aligned && !FitScreen()) Dispose();
            return null;
        }

        public void Dispose()
        {
            if (!Active) return;
            // Keep the snapshot for the next Poll if Explorer is still tearing down.
            restoring = true;
            if (IsPlayer(player))
            {
                var parent = GetParent(player);
                if (parent != IntPtr.Zero && parent != GetDesktopWindow() && SetParent(player, IntPtr.Zero) == IntPtr.Zero) return;
                // Check for a top-level window after clearing WS_CHILD. Let placement perform the maximize.
                if (SetWindowLongW(player, Style, originalStyle & ~Maximized) == 0 || GetParent(player) != IntPtr.Zero ||
                    !SetWindowPos(player, IntPtr.Zero, 0, 0, 0, 0, FrameChanged | NoMove | NoSize) ||
                    !SetWindowPlacement(player, ref placement)) return;
            }
            player = worker = shell = IntPtr.Zero;
            target = default;
            layout = null;
            restoring = false;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct Point { public int x, y; }
        [StructLayout(LayoutKind.Sequential)]
        struct Area { public int left, top, right, bottom; }
        [StructLayout(LayoutKind.Sequential)]
        struct Placement
        {
            public int length, flags, show;
            public Point minimized, maximized;
            public Area normal;
        }

        [DllImport("kernel32.dll")] static extern uint GetCurrentProcessId();
        [DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();
        [DllImport("user32.dll")] static extern IntPtr GetThreadDesktop(uint threadId);
        [DllImport("user32.dll")] static extern bool EnumDesktopWindows(IntPtr desktop, VisitWindow callback, IntPtr param);
        [DllImport("user32.dll")] static extern bool SystemParametersInfoW(uint action, uint param, out Area area, uint flags);
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr window);
        [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        static extern int GetClassNameW(IntPtr window, [Out] char[] name, int count);
        [DllImport("user32.dll")] static extern bool GetLayeredWindowAttributes(IntPtr window, out uint key, out byte alpha, out uint flags);
        [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr window, uint id, out uint value, uint size);
        [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr window, uint id, out Area area, uint size);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
        [DllImport("user32.dll")] static extern IntPtr GetShellWindow();
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string type, string title);
        [DllImport("user32.dll")] static extern IntPtr SendMessageTimeoutW(IntPtr hwnd, uint msg,
            IntPtr wParam, IntPtr lParam, uint flags, uint timeout, out IntPtr result);
        [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr hwnd, int command);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr hwnd);
        [DllImport("user32.dll")] static extern uint GetWindowLongW(IntPtr hwnd, int index);
        [DllImport("user32.dll")] static extern uint SetWindowLongW(IntPtr hwnd, int index, uint value);
        [DllImport("user32.dll")] static extern IntPtr GetParent(IntPtr hwnd);
        [DllImport("user32.dll")] static extern IntPtr GetDesktopWindow();
        [DllImport("user32.dll")] static extern IntPtr SetParent(IntPtr hwnd, IntPtr parent);
        [DllImport("user32.dll")] static extern int GetSystemMetrics(int index);
        [DllImport("user32.dll")] static extern bool ScreenToClient(IntPtr hwnd, ref Point point);
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr hwnd, out Area area);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr hwnd, IntPtr after,
            int x, int y, int width, int height, uint flags);
        [DllImport("user32.dll")] static extern bool GetWindowPlacement(IntPtr hwnd, ref Placement state);
        [DllImport("user32.dll")] static extern bool SetWindowPlacement(IntPtr hwnd, ref Placement state);
        [DllImport("user32.dll")] static extern short GetAsyncKeyState(int key);
#else
        public bool Active => false;
        internal static bool ExitRequested => false;
        internal bool Attach(Display selected, Display[] screens, out string reason)
        {
            reason = "仅 Windows 独立播放器支持桌面壁纸模式。";
            return false;
        }
        internal static bool WindowMaximized => false;
        public void ToggleMaximize() { }
        internal Display[] Poll(bool reattach) => null;
        public void Dispose() { }
#endif
    }
}
