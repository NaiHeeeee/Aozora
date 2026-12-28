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
    internal sealed partial class DesktopHost
    {
        internal static bool MapPoint(Rect display, int x, int y, int width, int height, out Vector2 point)
        {
            point = default;
            double localX = x - (double)display.x, localY = y - (double)display.y;
            if (width <= 0 || height <= 0 || !float.IsFinite(display.width) || !float.IsFinite(display.height)
                || !(localX >= 0 && localX < display.width && localY >= 0 && localY < display.height)) return false;
            // Windows virtual-screen coordinates start at the top. Unity's bottom row is pixel zero.
            point = new Vector2((int)(localX * width / display.width), height - 1 - (int)(localY * height / display.height));
            return true;
        }

#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
        IntPtr iconHost, iconView, iconList;

        internal static Vector2 ScreenPoint(int x, int y) => new Vector2(x, GetSystemMetrics(1) - 1 - y);

        internal bool ReadDesktopPoint(out Vector2 point, out bool pressed)
        {
            point = default;
            pressed = false;
            if (!Active || restoring || !IsPlayer(player) || GetShellWindow() != shell || GetParent(player) != worker ||
                !GetCursorPos(out var p) || !MapPoint(target.Bounds, p.x, p.y, Screen.width, Screen.height, out var mapped))
                return false;

            var hit = WindowFromPoint(p);
            if (hit == IntPtr.Zero || !FindIconList() ||
                (hit != iconList && hit != iconView && hit != iconHost && hit != worker && hit != player)) return false;
            if (IsWindowVisible(iconList) && !IsBlankList(iconList, p.x, p.y)) return false;

            // A shell provider can take time to reply. Never use the button state of a different target.
            if (!GetCursorPos(out var now) || WindowFromPoint(now) != hit) return false;
            if ((now.x != p.x || now.y != p.y) && (!MapPoint(target.Bounds, now.x, now.y, Screen.width, Screen.height, out mapped)
                || (IsWindowVisible(iconList) && !IsBlankList(iconList, now.x, now.y))))
                return false;
            const int SwapButtons = 23;
            pressed = GetAsyncKeyState(GetSystemMetrics(SwapButtons) == 0 ? 1 : 2) < 0;
            point = mapped;
            return true;
        }

        bool FindIconList()
        {
            GetWindowThreadProcessId(shell, out uint explorer);
            if (explorer == 0) return false;
            if (iconList != IntPtr.Zero && GetParent(iconList) == iconView && GetParent(iconView) == iconHost
                && GetWindowThreadProcessId(iconList, out uint pid) != 0 && pid == explorer) return true;

            iconList = IntPtr.Zero;
            var host = shell;
            do
            {
                GetWindowThreadProcessId(host, out uint owner);
                if (owner != explorer) continue;
                var view = FindWindowEx(host, IntPtr.Zero, "SHELLDLL_DefView", null);
                if (view == IntPtr.Zero) continue;
                var list = FindWindowEx(view, IntPtr.Zero, "SysListView32", null);
                if (list == IntPtr.Zero || GetWindowThreadProcessId(list, out uint process) == 0 || process != explorer)
                    continue;
                iconHost = host;
                iconView = view;
                iconList = list;
                return true;
            }
            while ((host = FindWindowEx(IntPtr.Zero, host == shell ? IntPtr.Zero : host, "WorkerW", null)) != IntPtr.Zero);
            return false;
        }

        [StructLayout(LayoutKind.Explicit, Size = 24)]
        struct HitResult
        {
            [FieldOffset(0)] public ushort type;
            [FieldOffset(8)] public int child;
        }

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        delegate int HitTest(IntPtr self, int x, int y, ref HitResult result);
        static readonly Guid AccessibleId = new("618736E0-3C3D-11CF-810C-00AA00389B71");
        static readonly char[] listClass = new char[32];
        static IntPtr hitMethod;
        static HitTest hitTest;

        internal static bool IsBlankList(IntPtr list, int x, int y)
        {
            if (list == IntPtr.Zero || !IsWindowVisible(list) || IsHungAppWindow(list)) return false;
            int n = GetClassNameW(list, listClass, listClass.Length);
            if (!listClass.AsSpan(0, n).SequenceEqual("SysListView32".AsSpan())) return false;
            var local = new Point { x = x, y = y };
            if (!ScreenToClient(list, ref local) || !GetClientRect(list, out var area) ||
                local.x < area.left || local.y < area.top || local.x >= area.right || local.y >= area.bottom)
                return false;

            const uint ClientObject = 0xFFFFFFFC;
            var iid = AccessibleId;
            if (AccessibleObjectFromWindow(list, ClientObject, ref iid, out var accessible) != 0 ||
                accessible == IntPtr.Zero) return false;
            var result = default(HitResult);
            try
            {
                // Use the local IAccessible proxy's accHitTest slot (Windows SDK oleacc.h).
                // Keep only the typed call stub, never the provider or a previous hit result.
                var method = Marshal.ReadIntPtr(Marshal.ReadIntPtr(accessible), 24 * IntPtr.Size);
                if (method != hitMethod)
                {
                    hitTest = Marshal.GetDelegateForFunctionPointer<HitTest>(method);
                    hitMethod = method;
                }
                // Only VT_I4 / CHILDID_SELF represents an unoccupied point on the list.
                return hitTest(accessible, x, y, ref result) == 0 && result.type == 3 && result.child == 0;
            }
            finally
            {
                if (result.type != 0 && result.type != 3) VariantClear(ref result);
                Marshal.Release(accessible);
            }
        }

        [DllImport("user32.dll")] static extern bool GetCursorPos(out Point point);
        [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(Point point);
        [DllImport("user32.dll")] static extern bool GetClientRect(IntPtr window, out Area area);
        [DllImport("user32.dll")] static extern bool IsHungAppWindow(IntPtr window);
        [DllImport("oleacc.dll")] static extern int AccessibleObjectFromWindow(IntPtr window, uint id, ref Guid iid, out IntPtr accessible);
        [DllImport("oleaut32.dll")] static extern int VariantClear(ref HitResult result);
#else
        internal static Vector2 ScreenPoint(int x, int y) => new Vector2(x, Screen.height - 1 - y);
        internal static bool IsBlankList(IntPtr list, int x, int y) => false;
        internal bool ReadDesktopPoint(out Vector2 point, out bool pressed)
        {
            point = default;
            pressed = false;
            return false;
        }
#endif
    }
}
