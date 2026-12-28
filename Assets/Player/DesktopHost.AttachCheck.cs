// SPDX-License-Identifier: MPL-2.0
//
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.
// Copyright (c) 2026 NaiHe

#if !LUMA_PORTABLE
using System;
using System.Runtime.InteropServices;
using UnityEngine;

namespace LumaDeck
{
    internal sealed partial class DesktopHost
    {
#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
        static bool IsTestDesktop()
        {
            var desktop = GetThreadDesktop(GetCurrentThreadId());
            var name = new char[64];
            if (desktop == IntPtr.Zero || !GetUserObjectInformationW(desktop, 2, name, name.Length * 2, out _)) return false;
            string id = new string(name).TrimEnd('\0');
            return id.StartsWith("DeckTest", StringComparison.Ordinal) && Guid.TryParseExact(id.Substring(8), "N", out _);
        }

        internal static RectInt TestBounds(bool maximized)
        {
            if (!IsTestDesktop()) return default;
            var window = PlayerWindow();
            if (window == IntPtr.Zero || !GetWindowRect(window,out var box) ||
                ((GetWindowLongW(window,Style) & Maximized) != 0) != maximized) return default;
            return new RectInt(box.left,box.top,box.right-box.left,box.bottom-box.top);
        }

        // Unity caps launch dimensions to the monitor. Resize only our dedicated test window.
        internal static bool SizeTestWindow(int width, int height)
        {
            if (width < 680 || width > 3840 || height < 450 || height > 2160 || !IsTestDesktop()) return false;
            var outer = TestBounds(false);
            return outer.width > 0 && SetWindowPos(PlayerWindow(),IntPtr.Zero,0,0,
                outer.width+width-Screen.width,outer.height+height-Screen.height,NoMove | NoActivate | 4);
        }

