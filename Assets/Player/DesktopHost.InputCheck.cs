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
        internal static bool CheckCoverageGeometry()
        {
            var test = new DesktopHost();
            var left = new IntPtr(1);
            var main = new IntPtr(2);
            test.AddWorkArea(new Area { left = -1920, top = -40, bottom = 1000 }, false);
            test.AddWorkArea(new Area { right = 1280, bottom = 680 }, true);
            bool Is(Cover expected, IntPtr contributor) =>
                test.CoverageResult(out var handle) == expected && contributor == handle;
            test.SubtractWindow(left, new Area { left = -1920, right = -20, top = -40, bottom = 1000 });
            if (!Is(Cover.Partial, left)) return false;
            test.SubtractWindow(main, new Area { right = 640, bottom = 680 });
            if (!Is(Cover.Partial, main)) return false;
            test.SubtractWindow(left, new Area { left = -20, right = 10, top = -40, bottom = 1000 });
            if (!Is(Cover.Full, left)) return false;
            test.SubtractWindow(main, new Area { left = 640, right = 1280, bottom = 680 });
            if (!Is(Cover.Full, main)) return false;

            test.workCount = 0;
            test.AddWorkArea(new Area { left = -1920, bottom = 1000 }, false, true);
            test.AddWorkArea(new Area { right = 1280, bottom = 680 }, true);
            test.SubtractWindow(main, new Area { right = 640, bottom = 680 });
            test.SubtractWindow(left, new Area { left = -1920, right = -20, bottom = 1000 });
            if (!Is(Cover.Partial, left)) return false;
            test.SubtractWindow(main, new Area { left = 640, right = 1280, bottom = 680 });
            if (!Is(Cover.Full, main)) return false;
            test.SubtractWindow(left, new Area { left = -20, bottom = 1000 });
            return Is(Cover.Full, left);
        }

        // Only the private desktop created by Tests/WindowCheck.ps1. No input is synthesized.
        internal static bool CheckDesktopList()
        {
            var desktop = GetThreadDesktop(GetCurrentThreadId());
            var name = new char[64];
            if (desktop == IntPtr.Zero || !GetUserObjectInformationW(desktop, 2, name, name.Length * 2, out _)) return false;
            string id = new string(name).TrimEnd('\0');
            if (!id.StartsWith("DeckTest", StringComparison.Ordinal) || !Guid.TryParseExact(id.Substring(8), "N", out _))
                return false;

            var controls = new Controls { size = 8, classes = 1 };
            if (!InitCommonControlsEx(ref controls)) return false;
            // WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW, WS_POPUP | LVS_AUTOARRANGE | LVS_SHAREIMAGELISTS.
            var list = CreateWindowExW(0x08000080, "SysListView32", null, 0x80000140, 40, 40, 480, 300,
                IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
            if (list == IntPtr.Zero) return false;
            IntPtr images = IntPtr.Zero;
            try
            {
                if (!IsPlayer(list)) return false;
                images = ImageList_Create(32, 32, 0x21, 1, 1);
                var icon = LoadIconW(IntPtr.Zero, new IntPtr(32512));
                if (images == IntPtr.Zero || icon == IntPtr.Zero || ImageList_ReplaceIcon(images, -1, icon) != 0) return false;
                SendMessageW(list, 0x1003, IntPtr.Zero, images); // LVM_SETIMAGELIST
                var item = new ListItem { mask = 3, text = "Sample" };
                if (SendMessageW(list, 0x104D, IntPtr.Zero, ref item) != IntPtr.Zero) return false; // LVM_INSERTITEMW
                ShowWindow(list, 8);
                SendMessageW(list, 0x1016, IntPtr.Zero, IntPtr.Zero); // LVM_ARRANGE
                var origin = new Point();
                if (!ClientToScreen(list, ref origin) || !GetClientRect(list, out var rect)) return false;

                bool Blocked(int part)
                {
                    var area = new Area { left = part };
                    if (SendMessageW(list, 0x100E, IntPtr.Zero, ref area) == IntPtr.Zero ||
                        area.left >= area.right || area.top >= area.bottom || area.left < 0 || area.top < 0 ||
                        area.right > rect.right || area.bottom > rect.bottom) return false;
                    return !IsBlankList(list, origin.x + (area.left + area.right) / 2, origin.y + (area.top + area.bottom) / 2);
                }

                int right = origin.x + rect.right, bottom = origin.y + rect.bottom;
                bool blank = IsBlankList(list, right - 8, bottom - 8);
                bool image = Blocked(1), label = Blocked(2);
                bool edges = !IsBlankList(list, right, bottom - 8) && !IsBlankList(list, right - 8, bottom)
                    && !IsBlankList(list, origin.x - 1, origin.y) && !IsBlankList(list, origin.x, origin.y - 1);
                int height = GetSystemMetrics(1);
                bool flip = ScreenPoint(12, 0) == new Vector2(12, height - 1) && ScreenPoint(15, height - 1) == new Vector2(15, 0);
                Debug.Log($"PROBE_DESKTOP_LIST blank={blank} icon={image} label={label} edges={edges} flip={flip}");
                return blank && image && label && edges && flip;
            }
            finally
            {
                DestroyWindow(list);
                if (images != IntPtr.Zero) ImageList_Destroy(images);
            }
        }

        [StructLayout(LayoutKind.Sequential)]
        struct Controls { public uint size, classes; }
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct ListItem
        {
            public uint mask;
            public int index, subItem;
            public uint state, stateMask;
            [MarshalAs(UnmanagedType.LPWStr)] public string text;
            public int textLength, image;
            public IntPtr data;
            public int indent, groupId;
            public uint columnCount;
            public IntPtr columns, formats;
            public int group;
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        static extern bool GetUserObjectInformationW(IntPtr obj, int index, [Out] char[] text, int bytes, out int required);
        [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        static extern IntPtr CreateWindowExW(uint ex, string type, string title, uint style, int x, int y, int width, int height,
            IntPtr parent, IntPtr menu, IntPtr instance, IntPtr param);
        [DllImport("user32.dll")] static extern bool DestroyWindow(IntPtr window);
        [DllImport("user32.dll")] static extern bool ClientToScreen(IntPtr window, ref Point point);
        [DllImport("user32.dll")] static extern IntPtr LoadIconW(IntPtr instance, IntPtr id);
        [DllImport("user32.dll")] static extern IntPtr SendMessageW(IntPtr window, uint message, IntPtr wParam, IntPtr data);
        [DllImport("user32.dll")] static extern IntPtr SendMessageW(IntPtr window, uint message, IntPtr wParam, ref ListItem item);
        [DllImport("user32.dll")] static extern IntPtr SendMessageW(IntPtr window, uint message, IntPtr wParam, ref Area rect);
        [DllImport("comctl32.dll")] static extern bool InitCommonControlsEx(ref Controls controls);
        [DllImport("comctl32.dll")] static extern IntPtr ImageList_Create(int width, int height, uint flags, int count, int grow);
        [DllImport("comctl32.dll")] static extern int ImageList_ReplaceIcon(IntPtr images, int index, IntPtr icon);
        [DllImport("comctl32.dll")] static extern bool ImageList_Destroy(IntPtr images);
#else
        internal static bool CheckCoverageGeometry() => false;
        internal static bool CheckDesktopList() => false;
#endif
    }
}
#endif
