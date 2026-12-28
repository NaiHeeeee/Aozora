// SPDX-License-Identifier: MPL-2.0
//
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.
// Copyright (c) 2026 NaiHe

using System;
using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

namespace LumaDeck
{
    internal sealed class TrayHost : IDisposable
    {
        internal readonly struct Item
        {
            internal readonly string Text;
            internal readonly int Id;
            internal readonly Item[] Children;

            internal Item(string text, int id = 0, Item[] children = null)
            {
                Text = text;
                Id = id;
                Children = children;
            }
        }

#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
        const uint Notify = 0x8001, MenuReady = 0x8002;
        const uint Add = 0, Modify = 1, Delete = 2, SetFocus = 3, SetVersion = 4;
        const uint Close = 0x10, Destroy = 2, CancelMode = 0x1F;
        const uint Checked = 8, Disabled = 1, Popup = 0x10, Separator = 0x800, ByPosition = 0x400;
        static readonly WindowProc procedure = Dispatch;
        [ThreadStatic] static TrayHost owner;
        readonly Func<Item[]> build;
#if !LUMA_PORTABLE
        readonly bool localProbe;
#endif
        readonly ConcurrentQueue<int> commands = new();
#if !LUMA_PORTABLE
        readonly TaskCompletionSource<bool> ready = new();
#endif
        readonly Thread thread;
        IntPtr window;
        int disposed;
        Item[] menu;
        uint taskbar, location;
        IconData data;
        bool modern, showing, waiting, windowIconSet;
        volatile bool installed;
#if LUMA_PORTABLE
        internal TrayHost(Func<Item[]> build)
        {
#else
        internal bool Installed => installed && Volatile.Read(ref disposed) == 0;

        internal TrayHost(Func<Item[]> build) : this(build, false) { }

        TrayHost(Func<Item[]> build, bool localProbe)
        {
            this.localProbe = localProbe;
#endif
            this.build = build ?? throw new ArgumentNullException(nameof(build));
            thread = new Thread(Run) { Name = AppIdentity.ShortName + " tray", IsBackground = true };
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
        }

        internal int Poll()
        {
            if (Volatile.Read(ref disposed) != 0) return 0;
            if (!windowIconSet && installed)
            {
                var player = DesktopHost.PlayerWindow();
                if (player != IntPtr.Zero)
                {
                    // The player defaults both WM_GETICON sizes to the large icon. Use the compact resource for the caption.
                    int size = GetSystemMetrics(49); // SM_CXSMICON
                    var icon = LoadImageW(GetModuleHandleW(null), new IntPtr(103), 1, size, size, 0x8000); // LR_SHARED
                    if (icon != IntPtr.Zero) SendMessageW(player, 0x80, IntPtr.Zero, icon);
                    windowIconSet = true;
                }
            }
            if (!commands.TryDequeue(out int id)) return 0;
            if (id != 0) return id;
            // Keep the build request in the same FIFO as actions. A newer menu can renumber favorites.
            try { Interlocked.Exchange(ref menu, build()); }
            finally { Post(MenuReady); }
            return 0;
        }

        internal void ReturnFocus()
        {
            // A background notification must not take focus away from another application.
            var handle = Volatile.Read(ref window);
            if (handle == IntPtr.Zero || GetForegroundWindow() != handle) return;
            var player = DesktopHost.PlayerWindow();
            if (player != IntPtr.Zero) SetForegroundWindow(player);
        }

        void Post(uint message)
        {
            var handle = Volatile.Read(ref window);
            if (handle != IntPtr.Zero) PostMessageW(handle, message, IntPtr.Zero, IntPtr.Zero);
        }

        public void Dispose()
        {
            if (Interlocked.Exchange(ref disposed, 1) != 0) return;
            Post(CancelMode);
            Post(Close);
            if (Thread.CurrentThread != thread) thread.Join(500);
        }

        void Run()
        {
            owner = this;
            var wc = new WindowClass
            {
                size = Marshal.SizeOf<WindowClass>(), instance = GetModuleHandleW(null),
                name = AppIdentity.ShortName + ".Tray." + Guid.NewGuid().ToString("N"), proc = Marshal.GetFunctionPointerForDelegate(procedure)
            };
            bool registered = false;
            try
            {
                taskbar = RegisterWindowMessageW("TaskbarCreated");
                if (taskbar == 0 || RegisterClassExW(ref wc) == 0) return;
                registered = true;
                // A hidden top-level tool window receives Explorer's broadcast. HWND_MESSAGE does not.
                var handle = CreateWindowExW(0x80, wc.name, null, 0x80000000, 0, 0, 0, 0,
                    IntPtr.Zero, IntPtr.Zero, wc.instance, IntPtr.Zero);
                if (handle == IntPtr.Zero) return;
                Volatile.Write(ref window, handle);
                data = new IconData { size = Marshal.SizeOf<IconData>(), window = handle, id = 1,
                    flags = 0x87, callback = Notify, tip = AppIdentity.Name, version = 4, info = "", title = "" };
                var path = new StringBuilder(32768);
                if (GetModuleFileNameW(IntPtr.Zero, path, path.Capacity) > 0)
                    ExtractIconExW(path.ToString(), 0, IntPtr.Zero, out data.icon, 1);
                if (Volatile.Read(ref disposed) != 0) return;
                Install();
#if !LUMA_PORTABLE
                ready.TrySetResult(installed);
#endif
                while (Volatile.Read(ref disposed) == 0 && GetMessageW(out var msg, IntPtr.Zero, 0, 0) > 0)
                    DispatchMessageW(ref msg);
            }
            finally
            {
#if !LUMA_PORTABLE
                ready.TrySetResult(false);
#endif
                if (window != IntPtr.Zero) DestroyWindow(window);
                if (data.icon != IntPtr.Zero) DestroyIcon(data.icon);
                if (registered) UnregisterClassW(wc.name, wc.instance);
                owner = null;
            }
        }

        void Install()
        {
#if !LUMA_PORTABLE
            if (localProbe) return;
#endif
            installed = data.icon != IntPtr.Zero && (Shell_NotifyIconW(Add, ref data) || Shell_NotifyIconW(Modify, ref data));
            modern = installed && Shell_NotifyIconW(SetVersion, ref data);
        }

        static IntPtr Dispatch(IntPtr hwnd, uint message, IntPtr w, IntPtr l)
        {
            var tray = owner;
            if (tray == null || hwnd != tray.window) return DefWindowProcW(hwnd, message, w, l);
            if (message == Destroy)
            {
                if (tray.installed) Shell_NotifyIconW(Delete, ref tray.data);
                tray.installed = false;
                Volatile.Write(ref tray.window, IntPtr.Zero);
                PostQuitMessage(0);
            }
            else if (message == tray.taskbar) tray.Install();
            else if (message == MenuReady) tray.ShowMenu();
            else if (message == Notify && !tray.showing)
            {
                int code = (int)(l.ToInt64() & 0xffff);
                long id = tray.modern ? (l.ToInt64() >> 16) & 0xffff : w.ToInt64();
                if (id != tray.data.id) return IntPtr.Zero;
                if (code == 0x203 || code == 0x401) tray.commands.Enqueue(1); // Double-click or NIN_KEYSELECT
                else if (!tray.waiting && code == (tray.modern ? 0x7B : 0x205)) // WM_CONTEXTMENU or legacy WM_RBUTTONUP
                {
                    tray.waiting = true;
                    tray.location = tray.modern ? unchecked((uint)w.ToInt64()) : GetMessagePos();
                    tray.commands.Enqueue(0);
                }
            }
            else return DefWindowProcW(hwnd, message, w, l);
            return IntPtr.Zero;
        }

        void ShowMenu()
        {
            waiting = false;
            var items = Interlocked.Exchange(ref menu, null);
#if LUMA_PORTABLE
            if (showing || items == null || Volatile.Read(ref disposed) != 0) return;
#else
            if (localProbe || showing || items == null || Volatile.Read(ref disposed) != 0) return;
#endif
            var popup = BuildMenu(items);
            if (popup == IntPtr.Zero) return;
            showing = true;
            try
            {
                SetForegroundWindow(window);
                int x = unchecked((short)location), y = unchecked((short)(location >> 16));
                // TPM_RETURNCMD | TPM_NONOTIFY | TPM_RIGHTBUTTON
                int choice = TrackPopupMenuEx(popup, 0x182, x, y, window, IntPtr.Zero);
                if (choice > 0) commands.Enqueue(choice);
                else if (installed) Shell_NotifyIconW(SetFocus, ref data);
                Post(0);
            }
            finally
            {
                showing = false;
                DestroyMenu(popup);
            }
        }

        static string Label(Item item) => (item.Text ?? "").Replace("&", "&&");

#if !LUMA_PORTABLE
        // Exercise the native window and callback without adding an icon to the notification area.
        internal static bool CheckLifecycle()
        {
            var host = new TrayHost(() => Array.Empty<Item>(), true);
            bool legacy = false, version4 = false;
            try
            {
                if (!host.ready.Task.Wait(2000) || host.Installed || host.window == IntPtr.Zero) return false;
                if (host.data.icon == IntPtr.Zero || host.data.tip != "晴窗 Aozora") return false;
                Debug.Log($"PROBE_TRAY_ICON source=exe tip={host.data.tip}");
                // Legacy callbacks pass the icon ID in wParam. Version 4 packs it above the event.
                int id = (int)host.data.id;
                bool Send(int w, int l) => PostMessageW(host.window, Notify, new IntPtr(w), new IntPtr(l));
                bool Delivered() => SpinWait.SpinUntil(() => host.Poll() == 1, 1000);
                legacy = Send(id + 1, 0x203) && Send(id, 0x203) && Delivered();
                Volatile.Write(ref host.modern, true);
                version4 = Send(0, (id << 16) | 0x401) && Delivered();
            }
            finally { host.Dispose(); }
            bool closed = !host.thread.IsAlive && host.window == IntPtr.Zero;
            Debug.Log($"PROBE_TRAY_CALLBACK legacy={legacy} version4={version4} closed={closed}");
            return legacy && version4 && closed && host.commands.IsEmpty;
        }

#endif
        static IntPtr BuildMenu(Item[] items)
        {
            if (items == null || items.Length == 0) return IntPtr.Zero;
            var result = CreatePopupMenu();
            if (result == IntPtr.Zero) return result;
            foreach (var item in items)
            {
                bool parent = item.Children?.Length > 0;
                var child = parent ? BuildMenu(item.Children) : IntPtr.Zero;
                uint flags = 0;
                if (parent) flags |= Popup;
                else if (item.Id == 0) flags |= item.Text == null ? Separator : Disabled;
                if ((parent && child == IntPtr.Zero) || !AppendMenuW(result, flags,
                    parent ? child : new IntPtr(item.Id), Label(item)))
                {
                    if (child != IntPtr.Zero) DestroyMenu(child);
                    DestroyMenu(result);
                    return IntPtr.Zero;
                }
            }
            return result;
        }

#if !LUMA_PORTABLE
        internal static bool CheckMenu(Item[] items)
        {
            static bool Read(IntPtr root, Item[] expected)
            {
                if (root == IntPtr.Zero || GetMenuItemCount(root) != expected.Length) return false;
                for (int i = 0; i < expected.Length; i++)
                {
                    var item = expected[i];
                    uint state = GetMenuState(root, i, ByPosition);
                    if (state == uint.MaxValue) return false;
                    if (item.Text == null && item.Id == 0 && !(item.Children?.Length > 0))
                    {
                        if ((state & Separator) == 0) return false;
                        continue;
                    }
                    string label = Label(item);
                    var text = new StringBuilder(label.Length + 1);
                    if (GetMenuStringW(root, i, text, text.Capacity, ByPosition) != label.Length ||
                        text.ToString() != label || (state & Checked) != 0) return false;
                    if (item.Children?.Length > 0)
                    {
                        if ((state & Popup) == 0 || !Read(GetSubMenu(root, i), item.Children)) return false;
                    }
                    else if ((state & Popup) != 0 || GetMenuItemID(root, i) != item.Id ||
                        ((state & 3) != 0) != (item.Id == 0)) return false;
                }
                return true;
            }

            var popup = BuildMenu(items);
            if (popup == IntPtr.Zero) return false;
            try { return Read(popup, items); }
            finally { DestroyMenu(popup); }
        }

#endif
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct WindowClass
        {
            public int size, style;
            public IntPtr proc;
            public int classExtra, windowExtra;
            public IntPtr instance, icon, cursor, background;
            public string menuName, name;
            public IntPtr smallIcon;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct Message
        {
            public IntPtr window;
            public uint id;
            public IntPtr wParam, lParam;
            public uint time;
            public int x, y;
            public uint reserved;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct IconData
        {
            public int size;
            public IntPtr window;
            public uint id, flags, callback;
            public IntPtr icon;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string tip;
            public uint state, mask;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string info;
            public uint version;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string title;
            public uint infoFlags;
            public Guid guid;
            public IntPtr balloonIcon;
        }

        const CharSet Wide = CharSet.Unicode;
        const string User = "user32.dll", Shell = "shell32.dll";
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        delegate IntPtr WindowProc(IntPtr window, uint message, IntPtr w, IntPtr l);
        [DllImport("kernel32.dll", CharSet = Wide, ExactSpelling = true)]
        static extern IntPtr GetModuleHandleW(string name);
        [DllImport("kernel32.dll", CharSet = Wide, ExactSpelling = true)]
        static extern uint GetModuleFileNameW(IntPtr module, StringBuilder file, int size);
        [DllImport(User, CharSet = Wide, ExactSpelling = true)] static extern ushort RegisterClassExW(ref WindowClass wc);
        [DllImport(User, CharSet = Wide, ExactSpelling = true)] static extern bool UnregisterClassW(string name, IntPtr instance);
        [DllImport(User, CharSet = Wide, ExactSpelling = true)] static extern uint RegisterWindowMessageW(string name);
        [DllImport(User, CharSet = Wide, ExactSpelling = true)]
        static extern IntPtr CreateWindowExW(uint ex, string type, string title, uint style, int x, int y, int width, int height,
            IntPtr parent, IntPtr menu, IntPtr instance, IntPtr param);
        [DllImport(User)] static extern int GetSystemMetrics(int index);
        [DllImport(User)] static extern IntPtr LoadImageW(IntPtr module, IntPtr id, uint type, int width, int height, uint flags);
        [DllImport(User)] static extern IntPtr SendMessageW(IntPtr hwnd, uint message, IntPtr w, IntPtr l);
        [DllImport(User)] static extern bool DestroyWindow(IntPtr hwnd);
        [DllImport(User)] static extern IntPtr DefWindowProcW(IntPtr hwnd, uint message, IntPtr w, IntPtr l);
        [DllImport(User)] static extern int GetMessageW(out Message msg, IntPtr hwnd, uint min, uint max);
        [DllImport(User)] static extern uint GetMessagePos();
        [DllImport(User)] static extern IntPtr DispatchMessageW(ref Message msg);
        [DllImport(User)] static extern bool PostMessageW(IntPtr hwnd, uint message, IntPtr w, IntPtr l);
        [DllImport(User)] static extern void PostQuitMessage(int code);
        [DllImport(Shell, CharSet = Wide, ExactSpelling = true)] static extern bool Shell_NotifyIconW(uint op, ref IconData data);
        [DllImport(Shell, CharSet = Wide, ExactSpelling = true)]
        static extern uint ExtractIconExW(string path, int index, IntPtr large, out IntPtr small, uint count);
        [DllImport(User)] static extern IntPtr CreatePopupMenu();
        [DllImport(User)] static extern bool DestroyMenu(IntPtr menu);
        [DllImport(User)] static extern IntPtr GetForegroundWindow();
        [DllImport(User)] static extern bool SetForegroundWindow(IntPtr hwnd);
        [DllImport(User)] static extern int TrackPopupMenuEx(IntPtr menu, uint flags, int x, int y, IntPtr hwnd, IntPtr parameters);
        [DllImport(User, CharSet = Wide, ExactSpelling = true)]
        static extern bool AppendMenuW(IntPtr menu, uint flags, IntPtr id, string text);
#if !LUMA_PORTABLE
        [DllImport(User)] static extern int GetMenuItemCount(IntPtr menu);
        [DllImport(User)] static extern int GetMenuItemID(IntPtr menu, int index);
        [DllImport(User)] static extern IntPtr GetSubMenu(IntPtr menu, int index);
        [DllImport(User)] static extern uint GetMenuState(IntPtr menu, int index, uint flags);
        [DllImport(User, CharSet = Wide, ExactSpelling = true)]
        static extern int GetMenuStringW(IntPtr menu, int index, StringBuilder text, int count, uint flags);
#endif
        [DllImport(User)] static extern bool DestroyIcon(IntPtr icon);
#else
        internal TrayHost(Func<Item[]> build) { }
#if !LUMA_PORTABLE
        internal bool Installed => false;
#endif
        internal int Poll() => 0;
        internal void ReturnFocus() { }
#if !LUMA_PORTABLE
        internal static bool CheckLifecycle() => false;
        internal static bool CheckMenu(Item[] items) => false;
#endif
        public void Dispose() { }
#endif
    }
}