        // Test only the two windows created here. Never use Attach(), Poll() or a shell window.
        internal static bool CheckAttachWindow()
        {
            if (!IsTestDesktop()) return false;

            var left = new Rect(-1920, -180, 1920, 1080);
            bool mapped = MapPoint(left, -1920, -180, 1920, 1080, out var top) && top == new Vector2(0, 1079)
                && MapPoint(left, -1, 899, 1920, 1080, out var bottom) && bottom == new Vector2(1919, 0)
                && MapPoint(left, -960, 360, 1280, 720, out var scaled) && scaled == new Vector2(640, 359)
                && !MapPoint(left, -1921, 0, 1920, 1080, out _) && !MapPoint(left, 0, 0, 1920, 1080, out _)
                && !MapPoint(left, -100, -181, 1920, 1080, out _) && !MapPoint(left, -100, 900, 1920, 1080, out _);
            Debug.Log($"PROBE_ATTACH_MAP negative={mapped}");

            const uint NoFocus = 0x08000000, BlackRect = 4;
            var test = new DesktopHost();
            var host = CreateWindowExW(NoFocus, "STATIC", null, Popup | BlackRect, -128, -64, 720, 480,
                IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
            if (host == IntPtr.Zero) return false;
            var window = IntPtr.Zero;
            var replacement = IntPtr.Zero;
            try
            {
                window = CreateWindowExW(NoFocus, "STATIC", null, WindowFrame | BlackRect, 96, 90, 420, 260,
                    IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
                if (window == IntPtr.Zero || !IsPlayer(host) || !IsPlayer(window)) return false;
                replacement = CreateWindowExW(NoFocus, "STATIC", null, Popup | BlackRect, 0, 0, 720, 480,
                    IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
                if (replacement == IntPtr.Zero) return false;
                ShowWindow(host, 8);
                ShowWindow(window, 8);

                static bool Same(Area a, Area b) => a.left == b.left && a.right == b.right && a.top == b.top && a.bottom == b.bottom;
                bool Matches(Area expected) => GetWindowRect(window, out var actual) && Same(actual, expected);

                bool Exercise(bool maximized, bool fail, bool minimized, int mode = -1)
                {
                    var saved = new Placement { length = Marshal.SizeOf<Placement>() };
                    uint style = GetWindowLongW(window, Style);
                    if (test.Active || GetParent(window) != IntPtr.Zero || (style & WindowFrame) != WindowFrame ||
                        ((style & Maximized) != 0) != maximized || !GetWindowPlacement(window, ref saved) ||
                        !GetWindowRect(window, out var original) || !GetWindowRect(host, out var outer)) return false;

                    // Force FitScreen to fail after parenting by extending one pixel beyond the host.
                    var area = new Area { left = outer.left + 40, top = outer.top + 32,
                        right = fail ? outer.right + 1 : outer.left + 552, bottom = outer.top + 352 };
                    var rect = Rect.MinMaxRect(area.left, area.top, area.right, area.bottom);
                    var display = new Display("Fixture", "Private host", rect, rect, false);
                    if (minimized)
                    {
                        ShowWindow(window, 6);
                        if (!IsIconic(window)) return false;
                    }
                    bool attached = test.AttachWindow(window, host, display, out var reason);
                    bool valid = fail && !attached && !test.Active && !string.IsNullOrEmpty(reason);
                    if (!fail && attached)
                    {
                        uint mask = Child | Popup | WindowFrame | Maximized | Minimized;
                        valid = attached && test.Active && GetParent(window) == host &&
                            (GetWindowLongW(window, Style) & mask) == Child && Matches(area);
                        // Moving the host changes the client origin but not the target's screen rectangle.
                        const uint NoZOrder = 4;
                        valid = valid && SetWindowPos(host, IntPtr.Zero, outer.left + 7, outer.top + 5, 0, 0,
                            NoSize | NoActivate | NoZOrder) && !Matches(area);
                        test.layout = new[] { display };
                        test.ApplyLayout(test.layout, false, true);
                        valid &= test.Active && Matches(area);
                        if (mode < 0)
                        {
                            SetParent(window, replacement);
                            valid &= GetParent(window) == replacement;
                            valid &= test.ApplyLayout(test.layout, true, true) == null;
                        }
                        else
                        {
                            bool lost = (mode & 2) != 0, reattach = (mode & 1) != 0;
                            if (lost)
                            {
                                SetParent(window, replacement);
                                valid &= GetParent(window) == replacement;
                            }
                            var pair = new[] { display, new Display("Additional", "Second", left, left, true) };
                            var request = test.ApplyLayout(pair, lost, reattach);
                            bool retained = test.Active;
                            valid &= retained == (!lost && !reattach) && request == (reattach ? pair : null);
                            if (retained) valid &= test.ApplyLayout(pair, false, true) == null && test.Active;
                            Debug.Log($"PROBE_LAYOUT_DELTA lost={lost} reattach={reattach} retained={retained} request={request != null} valid={valid}");
                            test.Dispose();
                        }
                    }
                    // On failure inspect the automatic rollback before any cleanup in finally.
                    var after = new Placement { length = Marshal.SizeOf<Placement>() };
                    uint restoredStyle = GetWindowLongW(window, Style);
                    bool position = GetWindowRect(window, out var returned) && Same(original, returned);
                    bool normalRect = GetWindowPlacement(window, ref after) && Same(after.normal, saved.normal);
                    bool restored = !test.Active && GetParent(window) == IntPtr.Zero && restoredStyle == style &&
                        position && normalRect && after.show == saved.show;
                    Debug.Log($"PROBE_ATTACH_WINDOW maximized={maximized} failure={fail} attached={attached} minimized={minimized} " +
                        $"valid={valid} restored={restored} position={position} normalRect={normalRect} " +
                        $"style={style:X8}/{restoredStyle:X8} show={saved.show}/{after.show} " +
                        $"rect={original.left},{original.top},{original.right},{original.bottom}->{returned.left},{returned.top},{returned.right},{returned.bottom}");
                    return valid && restored;
                }

                if (!GetWindowRect(window, out var normal)) return false;
                for (int i = 0; i < 4; i++) if (!Exercise(false, false, false, i)) return false;
                foreach (bool maximized in new[] { false, true })
                {
                    if (maximized) ShowWindow(window, 3);
                    foreach (bool minimized in new[] { false, true })
                        if (!Exercise(maximized, false, minimized) || !Exercise(maximized, true, minimized)) return false;
                }
                ShowWindow(window, 9);
                return mapped && Matches(normal) && (GetWindowLongW(window, Style) & Maximized) == 0;
            }
            finally
            {
                test.Dispose();
                if (window != IntPtr.Zero) DestroyWindow(window);
                if (replacement != IntPtr.Zero) DestroyWindow(replacement);
                DestroyWindow(host);
            }
        }
#else
        internal static bool SizeTestWindow(int width, int height) => false;
        internal static RectInt TestBounds(bool maximized) => default;
        internal static bool CheckAttachWindow() => false;
#endif
    }
}
#endif
